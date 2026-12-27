using LocalConnect.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var databaseUrl = builder.Configuration["DATABASE_URL"];
var connectionString = builder.Configuration.GetConnectionString("LocalConnect");

if (string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(databaseUrl))
{
    var databaseUri = new Uri(databaseUrl);
    var credentials = databaseUri.UserInfo.Split(':', 2);
    var databaseName = databaseUri.AbsolutePath.TrimStart('/');

    var connection = new NpgsqlConnectionStringBuilder
    {
        Host = databaseUri.Host,
        Port = databaseUri.Port > 0 ? databaseUri.Port : 5432,
        Username = Uri.UnescapeDataString(credentials[0]),
        Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
        Database = databaseName,
        SslMode = SslMode.Require,
        TrustServerCertificate = true
    };
    connectionString = connection.ConnectionString;
}

if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<LocalConnectDbContext>(options =>
        options.UseNpgsql(connectionString));
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length > 0)
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
    });
});

var app = builder.Build();

app.UseCors("WebClient");

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (IServiceProvider services, CancellationToken cancellationToken) =>
{
    var db = services.GetService<LocalConnectDbContext>();
    if (db is null)
        return Results.Problem("Database connection is not configured.", statusCode: 503);

    try
    {
        var connected = await db.Database.CanConnectAsync(cancellationToken);
        return connected
            ? Results.Ok(new { status = "ready", database = "connected" })
            : Results.Problem("Database is unavailable.", statusCode: 503);
    }
    catch
    {
        return Results.Problem("Database is unavailable.", statusCode: 503);
    }
});

app.MapGet("/", () => Results.Ok(new { name = "LocalConnect API", version = "v1" }));

app.Run();

public partial class Program { }
