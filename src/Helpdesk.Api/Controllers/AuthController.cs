using Helpdesk.Infrastructure.Services;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Helpdesk.Api.Controllers;

[Route("api/auth")]
public class AuthController(AuthService auth) : ApiControllerBase
{
    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.Auth)]
    public Task<AuthResponse> Register(RegisterRequest request) => auth.RegisterAsync(request);

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Auth)]
    public Task<AuthResponse> Login(LoginRequest request) => auth.LoginAsync(request);

    // Not rate limited: the token is 256 random bits, and a shared limit would sign people out.
    [HttpPost("refresh")]
    public Task<AuthResponse> Refresh(RefreshRequest request) => auth.RefreshAsync(request.RefreshToken);

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshRequest request)
    {
        await auth.LogoutAsync(request.RefreshToken);
        return NoContent();
    }
}
