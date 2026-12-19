using System.ComponentModel.DataAnnotations;

namespace MiniSportsbook.Api.Models;

// Immutable DTOs using C# records to decouple API contracts from database entities.

public record PlaceBetRequest(
    int UserId,
    int MatchId,
    [Required] string Selection,
    [Range(10, 100000)] decimal Stake,
    [Required, MaxLength(64)] string IdempotencyKey
);

public record BetResponse(
    int Id,
    int UserId,
    int MatchId,
    string MatchTitle,
    string Selection,
    decimal Stake,
    decimal LockedOdds,
    decimal PotentialPayout,
    decimal ActualPayout,
    string Status,
    string IdempotencyKey,
    DateTime CreatedAt
);

public record UpdateOddsRequest(
    [Range(1.01, 50.0)] decimal HomeOdds,
    [Range(0, 50.0)] decimal DrawOdds,
    [Range(1.01, 50.0)] decimal AwayOdds,
    string? Status
);

public record SettleMatchRequest(
    [Required] string Result // Home | Draw | Away
);

public record TopUpRequest(
    [Range(100, 100000)] decimal Amount
);

public record LoginRequest(
    [Required] string Username,
    [Required] string Password
);

public record RegisterRequest(
    [Required, MinLength(3), MaxLength(32)] string Username,
    [Required, MinLength(6), MaxLength(100)] string Password
);

public record DemoLoginRequest(
    [Required] string Role // Player | Trader
);

public record AuthResponse(
    string Token,
    int UserId,
    string Username,
    string Role,
    DateTime ExpiresAt
);

/// <summary>
/// Projection DTO mapped from Dapper raw T-SQL analytics query.
/// </summary>
public class HotMatchReportDto
{
    public int MatchId { get; set; }
    public string League { get; set; } = string.Empty;
    public string MatchTitle { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int TotalBets { get; set; }
    public decimal TotalStake { get; set; }
    public decimal TotalPayout { get; set; }
    public decimal HouseNetProfit { get; set; }
}
