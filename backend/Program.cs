using Microsoft.EntityFrameworkCore;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Hubs;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Register Controllers, SignalR (real-time push), MemoryCache, and Swagger (OpenAPI documentation)
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddMemoryCache();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Register EF Core DbContext (Scoped lifetime: one instance per HTTP request)
// EnableRetryOnFailure handles transient errors (e.g., Azure SQL Serverless auto-resume)
builder.Services.AddDbContext<SportsbookDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null)));

// 3. Register business logic service via Scoped DI for testability and decoupling
builder.Services.AddScoped<IBettingService, BettingService>();

// 4. Configure CORS to allow local dev servers and configured production origins (e.g., Azure Static Web Apps)
var allowedOrigins = builder.Configuration["AllowedOrigins"]
    ?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        var origins = new[]
            {
                "http://localhost:5173",
                "http://127.0.0.1:5173",
                "http://localhost:8080",
                "https://red-dune-0e15d3d00.6.azurestaticapps.net"
            }
            .Concat(allowedOrigins)
            .Distinct()
            .ToArray();

        policy.WithOrigins(origins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// 5. Auto-create schema and seed demo data on startup (with retry loop for Docker Compose MSSQL readiness)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SportsbookDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    for (var attempt = 1; attempt <= 10; attempt++)
    {
        try
        {
            await db.Database.EnsureCreatedAsync();
            await DbSeeder.SeedAsync(db);

            // Pre-warm read cache so the first visitor sees instant <50ms page loads even if Azure SQL later auto-pauses
            var bettingService = scope.ServiceProvider.GetRequiredService<IBettingService>();
            await bettingService.GetMatchesAsync();
            await bettingService.GetUserAsync(1);
            await bettingService.GetUserBetsAsync(1);
            break;
        }
        catch (Exception ex) when (attempt < 10)
        {
            logger.LogWarning(ex, "Waiting for MSSQL to be ready (attempt {Attempt}/10)...", attempt);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

// 6. Middleware pipeline (outermost to innermost)
app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("EnableSwagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowFrontend");
app.MapGet("/health", () => Results.Ok(new { status = "ok", timestamp = DateTime.UtcNow }));
app.MapHub<SportsbookHub>("/hubs/sportsbook");
app.MapControllers();

app.Run();
