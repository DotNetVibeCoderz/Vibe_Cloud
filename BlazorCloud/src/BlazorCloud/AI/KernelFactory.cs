using BlazorCloud.AI.Plugins;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.Google;
using Microsoft.SemanticKernel.Connectors.Ollama;
using Microsoft.SemanticKernel.Connectors.OpenAI;

#pragma warning disable SKEXP0001, SKEXP0010, SKEXP0070

namespace BlazorCloud.AI;

/// <summary>
/// Builds a Semantic Kernel wired to the provider selected in configuration
/// (Ai:Provider = OpenAI | Anthropic | Gemini | Ollama) with all Clippy Cloud plugins.
/// Falls back to the offline SimulatedChatCompletionService when no key is configured.
/// </summary>
public class KernelFactory(IConfiguration config, IServiceProvider services, IHttpClientFactory httpFactory)
{
    public record KernelBundle(Kernel Kernel, IChatCompletionService Chat, PromptExecutionSettings Settings, string ProviderLabel);

    public KernelBundle Create(string userId, string userName)
    {
        var provider = (config["Ai:Provider"] ?? "OpenAI").Trim();
        var temperature = config.GetValue("Ai:Temperature", 0.7);
        var maxTokens = config.GetValue("Ai:MaxTokens", 2048);

        var builder = Kernel.CreateBuilder();
        PromptExecutionSettings settings;
        string label;

        switch (provider.ToLowerInvariant())
        {
            case "anthropic" when HasKey("Ai:Anthropic:ApiKey"):
            {
                var model = config["Ai:Anthropic:Model"] ?? "claude-sonnet-5";
                builder.Services.AddSingleton<IChatCompletionService>(
                    new AnthropicChatCompletionService(config["Ai:Anthropic:ApiKey"]!, model, temperature, maxTokens, httpFactory));
                settings = new PromptExecutionSettings();
                label = $"Anthropic · {model}";
                break;
            }
            case "gemini" when HasKey("Ai:Gemini:ApiKey"):
            {
                var model = config["Ai:Gemini:Model"] ?? "gemini-2.0-flash";
                builder.AddGoogleAIGeminiChatCompletion(model, config["Ai:Gemini:ApiKey"]!);
                settings = new GeminiPromptExecutionSettings
                {
                    Temperature = temperature, MaxTokens = maxTokens,
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(),
                };
                label = $"Gemini · {model}";
                break;
            }
            case "ollama" when HasKey("Ai:Ollama:Endpoint"):
            {
                var model = config["Ai:Ollama:Model"] ?? "llama3.1";
                builder.AddOllamaChatCompletion(model, new Uri(config["Ai:Ollama:Endpoint"]!));
                settings = new OllamaPromptExecutionSettings
                {
                    Temperature = (float)temperature,
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(),
                };
                label = $"Ollama · {model}";
                break;
            }
            case "openai" when HasKey("Ai:OpenAI:ApiKey"):
            {
                var model = config["Ai:OpenAI:Model"] ?? "gpt-4o-mini";
                var baseUrl = config["Ai:OpenAI:BaseUrl"];
                if (string.IsNullOrWhiteSpace(baseUrl))
                    builder.AddOpenAIChatCompletion(model, config["Ai:OpenAI:ApiKey"]!);
                else
                    builder.AddOpenAIChatCompletion(model, new Uri(baseUrl), config["Ai:OpenAI:ApiKey"]!);
                settings = new OpenAIPromptExecutionSettings
                {
                    Temperature = temperature, MaxTokens = maxTokens,
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(),
                };
                label = $"OpenAI · {model}";
                break;
            }
            default:
            {
                builder.Services.AddSingleton<IChatCompletionService>(new SimulatedChatCompletionService());
                settings = new PromptExecutionSettings();
                label = "Simulated (offline)";
                break;
            }
        }

        var kernel = builder.Build();
        kernel.Plugins.AddFromObject(new UtilityPlugin(), "utility");
        kernel.Plugins.AddFromObject(new WebPlugin(httpFactory, config), "web");
        kernel.Plugins.AddFromObject(new CloudOpsPlugin(services, userId, userName), "cloud");

        return new KernelBundle(kernel, kernel.GetRequiredService<IChatCompletionService>(), settings, label);
    }

    private bool HasKey(string key) => !string.IsNullOrWhiteSpace(config[key]);
}
