using System.Security.Cryptography;
using System.Text;
using Helpdesk.Core;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Helpdesk.Infrastructure.Services;

public class AuthService(AppDbContext db, IPasswordHasher<User> hasher, JwtService jwt, JwtOptions options)
{
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        var user = new User
        {
            Email = Normalize(request.Email),
            FullName = request.FullName.Trim(),
            Department = request.Department?.Trim() ?? "",
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorKind.Conflict, "Пользователь с таким email уже есть.");
        }
        return await RespondAsync(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var email = Normalize(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
        if (user is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            throw new DomainException(ErrorKind.Unauthorized, "Неверный email или пароль.");
        await db.RefreshTokens.Where(t => t.UserId == user.Id && t.ExpiresAt <= DateTime.UtcNow).ExecuteDeleteAsync();
        return await RespondAsync(user);
    }

    /// <summary>Trades a refresh token for a new pair. The old one stops working.</summary>
    public async Task<AuthResponse> RefreshAsync(string refreshToken)
    {
        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null || stored.ExpiresAt <= DateTime.UtcNow) throw Expired();
        var user = await db.Users.SingleAsync(u => u.Id == stored.UserId);
        db.RefreshTokens.Remove(stored); // Saved together with the new token.
        try
        {
            return await RespondAsync(user);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Expired(); // Another request used this token a moment earlier.
        }
    }

    /// <summary>Revokes this one session: demo accounts are shared, so the other sessions stay.</summary>
    public Task LogoutAsync(string refreshToken)
    {
        var hash = Hash(refreshToken);
        return db.RefreshTokens.Where(t => t.TokenHash == hash).ExecuteDeleteAsync();
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static DomainException Expired() => new(ErrorKind.Unauthorized, "Сессия закончилась. Войдите снова.");

    private async Task<AuthResponse> RespondAsync(User user)
    {
        var refreshToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id, TokenHash = Hash(refreshToken), ExpiresAt = DateTime.UtcNow.AddDays(options.RefreshDays)
        });
        await db.SaveChangesAsync();
        return new AuthResponse(jwt.CreateToken(user), user.ToDto(), refreshToken, options.LifetimeMinutes * 60);
    }
}
