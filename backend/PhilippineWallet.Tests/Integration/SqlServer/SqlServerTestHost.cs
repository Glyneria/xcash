using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using PhilippineWallet.Infrastructure;
using PhilippineWallet.Domain;
using System.Data.Common;
// Top-level Program is internal. WebApplicationFactory resolves the entry point by assembly.
using ApiAssembly = PhilippineWallet.Api.Controllers.TransferController;

namespace PhilippineWallet.Tests.Integration.SqlServer;

internal sealed class SqlServerTestHost : WebApplicationFactory<ApiAssembly>
{
    readonly string connection;
    public readonly Probe Events = new();
    public SqlServerTestHost()
    {
        var input = Environment.GetEnvironmentVariable("XCASH_TEST_SQL")
            ?? throw new InvalidOperationException("Set XCASH_TEST_SQL to a disposable Docker SQL Server or LocalDB instance.");
        var builder = new SqlConnectionStringBuilder(input);
        if (!new[] { "localhost", "127.0.0.1", @"(localdb)\MSSQLLocalDB" }.Contains(
                builder.DataSource.Split(',')[0], StringComparer.OrdinalIgnoreCase)
            || builder.AttachDBFilename.Length != 0)
            throw new InvalidOperationException("Local test SQL Server only.");
        builder.InitialCatalog = "XCASH_Test_" + Guid.NewGuid().ToString("N");
        connection = builder.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(s =>
        {
            s.AddSingleton<ILoggerProvider>(new SqlErrors(Events));
            s.RemoveAll<IDbContextOptionsConfiguration<WalletDbContext>>();
            s.RemoveAll<DbContextOptions<WalletDbContext>>();
            s.RemoveAll<WalletDbContext>();
            s.AddDbContext<WalletDbContext>(o => o.UseSqlServer(connection).AddInterceptors(Events));
        });
    }

    public WalletDbContext Inspect() => new(new DbContextOptionsBuilder<WalletDbContext>()
        .UseSqlServer(connection).Options);

    public override async ValueTask DisposeAsync()
    {
        try { await base.DisposeAsync(); }
        finally
        {
            await using var db = Inspect();
            await db.Database.EnsureDeletedAsync();
        }
    }
}

internal sealed class Probe : DbCommandInterceptor
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<SqlException,byte> victims = new();
    public int Deadlocks => victims.Count;
    public void Observe(Exception? error)
    {
        for (var ex=error; ex!=null; ex=ex.InnerException)
            if (ex is SqlException sql && sql.Errors.Cast<SqlError>().Any(x=>x.Number==1205))
                victims.TryAdd(sql,0);
    }
    public override Task CommandFailedAsync(DbCommand cmd, CommandErrorEventData e, CancellationToken ct = default)
    {
        Observe(e.Exception);
        return Task.CompletedTask;
    }
 }
// Some errors arrive while enumerating the reader, after the command callback.
// Deduplicate the same exception logged by EF, middleware and the API handler.
internal sealed class SqlErrors(Probe probe) : ILoggerProvider, ILogger
{
    public void Dispose() {}
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => level >= LogLevel.Error;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
        Func<TState,Exception?,string> formatter) => probe.Observe(error);
}
