using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace BlazorCloud.Services;

/// <summary>
/// SaaS AI endpoints (LLM chat, completion, embedding, OCR/vision, speech, creative AI).
/// Simulator mode returns realistic synthetic results; Real mode calls the configured
/// OpenAI-compatible API (Ai:SaaS:BaseUrl + ApiKey).
/// </summary>
public class SaasAiService(IConfiguration config, IHttpClientFactory httpFactory, OperationModeService mode)
{
    private static readonly Random Rnd = new();

    private HttpClient Client()
    {
        var http = httpFactory.CreateClient("saas-ai");
        http.BaseAddress = new Uri((config["Ai:SaaS:BaseUrl"] ?? "https://api.openai.com/v1").TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config["Ai:SaaS:ApiKey"] ?? "");
        return http;
    }

    private bool RealConfigured => !string.IsNullOrWhiteSpace(config["Ai:SaaS:ApiKey"]);
    private bool UseReal => !mode.IsSimulator && RealConfigured;

    public async Task<string> ChatAsync(string prompt, string? model = null)
    {
        if (!UseReal)
        {
            await Task.Delay(Rnd.Next(400, 900));
            return $"[simulated · {model ?? "gpt-sim-1"}] Ini respons simulasi untuk: \"{Truncate(prompt, 80)}\".\n\n" +
                   "Dalam Real Operations mode dengan API key terkonfigurasi, permintaan ini diteruskan ke endpoint LLM yang sebenarnya.";
        }
        var body = new
        {
            model = model ?? config["Ai:SaaS:ChatModel"] ?? "gpt-4o-mini",
            messages = new[] { new { role = "user", content = prompt } },
        };
        var resp = await Client().PostAsync("chat/completions", Json(body));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async Task<string> CompleteAsync(string prompt, int maxTokens = 200)
    {
        if (!UseReal)
        {
            await Task.Delay(Rnd.Next(300, 700));
            return prompt.TrimEnd() + " … " + string.Join(' ',
                Enumerable.Range(0, 3).Select(_ => new[]
                {
                    "sistem berjalan optimal dengan konfigurasi ini.",
                    "langkah berikutnya adalah melakukan validasi menyeluruh.",
                    "kapasitas dapat ditingkatkan sesuai kebutuhan beban kerja.",
                }[Rnd.Next(3)]));
        }
        return await ChatAsync($"Continue this text (max {maxTokens} tokens):\n\n{prompt}");
    }

    public async Task<float[]> EmbedAsync(string text)
    {
        if (!UseReal)
        {
            // deterministic pseudo-embedding so semantic demo is stable
            var rnd = new Random(text.GetHashCode());
            return Enumerable.Range(0, 384).Select(_ => (float)(rnd.NextDouble() * 2 - 1)).ToArray();
        }
        var body = new { model = config["Ai:SaaS:EmbeddingModel"] ?? "text-embedding-3-small", input = text };
        var resp = await Client().PostAsync("embeddings", Json(body));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data")[0].GetProperty("embedding").EnumerateArray().Select(e => e.GetSingle()).ToArray();
    }

    public static double CosineSimilarity(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return dot / (Math.Sqrt(na) * Math.Sqrt(nb) + 1e-9);
    }

    public async Task<string> OcrAsync(string fileName, string imageUrl)
    {
        if (!UseReal)
        {
            await Task.Delay(Rnd.Next(600, 1400));
            return $"""
                [simulated OCR] {fileName}
                ────────────────────────────
                INVOICE #INV-2026-{Rnd.Next(1000, 9999)}
                PT Maju Bersama Sejahtera
                Jl. Sudirman Kav. 52-53, Jakarta

                Item                    Qty    Harga
                Cloud VM m1.large        2   4.800.000
                Managed PostgreSQL       1   1.296.000
                Object Storage 500GB     1     750.000
                ────────────────────────────
                TOTAL                       6.846.000 IDR
                Confidence: {Rnd.Next(91, 99)}.{Rnd.Next(0, 9)}%
                """;
        }
        return await ChatVisionAsync("Extract all text from this image (OCR). Preserve layout.", imageUrl);
    }

    public async Task<string> VisionAsync(string prompt, string imageUrl)
    {
        if (!UseReal)
        {
            await Task.Delay(Rnd.Next(600, 1200));
            return $"[simulated vision] Gambar terdeteksi berisi: dokumen/diagram dengan {Rnd.Next(2, 7)} objek utama. " +
                   $"Analisis untuk \"{Truncate(prompt, 60)}\": objek dominan tampak seperti arsitektur cloud dengan komponen compute, storage, dan network. Confidence {Rnd.Next(85, 98)}%.";
        }
        return await ChatVisionAsync(prompt, imageUrl);
    }

    private async Task<string> ChatVisionAsync(string prompt, string imageUrl)
    {
        var body = new
        {
            model = config["Ai:SaaS:VisionModel"] ?? config["Ai:SaaS:ChatModel"] ?? "gpt-4o-mini",
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new { type = "image_url", image_url = new { url = imageUrl } },
                    },
                },
            },
        };
        var resp = await Client().PostAsync("chat/completions", Json(body));
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async Task<string> SpeechToTextAsync(string fileName)
    {
        await Task.Delay(Rnd.Next(800, 1500));
        return $"[simulated STT · {fileName}] \"Selamat pagi, tolong buatkan laporan penggunaan cloud bulan ini " +
               "dan jadwalkan scaling otomatis untuk cluster produksi menjelang akhir bulan.\" (id-ID, {0:F1}s audio)";
    }

    public async Task<byte[]> TextToSpeechAsync(string text, string voice = "alloy")
    {
        if (UseReal)
        {
            var body = new { model = config["Ai:SaaS:TtsModel"] ?? "tts-1", input = text, voice };
            var resp = await Client().PostAsync("audio/speech", Json(body));
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsByteArrayAsync();
        }
        // simulator: generate a tiny audible WAV tone sequence derived from the text
        await Task.Delay(500);
        return GenerateToneWav(text);
    }

    public async Task<string> GenerateImageAsync(string prompt)
    {
        if (UseReal)
        {
            var body = new { model = config["Ai:SaaS:ImageModel"] ?? "dall-e-3", prompt, n = 1, size = "1024x1024" };
            var resp = await Client().PostAsync("images/generations", Json(body));
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var data = doc.RootElement.GetProperty("data")[0];
            return data.TryGetProperty("url", out var url) ? url.GetString()! : $"data:image/png;base64,{data.GetProperty("b64_json").GetString()}";
        }
        await Task.Delay(Rnd.Next(900, 1800));
        return GeneratePlaceholderSvg(prompt);
    }

    public async Task<string> GenerateMusicAsync(string prompt, int seconds = 10)
    {
        await Task.Delay(Rnd.Next(900, 1600));
        var wav = GenerateToneWav(prompt, melodic: true, seconds: Math.Min(seconds, 12));
        return $"data:audio/wav;base64,{Convert.ToBase64String(wav)}";
    }

    // ---- helpers ----
    private static StringContent Json(object o) => new(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");
    private static string Truncate(string s, int len) => s.Length <= len ? s : s[..len] + "…";

    /// <summary>Simple synth: renders the prompt into a pentatonic tone sequence WAV (simulator creative AI).</summary>
    private static byte[] GenerateToneWav(string seedText, bool melodic = false, int seconds = 3)
    {
        const int rate = 22050;
        var rnd = new Random(seedText.GetHashCode());
        double[] scale = [261.63, 293.66, 329.63, 392.00, 440.00, 523.25]; // C pentatonic
        var samples = new short[rate * seconds];
        var noteLen = melodic ? rate / 4 : rate / 2;
        double freq = scale[rnd.Next(scale.Length)];
        for (var i = 0; i < samples.Length; i++)
        {
            if (i % noteLen == 0) freq = scale[rnd.Next(scale.Length)];
            var env = 1.0 - (i % noteLen) / (double)noteLen * 0.7;
            samples[i] = (short)(Math.Sin(2 * Math.PI * freq * i / rate) * 9000 * env);
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var dataLen = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8); w.Write("fmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataLen);
        foreach (var s in samples) w.Write(s);
        return ms.ToArray();
    }

    private static string GeneratePlaceholderSvg(string prompt)
    {
        var rnd = new Random(prompt.GetHashCode());
        string[] palettes = ["#FFB5A7,#FCD5CE,#F8EDEB,#F9DCC4", "#CDB4DB,#FFC8DD,#FFAFCC,#BDE0FE", "#CCD5AE,#E9EDC9,#FEFAE0,#FAEDCD", "#8ECAE6,#219EBC,#FFB703,#FB8500"];
        var colors = palettes[rnd.Next(palettes.Length)].Split(',');
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='512' height='512' viewBox='0 0 512 512'><rect width='512' height='512' fill='{colors[2]}'/>");
        for (var i = 0; i < 14; i++)
        {
            var c = colors[rnd.Next(colors.Length)];
            switch (rnd.Next(3))
            {
                case 0: sb.Append($"<circle cx='{rnd.Next(512)}' cy='{rnd.Next(512)}' r='{rnd.Next(20, 110)}' fill='{c}' opacity='0.85'/>"); break;
                case 1: sb.Append($"<rect x='{rnd.Next(430)}' y='{rnd.Next(430)}' width='{rnd.Next(40, 150)}' height='{rnd.Next(40, 150)}' rx='18' fill='{c}' opacity='0.85' transform='rotate({rnd.Next(-30, 30)} 256 256)'/>"); break;
                default: sb.Append($"<polygon points='{rnd.Next(512)},{rnd.Next(512)} {rnd.Next(512)},{rnd.Next(512)} {rnd.Next(512)},{rnd.Next(512)}' fill='{c}' opacity='0.7'/>"); break;
            }
        }
        var label = System.Net.WebUtility.HtmlEncode(Truncate(prompt, 40));
        sb.Append($"<rect x='0' y='448' width='512' height='64' fill='#00000055'/><text x='16' y='486' font-family='monospace' font-size='20' fill='#fff'>{label}</text></svg>");
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
    }
}
