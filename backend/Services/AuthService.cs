using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Models;

namespace MiniSportsbook.Api.Services;

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task<AuthResponse> RegisterAsync(RegisterRequest request);
    Task<AuthResponse> DemoLoginAsync(string role);
    Task<object> DeleteOwnAccountAsync(int userId);
}

/// <summary>
/// Handles password verification (PBKDF2 salted hash) and JWT Bearer token issuance for RBAC.
/// </summary>
public class AuthService : IAuthService
{
    public const string DefaultDemoJwtKey = "MiniSportsbook-Demo-JWT-Signing-Key-2026-ChangeInProd!";
    public const string DefaultIssuer = "MiniSportsbook.Api";
    public const string DefaultAudience = "MiniSportsbook.Client";

    private sealed record CachedAuthUser(int Id, string Username, string Role, string PasswordHash, bool IsDeleted);

    private static readonly DistributedCacheEntryOptions AuthCacheOptions = new()
    {
        SlidingExpiration = TimeSpan.FromHours(24)
    };

    private readonly SportsbookDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly IDistributedCache _cache;
    private readonly PasswordHasher<User> _passwordHasher = new();

    public AuthService(SportsbookDbContext db, IConfiguration configuration, IDistributedCache cache)
    {
        _db = db;
        _configuration = configuration;
        _cache = cache;
    }

    private async Task<CachedAuthUser?> GetUserByUsernameAsync(string username)
    {
        var key = $"sportsbook:auth:{username}";
        var cached = await _cache.GetJsonAsync<CachedAuthUser>(key);
        if (cached is not null)
            return cached;

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == username);

        if (user is null)
            return null;

        var authUser = new CachedAuthUser(user.Id, user.Username, user.Role, user.PasswordHash, user.IsDeleted);
        await _cache.SetJsonAsync(key, authUser, AuthCacheOptions);
        return authUser;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var user = await GetUserByUsernameAsync(request.Username.Trim());

        if (user is null || user.IsDeleted || string.IsNullOrEmpty(user.PasswordHash))
            throw new DomainException("Invalid username or password.", StatusCodes.Status401Unauthorized);

        var verify = _passwordHasher.VerifyHashedPassword(new User { Id = user.Id, Username = user.Username }, user.PasswordHash, request.Password);
        if (verify == PasswordVerificationResult.Failed)
            throw new DomainException("Invalid username or password.", StatusCodes.Status401Unauthorized);

        return IssueToken(user.Id, user.Username, user.Role);
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        var username = request.Username.Trim();
        if (username.Length < 3 || username.Length > 32)
            throw new DomainException("Username must be between 3 and 32 characters.");

        if (request.Password.Length < 6)
            throw new DomainException("Password must be at least 6 characters.");

        var exists = await _db.Users.AsNoTracking().AnyAsync(u => u.Username == username);
        if (exists)
            throw new DomainException($"Username '{username}' is already taken.", StatusCodes.Status409Conflict);

        // Role is strictly assigned server-side as "Player" to prevent privilege escalation.
        var user = new User
        {
            Username = username,
            Role = "Player",
            Balance = 10000.00m,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        _db.Users.Add(user);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new DomainException($"Username '{username}' is already taken.", StatusCodes.Status409Conflict);
        }

        var authUser = new CachedAuthUser(user.Id, user.Username, user.Role, user.PasswordHash, user.IsDeleted);
        await _cache.SetJsonAsync($"sportsbook:auth:{user.Username}", authUser, AuthCacheOptions);
        return IssueToken(user.Id, user.Username, user.Role);
    }

    /// <summary>
    /// Soft-deletes and anonymizes a Player account while preserving settled bet history for audit compliance.
    /// Rejects deletion if the player has any unsettled Pending bets or is a built-in demo account.
    /// </summary>
    public async Task<object> DeleteOwnAccountAsync(int userId)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.IsDeleted)
            throw new DomainException("Account not found.", StatusCodes.Status404NotFound);

        if (user.Username is "DemoPlayer" or "DemoTrader" || user.Role != "Player")
            throw new DomainException("Built-in demo and trader accounts cannot be self-deleted.");

        var hasPendingBets = await _db.Bets.AsNoTracking()
            .AnyAsync(b => b.UserId == userId && b.Status == "Pending");
        if (hasPendingBets)
            throw new DomainException(
                "Cannot delete account while you have unsettled pending bets. Wait for settlement first.",
                StatusCodes.Status409Conflict);

        var oldUsername = user.Username;
        user.IsDeleted = true;
        user.DeletedAt = DateTime.UtcNow;
        user.Username = $"deleted_{user.Id}_{DateTime.UtcNow:yyyyMMddHHmmss}";
        user.PasswordHash = string.Empty;

        await _db.SaveChangesAsync();

        await _cache.RemoveSafeAsync($"sportsbook:auth:{oldUsername}");
        await _cache.RemoveSafeAsync($"sportsbook:user:{userId}");
        await _cache.RemoveSafeAsync($"sportsbook:bets:{userId}");

        return new
        {
            message = "Account soft-deleted and anonymized. Settled bet history is preserved for audit compliance."
        };
    }

    public async Task<AuthResponse> DemoLoginAsync(string role)
    {
        var normalized = role.Trim().ToLowerInvariant() switch
        {
            "player" => "Player",
            "trader" or "admin" => "Trader",
            _ => throw new DomainException("Demo role must be 'Player' or 'Trader'.")
        };

        var targetUsername = normalized == "Trader" ? "DemoTrader" : "DemoPlayer";
        var user = await GetUserByUsernameAsync(targetUsername);

        if (user is null)
            throw new DomainException($"Demo user '{targetUsername}' not found.", StatusCodes.Status404NotFound);

        return IssueToken(user.Id, user.Username, user.Role);
    }

    private AuthResponse IssueToken(int userId, string username, string role)
    {
        var keyString = _configuration["Jwt:Key"] ?? DefaultDemoJwtKey;
        var issuer = _configuration["Jwt:Issuer"] ?? DefaultIssuer;
        var audience = _configuration["Jwt:Audience"] ?? DefaultAudience;

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyString));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddHours(8);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials
        );

        var encoded = new JwtSecurityTokenHandler().WriteToken(token);
        return new AuthResponse(encoded, userId, username, role, expiresAt);
    }
}
