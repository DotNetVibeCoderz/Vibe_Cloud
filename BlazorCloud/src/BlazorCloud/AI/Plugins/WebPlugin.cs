using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.SemanticKernel;

namespace BlazorCloud.AI.Plugins;

public partial class WebPlugin(IHttpClientFactory httpFactory, IConfiguration config)
{
    [KernelFunction("web_search")]
    [Description("Search the internet via Tavily. Returns top results with title, url and snippet.")]
    public async Task<string> WebSearch([Description("The search query")] string query)
    {
        var apiKey = config["Ai:Tavily:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return $"""
                [simulated search — set Ai:Tavily:ApiKey untuk hasil nyata]
                1. "{query} — Dokumentasi Resmi" — https://docs.example.com — Panduan lengkap tentang {query}.
                2. "{query} Best Practices 2026" — https://blog.example.com — Praktik terbaik dan rekomendasi arsitektur.
                3. "Troubleshooting {query}" — https://stackoverflow.com — Solusi masalah umum dari komunitas.
                """;
        }
        var http = httpFactory.CreateClient("web");
        var body = new { api_key = apiKey, query, max_results = 5, include_answer = true };
        var resp = await http.PostAsync("https://api.tavily.com/search",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode) return $"Tavily error {(int)resp.StatusCode}";
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var sb = new StringBuilder();
        if (doc.RootElement.TryGetProperty("answer", out var ans) && ans.ValueKind == JsonValueKind.String)
            sb.AppendLine($"Answer: {ans.GetString()}\n");
        if (doc.RootElement.TryGetProperty("results", out var results))
            foreach (var r in results.EnumerateArray().Take(5))
                sb.AppendLine($"- {r.GetProperty("title").GetString()} — {r.GetProperty("url").GetString()}\n  {Truncate(r.GetProperty("content").GetString() ?? "", 200)}");
        return sb.ToString();
    }

    [KernelFunction("scrape_page")]
    [Description("Fetch a web page URL and return its readable text content (HTML stripped).")]
    public async Task<string> ScrapePage([Description("Absolute URL of the page")] string url)
    {
        try
        {
            var http = httpFactory.CreateClient("web");
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (BlazorCloud-Assistant)");
            var html = await http.GetStringAsync(url);
            var text = ScriptTag().Replace(html, " ");
            text = AnyTag().Replace(text, " ");
            text = System.Net.WebUtility.HtmlDecode(text);
            text = Whitespace().Replace(text, " ").Trim();
            return Truncate(text, 4000);
        }
        catch (Exception ex)
        {
            return $"Gagal mengambil {url}: {ex.Message}";
        }
    }

    [KernelFunction("read_file_from_url")]
    [Description("Download a text-based file (txt, md, csv, json, yaml, log) from a URL and return its content.")]
    public async Task<string> ReadFileFromUrl([Description("Absolute URL of the file")] string url)
    {
        try
        {
            var http = httpFactory.CreateClient("web");
            var content = await http.GetStringAsync(url);
            return Truncate(content, 6000);
        }
        catch (Exception ex)
        {
            return $"Gagal membaca file {url}: {ex.Message}";
        }
    }

    private static string Truncate(string s, int len) => s.Length <= len ? s : s[..len] + "\n…(dipotong)";

    [GeneratedRegex(@"<(script|style)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptTag();
    [GeneratedRegex("<[^>]+>")]
    private static partial Regex AnyTag();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
