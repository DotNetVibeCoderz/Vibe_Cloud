using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace BlazorCloud.AI;

/// <summary>
/// Offline assistant used when no LLM API key is configured. It routes recognizable
/// intents (Indonesian/English keywords) straight to the kernel functions so the
/// assistant remains genuinely useful in pure Simulator setups.
/// </summary>
public class SimulatedChatCompletionService : IChatCompletionService
{
    public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?> { ["ModelId"] = "clippy-sim-1" };

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        var text = chatHistory.LastOrDefault(m => m.Role == AuthorRole.User)?.Content ?? "";
        var reply = kernel is null ? Intro() : await RouteAsync(text, kernel);
        return [new ChatMessageContent(AuthorRole.Assistant, reply)];
    }

    public async IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var results = await GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
        foreach (var chunk in (results[0].Content ?? "").Chunk(64))
        {
            await Task.Delay(15, cancellationToken);
            yield return new StreamingChatMessageContent(AuthorRole.Assistant, new string(chunk));
        }
    }

    private static async Task<string> RouteAsync(string input, Kernel kernel)
    {
        var q = input.ToLowerInvariant();
        var sb = new StringBuilder();

        async Task<string> Fn(string plugin, string name, KernelArguments? args = null)
        {
            if (!kernel.Plugins.TryGetFunction(plugin, name, out var fn)) return $"(fungsi {name} tidak tersedia)";
            var result = await fn.InvokeAsync(kernel, args ?? []);
            return result.ToString();
        }

        bool Any(params string[] keys) => keys.Any(q.Contains);

        if (Any("masalah", "problem", "error", "crash", "sehat", "health", "cek layanan", "check"))
            sb.AppendLine(await Fn("cloud", "check_problems"));
        else if (Any("buat vm", "create vm", "provision vm", "vm baru"))
        {
            var name = ExtractName(q) ?? $"vm-{DateTime.Now:HHmmss}";
            var flavor = Any("gpu", "a100") ? "g1.t4" : Any("besar", "large", "xlarge") ? "m1.large" : "m1.medium";
            sb.AppendLine(await Fn("cloud", "create_vm", new() { ["name"] = name, ["flavor"] = flavor }));
        }
        else if (Any("stop vm", "matikan", "hentikan vm"))
            sb.AppendLine("Sebutkan nama VM-nya, contoh: *manage_vm erp-staging stop* — atau gunakan halaman VMs. Daftar VM:\n\n" + await Fn("cloud", "list_vms"));
        else if (Any("vm", "virtual machine", "server", "instance") && Any("list", "daftar", "tampil", "status", "ada apa", "punya"))
            sb.AppendLine(await Fn("cloud", "list_vms"));
        else if (Any("buat database", "create database", "database baru"))
            sb.AppendLine(await Fn("cloud", "create_database", new() { ["name"] = ExtractName(q) ?? $"db-{DateTime.Now:HHmmss}" }));
        else if (Any("backup"))
            sb.AppendLine("Sebutkan database yang ingin di-backup. Daftar database:\n\n" + await Fn("cloud", "list_databases"));
        else if (Any("database", "db "))
            sb.AppendLine(await Fn("cloud", "list_databases"));
        else if (Any("cluster", "kubernetes", "k8s", "pod"))
            sb.AppendLine(await Fn("cloud", "list_clusters"));
        else if (Any("storage", "bucket", "penyimpanan"))
            sb.AppendLine(await Fn("cloud", "list_storage"));
        else if (Any("biaya", "billing", "tagihan", "cost", "spend"))
            sb.AppendLine(await Fn("cloud", "get_billing_summary"));
        else if (Any("harga", "price", "pricing", "tarif"))
            sb.AppendLine(await Fn("cloud", "get_service_prices"));
        else if (Any("kuota", "quota"))
            sb.AppendLine(await Fn("cloud", "get_my_quota"));
        else if (Any("buat tiket", "create ticket", "tiket baru", "lapor"))
            sb.AppendLine(await Fn("cloud", "create_ticket", new() { ["title"] = input.Length > 60 ? input[..60] : input, ["description"] = input }));
        else if (Any("tiket", "ticket"))
            sb.AppendLine(await Fn("cloud", "list_tickets"));
        else if (Any("event", "log aktivitas", "kejadian"))
            sb.AppendLine(await Fn("cloud", "get_recent_events"));
        else if (Any("jam", "tanggal", "hari ini", "date", "time", "waktu"))
            sb.AppendLine(await Fn("utility", "current_datetime"));
        else if (Any("hitung", "calculate", "berapa hasil"))
            sb.AppendLine(await Fn("utility", "calculate", new() { ["expression"] = ExtractExpression(input) ?? "1+1" }));
        else if (Any("cari", "search", "internet"))
            sb.AppendLine(await Fn("web", "web_search", new() { ["query"] = input }));
        else if (Any("ingat", "remember", "preferensi", "preference"))
            sb.AppendLine(await Fn("cloud", "get_preferences"));
        else if (Any("stack", "full stack", "satu paket"))
            sb.AppendLine(await Fn("cloud", "provision_full_stack", new() { ["prefix"] = ExtractName(q) ?? "app" }));
        else if (Any("autoscal", "backup", "mode", "gpu", "role", "script", "terminal", "cara", "bagaimana", "how"))
            sb.AppendLine(await Fn("cloud", "knowledge_base", new() { ["topic"] = input }));
        else
            sb.AppendLine(Intro());

        sb.AppendLine("\n---\n*🤖 Mode demo offline — konfigurasi API key LLM (OpenAI/Anthropic/Gemini/Ollama) di **Settings** untuk percakapan natural penuh.*");
        return sb.ToString();
    }

    private static string? ExtractName(string q)
    {
        var tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var idx = Array.FindIndex(tokens, t => t is "nama" or "named" or "bernama" or "name");
        if (idx >= 0 && idx + 1 < tokens.Length) return Sanitize(tokens[idx + 1]);
        var last = tokens.LastOrDefault();
        return last is not null && last.Contains('-') ? Sanitize(last) : null;
        static string Sanitize(string s) => new([.. s.Where(c => char.IsLetterOrDigit(c) || c == '-')]);
    }

    private static string? ExtractExpression(string input)
    {
        var expr = new string([.. input.Where(c => char.IsDigit(c) || "+-*/%.,() ".Contains(c))]).Trim();
        return string.IsNullOrWhiteSpace(expr) ? null : expr;
    }

    private static string Intro() => """
        Halo! Saya **Clippy Cloud** 📎☁️ — saat ini berjalan dalam mode demo offline.

        Yang bisa saya bantu:
        - **"daftar vm"** / **"status database"** / **"list cluster"** — lihat resource
        - **"buat vm nama web-01"** — provisioning via natural language
        - **"cek masalah"** — analisis log & status layanan
        - **"berapa biaya bulan ini"** — ringkasan billing
        - **"buat tiket ..."** — buka tiket support
        - **"berapa hasil 4800*24*30"** — kalkulasi
        """;
}
