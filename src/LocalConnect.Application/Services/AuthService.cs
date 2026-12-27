using System.Net.Mail;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Application.Services;

public sealed class AuthService(IAppDbContext db, ICredentialHasher hasher, ITokenIssuer tokens, TimeProvider clock)
{
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);
    private const int MaxFailedSignIns = 8;
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        // Admin accounts are never self-registered.
        UserRole? role = request.Role?.ToLowerInvariant() switch
        {
            "customer" => UserRole.Customer,
            "business" or "businessowner" => UserRole.BusinessOwner,
            _ => null,
        };
        var check = new Validator()
            .Check(email.Length <= 254 && MailAddress.TryCreate(email, out var parsed) && parsed.Address == email, "email", "Enter a valid email address.")
            .Text(request.DisplayName, "displayName", 2, 80)
            .Optional(request.Phone, "phone", 30)
            .Check(role is not null, "role", "Role must be 'customer' or 'business'.");
        CheckPassword(check, request.Password, "password");
        check.ThrowIfInvalid();

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw AppException.Conflict("An account with that email already exists.");

        var user = new User
        {
            Email = email,
            DisplayName = request.DisplayName.Trim(),
            Phone = Clean.Trimmed(request.Phone),
            Role = role!.Value,
            CreatedAt = Now,
        };
        user.PasswordHash = hasher.Hash(user, request.Password);
        db.Users.Add(user);
        return await IssueAsync(user, Guid.NewGuid(), ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);
        var invalid = AppException.Unauthorized("Email or password is incorrect.");
        if (user is null)
        {
            // Spend comparable time so response timing does not reveal which emails exist.
            hasher.Hash(new User { Email = email, DisplayName = email }, request.Password ?? string.Empty);
            throw invalid;
        }

        if (user.LockedUntil > Now)
            throw new AppException(429, "Too many failed sign-in attempts. Try again in a few minutes.");

        if (!hasher.Verify(user, request.Password ?? string.Empty))
        {
            user.FailedSignIns++;
            if (user.FailedSignIns >= MaxFailedSignIns)
            {
                user.LockedUntil = Now + Lockout;
                user.FailedSignIns = 0;
            }

            await db.SaveChangesAsync(ct);
            throw invalid;
        }

        if (user.IsSuspended)
            throw AppException.Forbidden("This account is suspended.");

        user.FailedSignIns = 0;
        user.LockedUntil = null;
        return await IssueAsync(user, Guid.NewGuid(), ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var invalid = AppException.Unauthorized("Your session has expired. Sign in again.");
        var hash = tokens.HashRefreshToken(request.RefreshToken ?? string.Empty);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct) ?? throw invalid;
        if (stored.RevokedAt is not null)
        {
            await RevokeAsync(db.RefreshTokens.Where(t => t.FamilyId == stored.FamilyId), ct);
            throw invalid;
        }

        var user = await db.Users.SingleAsync(u => u.Id == stored.UserId, ct);
        if (stored.ExpiresAt <= Now || user.IsSuspended)
            throw invalid;

        // Conditional update so two concurrent refreshes cannot both rotate the same token.
        var now = Now;
        var rotated = await db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
        return rotated == 1 ? await IssueAsync(user, stored.FamilyId, ct) : throw invalid;
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = tokens.HashRefreshToken(request.RefreshToken ?? string.Empty);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is not null)
            await RevokeAsync(db.RefreshTokens.Where(t => t.FamilyId == stored.FamilyId), ct);
    }

    public async Task<UserDto> GetAsync(Guid userId, CancellationToken ct) =>
        UserDto.From(await db.Users.SingleAsync(u => u.Id == userId, ct));

    public async Task<UserDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        new Validator().Text(request.DisplayName, "displayName", 2, 80).Optional(request.Phone, "phone", 30).ThrowIfInvalid();
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        user.DisplayName = request.DisplayName.Trim();
        user.Phone = Clean.Trimmed(request.Phone);
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }

    /// <summary>Changing the password ends every other session and returns a fresh one.</summary>
    public async Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var check = new Validator();
        CheckPassword(check, request.NewPassword, "newPassword");
        check.ThrowIfInvalid();

        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        if (!hasher.Verify(user, request.CurrentPassword ?? string.Empty))
            throw AppException.BadRequest("Your current password is incorrect.");

        user.PasswordHash = hasher.Hash(user, request.NewPassword);
        await RevokeAsync(db.RefreshTokens.Where(t => t.UserId == userId), ct);
        return await IssueAsync(user, Guid.NewGuid(), ct);
    }

    /// <summary>Creates the first administrator from configuration. Never changes an existing account.</summary>
    public async Task<bool> EnsureAdminAsync(string email, string password, CancellationToken ct)
    {
        email = NormalizeEmail(email);
        if (email.Length == 0 || await db.Users.AnyAsync(u => u.Email == email || u.Role == UserRole.Admin, ct))
            return false;

        var check = new Validator();
        CheckPassword(check, password, "password");
        check.ThrowIfInvalid();

        var user = new User { Email = email, DisplayName = "Administrator", Role = UserRole.Admin, CreatedAt = Now };
        user.PasswordHash = hasher.Hash(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static void CheckPassword(Validator check, string? password, string field) =>
        check.Check(
            password is { Length: >= 10 and <= 128 } && password.Any(char.IsLetter) && password.Any(char.IsDigit),
            field,
            "Use 10 to 128 characters with at least one letter and one number.");

    private async Task RevokeAsync(IQueryable<RefreshToken> query, CancellationToken ct)
    {
        var now = Now;
        await query.Where(t => t.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private async Task<AuthResponse> IssueAsync(User user, Guid family, CancellationToken ct)
    {
        var refresh = tokens.CreateRefreshToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            FamilyId = family,
            TokenHash = tokens.HashRefreshToken(refresh),
            CreatedAt = Now,
            ExpiresAt = Now + RefreshLifetime,
        });
        await db.SaveChangesAsync(ct);
        var (access, expires) = tokens.CreateAccessToken(user);
        return new AuthResponse(access, expires, refresh, UserDto.From(user));
    }
}
