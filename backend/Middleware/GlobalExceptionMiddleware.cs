using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MiniSportsbook.Api.Middleware;

/// <summary>
/// 自訂商業邏輯例外，讓 Middleware 統一轉換成對應的 HTTP Status Code
/// </summary>
public class DomainException : Exception
{
    public int StatusCode { get; }

    public DomainException(string message, int statusCode = (int)HttpStatusCode.BadRequest)
        : base(message)
    {
        StatusCode = statusCode;
    }
}

/// <summary>
/// ASP.NET Core Middleware 管線範例：
/// 1. 記錄每個 Request 的執行耗時 (ms)
/// 2. 集中攔截商業例外、EF Core 併發衝突 (RowVersion)、與未預期錯誤，統一回傳 JSON
/// </summary>
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning("Domain error: {Message}", ex.Message);
            await WriteErrorAsync(context, ex.StatusCode, ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // 當兩個高併發請求同時修改同一個會員餘額時，SQL Server RowVersion 不符會觸發此例外
            _logger.LogWarning(ex, "Optimistic concurrency conflict detected.");
            await WriteErrorAsync(context, StatusCodes.Status409Conflict, "偵測到併發異動衝突（餘額或盤口已更新），請重新嘗試。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled server error.");
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, "系統發生未預期錯誤，請稍後再試。");
        }
        finally
        {
            sw.Stop();
            _logger.LogInformation("{Method} {Path} => {StatusCode} ({ElapsedMs} ms)",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = JsonSerializer.Serialize(new
        {
            error = message,
            statusCode,
            timestamp = DateTime.UtcNow
        });
        await context.Response.WriteAsync(payload);
    }
}
