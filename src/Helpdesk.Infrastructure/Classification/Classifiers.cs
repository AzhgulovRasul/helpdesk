using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Helpdesk.Core;
using Microsoft.Extensions.Logging;
using Result = Helpdesk.Shared.Classification;

namespace Helpdesk.Infrastructure.Classification;

public interface ITicketClassifier
{
    Task<Result> ClassifyAsync(string title, string description, CancellationToken ct = default);
}

public class KeywordTicketClassifier : ITicketClassifier
{
    private static readonly (Category Category, string[] Words)[] Rules =
    [
        (Category.Access, ["пароль", "доступ", "логин", "учётн", "учетн", "password", "login"]),
        (Category.Network, ["wi-fi", "wifi", "интернет", "сеть", "сети", "vpn", "network"]),
        (Category.Hardware, ["принтер", "монитор", "ноутбук", "клавиатур", "мышь", "компьютер", "printer"]),
        (Category.Software, ["программ", "установ", "обновл", "office", "1с", "windows", "ошибк"]),
    ];

    private static readonly string[] Urgent = ["срочно", "авария", "urgent"];

    public Task<Result> ClassifyAsync(string title, string description, CancellationToken ct = default)
    {
        // The title is the stronger signal: "Установить Office" on a new laptop is a software ticket.
        var category = Match(title) ?? Match(description) ?? Category.Other;
        var text = $"{title} {description}".ToLowerInvariant();
        var priority = Urgent.Any(text.Contains) ? Priority.High : Priority.Medium;
        return Task.FromResult(new Result(category, priority, ByAi: false));
    }

    private static Category? Match(string text)
    {
        var lower = text.ToLowerInvariant();
        foreach (var (category, words) in Rules)
            if (words.Any(lower.Contains)) return category;
        return null;
    }
}

public class LlmOptions
{
    /// <summary>OpenAI-compatible base URL ending in /v1.</summary>
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public double TimeoutSeconds { get; set; } = 3;

    public bool Enabled => BaseUrl != "" && ApiKey != "" && Model != "";
}

public class LlmTicketClassifier(
    HttpClient http, LlmOptions options, KeywordTicketClassifier fallback,
    ILogger<LlmTicketClassifier> logger) : ITicketClassifier
{
    public async Task<Result> ClassifyAsync(string title, string description, CancellationToken ct = default)
    {
        if (!options.Enabled) return await fallback.ClassifyAsync(title, description, ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));

            using var request = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.TrimEnd('/') + "/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            request.Content = JsonContent.Create(new
            {
                model = options.Model,
                temperature = 0,
                messages = new object[]
                {
                    new { role = "system", content =
                        "Classify an IT support ticket. Reply with JSON only: {\"category\":\"...\",\"priority\":\"...\"}. " +
                        $"category: {string.Join(", ", Enum.GetNames<Category>())}. " +
                        $"priority: {string.Join(", ", Enum.GetNames<Priority>())}." },
                    new { role = "user", content = $"{title}\n\n{description}" }
                }
            });

            using var response = await http.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
            var content = body.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()!;
            if (Parse(content) is { } result) return result;
            logger.LogWarning("LLM returned an unusable classification, using keywords");
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Any provider failure must never block ticket creation.
            logger.LogWarning(e, "LLM classification failed, using keywords");
        }
        return await fallback.ClassifyAsync(title, description, ct);
    }

    /// <summary>Accepts only names that exist in the enums, so an invented category never reaches the database.</summary>
    private static Result? Parse(string content)
    {
        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        if (start < 0 || end < start) return null;
        using var json = JsonDocument.Parse(content[start..(end + 1)]);
        return TryName<Category>(json.RootElement, "category", out var category) &&
               TryName<Priority>(json.RootElement, "priority", out var priority)
            ? new Result(category, priority, ByAi: true)
            : null;
    }

    private static bool TryName<T>(JsonElement root, string property, out T value) where T : struct, Enum
    {
        value = default;
        if (!root.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.String) return false;
        var name = Enum.GetNames<T>().FirstOrDefault(n => n.Equals(element.GetString(), StringComparison.OrdinalIgnoreCase));
        if (name is null) return false;
        value = Enum.Parse<T>(name);
        return true;
    }
}
