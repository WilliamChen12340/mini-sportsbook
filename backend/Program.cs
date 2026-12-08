using Microsoft.EntityFrameworkCore;
using MiniSportsbook.Api.Data;
using MiniSportsbook.Api.Middleware;
using MiniSportsbook.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// 1. 註冊 Controllers 與 Swagger (OpenAPI 文件)
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. 註冊 EF Core DbContext (預設為 Scoped 生命週期：每個 HTTP Request 共用一個實例)
builder.Services.AddDbContext<SportsbookDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 3. 註冊商業邏輯服務 (Scoped DI)：Controller 只需依賴 IBettingService 介面，方便單元測試與抽換實作
builder.Services.AddScoped<IBettingService, BettingService>();

// 4. 設定 CORS：允許前端 Vue (Vite 預設 Port 5173) 跨來源呼叫 Web API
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

// 5. 啟動時自動建立資料庫/資料表並塞入預設測試資料（含重試機制，確保 Docker Compose 啟動時能等待 MSSQL 就緒）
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

// 6. Middleware 管線順序 (由外到內包覆 Request / Response)
app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowFrontend");
app.MapControllers();

app.Run();
