using System.Text;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Hubs;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Register Controllers, SignalR (with optional Redis Backplane), Distributed Cache (Redis or Memory fallback), and Swagger
builder.Services.AddControllers();
var redisConnection = builder.Configuration.GetConnectionString("Redis")
    ?? builder.Configuration["Redis:ConnectionString"];

var signalRBuilder = builder.Services.AddSignalR();
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        var configOptions = StackExchange.Redis.ConfigurationOptions.Parse(redisConnection);
        configOptions.AbortOnConnectFail = false;
        configOptions.ConnectTimeout = 3000;
        options.ConfigurationOptions = configOptions;
        options.InstanceName = "MiniSportsbook:";
    });

    signalRBuilder.AddStackExchangeRedis(redisConnection, options =>
    {
        options.Configuration.AbortOnConnectFail = false;
        options.Configuration.ConnectTimeout = 3000;
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("MiniSportsbook");
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT token obtained from POST /api/auth/demo-login or /api/auth/login"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// 1b. Configure JWT Bearer Authentication & Role-Based Authorization (RBAC)
var jwtKey = builder.Configuration["Jwt:Key"] ?? AuthService.DefaultDemoJwtKey;
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? AuthService.DefaultIssuer;
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? AuthService.DefaultAudience;

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// 1c. Enable OpenTelemetry + Azure Monitor (Application Insights) when configured in Azure
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    builder.Services.AddOpenTelemetry().UseAzureMonitor();
}

// 2. Register EF Core DbContext (Scoped lifetime: one instance per HTTP request)
// EnableRetryOnFailure handles transient errors (e.g., Azure SQL Serverless auto-resume)
builder.Services.AddDbContext<SportsbookDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null)));

// 3. Register business logic & auth services via Scoped DI for testability and decoupling
builder.Services.AddScoped<IBettingService, BettingService>();
builder.Services.AddScoped<IAuthService, AuthService>();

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

            // Idempotent schema upgrade for existing SQL Server databases created before Role/PasswordHash/IsDeleted existed
            if (db.Database.IsSqlServer())
            {
                await db.Database.ExecuteSqlRawAsync("""
                    IF COL_LENGTH('Users', 'Role') IS NULL
                        ALTER TABLE Users ADD Role NVARCHAR(32) NOT NULL DEFAULT 'Player';
                    IF COL_LENGTH('Users', 'PasswordHash') IS NULL
                        ALTER TABLE Users ADD PasswordHash NVARCHAR(512) NOT NULL DEFAULT '';
                    IF COL_LENGTH('Users', 'IsDeleted') IS NULL
                        ALTER TABLE Users ADD IsDeleted BIT NOT NULL DEFAULT 0;
                    IF COL_LENGTH('Users', 'DeletedAt') IS NULL
                        ALTER TABLE Users ADD DeletedAt DATETIME2 NULL;
                    """);
            }

            await DbSeeder.SeedAsync(db);

            // Pre-warm read & auth caches for both DemoPlayer and DemoTrader so first visits stay <100ms even if Azure SQL auto-pauses
            var bettingService = scope.ServiceProvider.GetRequiredService<IBettingService>();
            var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
            var playerAuth = await authService.DemoLoginAsync("Player");
            var traderAuth = await authService.DemoLoginAsync("Trader");
            await bettingService.GetMatchesAsync();
            await bettingService.GetUserAsync(playerAuth.UserId);
            await bettingService.GetUserBetsAsync(playerAuth.UserId);
            await bettingService.GetUserAsync(traderAuth.UserId);
            await bettingService.GetUserBetsAsync(traderAuth.UserId);
            await bettingService.GetHotMatchReportsAsync();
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
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    cache = string.IsNullOrWhiteSpace(redisConnection) ? "in-memory" : "redis",
    timestamp = DateTime.UtcNow
}));
app.MapHub<SportsbookHub>("/hubs/sportsbook");
app.MapControllers();

app.Run();
