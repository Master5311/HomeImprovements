namespace HomeImprovements.Web.Services;

/// <summary>
/// Tells the open overview pages that something they show has changed (an entry was recorded, the limit or a member changed),
/// so they reload by themselves. All circuits run in this one process, so a plain event is enough.
/// </summary>
public sealed class OverviewNotifier(ILogger<OverviewNotifier> logger)
{
    public event Action? Changed;

    /// <summary>Calls every subscriber. A subscriber that fails (for example a page that was just closed) never affects the caller.</summary>
    public void NotifyChanged()
    {
        var handlers = Changed;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Action>())
        {
            try
            {
                handler();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "An overview page could not be told about a change.");
            }
        }
    }
}
