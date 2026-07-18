using System.Text.Json;
using System.Text.Json.Nodes;

namespace BlazorCloud.Services;

/// <summary>
/// Reads configuration through IConfiguration and persists user-editable overrides to
/// appsettings.overrides.json (registered with reloadOnChange) so every setting can be
/// changed from the UI without redeploying.
/// </summary>
public class SettingsService(IConfiguration config, IWebHostEnvironment env)
{
    private readonly string _overridePath = Path.Combine(env.ContentRootPath, "appsettings.overrides.json");
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public string? Get(string key) => config[key];
    public T GetValue<T>(string key, T fallback) => config.GetValue(key, fallback)!;

    public async Task SetAsync(string key, string? value) => await SetManyAsync(new Dictionary<string, string?> { [key] = value });

    public async Task SetManyAsync(IDictionary<string, string?> values)
    {
        await Gate.WaitAsync();
        try
        {
            var root = File.Exists(_overridePath)
                ? JsonNode.Parse(await File.ReadAllTextAsync(_overridePath)) as JsonObject ?? new JsonObject()
                : new JsonObject();

            foreach (var (key, value) in values)
            {
                var parts = key.Split(':');
                var node = root;
                for (var i = 0; i < parts.Length - 1; i++)
                {
                    if (node[parts[i]] is not JsonObject child)
                        node[parts[i]] = child = new JsonObject();
                    node = child;
                }
                node[parts[^1]] = value is null ? null : JsonValue.Create(value);
            }

            await File.WriteAllTextAsync(_overridePath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            if (config is IConfigurationRoot cr) cr.Reload();
        }
        finally { Gate.Release(); }
    }
}
