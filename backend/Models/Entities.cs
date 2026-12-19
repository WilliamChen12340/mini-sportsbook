using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MiniSportsbook.Api.Models;

/// <summary>
/// User account entity: uses decimal for financial precision and RowVersion for optimistic concurrency control.
/// </summary>
public class User
{
    public int Id { get; set; }

    [MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    /// <summary>RBAC role: Player | Trader | Admin</summary>
    [MaxLength(32)]
    public string Role { get; set; } = "Player";

    /// <summary>PBKDF2 salted password hash (never serialized in API responses).</summary>
    [JsonIgnore]
    [MaxLength(512)]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Wallet balance. Always use decimal (never float/double) for financial amounts.</summary>
    public decimal Balance { get; set; }

    /// <summary>SQL Server rowversion token; EF Core checks it in UPDATE WHERE clauses to prevent race conditions.</summary>
    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    /// <summary>Soft-delete flag: preserves settled bet history for financial audit compliance.</summary>
    public bool IsDeleted { get; set; } = false;

    public DateTime? DeletedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Bet> Bets { get; set; } = new List<Bet>();
}

/// <summary>
/// Sports match and betting market entity.
/// </summary>
public class Match
{
    public int Id { get; set; }

    [MaxLength(50)]
    public string League { get; set; } = string.Empty;

    [MaxLength(80)]
    public string HomeTeam { get; set; } = string.Empty;

    [MaxLength(80)]
    public string AwayTeam { get; set; } = string.Empty;

    public DateTime StartTime { get; set; }

    /// <summary>Open | Locked | Settled</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "Open";

    /// <summary>Settlement result: Home | Draw | Away (null before settlement)</summary>
    [MaxLength(10)]
    public string? Result { get; set; }

    public decimal HomeOdds { get; set; }
    public decimal DrawOdds { get; set; }
    public decimal AwayOdds { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<Bet> Bets { get; set; } = new List<Bet>();
}

/// <summary>
/// Bet ticket entity: captures locked odds at placement time and enforces idempotency via a unique key.
/// </summary>
public class Bet
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public int MatchId { get; set; }
    public Match? Match { get; set; }

    /// <summary>Bet selection: Home | Draw | Away</summary>
    [MaxLength(10)]
    public string Selection { get; set; } = string.Empty;

    /// <summary>Wagered stake amount</summary>
    public decimal Stake { get; set; }

    /// <summary>Odds locked at bet placement time (unaffected by subsequent odds changes)</summary>
    public decimal LockedOdds { get; set; }

    /// <summary>Expected payout = Stake * LockedOdds</summary>
    public decimal PotentialPayout { get; set; }

    /// <summary>Actual credited payout (0 if pending or lost)</summary>
    public decimal ActualPayout { get; set; }

    /// <summary>Pending | Won | Lost</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "Pending";

    /// <summary>Idempotency key (Unique Index) to prevent duplicate charges on retries or double-clicks</summary>
    [MaxLength(64)]
    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
