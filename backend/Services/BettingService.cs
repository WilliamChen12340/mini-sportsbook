using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Models;

namespace MiniSportsbook.Api.Services;

/// <summary>
/// 運彩核心商業邏輯層（透過 DI 註冊為 Scoped 生命週期，與同一個 Request 的 DbContext 共用）
/// </summary>
public class BettingService : IBettingService
{
    private static readonly HashSet<string> ValidSelections = new(StringComparer.OrdinalIgnoreCase)
    {
        "Home", "Draw", "Away"
    };

    private readonly SportsbookDbContext _db;
    private readonly string _connectionString;

    public BettingService(SportsbookDbContext db, IConfiguration configuration)
    {
        _db = db;
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Missing DefaultConnection string.");
    }

    public async Task<List<Match>> GetMatchesAsync()
    {
        // 唯讀查詢加上 AsNoTracking()：關閉 EF Core Change Tracker，減少記憶體配置與 CPU 開銷
        return await _db.Matches
            .AsNoTracking()
            .OrderBy(m => m.StartTime)
            .ToListAsync();
    }

    public async Task<User> GetUserAsync(int userId)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            throw new DomainException($"找不到會員 (ID: {userId})", StatusCodes.Status404NotFound);
        return user;
    }

    public async Task<User> TopUpAsync(int userId, decimal amount)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            throw new DomainException($"找不到會員 (ID: {userId})", StatusCodes.Status404NotFound);

        user.Balance += amount;
        await _db.SaveChangesAsync();
        return user;
    }

    /// <summary>
    /// 核心下注交易：冪等性防重 + ACID Transaction + 封盤檢查 + 樂觀鎖防併發超扣
    /// </summary>
    public async Task<BetResponse> PlaceBetAsync(PlaceBetRequest request)
    {
        if (!ValidSelections.Contains(request.Selection))
            throw new DomainException("無效的下注選項，請選擇 Home、Draw 或 Away。");

        var normalizedSelection = NormalizeSelection(request.Selection);

        // 1. 冪等性檢查 (Idempotency)：如果同一個 IdempotencyKey 已下注成功，直接回傳原注單不重複扣款
        var existingBet = await _db.Bets
            .AsNoTracking()
            .Include(b => b.Match)
            .FirstOrDefaultAsync(b => b.IdempotencyKey == request.IdempotencyKey);

        if (existingBet is not null)
            return ToBetResponse(existingBet);

        // 2. 開啟資料庫交易 (Transaction)：確保「扣款」與「建立注單」要嘛同時成功，要嘛同時回滾
        await using var tx = await _db.Database.BeginTransactionAsync();

        var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == request.MatchId);
        if (match is null)
            throw new DomainException($"找不到賽事 (ID: {request.MatchId})", StatusCodes.Status404NotFound);

        if (!string.Equals(match.Status, "Open", StringComparison.OrdinalIgnoreCase))
            throw new DomainException($"該場賽事目前狀態為「{match.Status}」，已停止下注。", StatusCodes.Status409Conflict);

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId);
        if (user is null)
            throw new DomainException($"找不到會員 (ID: {request.UserId})", StatusCodes.Status404NotFound);

        if (user.Balance < request.Stake)
            throw new DomainException($"餘額不足！目前餘額：{user.Balance:N2}，下注金額：{request.Stake:N2}");

        var lockedOdds = normalizedSelection switch
        {
            "Home" => match.HomeOdds,
            "Draw" => match.DrawOdds,
            "Away" => match.AwayOdds,
            _ => throw new DomainException("無效的下注選項。")
        };

        // 3. 扣款並建立注單（EF Core 會在 UPDATE Users 時自動檢查 RowVersion 樂觀鎖）
        user.Balance -= request.Stake;

        var bet = new Bet
        {
            UserId = user.Id,
            MatchId = match.Id,
            Selection = normalizedSelection,
            Stake = request.Stake,
            LockedOdds = lockedOdds,
            PotentialPayout = Math.Round(request.Stake * lockedOdds, 2, MidpointRounding.AwayFromZero),
            ActualPayout = 0m,
            Status = "Pending",
            IdempotencyKey = request.IdempotencyKey,
            CreatedAt = DateTime.UtcNow
        };

        _db.Bets.Add(bet);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        bet.Match = match;
        return ToBetResponse(bet);
    }

    public async Task<List<BetResponse>> GetUserBetsAsync(int userId)
    {
        // 使用 Include(b => b.Match) 一次 JOIN 撈出賽事名稱，避免 N+1 Query 問題
        var bets = await _db.Bets
            .AsNoTracking()
            .Include(b => b.Match)
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();

        return bets.Select(ToBetResponse).ToList();
    }

    public async Task<Match> UpdateOddsAsync(int matchId, UpdateOddsRequest request)
    {
        var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == matchId);
        if (match is null)
            throw new DomainException($"找不到賽事 (ID: {matchId})", StatusCodes.Status404NotFound);

        if (match.Status == "Settled")
            throw new DomainException("已開獎結算的賽事不可再修改賠率。", StatusCodes.Status409Conflict);

        match.HomeOdds = request.HomeOdds;
        match.DrawOdds = request.DrawOdds;
        match.AwayOdds = request.AwayOdds;

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (request.Status is not ("Open" or "Locked"))
                throw new DomainException("控盤狀態僅能切換為 Open 或 Locked。");
            match.Status = request.Status;
        }

        await _db.SaveChangesAsync();
        return match;
    }

    /// <summary>
    /// 開獎批次結算派彩：在同一個 Transaction 內更新賽事狀態、結算所有 Pending 注單並派彩入帳
    /// </summary>
    public async Task<object> SettleMatchAsync(int matchId, SettleMatchRequest request)
    {
        if (!ValidSelections.Contains(request.Result))
            throw new DomainException("無效的開獎結果，請輸入 Home、Draw 或 Away。");

        var normalizedResult = NormalizeSelection(request.Result);

        await using var tx = await _db.Database.BeginTransactionAsync();

        var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == matchId);
        if (match is null)
            throw new DomainException($"找不到賽事 (ID: {matchId})", StatusCodes.Status404NotFound);

        if (match.Status == "Settled")
            throw new DomainException("該賽事已完成開獎結算，請勿重複結算。", StatusCodes.Status409Conflict);

        match.Status = "Settled";
        match.Result = normalizedResult;

        // 搭配資料庫複合索引 (MatchId, Status) 走 Index Seek，並用 Include 一次載入會員避免 N+1
        var pendingBets = await _db.Bets
            .Include(b => b.User)
            .Where(b => b.MatchId == matchId && b.Status == "Pending")
            .ToListAsync();

        int wonCount = 0;
        decimal totalPayout = 0m;

        foreach (var bet in pendingBets)
        {
            if (bet.Selection == normalizedResult)
            {
                bet.Status = "Won";
                bet.ActualPayout = bet.PotentialPayout;
                if (bet.User is not null)
                {
                    bet.User.Balance += bet.PotentialPayout;
                }
                wonCount++;
                totalPayout += bet.PotentialPayout;
            }
            else
            {
                bet.Status = "Lost";
                bet.ActualPayout = 0m;
            }
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return new
        {
            matchId = match.Id,
            result = normalizedResult,
            settledBets = pendingBets.Count,
            wonBets = wonCount,
            totalPayout
        };
    }

    /// <summary>
    /// 熱門賽事投注報表：改用 Dapper 執行原生 T-SQL 聚合查詢，展示 EF Core vs Dapper 的混合實戰策略
    /// </summary>
    public async Task<List<HotMatchReportDto>> GetHotMatchReportsAsync()
    {
        const string sql = """
            SELECT
                m.Id AS MatchId,
                m.League,
                m.HomeTeam + ' vs ' + m.AwayTeam AS MatchTitle,
                m.Status,
                COUNT(b.Id) AS TotalBets,
                ISNULL(SUM(b.Stake), 0) AS TotalStake,
                ISNULL(SUM(b.ActualPayout), 0) AS TotalPayout,
                ISNULL(SUM(b.Stake), 0) - ISNULL(SUM(b.ActualPayout), 0) AS HouseNetProfit
            FROM Matches m
            LEFT JOIN Bets b ON m.Id = b.MatchId
            GROUP BY m.Id, m.League, m.HomeTeam, m.AwayTeam, m.Status
            ORDER BY TotalStake DESC, m.Id ASC;
            """;

        await using var conn = new SqlConnection(_connectionString);
        var rows = await conn.QueryAsync<HotMatchReportDto>(sql);
        return rows.ToList();
    }

    private static string NormalizeSelection(string selection) => selection.Trim().ToLowerInvariant() switch
    {
        "home" => "Home",
        "draw" => "Draw",
        "away" => "Away",
        _ => throw new DomainException("無效的選項。")
    };

    private static BetResponse ToBetResponse(Bet bet) => new(
        bet.Id,
        bet.UserId,
        bet.MatchId,
        bet.Match is null ? $"Match #{bet.MatchId}" : $"{bet.Match.HomeTeam} vs {bet.Match.AwayTeam}",
        bet.Selection,
        bet.Stake,
        bet.LockedOdds,
        bet.PotentialPayout,
        bet.ActualPayout,
        bet.Status,
        bet.IdempotencyKey,
        bet.CreatedAt
    );
}
