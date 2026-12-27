using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LocalConnect.Application.Abstractions;
using LocalConnect.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace LocalConnect.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string Issuer = "localconnect-api";
    public const string Audience = "localconnect-app";

    /// <summary>HMAC signing secret, at least 32 bytes, supplied by the environment.</summary>
    public required string Key { get; init; }

    public SymmetricSecurityKey SecurityKey => new(Encoding.UTF8.GetBytes(Key));
}

/// <summary>ASP.NET Core Identity's salted PBKDF2 hasher.</summary>
public sealed class CredentialHasher : ICredentialHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string password) =>
        _hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
}

public sealed class TokenIssuer(JwtOptions options, TimeProvider clock) : ITokenIssuer
{
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now + AccessLifetime;
        var token = new JwtSecurityToken(
            JwtOptions.Issuer,
            JwtOptions.Audience,
            [new Claim("sub", user.Id.ToString()), new Claim("role", user.Role.ToString())],
            now,
            expires,
            new SigningCredentials(options.SecurityKey, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public string CreateRefreshToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
