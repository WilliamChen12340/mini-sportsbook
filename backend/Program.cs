using Microsoft.EntityFrameworkCore;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. Register Controllers and Swagger (OpenAPI documentation)
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Register EF Core DbContext (Scoped lifetime: one instance per HTTP request)
builder.Services.AddDbContext<SportsbookDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 3. Register business logic service via Scoped DI for testability and decoupling
builder.Services.AddScoped<IBettingService, BettingService>();

// 4. Configure CORS to allow Vue dev server origins
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:8080")
              .AllowAnyHeader()
              .AllowAnyMethod();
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

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowFrontend");
app.MapControllers();

app.Run();
