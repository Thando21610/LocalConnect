using LocalConnect.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var connectionString = builder.Configuration.GetConnectionString("LocalConnect")
    ?? builder.Configuration["DATABASE_URL"];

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

app.UseHttpsRedirection();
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
        await db.Database.CanConnectAsync(cancellationToken);
        return Results.Ok(new { status = "ready", database = "connected" });
    }
    catch
    {
        return Results.Problem("Database is unavailable.", statusCode: 503);
    }
});

app.MapGet("/", () => Results.Ok(new { name = "LocalConnect API", version = "v1" }));

app.Run();

public partial class Program;