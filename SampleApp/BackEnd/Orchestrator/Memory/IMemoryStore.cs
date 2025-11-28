namespace YourApp.Orchestrator.Memory;

/// <summary>
/// Interface for short-term memory storage (Redis).
/// Provides fast, temporary caching for agent results.
/// </summary>
public interface IMemoryStore
{
    /// <summary>
    /// Get a cached value by key.
    /// Returns null if key doesn't exist or has expired.
    /// </summary>
    Task<T?> GetAsync<T>(string key) where T : class;

    /// <summary>
    /// Store a value with expiration.
    /// </summary>
    Task SetAsync<T>(string key, T value, TimeSpan expiration) where T : class;

    /// <summary>
    /// Delete a cached value.
    /// </summary>
    Task<bool> DeleteAsync(string key);

    /// <summary>
    /// Check if a key exists.
    /// </summary>
    Task<bool> ExistsAsync(string key);

    /// <summary>
    /// Get multiple values in a single operation.
    /// </summary>
    Task<Dictionary<string, T?>> GetBatchAsync<T>(List<string> keys) where T : class;

    /// <summary>
    /// Set multiple values in a single operation.
    /// </summary>
    Task SetBatchAsync<T>(Dictionary<string, T> items, TimeSpan expiration) where T : class;

    /// <summary>
    /// Get all keys matching a pattern.
    /// </summary>
    Task<List<string>> GetKeysAsync(string pattern);

    /// <summary>
    /// Delete all keys matching a pattern.
    /// </summary>
    Task<long> DeleteByPatternAsync(string pattern);
}