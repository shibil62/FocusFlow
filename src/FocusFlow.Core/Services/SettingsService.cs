using System.Globalization;
using System.Collections.Concurrent;
using FocusFlow.Data;

namespace FocusFlow.Services;

public sealed class SettingsService : Notifier, ISettings
{
    private readonly SettingsRepository _repo;
    private readonly ConcurrentDictionary<string, string> _map = new();

    public SettingsService(SettingsRepository repo)
    {
        _repo = repo;
        foreach (var kv in repo.LoadAll()) _map[kv.Key] = kv.Value;
    }

    public void Reload()
    {
        _map.Clear();
        foreach (var kv in _repo.LoadAll()) _map[kv.Key] = kv.Value;
        Fire();
    }

    public string Get(string key, string def) => _map.TryGetValue(key, out var v) ? v : def;
    public string? GetOrNull(string key) => _map.TryGetValue(key, out var v) ? v : null;
    public bool GetBool(string key, bool def) => _map.TryGetValue(key, out var v) ? v == "true" : def;
    public int GetInt(string key, int def) =>
        _map.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i) ? i : def;

    public void Set(string key, string value) { SetQuiet(key, value); Fire(); }
    public void Set(string key, bool value) => Set(key, value ? "true" : "false");
    public void Set(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Persists without notifying listeners (window geometry, timer state).</summary>
    public void SetQuiet(string key, string value) { _map[key] = value; _repo.Put(key, value); }
    public void RemoveQuiet(string key) { _map.TryRemove(key, out _); _repo.Remove(key); }
}
