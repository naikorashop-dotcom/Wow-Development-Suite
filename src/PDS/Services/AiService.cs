using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PDS.Models;

namespace PDS.Services;

public sealed class AiService
{
    private readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromMinutes(5)
    };

    public Task<string> SendAsync(
        string provider,
        string? apiKey,
        string model,
        IReadOnlyList<ChatMessage> messages,
        string? projectContext,
        CancellationToken token)
    {
        return provider switch
        {
            "Gemini" => SendGeminiAsync(apiKey, model, messages, projectContext, token),
            "Ollama" => SendOllamaAsync(model, messages, projectContext, token),
            _ => SendOpenAiAsync(apiKey, model, messages, projectContext, token)
        };
    }

    private static string SystemInstruction =>
        "You are the PDS assistant for Neon. " +
        "Focus on WoW 3.3.5 modding, Noggit, WarcraftXL, WMO, M2, BLP, ADT, " +
        "MPQ patch building and PDS map 451. Answer in the user's language. " +
        "Never claim local file access beyond explicitly supplied context.";

    private async Task<string> SendOpenAiAsync(
        string? apiKey,
        string model,
        IReadOnlyList<ChatMessage> messages,
        string? projectContext,
        CancellationToken token)
    {
        RequireKey(apiKey, "OpenAI");

        var input = new List<object>();
        if (!string.IsNullOrWhiteSpace(projectContext))
        {
            input.Add(new
            {
                role = "user",
                content = new[] { new { type = "input_text", text = projectContext } }
            });
        }

        foreach (var message in messages)
        {
            input.Add(new
            {
                role = message.Role,
                content = new[] { new { type = "input_text", text = message.Content } }
            });
        }

        var payload = new
        {
            model,
            instructions = SystemInstruction,
            input,
            max_output_tokens = 1800
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post, "https://api.openai.com/v1/responses");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent(payload);

        using HttpResponseMessage response = await _http.SendAsync(request, token);
        string raw = await response.Content.ReadAsStringAsync(token);
        EnsureSuccess("OpenAI", response, raw);

        using JsonDocument doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("output_text", out var direct))
            return direct.GetString() ?? string.Empty;

        var parts = new List<string>();
        if (doc.RootElement.TryGetProperty("output", out var output))
        {
            foreach (var item in output.EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var content)) continue;
                foreach (var part in content.EnumerateArray())
                {
                    if (part.TryGetProperty("type", out var type) &&
                        type.GetString() == "output_text" &&
                        part.TryGetProperty("text", out var text))
                        parts.Add(text.GetString() ?? string.Empty);
                }
            }
        }

        return string.Join(Environment.NewLine, parts);
    }

    private async Task<string> SendGeminiAsync(
        string? apiKey,
        string model,
        IReadOnlyList<ChatMessage> messages,
        string? projectContext,
        CancellationToken token)
    {
        RequireKey(apiKey, "Gemini");

        var contents = new List<object>();
        if (!string.IsNullOrWhiteSpace(projectContext))
        {
            contents.Add(new
            {
                role = "user",
                parts = new[] { new { text = projectContext } }
            });
        }

        foreach (var message in messages)
        {
            contents.Add(new
            {
                role = message.Role == "assistant" ? "model" : "user",
                parts = new[] { new { text = message.Content } }
            });
        }

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = SystemInstruction } }
            },
            contents,
            generationConfig = new
            {
                maxOutputTokens = 1800
            }
        };

        string requestedModel = string.IsNullOrWhiteSpace(model)
            ? "gemini-flash-latest"
            : model.Trim();

        string[] modelsToTry =
        {
            requestedModel,
            "gemini-flash-latest",
            "gemini-3.5-flash",
            "gemini-3.1-flash-lite"
        };

        string? lastError = null;

        foreach (string candidateModel in modelsToTry.Distinct(
                     StringComparer.OrdinalIgnoreCase))
        {
            string safeModel = Uri.EscapeDataString(candidateModel);
            string url =
                $"https://generativelanguage.googleapis.com/v1beta/models/{safeModel}:generateContent";

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("x-goog-api-key", apiKey);
            request.Content = JsonContent(payload);

            using HttpResponseMessage response =
                await _http.SendAsync(request, token);
            string raw = await response.Content.ReadAsStringAsync(token);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                lastError = raw;
                continue;
            }

            EnsureSuccess("Gemini", response, raw);

            using JsonDocument doc = JsonDocument.Parse(raw);
            var parts = new List<string>();

            if (doc.RootElement.TryGetProperty("candidates", out var candidates))
            {
                foreach (var candidate in candidates.EnumerateArray())
                {
                    if (!candidate.TryGetProperty("content", out var content) ||
                        !content.TryGetProperty("parts", out var contentParts))
                        continue;

                    foreach (var part in contentParts.EnumerateArray())
                    {
                        if (part.TryGetProperty("text", out var text))
                            parts.Add(text.GetString() ?? string.Empty);
                    }
                }
            }

            if (parts.Count == 0)
                throw new InvalidOperationException(
                    $"Gemini ({candidateModel}) hat keine Textantwort zurückgegeben.\n{raw}");

            return string.Join(Environment.NewLine, parts);
        }

        throw new InvalidOperationException(
            "Keines der verfügbaren Gemini-Modelle konnte geöffnet werden. " +
            "Versucht wurden gemini-flash-latest, gemini-3.5-flash und " +
            "gemini-3.1-flash-lite.\n\nLetzte API-Meldung:\n" + lastError);
    }

    private async Task<string> SendOllamaAsync(
        string model,
        IReadOnlyList<ChatMessage> messages,
        string? projectContext,
        CancellationToken token)
    {
        var chat = new List<object>
        {
            new { role = "system", content = SystemInstruction }
        };

        if (!string.IsNullOrWhiteSpace(projectContext))
            chat.Add(new { role = "user", content = projectContext });

        foreach (var message in messages)
            chat.Add(new { role = message.Role, content = message.Content });

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(model) ? "qwen2.5-coder:7b" : model,
            messages = chat,
            stream = false,
            options = new { temperature = 0.5 }
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post, "http://127.0.0.1:11434/api/chat");
        request.Content = JsonContent(payload);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, token);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                "Ollama ist nicht erreichbar. Starte Ollama und prüfe, ob " +
                "http://127.0.0.1:11434 erreichbar ist.", ex);
        }

        using (response)
        {
            string raw = await response.Content.ReadAsStringAsync(token);
            EnsureSuccess("Ollama", response, raw);

            using JsonDocument doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var content))
                return content.GetString() ?? string.Empty;

            throw new InvalidOperationException(
                "Ollama hat keine Textantwort zurückgegeben.\n" + raw);
        }
    }

    private static StringContent JsonContent(object payload) =>
        new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

    private static void RequireKey(string? apiKey, string provider)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                $"Für {provider} ist kein API-Key gespeichert.");
    }

    private static void EnsureSuccess(
        string provider,
        HttpResponseMessage response,
        string raw)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"{provider} API: {(int)response.StatusCode} " +
                $"{response.ReasonPhrase}\n{raw}");
    }
}
