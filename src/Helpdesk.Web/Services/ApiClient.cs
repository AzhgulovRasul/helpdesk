using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Helpdesk.Shared;
using MudBlazor;

namespace Helpdesk.Web.Services;

public class ApiException(string message) : Exception(message);

public class ApiClient(HttpClient http)
{
    private const string Unreachable =
        "Сервер недоступен. Бесплатный хостинг засыпает: первый запрос может идти до минуты, попробуйте ещё раз.";

    public Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url);
    public Task<T> PostAsync<T>(string url, object body) => SendAsync<T>(HttpMethod.Post, url, body);
    public Task<T> PatchAsync<T>(string url, object body) => SendAsync<T>(HttpMethod.Patch, url, body);

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: Json.Options);
            using var response = await http.SendAsync(request);
            if (!response.IsSuccessStatusCode) throw new ApiException(await DescribeAsync(response));
            return (await response.Content.ReadFromJsonAsync<T>(Json.Options))!;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new ApiException(Unreachable);
        }
    }

    private static async Task<string> DescribeAsync(HttpResponseMessage response)
    {
        var fallback = $"Ошибка {(int)response.StatusCode}";
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (problem.TryGetProperty("errors", out var errors))
                return string.Join(" ", errors.EnumerateObject().SelectMany(p => p.Value.EnumerateArray()).Select(v => v.GetString()));
            if (problem.TryGetProperty("detail", out var detail)) return detail.GetString() ?? fallback;
            // A 401 without an explanation comes from the token check, after renewing it has failed.
            if (response.StatusCode == HttpStatusCode.Unauthorized) return "Сессия закончилась. Войдите снова.";
            return problem.TryGetProperty("title", out var title) ? title.GetString() ?? fallback : fallback;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return fallback;
        }
    }
}

public static class SnackbarExtensions
{
    /// <summary>Runs an API call and shows its error to the user. False when it failed.</summary>
    public static async Task<bool> TryAsync(this ISnackbar snackbar, Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (ApiException e)
        {
            snackbar.Add(e.Message, Severity.Error);
            return false;
        }
    }
}
