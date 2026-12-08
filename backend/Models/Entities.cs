using System.ComponentModel.DataAnnotations;

namespace MiniSportsbook.Api.Models;

/// <summary>
/// 會員資料表：重點在於 Balance 使用 decimal (精準十進位) 與 RowVersion (樂觀鎖防併發超扣)
/// </summary>
public class User
{
    public int Id { get; set; }

    [MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    /// <summary>帳戶餘額，金融/運彩金額嚴禁使用 float/double，必須用 decimal</summary>
    public decimal Balance { get; set; }

    /// <summary>SQL Server 內建 rowversion，EF Core 會在 UPDATE WHERE 子句自動比對，防止併發 Race Condition</summary>
    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Bet> Bets { get; set; } = new List<Bet>();
}

/// <summary>
/// 賽事盤口資料表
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

    /// <summary>Open (開放下注) | Locked (已封盤) | Settled (已開獎結算)</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "Open";

    /// <summary>開獎結果：Home | Draw | Away (未開獎時為 null)</summary>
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
/// 注單資料表：記錄下注當下鎖定的賠率 (LockedOdds) 與防重複送出的冪等鍵 (IdempotencyKey)
/// </summary>
public class Bet
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    public int MatchId { get; set; }
    public Match? Match { get; set; }

    /// <summary>下注選項：Home | Draw | Away</summary>
    [MaxLength(10)]
    public string Selection { get; set; } = string.Empty;

    /// <summary>下注本金</summary>
    public decimal Stake { get; set; }

    /// <summary>下注當下鎖定的賠率（後續盤口改賠率不影響已成立注單）</summary>
    public decimal LockedOdds { get; set; }

    /// <summary>預計派彩金額 = Stake * LockedOdds</summary>
    public decimal PotentialPayout { get; set; }

    /// <summary>實際派彩金額（未結算或輸了為 0）</summary>
    public decimal ActualPayout { get; set; }

    /// <summary>Pending | Won | Lost</summary>
    [MaxLength(20)]
    public string Status { get; set; } = "Pending";

    /// <summary>冪等鍵（Unique Index）：防止前端連點或網路重試導致重複扣款</summary>
    [MaxLength(64)]
    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
