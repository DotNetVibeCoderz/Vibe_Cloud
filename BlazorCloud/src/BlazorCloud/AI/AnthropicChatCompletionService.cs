using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace BlazorCloud.AI;

/// <summary>
/// Anthropic Messages API connector for Semantic Kernel with function-calling support:
/// kernel plugins are exposed as Anthropic tools and tool_use blocks are resolved in a loop.
/// </summary>
public class AnthropicChatCompletionService(string apiKey, string model, double temperature, int maxTokens, IHttpClientFactory httpFactory)
    : IChatCompletionService
{
    private const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const int MaxToolRounds = 8;

    public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?> { ["ModelId"] = model };

    public async Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null, CancellationToken cancellationToken = default)
    {
        var http = httpFactory.CreateClient("anthropic");
        http.DefaultRequestHeaders.Remove("x-api-key");
        http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        http.DefaultRequestHeaders.Remove("anthropic-version");
        http.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");

        var (system, messages) = BuildMessages(chatHistory);
        var tools = BuildTools(kernel);

        for (var round = 0; round < MaxToolRounds; round++)
        {
            var body = new JsonObject
            {
                ["model"] = model,
                ["max_tokens"] = maxTokens,
                ["temperature"] = temperature,
                ["system"] = system,
                ["messages"] = JsonNode.Parse(JsonSerializer.Serialize(messages)),
            };
            if (tools is not null) body["tools"] = JsonNode.Parse(tools.ToJsonString());

            var resp = await http.PostAsync(Endpoint,
                new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), cancellationToken);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
                throw new KernelException($"Anthropic API error {(int)resp.StatusCode}: {json}");

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var stopReason = root.GetProperty("stop_reason").GetString();
            var contentBlocks = root.GetProperty("content");

            if (stopReason != "tool_use" || kernel is null)
            {
                var text = string.Join("\n", contentBlocks.EnumerateArray()
                    .Where(b => b.GetProperty("type").GetString() == "text")
                    .Select(b => b.GetProperty("text").GetString()));
                return [new ChatMessageContent(AuthorRole.Assistant, text)];
            }

            // Execute requested tools, then continue the conversation.
            var assistantContent = new List<object>();
            var toolResults = new List<object>();
            foreach (var block in contentBlocks.EnumerateArray())
            {
                var type = block.GetProperty("type").GetString();
                if (type == "text")
                {
                    assistantContent.Add(new { type = "text", text = block.GetProperty("text").GetString() });
                }
                else if (type == "tool_use")
                {
                    var id = block.GetProperty("id").GetString()!;
                    var name = block.GetProperty("name").GetString()!;
                    var input = block.GetProperty("input");
                    assistantContent.Add(new { type = "tool_use", id, name, input = JsonSerializer.Deserialize<object>(input.GetRawText()) });
                    var result = await InvokeToolAsync(kernel, name, input, cancellationToken);
                    toolResults.Add(new { type = "tool_result", tool_use_id = id, content = result });
                }
            }
            messages.Add(new Dictionary<string, object> { ["role"] = "assistant", ["content"] = assistantContent });
            messages.Add(new Dictionary<string, object> { ["role"] = "user", ["content"] = toolResults });
        }

        return [new ChatMessageContent(AuthorRole.Assistant, "(berhenti: terlalu banyak putaran tool call)")];
    }

    public async IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory, PromptExecutionSettings? executionSettings = null, Kernel? kernel = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var results = await GetChatMessageContentsAsync(chatHistory, executionSettings, kernel, cancellationToken);
        foreach (var chunk in (results[0].Content ?? "").Chunk(48))
            yield return new StreamingChatMessageContent(AuthorRole.Assistant, new string(chunk));
    }

    private static (string system, List<Dictionary<string, object>> messages) BuildMessages(ChatHistory history)
    {
        var system = string.Join("\n", history.Where(m => m.Role == AuthorRole.System).Select(m => m.Content));
        var messages = new List<Dictionary<string, object>>();
        foreach (var msg in history.Where(m => m.Role != AuthorRole.System))
        {
            var content = new List<object>();
            foreach (var item in msg.Items)
            {
                switch (item)
                {
                    case Microsoft.SemanticKernel.TextContent t when !string.IsNullOrWhiteSpace(t.Text):
                        content.Add(new { type = "text", text = t.Text });
                        break;
                    case ImageContent img when img.DataUri is not null:
                    {
                        var parts = img.DataUri.Split([':', ';', ','], 4); // data:image/png;base64,xxxx
                        content.Add(new
                        {
                            type = "image",
                            source = new { type = "base64", media_type = parts.Length > 1 ? parts[1] : "image/png", data = parts.Length > 3 ? parts[3] : "" },
                        });
                        break;
                    }
                    case ImageContent { Uri: not null } img:
                        content.Add(new { type = "image", source = new { type = "url", url = img.Uri.ToString() } });
                        break;
                }
            }
            if (content.Count == 0) content.Add(new { type = "text", text = msg.Content ?? "" });
            messages.Add(new Dictionary<string, object>
            {
                ["role"] = msg.Role == AuthorRole.Assistant ? "assistant" : "user",
                ["content"] = content,
            });
        }
        return (system, messages);
    }

    private static JsonArray? BuildTools(Kernel? kernel)
    {
        if (kernel is null || kernel.Plugins.Count == 0) return null;
        var tools = new JsonArray();
        foreach (var meta in kernel.Plugins.GetFunctionsMetadata())
        {
            var props = new JsonObject();
            var required = new JsonArray();
            foreach (var p in meta.Parameters)
            {
                props[p.Name] = new JsonObject
                {
                    ["type"] = MapType(p.ParameterType),
                    ["description"] = p.Description ?? "",
                };
                if (p.IsRequired) required.Add(p.Name);
            }
            tools.Add(new JsonObject
            {
                ["name"] = $"{meta.PluginName}-{meta.Name}",
                ["description"] = meta.Description ?? "",
                ["input_schema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = required },
            });
        }
        return tools;
    }

    private static string MapType(Type? t)
    {
        if (t is null) return "string";
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(int) || t == typeof(long)) return "integer";
        if (t == typeof(double) || t == typeof(float) || t == typeof(decimal)) return "number";
        if (t == typeof(bool)) return "boolean";
        return "string";
    }

    private static async Task<string> InvokeToolAsync(Kernel kernel, string qualifiedName, JsonElement input, CancellationToken ct)
    {
        try
        {
            var idx = qualifiedName.IndexOf('-');
            var (plugin, func) = idx > 0 ? (qualifiedName[..idx], qualifiedName[(idx + 1)..]) : ("", qualifiedName);
            if (!kernel.Plugins.TryGetFunction(plugin, func, out var fn))
                return $"tool '{qualifiedName}' not found";

            var args = new KernelArguments();
            foreach (var prop in input.EnumerateObject())
                args[prop.Name] = prop.Value.ValueKind switch
                {
                    JsonValueKind.Number => prop.Value.TryGetInt64(out var l) ? l : prop.Value.GetDouble(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.String => prop.Value.GetString(),
                    _ => prop.Value.GetRawText(),
                };
            var result = await fn.InvokeAsync(kernel, args, ct);
            return result.ToString();
        }
        catch (Exception ex)
        {
            return $"tool error: {ex.Message}";
        }
    }
}
