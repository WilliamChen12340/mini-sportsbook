using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MiniSportsbook.Api.Middleware;

/// <summary>
/// Custom domain exception mapped cleanly to HTTP status codes by GlobalExceptionMiddleware.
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
/// ASP.NET Core middleware pipeline component:
/// 1. Tracks per-request latency (ms).
/// 2. Centralizes error handling for domain errors, EF Core optimistic concurrency conflicts, and unexpected exceptions.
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
            // Triggered when concurrent requests modify the same User/Match RowVersion simultaneously
            _logger.LogWarning(ex, "Optimistic concurrency conflict detected.");
            await WriteErrorAsync(context, StatusCodes.Status409Conflict,
                "Concurrent modification detected (balance or market updated). Please retry.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled server error.");
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError,
                "An unexpected server error occurred. Please try again later.");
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
