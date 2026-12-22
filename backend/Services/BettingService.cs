using Dapper;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Hubs;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Models;

namespace MiniSportsbook.Api.Services;

/// <summary>
/// Core sportsbook business logic (registered as Scoped DI, sharing the request-scoped DbContext).
/// Includes Read-Through IDistributedCache (Redis in production, Memory fallback locally) + background Azure SQL warm-up.
/// </summary>
public class BettingService : IBettingService
{
    private const string MatchesCacheKey = "sportsbook:matches";
    private const string ReportsCacheKey = "sportsbook:reports";
    private static string UserCacheKey(int userId) => $"sportsbook:user:{userId}";
    private static string BetsCacheKey(int userId) => $"sportsbook:bets:{userId}";

    private static readonly DistributedCacheEntryOptions ReadCacheOptions = new()
    {
        SlidingExpiration = TimeSpan.FromHours(24)
    };

    private static long _lastDbTouchUtcTicks = 0;
    private static int _warmupRunning = 0;

    private static readonly HashSet<string> ValidSelections = new(StringComparer.OrdinalIgnoreCase)
    {
        "Home", "Draw", "Away"
    };

    private readonly SportsbookDbContext _db;
    private readonly IHubContext<SportsbookHub> _hub;
    private readonly IDistributedCache _cache;
    private readonly string _connectionString;

    public BettingService(
        SportsbookDbContext db,
        IConfiguration configuration,
        IHubContext<SportsbookHub> hub,
        IDistributedCache cache)
    {
        _db = db;
        _hub = hub;
        _cache = cache;
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Missing DefaultConnection string.");
    }

    private static void TouchDbActivity()
    {
        Interlocked.Exchange(ref _lastDbTouchUtcTicks, DateTime.UtcNow.Ticks);
    }

    private void TriggerBackgroundDbWarmupIfIdle()
    {
        // Skip for SQLite in-memory unit tests
        if (_connectionString.Contains(":memory:", StringComparison.OrdinalIgnoreCase))
            return;

        var lastTicks = Interlocked.Read(ref _lastDbTouchUtcTicks);
        if (lastTicks > 0 && (DateTime.UtcNow - new DateTime(lastTicks, DateTimeKind.Utc)) < TimeSpan.FromMinutes(10))
            return;

        if (Interlocked.CompareExchange(ref _warmupRunning, 1, 0) != 0)
            return;

        var connStr = _connectionString;
        _ = Task.Run(async () =>
        {
            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();
                await conn.ExecuteScalarAsync<int>("SELECT 1");
                TouchDbActivity();
            }
            catch
            {
                // Best-effort background warm-up; real write/read calls still have EF Core retry strategy
            }
            finally
            {
                Interlocked.Exchange(ref _warmupRunning, 0);
            }
        });
    }

    private async Task InvalidateCacheAsync(
        bool invalidateMatches = false,
        bool invalidateReports = false,
        IEnumerable<int>? userIds = null,
        IEnumerable<int>? betUserIds = null)
    {
        var keys = new HashSet<string>();

        if (invalidateMatches)
            keys.Add(MatchesCacheKey);

        if (invalidateReports)
            keys.Add(ReportsCacheKey);

        if (userIds is not null)
        {
            foreach (var id in userIds)
                keys.Add(UserCacheKey(id));
        }

        if (betUserIds is not null)
        {
            foreach (var id in betUserIds)
                keys.Add(BetsCacheKey(id));
        }

        if (keys.Count > 0)
            await Task.WhenAll(keys.Select(k => _cache.RemoveSafeAsync(k)));
    }

    public async Task<List<Match>> GetMatchesAsync()
    {
        var cached = await _cache.GetJsonAsync<List<Match>>(MatchesCacheKey);
        if (cached is not null)
        {
            TriggerBackgroundDbWarmupIfIdle();
            return cached;
        }

        // AsNoTracking() disables EF Core change tracking for read-only queries to reduce memory & CPU overhead.
        var matches = await _db.Matches
            .AsNoTracking()
            .OrderBy(m => m.StartTime)
            .ToListAsync();

        TouchDbActivity();
        await _cache.SetJsonAsync(MatchesCacheKey, matches, ReadCacheOptions);
        return matches;
    }

    public async Task<User> GetUserAsync(int userId)
    {
        var key = UserCacheKey(userId);
        var cached = await _cache.GetJsonAsync<User>(key);
        if (cached is not null)
        {
            TriggerBackgroundDbWarmupIfIdle();
            return cached;
        }

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        TouchDbActivity();
        if (user is null)
            throw new DomainException($"User not found (ID: {userId}).", StatusCodes.Status404NotFound);

        await _cache.SetJsonAsync(key, user, ReadCacheOptions);
        return user;
    }

    public async Task<User> TopUpAsync(int userId, decimal amount)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            throw new DomainException($"User not found (ID: {userId}).", StatusCodes.Status404NotFound);

        user.Balance += amount;
        await _db.SaveChangesAsync();
        TouchDbActivity();
        await InvalidateCacheAsync(userIds: new[] { userId });
        return user;
    }

    /// <summary>
    /// Core bet placement: idempotency guard + ACID transaction + market status check + optimistic concurrency lock.
    /// </summary>
    public async Task<BetResponse> PlaceBetAsync(PlaceBetRequest request)
    {
        if (!ValidSelections.Contains(request.Selection))
            throw new DomainException("Invalid selection. Allowed values: Home, Draw, Away.");

        var normalizedSelection = NormalizeSelection(request.Selection);

        // 1. Idempotency check: if this IdempotencyKey was already processed, return the original bet without double-charging.
        var existingBet = await _db.Bets
            .AsNoTracking()
            .Include(b => b.Match)
            .FirstOrDefaultAsync(b => b.IdempotencyKey == request.IdempotencyKey);

        if (existingBet is not null)
            return ToBetResponse(existingBet);

        // 2. Explicit DB transaction inside EF Core ExecutionStrategy (compatible with EnableRetryOnFailure for Azure SQL).
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == request.MatchId);
            if (match is null)
                throw new DomainException($"Match not found (ID: {request.MatchId}).", StatusCodes.Status404NotFound);

            if (!string.Equals(match.Status, "Open", StringComparison.OrdinalIgnoreCase))
                throw new DomainException($"Match is currently '{match.Status}' and not accepting bets.", StatusCodes.Status409Conflict);

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId);
            if (user is null)
                throw new DomainException($"User not found (ID: {request.UserId}).", StatusCodes.Status404NotFound);

            if (user.Balance < request.Stake)
                throw new DomainException($"Insufficient balance. Available: ${user.Balance:N2}, Stake: ${request.Stake:N2}.");

            if (normalizedSelection == "Draw" && match.DrawOdds <= 0m)
                throw new DomainException("Draw is not available for 2-way markets.");

            var lockedOdds = normalizedSelection switch
            {
                "Home" => match.HomeOdds,
                "Draw" => match.DrawOdds,
                "Away" => match.AwayOdds,
                _ => throw new DomainException("Invalid selection.")
            };

            // 3. Deduct balance & create bet (EF Core checks User.RowVersion on UPDATE for optimistic locking).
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
            try
            {
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
            {
                // Handle concurrent duplicate IdempotencyKey race condition gracefully instead of returning 500
                await tx.RollbackAsync();
                var concurrentBet = await _db.Bets
                    .AsNoTracking()
                    .Include(b => b.Match)
                    .FirstOrDefaultAsync(b => b.IdempotencyKey == request.IdempotencyKey);

                if (concurrentBet is not null)
                    return ToBetResponse(concurrentBet);

                throw;
            }

            bet.Match = match;
            TouchDbActivity();
            await InvalidateCacheAsync(
                invalidateReports: true,
                userIds: new[] { request.UserId },
                betUserIds: new[] { request.UserId });
            return ToBetResponse(bet);
        });
    }

    public async Task<List<BetResponse>> GetUserBetsAsync(int userId)
    {
        var key = BetsCacheKey(userId);
        var cached = await _cache.GetJsonAsync<List<BetResponse>>(key);
        if (cached is not null)
        {
            TriggerBackgroundDbWarmupIfIdle();
            return cached;
        }

        // Eager-load Match via Include() to avoid N+1 query issues.
        var bets = await _db.Bets
            .AsNoTracking()
            .Include(b => b.Match)
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();

        var result = bets.Select(ToBetResponse).ToList();
        TouchDbActivity();
        await _cache.SetJsonAsync(key, result, ReadCacheOptions);
        return result;
    }

    public async Task<Match> UpdateOddsAsync(int matchId, UpdateOddsRequest request)
    {
        var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == matchId);
        if (match is null)
            throw new DomainException($"Match not found (ID: {matchId}).", StatusCodes.Status404NotFound);

        if (match.Status == "Settled")
            throw new DomainException("Cannot update odds for a settled match.", StatusCodes.Status409Conflict);

        match.HomeOdds = request.HomeOdds;
        if (match.DrawOdds > 0m)
        {
            if (request.DrawOdds < 1.01m)
                throw new DomainException("Draw odds must be at least 1.01 for 3-way markets.");
            match.DrawOdds = request.DrawOdds;
        }
        match.AwayOdds = request.AwayOdds;

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (request.Status is not ("Open" or "Locked"))
                throw new DomainException("Market status can only be set to 'Open' or 'Locked'.");
            match.Status = request.Status;
        }

        await _db.SaveChangesAsync();
        TouchDbActivity();
        await InvalidateCacheAsync(invalidateMatches: true, invalidateReports: true);
        await _hub.Clients.All.SendAsync("MarketUpdated", match);
        return match;
    }

    /// <summary>
    /// Atomic batch settlement: marks match settled, evaluates all Pending bets, and credits winning payouts in one transaction.
    /// </summary>
    public async Task<object> SettleMatchAsync(int matchId, SettleMatchRequest request)
    {
        if (!ValidSelections.Contains(request.Result))
            throw new DomainException("Invalid settlement result. Allowed values: Home, Draw, Away.");

        var normalizedResult = NormalizeSelection(request.Result);

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<object>(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var match = await _db.Matches.FirstOrDefaultAsync(m => m.Id == matchId);
            if (match is null)
                throw new DomainException($"Match not found (ID: {matchId}).", StatusCodes.Status404NotFound);

            if (match.Status == "Settled")
                throw new DomainException("Match has already been settled.", StatusCodes.Status409Conflict);

            if (normalizedResult == "Draw" && match.DrawOdds <= 0m)
                throw new DomainException("Draw is not a valid settlement result for 2-way markets.");

            match.Status = "Settled";
            match.Result = normalizedResult;

            // Leverages composite index (MatchId, Status) for Index Seek and Include(b => b.User) to avoid N+1 queries.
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
            TouchDbActivity();
            var affectedUserIds = pendingBets.Select(b => b.UserId).Distinct().ToList();
            await InvalidateCacheAsync(
                invalidateMatches: true,
                invalidateReports: true,
                userIds: affectedUserIds,
                betUserIds: affectedUserIds);

            var summary = new
            {
                matchId = match.Id,
                result = normalizedResult,
                settledBets = pendingBets.Count,
                wonBets = wonCount,
                totalPayout
            };

            await _hub.Clients.All.SendAsync("MatchSettled", summary);
            return summary;
        });
    }

    /// <summary>
    /// Hot matches analytics report: uses Dapper with raw T-SQL aggregation, IDistributedCache, and EF ExecutionStrategy retry for Azure SQL Serverless resume.
    /// </summary>
    public async Task<List<HotMatchReportDto>> GetHotMatchReportsAsync()
    {
        var cached = await _cache.GetJsonAsync<List<HotMatchReportDto>>(ReportsCacheKey);
        if (cached is not null)
        {
            TriggerBackgroundDbWarmupIfIdle();
            return cached;
        }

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

        var strategy = _db.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var conn = new SqlConnection(_connectionString);
            var rows = await conn.QueryAsync<HotMatchReportDto>(sql);
            return rows.ToList();
        });

        TouchDbActivity();
        await _cache.SetJsonAsync(ReportsCacheKey, result, ReadCacheOptions);
        return result;
    }

    /// <summary>
    /// Resets demo bets, restores all active Players' balances to $10,000, and re-seeds all 4 matches as Open.
    /// </summary>
    public async Task<object> ResetDemoDataAsync()
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<object>(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var allBets = await _db.Bets.ToListAsync();
            _db.Bets.RemoveRange(allBets);

            var allMatches = await _db.Matches.ToListAsync();
            _db.Matches.RemoveRange(allMatches);

            var activePlayers = await _db.Users
                .Where(u => u.Role == "Player" && !u.IsDeleted)
                .ToListAsync();

            foreach (var player in activePlayers)
            {
                player.Balance = 10000.00m;
            }

            await _db.SaveChangesAsync();
            await DbSeeder.SeedAsync(_db);
            await tx.CommitAsync();
            TouchDbActivity();

            var playerIds = activePlayers.Select(p => p.Id).ToList();
            await InvalidateCacheAsync(
                invalidateMatches: true,
                invalidateReports: true,
                userIds: playerIds,
                betUserIds: playerIds);

            await _hub.Clients.All.SendAsync("DemoReset");
            return new { message = "Demo data reset successfully.", balance = 10000.00m, resetPlayers = activePlayers.Count };
        });
    }

    private static string NormalizeSelection(string selection) => selection.Trim().ToLowerInvariant() switch
    {
        "home" => "Home",
        "draw" => "Draw",
        "away" => "Away",
        _ => throw new DomainException("Invalid selection.")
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
