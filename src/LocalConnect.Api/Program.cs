using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using LocalConnect.Api;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Services;
using LocalConnect.Domain;
using LocalConnect.Infrastructure.Ai;
using LocalConnect.Infrastructure.Persistence;
using LocalConnect.Infrastructure.Places;
using LocalConnect.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var databaseUrl = config["DATABASE_URL"];
var connectionString = config.GetConnectionString("LocalConnect");

if (string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(databaseUrl))
{
    var databaseUri = new Uri(databaseUrl);
    var credentials = databaseUri.UserInfo.Split(':', 2);
    var connection = new NpgsqlConnectionStringBuilder
    {
        Host = databaseUri.Host,
        Port = databaseUri.Port > 0 ? databaseUri.Port : 5432,
        Username = Uri.UnescapeDataString(credentials[0]),
        Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
        Database = databaseUri.AbsolutePath.TrimStart('/'),
        SslMode = SslMode.Require,
    };
    connectionString = connection.ConnectionString;
}

if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set DATABASE_URL or ConnectionStrings__LocalConnect.");

builder.Services.AddDbContext<LocalConnectDbContext>(options => options.UseNpgsql(
    connectionString,
    o => o.MigrationsHistoryTable(HistoryRepository.DefaultTableName, LocalConnectDbContext.Schema)));
builder.Services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<LocalConnectDbContext>());

var jwtKey = config["Jwt:Key"];
var migrateOnly = args.Contains("--migrate");
if ((jwtKey is null || jwtKey.Length < 32) && !migrateOnly)
    throw new InvalidOperationException("Set Jwt__Key to a random secret of at least 32 characters.");
var jwt = new JwtOptions { Key = jwtKey ?? new string('-', 32) };

builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ICredentialHasher, CredentialHasher>();
builder.Services.AddSingleton<ITokenIssuer, TokenIssuer>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<DirectoryService>();
builder.Services.AddSingleton(new GooglePlacesOptions
{
    Enabled = string.Equals(config["GOOGLE_PLACES_ENABLED"], "true", StringComparison.OrdinalIgnoreCase),
    ApiKey = config["GOOGLE_PLACES_API_KEY"],
    MaxResults = config.GetValue("GooglePlaces:MaxResults", 10),
    DefaultRadiusMeters = config.GetValue("GooglePlaces:DefaultRadiusMeters", 25000d),
});
builder.Services.AddHttpClient<GooglePlacesService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<BusinessService>();
builder.Services.AddScoped<EnquiryService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<AssistantService>();
builder.Services.AddSingleton(new GroqOptions
{
    Enabled = string.Equals(config["AI_ENABLED"], "true", StringComparison.OrdinalIgnoreCase),
    ApiKey = config["GROQ_API_KEY"],
    Model = config["GROQ_MODEL"],
});
builder.Services.AddHttpClient<IRecommender, GroqRecommender>(client =>
{
    client.BaseAddress = new Uri("https://api.groq.com/");
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ErrorHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = JwtOptions.Issuer,
        ValidAudience = JwtOptions.Audience,
        IssuerSigningKey = jwt.SecurityKey,
        ValidateIssuerSigningKey = true,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "sub",
        RoleClaimType = "role",
    };
    // Suspension and role changes take effect immediately rather than when the access token expires.
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<LocalConnectDbContext>();
            if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var id)
                || !Enum.TryParse<UserRole>(context.Principal.FindFirst("role")?.Value, out var role)
                || !await db.Users.AnyAsync(u => u.Id == id && u.Role == role && !u.IsSuspended, context.HttpContext.RequestAborted))
                context.Fail("Account is not active.");
        },
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Customer, p => p.RequireRole(nameof(UserRole.Customer)))
    .AddPolicy(Policies.Business, p => p.RequireRole(nameof(UserRole.BusinessOwner)))
    .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(UserRole.Admin)));

// Railway's edge sets X-Real-IP to the client address.
static string ClientKey(HttpContext c) =>
    c.Request.Headers["X-Real-IP"].FirstOrDefault() ?? c.Connection.RemoteIpAddress?.ToString() ?? "unknown";
var authPerMinute = config.GetValue("RateLimits:AuthPerMinute", 20);
var requestsPerMinute = config.GetValue("RateLimits:RequestsPerMinute", 300);
var assistantPerMinute = config.GetValue("RateLimits:AssistantPerMinute", 6);
var assistantPerDay = config.GetValue("RateLimits:AssistantPerDay", 500);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
        c.Request.Path.StartsWithSegments("/health")
            ? RateLimitPartition.GetNoLimiter("health")
            : RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(c),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = requestsPerMinute, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(Policies.AuthRateLimit, c => RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy(Policies.AssistantRateLimit, c => RateLimitPartition.GetFixedWindowLimiter(
        ClientKey(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = assistantPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
    {
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length > 0)
            policy.WithOrigins(origins.Select(o => o.TrimEnd('/')).ToArray()).AllowAnyHeader().AllowAnyMethod();
    });
});

var app = builder.Build();

// Release step: apply schema changes, create the first administrator if configured, then exit.
if (migrateOnly)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<LocalConnectDbContext>().Database.MigrateAsync();
    app.Logger.LogInformation("Database schema is up to date.");
    var email = config["Admin:Email"];
    var password = config["Admin:Password"];
    if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password)
        && await scope.ServiceProvider.GetRequiredService<AuthService>().EnsureAdminAsync(email, password, CancellationToken.None))
        app.Logger.LogInformation("Created the first administrator account.");
    return;
}

var assistantBudget = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions { PermitLimit = assistantPerDay, Window = TimeSpan.FromDays(1) });

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors("WebClient");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (LocalConnectDbContext db, CancellationToken cancellationToken) =>
{
    try
    {
        // Fails when the database is unreachable or the release step has not applied the schema.
        var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken);
        return pending.Any()
            ? Results.Problem("Database schema is out of date.", statusCode: 503)
            : Results.Ok(new { status = "ready", database = "connected" });
    }
    catch (Exception exception) when (exception is not OperationCanceledException)
    {
        return Results.Problem("Database is unavailable.", statusCode: 503);
    }
});

app.MapGet("/", () => Results.Ok(new { name = "LocalConnect API", version = "v1" }));
app.MapLocalConnectApi(assistantBudget);

app.Run();

public partial class Program { }
