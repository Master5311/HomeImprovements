using System.Threading.RateLimiting;

namespace HomeImprovements.Web.Security;

/// <summary>
/// Slows down password guessing on top of the account lockout: sign-in attempts are limited per client address.
/// Other requests are not limited.
/// </summary>
public static class LoginRateLimiting
{
    public const int AttemptsPerWindow = 20;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddLoginRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!HttpMethods.IsPost(context.Request.Method)
                    || !context.Request.Path.StartsWithSegments("/Account/Login", StringComparison.OrdinalIgnoreCase))
                {
                    return RateLimitPartition.GetNoLimiter("other");
                }

                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = AttemptsPerWindow,
                        Window = Window,
                        QueueLimit = 0,
                    });
            });
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await context.HttpContext.Response.WriteAsync("Příliš mnoho pokusů o přihlášení. Zkuste to za minutu.", ct);
            };
        });
}
