using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Contracts;
using PhilippineWallet.Infrastructure;
using Xunit.Abstractions;

namespace PhilippineWallet.Tests.Integration.SqlServer;

[Trait("Category", "Integration")]
[Trait("Database", "SqlServer")]
public class TransferConcurrencyTests(ITestOutputHelper output)
{
    const string Api = "/api/v1/";
    const string A = "09170000001", B = "09170000002";
    static HttpClient Client(SqlServerTestHost host) => host.CreateClient(new WebApplicationFactoryClientOptions {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true
    });

    static async Task<string> Register(HttpClient client, string mobile)
    {
        using var response = await client.PostAsJsonAsync(Api+"auth/register",
            new RegisterRequest(mobile,mobile,mobile+"@example.test","Test!"+Guid.NewGuid().ToString("N")+"9"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("customerId").GetString()!;
    }

    static async Task<TransferRequest> Quote(HttpClient c, string to, string amount)
    {
        using var response = await c.PostAsJsonAsync(Api+"transfers/quotes",new TransferQuoteRequest(to,amount));
        response.EnsureSuccessStatusCode();
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        return new(data.GetProperty("quoteId").GetString()!, "Wallet transfer");
    }

    record Call(HttpClient Client, TransferRequest Request, string Key);
    record Reply(int Status, string Code, string Id, string Body);
    static async Task<Reply> Send(Call call)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post,Api+"transfers") {
            Content = JsonContent.Create(call.Request)
        };
        message.Headers.Add("Idempotency-Key",call.Key);
        using var response = await call.Client.SendAsync(message);
        string text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        return new((int)response.StatusCode,
            root.TryGetProperty("errorCode",out var code) ? code.GetString()! : "",
            root.TryGetProperty("data",out var data) ? data.GetProperty("id").GetString()! : "",text);
    }

    static async Task<Reply[]> Race(Call[] calls)
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Each async delegate runs synchronously up to the same incomplete await.
        var pending = calls.Select(async call => { await gate.Task.ConfigureAwait(false); return await Send(call); }).ToArray();
        gate.SetResult(true);
        return await Task.WhenAll(pending);
    }

    static async Task<Guid> Seed(WalletDbContext db, string customer, long amount)
    {
        var wallet = await db.Wallets.SingleAsync(x=>x.CustomerId==customer);
        var id = (await db.LedgerAccounts.SingleAsync(x=>x.WalletId==wallet.Id)).Id;
        var funding = await db.JournalEntries.Include(x=>x.Lines)
            .SingleAsync(x=>x.OriginatingRequestId=="register-"+customer);
        if (amount==0) {
            db.JournalLines.RemoveRange(funding.Lines);
            db.JournalEntries.Remove(funding);
        } else {
            foreach (var l in funding.Lines)
                if (l.LedgerAccountId==id) l.CreditCentavos=amount;
                else l.DebitCentavos=amount;
        }
        await db.SaveChangesAsync();
        return id;
    }

    [Theory]
    [InlineData("distinct",10)]
    [InlineData("distinct",20)]
    [InlineData("opposite",20)]
    [InlineData("onequote",20)]
    public async Task ConcurrentRequests_PreserveLedgerAndBalances(string mode,int count)
    {
        await using var host = new SqlServerTestHost();
        using var a = Client(host);
        using var b = Client(host);
        await using var db = host.Inspect();
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var first = await Register(a,A);
        var second = await Register(b,B);
        bool both = mode=="opposite";
        var left = await Seed(db,first,10000);
        var right = await Seed(db,second,both ? 10000 : 0);
        var amount = mode=="opposite" ? "10.00" : "100.00";
        var shared = await Quote(a,B,amount);
        var calls = new List<Call>();
        for (int i=0; i<count; i++)
        {
            bool reverse = both && i%2==1;
            var dto = reverse ? await Quote(b,A,amount) :
                i==0 || mode=="onequote" ? shared : await Quote(a,B,amount);
            calls.Add(new(reverse ? b : a,dto,$"request-{i}"));
        }
        var replies = await Race(calls.ToArray());
        foreach (var r in replies) output.WriteLine($"{r.Status} {r.Body}");
        db.ChangeTracker.Clear();
        var lines = await db.JournalLines.ToListAsync();
        var entries = await db.JournalEntries.ToListAsync();
        var transfers = await db.WalletTransactions.ToListAsync();
        long Balance(Guid id) => lines.Where(x=>x.LedgerAccountId==id).Sum(x=>x.CreditCentavos-x.DebitCentavos);
        output.WriteLine($"A={Balance(left)} B={Balance(right)} transfers={transfers.Count} deadlocks={host.Events.Deadlocks}");
        output.WriteLine($"mode={mode} n={count} success={replies.Count(x=>x.Status==200)} conflicts={replies.Count(x=>x.Status==409)} insufficient={replies.Count(x=>x.Code=="INSUFFICIENT_FUNDS")} errors={replies.Count(x=>x.Status>=500)} debit={lines.Sum(x=>x.DebitCentavos)} credit={lines.Sum(x=>x.CreditCentavos)}");
        var reservations = await db.IdempotencyRecords.ToListAsync();
        Assert.All(transfers,t=>{
            var journal=entries.Single(x=>x.Id==t.JournalEntryId);
            Assert.Contains(reservations,r=>r.Id==journal.IdempotencyRecordId && r.Key==journal.OriginatingRequestId && r.CustomerId==t.SenderCustomerId);
        });
        Assert.Equal(replies.Count(r=>r.Status==200), transfers.Count);
        Assert.Equal(transfers.Count,entries.Count(x=>!x.OriginatingRequestId.StartsWith("register-")));
        Assert.Equal(transfers.Count,reservations.Count(x=>x.ProcessingState=="Completed"));
        Assert.Equal(transfers.Count,transfers.Select(t=>t.JournalEntryId).Distinct().Count());
        Assert.True(Balance(left)>=0 && Balance(right)>=0);
        Assert.Equal(lines.Sum(x=>x.DebitCentavos),lines.Sum(x=>x.CreditCentavos));
        Assert.All(lines,l=>Assert.Contains(entries,e=>e.Id==l.JournalEntryId));
        foreach (var e in entries)
        {
            var pair = lines.Where(x=>x.JournalEntryId==e.Id).ToList();
            Assert.Equal(2,pair.Count);
            Assert.Equal(pair.Sum(x=>x.DebitCentavos),pair.Sum(x=>x.CreditCentavos));
        }
        Assert.Equal(both ? 20000L : 10000L,Balance(left)+Balance(right));
        foreach (var t in transfers)
        {
            var e = Assert.Single(entries,x=>x.Id==t.JournalEntryId);
            Assert.Contains(calls,x=>x.Key==e.OriginatingRequestId);
            Assert.Equal(e.ReferenceNumber,t.ReferenceNumber);
            Assert.Equal(mode=="opposite" ? 1000L : 10000L,t.AmountCentavos);
            Assert.Contains(replies,r=>r.Status==200 && r.Id==t.Id.ToString());
            bool forward = t.SenderCustomerId==first;
            Assert.Equal(forward ? second : first,t.RecipientCustomerId);
            var pair = lines.Where(l=>l.JournalEntryId==e.Id);
            Assert.Contains(pair,l=>l.LedgerAccountId==(forward?left:right) && l.DebitCentavos==t.AmountCentavos && l.CreditCentavos==0);
            Assert.Contains(pair,l=>l.LedgerAccountId==(forward?right:left) && l.CreditCentavos==t.AmountCentavos && l.DebitCentavos==0);
        }

        output.WriteLine("Verified committed postings and journal pairs. States="+string.Join(",",reservations.GroupBy(x=>x.ProcessingState).Select(x=>x.Key+"="+x.Count())));

        Assert.Equal(0,host.Events.Deadlocks);
        Assert.Equal(both ? 10000L : 0L,Balance(left));
        Assert.Equal(10000L,Balance(right));
        Assert.Equal(both ? count : 1,transfers.Count);
        foreach (var r in replies.Where(x=>x.Status!=200)) {
            Assert.Equal(mode=="onequote"?409:400,r.Status);
            Assert.Equal(mode=="onequote"?"QUOTE_ALREADY_USED":"INSUFFICIENT_FUNDS",r.Code);
        }
    }
}
