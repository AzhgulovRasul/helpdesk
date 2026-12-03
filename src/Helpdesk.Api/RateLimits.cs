using System.Threading.RateLimiting;
using Helpdesk.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Helpdesk.Api;

public static class RateLimits
{
    public const string Auth = "auth";
    public const string Classify = "classify";

    public static IServiceCollection AddRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var auth = config.GetValue("RateLimit:AuthPerMinute", 30);
        var classify = config.GetValue("RateLimit:ClassifyPerMinute", 20);
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (context, _) => await context.HttpContext.RequestServices
                .GetRequiredService<IProblemDetailsService>()
                .TryWriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Detail = "Слишком много запросов. Подождите минуту и попробуйте снова."
                    }
                });
            // shortcut: behind a hosting proxy the address may be the proxy's, so visitors share one bucket;
            // configure forwarded headers once the host's behaviour is checked on a real deployment.
            o.AddPolicy(Auth, http => PerMinute(http.Connection.RemoteIpAddress?.ToString() ?? "unknown", auth));
            o.AddPolicy(Classify, http => PerMinute(http.User.FindFirst(JwtService.Id)?.Value ?? "", classify));
        });
    }

    private static RateLimitPartition<string> PerMinute(string key, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(key,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
}
