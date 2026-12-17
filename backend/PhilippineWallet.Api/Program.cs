using Fido2NetLib;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Infrastructure;
using PhilippineWallet.Application;

var builder = WebApplication.CreateBuilder(args);

var sqlConnectionString = builder.Configuration.GetConnectionString("SqlServer");
if (string.IsNullOrWhiteSpace(sqlConnectionString))
    throw new InvalidOperationException("Configure the 'SqlServer' connection string before starting the API.");

builder.Services.AddDbContext<WalletDbContext>(options =>
    options.UseSqlServer(sqlConnectionString));

builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 10;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<WalletDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "xcash.auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.LoginPath = "/api/v1/auth/login";
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
        policy.WithOrigins("http://localhost:5173", "http://localhost:8080")
            .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
}
builder.Services.AddScoped<ITransferService, TransferService>();

var passkeyRpId = builder.Configuration["Passkeys:RpId"];
var passkeyOrigins = builder.Configuration.GetSection("Passkeys:Origins").GetChildren()
    .Select(x => x.Value)
    .Where(x => !string.IsNullOrWhiteSpace(x))
    .Select(x => x!)
    .ToArray();
if (builder.Environment.IsDevelopment())
{
    passkeyRpId ??= "localhost";
    if (passkeyOrigins.Length == 0)
        passkeyOrigins = ["http://localhost:5173", "http://localhost:5000", "http://localhost:8080"];
}
if (string.IsNullOrWhiteSpace(passkeyRpId) || passkeyOrigins.Length == 0)
    throw new InvalidOperationException("Configure Passkeys:RpId and Passkeys:Origins for this host.");

builder.Services.AddSingleton(new Fido2(new Fido2Configuration
{
    RPID = passkeyRpId,
    RPName = "Xcash",
    Origins = new HashSet<string>(passkeyOrigins, StringComparer.OrdinalIgnoreCase),
    Timeout = 60000
}));

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("UnhandledException");
        logger.LogError(exceptionFeature?.Error, "Unhandled request exception");

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(new
        {
            type = "https://example.com/errors/internal-server-error",
            title = "An unexpected error occurred",
            status = 500,
            detail = "Please try again.",
            errorCode = "INTERNAL_SERVER_ERROR",
            traceId = context.TraceIdentifier
        });
    });
});

if (app.Environment.IsDevelopment())
    app.UseCors("Frontend");
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1"))
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        context.Response.Headers.Expires = "0";
    }

    await next();
});
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
    await db.Database.MigrateAsync();
}

app.Run();
