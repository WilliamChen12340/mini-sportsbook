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
        // 1. User 設定：精準十進位 + 樂觀鎖 RowVersion
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.Balance).HasPrecision(18, 2);
            entity.Property(u => u.RowVersion).IsRowVersion();
        });

        // 2. Match 設定：賠率精度 DECIMAL(6,2) + 樂觀鎖
        modelBuilder.Entity<Match>(entity =>
        {
            entity.Property(m => m.HomeOdds).HasPrecision(6, 2);
            entity.Property(m => m.DrawOdds).HasPrecision(6, 2);
            entity.Property(m => m.AwayOdds).HasPrecision(6, 2);
            entity.Property(m => m.RowVersion).IsRowVersion();
            entity.HasIndex(m => m.Status);
        });

        // 3. Bet 設定：金額精度 + 冪等鍵 Unique Index + 複合索引加速結算與個人查詢
        modelBuilder.Entity<Bet>(entity =>
        {
            entity.Property(b => b.Stake).HasPrecision(18, 2);
            entity.Property(b => b.LockedOdds).HasPrecision(6, 2);
            entity.Property(b => b.PotentialPayout).HasPrecision(18, 2);
            entity.Property(b => b.ActualPayout).HasPrecision(18, 2);

            // Unique Index 確保資料庫層級絕對不會寫入重複的 IdempotencyKey
            entity.HasIndex(b => b.IdempotencyKey).IsUnique();

            // 複合索引 (MatchId, Status)：開獎結算查詢該場次 Pending 注單時走 Index Seek
            entity.HasIndex(b => new { b.MatchId, b.Status });

            // 複合索引 (UserId, CreatedAt)：會員查個人注單歷史紀錄時走 Index Seek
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
                    HomeTeam = "洛杉磯湖人",
                    AwayTeam = "金州勇士",
                    StartTime = DateTime.UtcNow.AddHours(2),
                    Status = "Open",
                    HomeOdds = 1.85m,
                    DrawOdds = 12.50m,
                    AwayOdds = 2.05m
                },
                new Match
                {
                    League = "MLB",
                    HomeTeam = "洛杉磯道奇",
                    AwayTeam = "紐約洋基",
                    StartTime = DateTime.UtcNow.AddHours(4),
                    Status = "Open",
                    HomeOdds = 1.72m,
                    DrawOdds = 9.80m,
                    AwayOdds = 2.25m
                },
                new Match
                {
                    League = "英超",
                    HomeTeam = "曼城",
                    AwayTeam = "利物浦",
                    StartTime = DateTime.UtcNow.AddHours(6),
                    Status = "Open",
                    HomeOdds = 2.10m,
                    DrawOdds = 3.40m,
                    AwayOdds = 3.15m
                },
                new Match
                {
                    League = "中華職棒",
                    HomeTeam = "中信兄弟",
                    AwayTeam = "統一獅",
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
