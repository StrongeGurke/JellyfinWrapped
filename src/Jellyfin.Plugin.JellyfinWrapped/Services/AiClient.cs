using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MediaBrowser.Common.Net;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

public sealed record AiTarget(string Provider, string Url, string Key, string Model);

/// <summary>An error whose text may be shown to the user.</summary>
public sealed class AiException : Exception
{
    public AiException(string message)
        : base(message)
    {
    }

    public AiException()
    {
    }

    public AiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Talks to Claude, and to everything that speaks the OpenAI chat format: OpenAI, Gemini, OpenRouter, Ollama and others.</summary>
public sealed class AiClient
{
    private const string AnthropicVersion = "2026-10-21";
    private const long LargestAnswer = 2_000_000;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(4);

    private static readonly Dictionary<string, string> Addresses = new()
    {
        ["anthropic"] = "https://api.anthropic.com/v1",
        ["openai"] = "https://api.openai.com/v1",
        ["gemini"] = "https://generativelanguage.googleapis.com/v1beta/openai",
        ["openrouter"] = "https://openrouter.ai/api/v1",
    };

    private readonly IHttpClientFactory _http;

    public AiClient(IHttpClientFactory http)
    {
        _http = http;
    }

    /// <summary>The providers whose address is fixed. Users with their own key may only use these.</summary>
    public static IReadOnlyCollection<string> Known => Addresses.Keys;

    public static AiTarget Target(string? provider, string? url, string? key, string? model)
    {
        provider ??= string.Empty;
        string? address = null;
        if (provider == "custom")
        {
            address = url?.Trim().TrimEnd('/');
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                throw new AiException("Please enter the address of your AI server, for example http://localhost:11434/v1.");
            }
        }
        else if (!Addresses.TryGetValue(provider, out address))
        {
            throw new AiException("Please choose an AI provider.");
        }

        key = key?.Trim() ?? string.Empty;
        if (provider != "custom" && key.Length == 0)
        {
            throw new AiException("Please enter an API key.");
        }

        if (key.Any(c => c is < '!' or > '~'))
        {
            throw new AiException("The API key contains characters that do not belong there.");
        }

        model = model?.Trim() ?? string.Empty;
        return new AiTarget(provider, address!, key, model.Length == 0 && provider == "anthropic" ? "claude-opus-5-6" : model);
    }

    public async Task<IReadOnlyList<string>> ModelsAsync(AiTarget target, CancellationToken cancellationToken)
    {
        var answer = await SendAsync(target, HttpMethod.Get, target.Provider == "anthropic" ? "/models?limit=100" : "/models", null, cancellationToken).ConfigureAwait(false);
        return (answer?["data"] as JsonArray ?? [])
            .Select(m => Text(m?["id"])).OfType<string>()
            .Select(id => id.StartsWith("models/", StringComparison.Ordinal) ? id[7..] : id)
            .Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<string> AskAsync(AiTarget target, string prompt, CancellationToken cancellationToken)
    {
        if (target.Model.Length == 0)
        {
            throw new AiException("Please choose a model.");
        }

        var body = new JsonObject
        {
            ["model"] = target.Model,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
        };
        if (target.Provider == "anthropic")
        {
            body["max_tokens"] = 16000;
        }

        var answer = await SendAsync(target, HttpMethod.Post, target.Provider == "anthropic" ? "/messages" : "/chat/completions", body, cancellationToken).ConfigureAwait(false);
        var text = Answer(target.Provider, answer);
        return string.IsNullOrWhiteSpace(text) ? throw new AiException("The AI gave no answer. Please try again or choose another model.") : text;
    }

    internal static string? Answer(string provider, JsonNode? answer)
    {
        if (provider != "anthropic")
        {
            return Text(((answer?["choices"] as JsonArray)?.FirstOrDefault())?["message"]?["content"]);
        }

        if (Text(answer?["stop_reason"]) == "refusal")
        {
            throw new AiException("The AI declined this request. Try other wishes or another model.");
        }

        return string.Concat((answer?["content"] as JsonArray ?? []).Where(b => Text(b?["type"]) == "text").Select(b => Text(b?["text"])));
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private async Task<JsonNode?> SendAsync(AiTarget target, HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(Patience);
        using var request = new HttpRequestMessage(method, target.Url + path);
        if (target.Provider == "anthropic")
        {
            request.Headers.Add("x-api-key", target.Key);
            request.Headers.Add("anthropic-version", AnthropicVersion);
        }
        else if (target.Key.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Key);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        try
        {
            var client = _http.CreateClient(NamedClient.Default);
            client.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new AiException(Explain((int)response.StatusCode));
            }

            using var limited = new MemoryStream();
            var stream = await response.Content.ReadAsStreamAsync(stop.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[16384];
                int read;
                while ((read = await stream.ReadAsync(buffer, stop.Token).ConfigureAwait(false)) > 0)
                {
                    limited.Write(buffer, 0, read);
                    if (limited.Length > LargestAnswer)
                    {
                        throw new AiException("The answer of the AI was too long.");
                    }
                }
            }

            return JsonNode.Parse(limited.ToArray());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiException("The AI took too long to answer.");
        }
        catch (HttpRequestException)
        {
            throw new AiException("The AI could not be reached from the Jellyfin server.");
        }
        catch (JsonException)
        {
            throw new AiException("This address did not answer like an AI server.");
        }
    }

    /// <summary>The answer of the provider itself may contain parts of the key, so it is not passed on.</summary>
    private static string Explain(int status) => status switch
    {
        401 or 403 => "The API key was not accepted.",
        402 => "The account of this API key has no credit left.",
        404 => "The model or address was not found.",
        429 => "The AI is busy or the limit of this API key is used up. Please try again later.",
        >= 500 => "The AI has a problem right now. Please try again later.",
        _ => $"The AI refused the request (status {status}). Check the model.",
    };
}
