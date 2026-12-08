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
        if (!await db.Users.AnyAsync())
        {
            db.Users.Add(new User
            {
                Username = "DemoPlayer",
                Balance = 10000.00m
            });
            await db.SaveChangesAsync();
        }

        if (!await db.Matches.AnyAsync())
        {
            db.Matches.AddRange(
                new Match
                {
                    League = "NBA",
                    HomeTeam = "LA Lakers",
                    AwayTeam = "Golden State Warriors",
                    StartTime = DateTime.UtcNow.AddHours(2),
                    Status = "Open",
                    HomeOdds = 1.85m,
                    DrawOdds = 12.50m,
                    AwayOdds = 2.05m
                },
                new Match
                {
                    League = "MLB",
                    HomeTeam = "LA Dodgers",
                    AwayTeam = "NY Yankees",
                    StartTime = DateTime.UtcNow.AddHours(4),
                    Status = "Open",
                    HomeOdds = 1.72m,
                    DrawOdds = 9.80m,
                    AwayOdds = 2.25m
                },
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
                    League = "CPBL",
                    HomeTeam = "CTBC Brothers",
                    AwayTeam = "Uni-Lions",
                    StartTime = DateTime.UtcNow.AddHours(1),
                    Status = "Open",
                    HomeOdds = 1.90m,
                    DrawOdds = 10.00m,
                    AwayOdds = 1.95m
                }
            );
            await db.SaveChangesAsync();
        }
    }
}
