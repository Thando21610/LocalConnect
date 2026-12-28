using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalConnect.Application;
using LocalConnect.Application.Services;
using LocalConnect.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(LocalConnect.Api.Tests.ApiFactory))]

namespace LocalConnect.Api.Tests;

/// <summary>The real API against a real PostgreSQL, migrated with the production migrations.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";
    public const string Password = "Correct-horse-1";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine").Build();

    /// <summary>Real time plus an offset, so expiry can be tested.</summary>
    public OffsetClock Clock { get; } = new();

    public async Task<HttpClient> SignInAsync(string email)
    {
        var client = CreateClient();
        client.Authorize(await client.PostOk<AuthResponse>("/api/v1/auth/login", new LoginRequest(email, Password)));
        return client;
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LocalConnectDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<AuthService>().EnsureAdminAsync(AdminEmail, Password, default);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        // Never call a real AI provider, whatever the environment holds.
        builder.UseSetting("AI_ENABLED", "false");
        builder.UseSetting("ConnectionStrings:LocalConnect", _database.GetConnectionString());
        builder.UseSetting("Jwt:Key", "integration-test-signing-key-0123456789");
        builder.UseSetting("RateLimits:AuthPerMinute", "100000");
        builder.UseSetting("RateLimits:RequestsPerMinute", "100000");
        builder.UseSetting("Cors:AllowedOrigins:0", "https://web.example");
    }

    public async Task<(HttpClient Client, AuthResponse Session)> RegisterAsync(string role)
    {
        var client = CreateClient();
        var email = $"{Guid.NewGuid():N}@test.local";
        var session = await client.PostOk<AuthResponse>("/api/v1/auth/register", new RegisterRequest(email, Password, "Test " + role, null, role));
        client.Authorize(session);
        return (client, session);
    }

    public async Task<HttpClient> AdminAsync()
    {
        var client = CreateClient();
        client.Authorize(await client.PostOk<AuthResponse>("/api/v1/auth/login", new LoginRequest(AdminEmail, Password)));
        return client;
    }
}

public sealed class OffsetClock : TimeProvider
{
    private TimeSpan _offset;

    public void Advance(TimeSpan by) => _offset += by;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;
}

public static class HttpExtensions
{
    public static void Authorize(this HttpClient client, AuthResponse session) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

    public static async Task<T> Read<T>(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {body}");
        return JsonSerializer.Deserialize<T>(body, ApiFactory.Json)!;
    }

    public static async Task<T> GetOk<T>(this HttpClient client, string url) => await (await client.GetAsync(url)).Read<T>();

    public static async Task<T> PostOk<T>(this HttpClient client, string url, object body) =>
        await (await client.PostAsJsonAsync(url, body, ApiFactory.Json)).Read<T>();

    public static async Task<T> PutOk<T>(this HttpClient client, string url, object body) =>
        await (await client.PutAsJsonAsync(url, body, ApiFactory.Json)).Read<T>();

    public static async Task<HttpStatusCode> Status(this HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: ApiFactory.Json);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
