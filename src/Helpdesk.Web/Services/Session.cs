using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Helpdesk.Core;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Helpdesk.Web.Services;

/// <summary>Keeps the tokens in localStorage, renews the short-lived access token and turns its payload into the
/// Blazor user. The claims only drive what the UI shows; the API checks every request itself.</summary>
/// <param name="http">A client without <see cref="AuthHandler"/>, which itself depends on this class.</param>
public class Session(IJSRuntime js, HttpClient http) : AuthenticationStateProvider
{
    private const string Key = "helpdesk.auth";
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private readonly SemaphoreSlim _refreshing = new(1, 1);

    // RenewAt is counted on this machine's clock, so a wrong clock changes nothing.
    private sealed record Tokens(string Token, string RefreshToken, DateTimeOffset RenewAt);

    public async Task<string?> GetTokenAsync()
    {
        var tokens = await ReadAsync();
        if (tokens is null)
        {
            NotifyAuthenticationStateChanged(Task.FromResult(Anonymous)); // Signed out, perhaps in another tab.
            return null;
        }
        return tokens.RenewAt > DateTimeOffset.UtcNow ? tokens.Token : await RefreshAsync(tokens.Token);
    }

    // No refresh here: the first page must not wait for a sleeping server.
    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var tokens = await ReadAsync();
        return tokens is null ? Anonymous : State(tokens.Token);
    }

    public async Task SignInAsync(AuthResponse auth)
    {
        var tokens = new Tokens(auth.Token, auth.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(auth.ExpiresIn - 30));
        await js.InvokeVoidAsync("localStorage.setItem", Key, JsonSerializer.Serialize(tokens));
        NotifyAuthenticationStateChanged(Task.FromResult(State(auth.Token)));
    }

    public async Task LogoutAsync()
    {
        var tokens = await ReadAsync();
        await SignOutAsync();
        if (tokens is not null) _ = RevokeAsync(tokens.RefreshToken); // The user does not wait for the server.
    }

    /// <summary>Replaces an access token that is old or was rejected. Returns the token to use now,
    /// null when this user's session is over.</summary>
    public async Task<string?> RefreshAsync(string staleToken)
    {
        await _refreshing.WaitAsync();
        try
        {
            var tokens = await ReadAsync();
            if (tokens is null)
            {
                await SignOutAsync();
                return null;
            }
            if (tokens.Token != staleToken) return ForSameUser(staleToken, tokens.Token); // Already replaced.

            using var response = await http.PostAsJsonAsync("api/auth/refresh",
                new RefreshRequest { RefreshToken = tokens.RefreshToken });
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // shortcut: another tab may have just used this refresh token and not saved the new pair yet;
                // a fixed wait is enough here, use the Web Locks API if tabs still sign each other out.
                await Task.Delay(TimeSpan.FromSeconds(2));
                var latest = await ReadAsync();
                if (latest is not null && latest.RefreshToken != tokens.RefreshToken) return ForSameUser(staleToken, latest.Token);
                await SignOutAsync();
                return null;
            }
            if (!response.IsSuccessStatusCode) return staleToken;

            var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json.Options))!;
            var current = await ReadAsync();
            if (current?.RefreshToken != tokens.RefreshToken) // Signed out or in again while the request was on its way.
            {
                _ = RevokeAsync(auth.RefreshToken);
                return current is null ? null : ForSameUser(staleToken, current.Token);
            }
            await SignInAsync(auth);
            return auth.Token;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return staleToken; // A sleeping or unreachable server must not sign anyone out.
        }
        finally
        {
            _refreshing.Release();
        }
    }

    // Tabs share the storage: a request made for one user must never be repeated as another.
    private string? ForSameUser(string staleToken, string token)
    {
        var state = State(token);
        if (state.User.Id() == State(staleToken).User.Id()) return token;
        NotifyAuthenticationStateChanged(Task.FromResult(state));
        return null;
    }

    private async Task SignOutAsync()
    {
        await js.InvokeVoidAsync("localStorage.removeItem", Key);
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    private async Task RevokeAsync(string refreshToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/logout", new RefreshRequest { RefreshToken = refreshToken });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Console.WriteLine($"The session is closed here but not revoked on the server: {e.Message}");
        }
    }

    private async Task<Tokens?> ReadAsync()
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", Key);
        if (json is null) return null;
        try
        {
            return JsonSerializer.Deserialize<Tokens>(json) is { Token: not null, RefreshToken: not null } tokens ? tokens : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AuthenticationState State(string token)
    {
        try
        {
            var payload = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
            var claims = json.RootElement.EnumerateObject().Select(p => new Claim(p.Name, p.Value.ToString())).ToList();
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt", "name", "role")));
        }
        catch (Exception e) when (e is FormatException or JsonException or IndexOutOfRangeException or InvalidOperationException)
        {
            return Anonymous;
        }
    }
}

public static class UserExtensions
{
    public static int Id(this ClaimsPrincipal user) => int.TryParse(user.FindFirst("sub")?.Value, out var id) ? id : 0;
    public static bool IsStaff(this ClaimsPrincipal user) => user.IsInRole(nameof(Role.Agent)) || user.IsInRole(nameof(Role.Admin));
}
