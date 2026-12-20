using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace MiniSportsbook.Api.Services;

/// <summary>
/// Resilient JSON serialization helpers for IDistributedCache (Redis in production, MemoryDistributedCache locally/tests).
/// Swallows transient cache transport errors so the API gracefully degrades to SQL Server instead of returning 500.
/// </summary>
public static class DistributedCacheExtensions
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<T?> GetJsonAsync<T>(this IDistributedCache cache, string key)
    {
        try
        {
            var json = await cache.GetStringAsync(key);
            if (string.IsNullOrEmpty(json))
                return default;

            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch
        {
            return default;
        }
    }

    public static async Task SetJsonAsync<T>(
        this IDistributedCache cache,
        string key,
        T value,
        DistributedCacheEntryOptions options)
    {
        try
        {
            var json = JsonSerializer.Serialize(value, JsonOptions);
            await cache.SetStringAsync(key, json, options);
        }
        catch
        {
            // Best-effort cache write; DB remains the source of truth
        }
    }

    public static async Task RemoveSafeAsync(this IDistributedCache cache, string key)
    {
        try
        {
            await cache.RemoveAsync(key);
        }
        catch
        {
            // Best-effort cache invalidation
        }
    }
}
