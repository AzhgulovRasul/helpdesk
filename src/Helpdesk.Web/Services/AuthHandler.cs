using System.Net;
using System.Net.Http.Headers;

namespace Helpdesk.Web.Services;

public class AuthHandler(Session session, Uri apiAddress) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // The token goes to our API only, and signing in needs none.
        if (!apiAddress.IsBaseOf(request.RequestUri!) || request.RequestUri!.AbsolutePath.Contains("/api/auth/"))
            return await base.SendAsync(request, ct);

        var token = await session.GetTokenAsync();
        var response = await SendWithAsync(token);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

        // The server refused the token: renew it and repeat the request once.
        var renewed = await session.RefreshAsync(token ?? "");
        if (renewed is null || renewed == token) return response;
        response.Dispose();
        return await SendWithAsync(renewed);

        Task<HttpResponseMessage> SendWithAsync(string? bearer)
        {
            request.Headers.Authorization = bearer is null ? null : new AuthenticationHeaderValue("Bearer", bearer);
            return base.SendAsync(request, ct);
        }
    }
}
