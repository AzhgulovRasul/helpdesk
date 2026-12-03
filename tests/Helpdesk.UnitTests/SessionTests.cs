using System.Net;
using System.Net.Http.Json;
using System.Text;
using Helpdesk.Core;
using Helpdesk.Shared;
using Helpdesk.Web.Services;
using Microsoft.JSInterop;

namespace Helpdesk.UnitTests;

public class SessionTests
{
    private static readonly Uri Api = new("http://api.test/");

    [Fact]
    public async Task An_old_access_token_is_renewed_once_however_many_callers_ask()
    {
        var server = new Server(_ => Pair("new"));
        var session = await SignedInAsync(new Browser(), server, expiresIn: 0);

        var tokens = await Task.WhenAll(session.GetTokenAsync(), session.GetTokenAsync(), session.GetTokenAsync());

        Assert.All(tokens, t => Assert.Equal("new", t));
        Assert.Equal(["/api/auth/refresh"], server.Paths);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, null)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "old")]
    public async Task Only_a_refused_refresh_token_ends_the_session(HttpStatusCode answer, string? expected)
    {
        var session = await SignedInAsync(new Browser(), new Server(_ => new HttpResponseMessage(answer)), expiresIn: 0);

        Assert.Equal(expected, await session.GetTokenAsync());
    }

    [Fact]
    public async Task A_refresh_lost_to_another_tab_keeps_the_new_pair()
    {
        var browser = new Browser();
        var otherTab = new Session(browser, new HttpClient(new Server(_ => Pair("unused"))) { BaseAddress = Api });
        var session = await SignedInAsync(browser, new Server(_ =>
        {
            otherTab.SignInAsync(Auth("from-other-tab", 900)).GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }), expiresIn: 0);

        Assert.Equal("from-other-tab", await session.GetTokenAsync());
    }

    [Fact]
    public async Task A_rejected_request_is_repeated_with_a_new_token()
    {
        var server = new Server(request => request.RequestUri!.AbsolutePath == "/api/auth/refresh" ? Pair("new")
            : new HttpResponseMessage(request.Headers.Authorization?.Parameter == "new" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized));
        var session = await SignedInAsync(new Browser(), server, expiresIn: 900);
        var client = new HttpClient(new AuthHandler(session, Api) { InnerHandler = server }) { BaseAddress = Api };

        var response = await client.GetAsync("api/tickets");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["/api/tickets", "/api/auth/refresh", "/api/tickets"], server.Paths);
    }

    [Fact]
    public async Task Logout_forgets_the_tokens_and_revokes_them()
    {
        var server = new Server(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var session = await SignedInAsync(new Browser(), server, expiresIn: 900);

        await session.LogoutAsync();

        Assert.Null(await session.GetTokenAsync());
        Assert.Equal(["/api/auth/logout"], server.Paths);
    }

    [Fact]
    public async Task A_refresh_that_returns_after_another_sign_in_does_not_overwrite_it()
    {
        var browser = new Browser();
        var otherTab = new Session(browser, new HttpClient(new Server(_ => Pair("unused"))) { BaseAddress = Api });
        var server = new Server(request =>
        {
            if (request.RequestUri!.AbsolutePath != "/api/auth/refresh") return new HttpResponseMessage(HttpStatusCode.NoContent);
            otherTab.SignInAsync(Auth(Jwt(2), 900)).GetAwaiter().GetResult();
            return Pair(Jwt(1, "renewed"));
        });
        var session = new Session(browser, new HttpClient(server) { BaseAddress = Api });
        await session.SignInAsync(Auth(Jwt(1), 0));

        Assert.Null(await session.GetTokenAsync());
        Assert.Equal(Jwt(2), await otherTab.GetTokenAsync());
        Assert.Equal(["/api/auth/refresh", "/api/auth/logout"], server.Paths);
    }

    [Fact]
    public async Task A_rejected_request_is_never_repeated_as_another_user()
    {
        var browser = new Browser();
        var otherTab = new Session(browser, new HttpClient(new Server(_ => Pair("unused"))) { BaseAddress = Api });
        var server = new Server(_ =>
        {
            otherTab.SignInAsync(Auth(Jwt(2), 900)).GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });
        var session = new Session(browser, new HttpClient(server) { BaseAddress = Api });
        await session.SignInAsync(Auth(Jwt(1), 900));
        var client = new HttpClient(new AuthHandler(session, Api) { InnerHandler = server }) { BaseAddress = Api };

        var response = await client.PostAsync("api/tickets", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(["/api/tickets"], server.Paths);
    }

    /// <summary>Only the payload matters to the browser side.</summary>
    private static string Jwt(int userId, string signature = "s") =>
        $"h.{Convert.ToBase64String(Encoding.UTF8.GetBytes($$"""{"sub":"{{userId}}"}""")).TrimEnd('=')}.{signature}";

    private static AuthResponse Auth(string token, int expiresIn) =>
        new(token, new UserDto(1, "a@test.kz", "A", "", Role.Employee), "refresh-" + token, expiresIn);

    private static HttpResponseMessage Pair(string token) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(Auth(token, 900), options: Json.Options) };

    private static async Task<Session> SignedInAsync(Browser browser, Server server, int expiresIn)
    {
        var session = new Session(browser, new HttpClient(server) { BaseAddress = Api });
        await session.SignInAsync(Auth("old", expiresIn));
        return session;
    }

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            await Task.Yield();
            return answer(request);
        }
    }

    /// <summary>localStorage, shared by every tab of one browser.</summary>
    private sealed class Browser : IJSRuntime
    {
        private readonly Dictionary<string, string> _storage = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            var key = (string)args![0]!;
            if (identifier == "localStorage.setItem") _storage[key] = (string)args[1]!;
            if (identifier == "localStorage.removeItem") _storage.Remove(key);
            var value = identifier == "localStorage.getItem" ? _storage.GetValueOrDefault(key) : null;
            return ValueTask.FromResult((TValue)(object)value!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken ct, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }
}
