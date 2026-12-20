using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Hubs;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Models;
using MiniSportsbook.Api.Services;
using Xunit;

namespace MiniSportsbook.Tests;

public class BettingServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TestSportsbookDbContext _db;
    private readonly IDistributedCache _cache;
    private readonly BettingService _service;

    public BettingServiceTests()
    {
        // SQLite in-memory database supports real relational ACID transactions & unique indexes
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SportsbookDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new TestSportsbookDbContext(options);
        _db.Database.EnsureCreated();
        DbSeeder.SeedAsync(_db).GetAwaiter().GetResult();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "DataSource=:memory:"
            })
            .Build();

        _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        _service = new BettingService(_db, config, new FakeHubContext(), _cache);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task PlaceBet_ValidBet_DeductsBalanceAndLocksOdds()
    {
        var nbaMatch = await _db.Matches.FirstAsync(m => m.League == "NBA");

        var bet = await _service.PlaceBetAsync(new PlaceBetRequest(
            UserId: 1,
            MatchId: nbaMatch.Id,
            Selection: "Home",
            Stake: 500.00m,
            IdempotencyKey: "test-key-001"
        ));

        Assert.Equal("Pending", bet.Status);
        Assert.Equal(nbaMatch.HomeOdds, bet.LockedOdds);
        Assert.Equal(Math.Round(500.00m * nbaMatch.HomeOdds, 2, MidpointRounding.AwayFromZero), bet.PotentialPayout);

        var user = await _service.GetUserAsync(1);
        Assert.Equal(9500.00m, user.Balance);
    }

    [Fact]
    public async Task PlaceBet_DuplicateIdempotencyKey_ReturnsExistingBetWithoutDoubleCharging()
    {
        var match = await _db.Matches.FirstAsync(m => m.League == "Premier League");
        var request = new PlaceBetRequest(1, match.Id, "Home", 1000.00m, "dup-key-001");

        var first = await _service.PlaceBetAsync(request);
        var second = await _service.PlaceBetAsync(request);

        Assert.Equal(first.Id, second.Id);
        var user = await _service.GetUserAsync(1);
        Assert.Equal(9000.00m, user.Balance);
        Assert.Equal(1, await _db.Bets.CountAsync());
    }

    [Fact]
    public async Task PlaceBet_InsufficientBalance_ThrowsDomainException()
    {
        var match = await _db.Matches.FirstAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            _service.PlaceBetAsync(new PlaceBetRequest(1, match.Id, "Home", 25000.00m, "overdraft-key")));

        Assert.Contains("Insufficient balance", ex.Message);
        Assert.Equal(0, await _db.Bets.CountAsync());
    }

    [Fact]
    public async Task PlaceBet_LockedMarket_ThrowsConflictException()
    {
        var match = await _db.Matches.FirstAsync(m => m.League == "Premier League");
        await _service.UpdateOddsAsync(match.Id, new UpdateOddsRequest(2.10m, 3.40m, 3.15m, "Locked"));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            _service.PlaceBetAsync(new PlaceBetRequest(1, match.Id, "Home", 100.00m, "locked-key")));

        Assert.Equal(StatusCodes.Status409Conflict, ex.StatusCode);
    }

    [Fact]
    public async Task PlaceBet_DrawOnTwoWayNbaMarket_ThrowsDomainException()
    {
        var nbaMatch = await _db.Matches.FirstAsync(m => m.League == "NBA");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            _service.PlaceBetAsync(new PlaceBetRequest(1, nbaMatch.Id, "Draw", 100.00m, "nba-draw-key")));

        Assert.Contains("2-way", ex.Message);
    }

    [Fact]
    public async Task SettleMatch_CreditsWinnersAndRejectsDuplicateSettlement()
    {
        var match = await _db.Matches.FirstAsync(m => m.League == "Premier League");

        var winningBet = await _service.PlaceBetAsync(new PlaceBetRequest(1, match.Id, "Home", 1000.00m, "win-key"));
        var losingBet = await _service.PlaceBetAsync(new PlaceBetRequest(1, match.Id, "Away", 500.00m, "lose-key"));

        // Balance after staking 1000 + 500 = 8500
        await _service.SettleMatchAsync(match.Id, new SettleMatchRequest("Home"));

        var user = await _service.GetUserAsync(1);
        Assert.Equal(8500.00m + winningBet.PotentialPayout, user.Balance);

        var bets = await _service.GetUserBetsAsync(1);
        Assert.Equal("Won", bets.Single(b => b.Id == winningBet.Id).Status);
        Assert.Equal("Lost", bets.Single(b => b.Id == losingBet.Id).Status);

        // Settling the same match again must fail with 409 Conflict
        var dupEx = await Assert.ThrowsAsync<DomainException>(() =>
            _service.SettleMatchAsync(match.Id, new SettleMatchRequest("Home")));
        Assert.Equal(StatusCodes.Status409Conflict, dupEx.StatusCode);
    }

    [Fact]
    public async Task ResetDemoData_RestoresBalanceAndSeedsInSeasonMarkets()
    {
        var match = await _db.Matches.FirstAsync(m => m.League == "NBA");
        await _service.PlaceBetAsync(new PlaceBetRequest(1, match.Id, "Home", 2000.00m, "pre-reset-key"));

        await _service.ResetDemoDataAsync();

        var user = await _service.GetUserAsync(1);
        var matches = await _service.GetMatchesAsync();

        Assert.Equal(10000.00m, user.Balance);
        Assert.Equal(0, await _db.Bets.CountAsync());
        Assert.Equal(4, matches.Count);
        Assert.Equal(2, matches.Count(m => m.DrawOdds == 0m)); // 2-way NBA
        Assert.Equal(2, matches.Count(m => m.DrawOdds > 0m));  // 3-way European Football
    }

    [Fact]
    public async Task AuthService_ValidCredentialsAndDemoRoles_IssueSignedJwtWithRoleClaims()
    {
        var config = new ConfigurationBuilder().Build();
        var authService = new AuthService(_db, config, _cache);

        var playerAuth = await authService.LoginAsync(new LoginRequest("DemoPlayer", "Player@123"));
        Assert.Equal("Player", playerAuth.Role);
        Assert.False(string.IsNullOrWhiteSpace(playerAuth.Token));

        var traderAuth = await authService.DemoLoginAsync("Trader");
        Assert.Equal("Trader", traderAuth.Role);
        Assert.Equal("DemoTrader", traderAuth.Username);

        var badEx = await Assert.ThrowsAsync<DomainException>(() =>
            authService.LoginAsync(new LoginRequest("DemoPlayer", "WrongPassword")));
        Assert.Equal(StatusCodes.Status401Unauthorized, badEx.StatusCode);
    }

    [Fact]
    public async Task AuthService_RegisterNewPlayer_CreatesHashedAccountAndRejectsDuplicates()
    {
        var config = new ConfigurationBuilder().Build();
        var authService = new AuthService(_db, config, _cache);

        var reg = await authService.RegisterAsync(new RegisterRequest("NewPlayer01", "Secret@2026"));
        Assert.Equal("Player", reg.Role);
        Assert.Equal("NewPlayer01", reg.Username);
        Assert.False(string.IsNullOrWhiteSpace(reg.Token));

        var createdUser = await _service.GetUserAsync(reg.UserId);
        Assert.Equal(10000.00m, createdUser.Balance);

        // Verify registered user can log in with their password
        var login = await authService.LoginAsync(new LoginRequest("NewPlayer01", "Secret@2026"));
        Assert.Equal(reg.UserId, login.UserId);

        // Duplicate username must fail with 409 Conflict
        var dupEx = await Assert.ThrowsAsync<DomainException>(() =>
            authService.RegisterAsync(new RegisterRequest("NewPlayer01", "Another@2026")));
        Assert.Equal(StatusCodes.Status409Conflict, dupEx.StatusCode);
    }

    [Fact]
    public async Task AuthService_DeleteOwnAccount_BlocksPendingBetsAndSoftDeletesAfterSettlement()
    {
        var config = new ConfigurationBuilder().Build();
        var authService = new AuthService(_db, config, _cache);

        // Built-in DemoPlayer cannot be self-deleted
        var demoEx = await Assert.ThrowsAsync<DomainException>(() => authService.DeleteOwnAccountAsync(1));
        Assert.Contains("Built-in", demoEx.Message);

        // Register a new player and place a bet
        var reg = await authService.RegisterAsync(new RegisterRequest("TempPlayer", "Temp@1234"));
        var match = await _db.Matches.FirstAsync(m => m.League == "NBA");
        await _service.PlaceBetAsync(new PlaceBetRequest(reg.UserId, match.Id, "Home", 100.00m, "temp-bet-key"));

        // Must fail with 409 Conflict while bet is Pending
        var pendingEx = await Assert.ThrowsAsync<DomainException>(() => authService.DeleteOwnAccountAsync(reg.UserId));
        Assert.Equal(StatusCodes.Status409Conflict, pendingEx.StatusCode);

        // Settle the match, then self-delete should succeed (soft-delete + anonymize)
        await _service.SettleMatchAsync(match.Id, new SettleMatchRequest("Home"));
        await authService.DeleteOwnAccountAsync(reg.UserId);

        var deletedUser = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == reg.UserId);
        Assert.True(deletedUser.IsDeleted);
        Assert.StartsWith("deleted_", deletedUser.Username);
        Assert.Equal(string.Empty, deletedUser.PasswordHash);

        // Historical bet must still be preserved for audit compliance
        Assert.Equal(1, await _db.Bets.CountAsync(b => b.UserId == reg.UserId));

        // Soft-deleted user can no longer log in
        var loginEx = await Assert.ThrowsAsync<DomainException>(() =>
            authService.LoginAsync(new LoginRequest("TempPlayer", "Temp@1234")));
        Assert.Equal(StatusCodes.Status401Unauthorized, loginEx.StatusCode);
    }
}

/// <summary>
/// Test-only DbContext subclass that adapts SQL Server's auto-generated rowversion column for SQLite.
/// </summary>
internal sealed class TestSportsbookDbContext : SportsbookDbContext
{
    public TestSportsbookDbContext(DbContextOptions<SportsbookDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<User>().Property(u => u.RowVersion).ValueGeneratedNever();
        modelBuilder.Entity<Match>().Property(m => m.RowVersion).ValueGeneratedNever();
    }
}

/// <summary>
/// Lightweight no-op SignalR hub context for unit tests.
/// </summary>
internal sealed class FakeHubContext : IHubContext<SportsbookHub>
{
    public IHubClients Clients { get; } = new FakeHubClients();
    public IGroupManager Groups => throw new NotImplementedException();

    private sealed class FakeHubClients : IHubClients
    {
        private static readonly IClientProxy NoOpProxy = new FakeClientProxy();
        public IClientProxy All => NoOpProxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => NoOpProxy;
        public IClientProxy Client(string connectionId) => NoOpProxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => NoOpProxy;
        public IClientProxy Group(string groupName) => NoOpProxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => NoOpProxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => NoOpProxy;
        public IClientProxy User(string userId) => NoOpProxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => NoOpProxy;
    }

    private sealed class FakeClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
