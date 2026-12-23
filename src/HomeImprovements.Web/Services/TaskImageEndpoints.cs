using System.Security.Claims;
using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>
/// Serves the picture of a one-off task: <c>ukoly/{id}/obrazek</c> shows it, <c>?stahnout=true</c> downloads it.
/// Only the member the task is for, its author and admins get it (the fallback policy already requires signing in);
/// everybody else gets 404.
/// </summary>
public static class TaskImageEndpoints
{
    /// <summary>Address of the picture. The picture id makes the address change when the picture does, so it can be cached.</summary>
    public static string ViewUrl(int taskId, int imageId) => $"ukoly/{taskId}/obrazek?v={imageId}";

    public static string DownloadUrl(int taskId, int imageId) => $"{ViewUrl(taskId, imageId)}&stahnout=true";

    public static IEndpointRouteBuilder MapTaskImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("ukoly/{id:int}/obrazek", async (
            int id,
            bool? stahnout,
            HttpContext http,
            IDbContextFactory<ApplicationDbContext> dbFactory,
            TimeProvider time,
            OverviewNotifier notifier,
            CancellationToken ct) =>
        {
            // A plain request has no Blazor authentication state: the signed-in user comes from the cookie here,
            // and AdminGuard still checks with the database that they are active.
            var tasks = new OneOffTaskService(dbFactory, new AdminGuard(new PrincipalCurrentUser(http.User)), time, notifier);

            TaskImageFile? image;
            try
            {
                image = await tasks.GetImageAsync(id, ct);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.NotFound();
            }

            if (image is null)
            {
                return Results.NotFound();
            }

            // Private: the picture belongs to the family, shared caches must not keep it.
            http.Response.Headers.CacheControl = "private, max-age=604800";
            return Results.File(image.Data, image.ContentType, fileDownloadName: stahnout == true ? image.FileName : null);
        });

        return endpoints;
    }

    /// <summary>The user of the current HTTP request, for services used outside a Blazor circuit.</summary>
    private sealed class PrincipalCurrentUser(ClaimsPrincipal principal) : ICurrentUserService
    {
        public Task<CurrentUser?> GetAsync() => Task.FromResult(CurrentUser.FromPrincipal(principal));

        public async Task<CurrentUser> GetRequiredAsync() =>
            await GetAsync() ?? throw new UnauthorizedAccessException("Uživatel není přihlášen.");
    }
}
