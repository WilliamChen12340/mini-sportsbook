using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniSportsbook.Api.Models;

namespace MiniSportsbook.Api.Data;

public class SportsbookDbContext : DbContext
{
    public SportsbookDbContext(DbContextOptions<SportsbookDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<Bet> Bets => Set<Bet>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // 1. User: decimal precision + RowVersion optimistic concurrency token
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.Balance).HasPrecision(18, 2);
            entity.Property(u => u.RowVersion).IsRowVersion();
        });

        // 2. Match: DECIMAL(6,2) odds precision + RowVersion
        modelBuilder.Entity<Match>(entity =>
        {
            entity.Property(m => m.HomeOdds).HasPrecision(6, 2);
            entity.Property(m => m.DrawOdds).HasPrecision(6, 2);
            entity.Property(m => m.AwayOdds).HasPrecision(6, 2);
            entity.Property(m => m.RowVersion).IsRowVersion();
            entity.HasIndex(m => m.Status);
        });

        // 3. Bet: decimal precision + Unique Index for idempotency + composite indexes for settlement & history
        modelBuilder.Entity<Bet>(entity =>
        {
            entity.Property(b => b.Stake).HasPrecision(18, 2);
            entity.Property(b => b.LockedOdds).HasPrecision(6, 2);
            entity.Property(b => b.PotentialPayout).HasPrecision(18, 2);
            entity.Property(b => b.ActualPayout).HasPrecision(18, 2);

            // Unique Index guarantees database-level protection against duplicate IdempotencyKey submissions
            entity.HasIndex(b => b.IdempotencyKey).IsUnique();

            // Composite index (MatchId, Status) enables Index Seek during batch settlement
            entity.HasIndex(b => new { b.MatchId, b.Status });

            // Composite index (UserId, CreatedAt) enables Index Seek for user bet history queries
            entity.HasIndex(b => new { b.UserId, b.CreatedAt });

            entity.HasOne(b => b.User)
                  .WithMany(u => u.Bets)
                  .HasForeignKey(b => b.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(b => b.Match)
                  .WithMany(m => m.Bets)
                  .HasForeignKey(b => b.MatchId)
                  .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public static class DbSeeder
{
    public static async Task SeedAsync(SportsbookDbContext db)
    {
        var hasher = new PasswordHasher<User>();

        var demoPlayer = await db.Users.FirstOrDefaultAsync(u => u.Username == "DemoPlayer");
        if (demoPlayer is null)
        {
            demoPlayer = new User
            {
                Username = "DemoPlayer",
                Role = "Player",
                Balance = 10000.00m
            };
            demoPlayer.PasswordHash = hasher.HashPassword(demoPlayer, "Player@123");
            db.Users.Add(demoPlayer);
            await db.SaveChangesAsync();
        }
        else if (string.IsNullOrEmpty(demoPlayer.PasswordHash))
        {
            demoPlayer.Role = "Player";
            demoPlayer.PasswordHash = hasher.HashPassword(demoPlayer, "Player@123");
            await db.SaveChangesAsync();
        }

        var demoTrader = await db.Users.FirstOrDefaultAsync(u => u.Username == "DemoTrader");
        if (demoTrader is null)
        {
            demoTrader = new User
            {
                Username = "DemoTrader",
                Role = "Trader",
                Balance = 0.00m
            };
            demoTrader.PasswordHash = hasher.HashPassword(demoTrader, "Trader@123");
            db.Users.Add(demoTrader);
            await db.SaveChangesAsync();
        }
        else if (string.IsNullOrEmpty(demoTrader.PasswordHash))
        {
            demoTrader.Role = "Trader";
            demoTrader.PasswordHash = hasher.HashPassword(demoTrader, "Trader@123");
            await db.SaveChangesAsync();
        }

        if (!await db.Matches.AnyAsync())
        {
            db.Matches.AddRange(
                // 2-way markets (NBA: Moneyline Home/Away only, DrawOdds = 0)
                new Match
                {
                    League = "NBA",
                    HomeTeam = "LA Lakers",
                    AwayTeam = "Golden State Warriors",
                    StartTime = DateTime.UtcNow.AddHours(2),
                    Status = "Open",
                    HomeOdds = 1.85m,
                    DrawOdds = 0m,
                    AwayOdds = 1.98m
                },
                new Match
                {
                    League = "NBA",
                    HomeTeam = "Boston Celtics",
                    AwayTeam = "Milwaukee Bucks",
                    StartTime = DateTime.UtcNow.AddHours(4),
                    Status = "Open",
                    HomeOdds = 1.68m,
                    DrawOdds = 0m,
                    AwayOdds = 2.20m
                },
                // 3-way markets (European Football: 1X2 Home/Draw/Away)
                new Match
                {
                    League = "Premier League",
                    HomeTeam = "Manchester City",
                    AwayTeam = "Liverpool",
                    StartTime = DateTime.UtcNow.AddHours(6),
                    Status = "Open",
                    HomeOdds = 2.10m,
                    DrawOdds = 3.40m,
                    AwayOdds = 3.15m
                },
                new Match
                {
                    League = "La Liga",
                    HomeTeam = "Real Madrid",
                    AwayTeam = "FC Barcelona",
                    StartTime = DateTime.UtcNow.AddHours(8),
                    Status = "Open",
                    HomeOdds = 1.95m,
                    DrawOdds = 3.60m,
                    AwayOdds = 3.45m
                }
            );
            await db.SaveChangesAsync();
        }
    }
}
