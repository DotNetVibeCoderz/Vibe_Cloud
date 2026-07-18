using System.Text.Json;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using BlazorCloud.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace BlazorCloud.AI;

public record ChatAttachment(string Name, string Url, string ContentType)
{
    public bool IsImage => ContentType.StartsWith("image/");
}

public class AssistantService(
    IDbContextFactory<AppDbContext> factory,
    KernelFactory kernelFactory,
    IConfiguration config,
    OperationModeService mode,
    IWebHostEnvironment env,
    AuditService audit)
{
    public string ProviderLabel(string userId, string userName) => kernelFactory.Create(userId, userName).ProviderLabel;

    // ---------- sessions ----------

    public async Task<List<ChatSession>> ListSessionsAsync(string ownerId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ChatSessions.AsNoTracking().Where(s => s.OwnerId == ownerId)
            .OrderByDescending(s => s.UpdatedAt).ToListAsync();
    }

    public async Task<ChatSession> CreateSessionAsync(string ownerId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var session = new ChatSession { OwnerId = ownerId };
        db.ChatSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    public async Task DeleteSessionAsync(Guid sessionId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.ChatSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();
    }

    public async Task ResetSessionAsync(Guid sessionId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.ChatMessages.Where(m => m.SessionId == sessionId).ExecuteDeleteAsync();
    }

    public async Task<List<ChatMessage>> GetMessagesAsync(Guid sessionId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ChatMessages.AsNoTracking().Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.CreatedAt).ToListAsync();
    }

    // ---------- conversation ----------

    public async Task<ChatMessage> SendAsync(Guid sessionId, string userId, string userName, string text, List<ChatAttachment> attachments)
    {
        // persist the user message
        var userMsg = new ChatMessage
        {
            SessionId = sessionId, Role = ChatRole.User, Content = text,
            AttachmentsJson = JsonSerializer.Serialize(attachments),
        };
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.ChatMessages.Add(userMsg);
            var session = await db.ChatSessions.FirstAsync(s => s.Id == sessionId);
            session.UpdatedAt = DateTime.UtcNow;
            if (session.Title == "New chat" && text.Length > 0)
                session.Title = text.Length > 42 ? text[..42] + "…" : text;
            await db.SaveChangesAsync();
        }

        var bundle = kernelFactory.Create(userId, userName);
        var history = await BuildHistoryAsync(sessionId, userId, userName);

        string reply;
        try
        {
            var result = await bundle.Chat.GetChatMessageContentsAsync(history, bundle.Settings, bundle.Kernel);
            reply = result[^1].Content ?? "(kosong)";
        }
        catch (Exception ex)
        {
            reply = $"⚠️ Terjadi kesalahan saat menghubungi provider AI ({bundle.ProviderLabel}): {ex.Message}\n\n" +
                    "Periksa API key & konfigurasi di halaman **Settings**, atau kosongkan key untuk mode demo offline.";
        }

        var assistantMsg = new ChatMessage { SessionId = sessionId, Role = ChatRole.Assistant, Content = reply };
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.ChatMessages.Add(assistantMsg);
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "AssistantChat", "AI", $"session {sessionId}: \"{(text.Length > 60 ? text[..60] + "…" : text)}\"");
        return assistantMsg;
    }

    private async Task<ChatHistory> BuildHistoryAsync(Guid sessionId, string userId, string userName)
    {
        var systemPrompt = config["Ai:SystemPrompt"] ??
            "Kamu adalah Clippy Cloud, AI assistant untuk portal BlazorCloud.";
        systemPrompt += $"\n\nKonteks: user saat ini adalah {userName}. Mode operasi platform: {mode.Current}. " +
                        "Gunakan kernel functions untuk menjawab pertanyaan tentang resource, billing, masalah, dan untuk provisioning. " +
                        "Jawab dalam bahasa yang dipakai user (default Bahasa Indonesia). Format jawaban dengan markdown.";

        // contextual memory
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is not null && user.AssistantMemory != "{}")
            systemPrompt += $"\nPreferensi tersimpan user: {user.AssistantMemory}";

        var history = new ChatHistory(systemPrompt);
        var messages = await db.ChatMessages.AsNoTracking().Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.CreatedAt).Take(60).ToListAsync();

        foreach (var m in messages)
        {
            if (m.Role == ChatRole.Assistant)
            {
                history.AddAssistantMessage(m.Content);
                continue;
            }
            var attachments = JsonSerializer.Deserialize<List<ChatAttachment>>(m.AttachmentsJson) ?? [];
            var items = new ChatMessageContentItemCollection();
            var text = m.Content;
            foreach (var a in attachments.Where(a => !a.IsImage))
                text += $"\n\n[Dokumen terlampir: {a.Name}]({a.Url})";
            items.Add(new Microsoft.SemanticKernel.TextContent(text));
            foreach (var a in attachments.Where(a => a.IsImage))
            {
                var dataUri = ToDataUri(a);
                if (dataUri is not null) items.Add(new ImageContent(dataUri));
            }
            history.AddUserMessage(items);
        }
        return history;
    }

    /// <summary>Inline local uploads as data URIs so every provider can read them.</summary>
    private string? ToDataUri(ChatAttachment a)
    {
        try
        {
            if (!a.Url.StartsWith('/')) return a.Url;
            var path = Path.Combine(env.WebRootPath, a.Url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            return $"data:{a.ContentType};base64,{Convert.ToBase64String(bytes)}";
        }
        catch { return null; }
    }
}
