using MudBlazor;

namespace HomeImprovements.Web.Components.Shared;

public static class DialogServiceExtensions
{
    /// <summary>Shows a Czech confirmation dialog. Returns true only when the user confirms.</summary>
    /// <param name="danger">Red button and warning icon, for deleting or deactivating.</param>
    public static async Task<bool> ConfirmAsync(
        this IDialogService dialogs,
        string title,
        string text,
        string confirmText = "Ano",
        bool danger = false)
    {
        var parameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Title, title },
            { x => x.ContentText, text },
            { x => x.ConfirmText, confirmText },
            { x => x.Color, danger ? Color.Error : Color.Primary },
            { x => x.Icon, danger ? Icons.Material.Filled.WarningAmber : Icons.Material.Filled.HelpOutline },
        };

        var options = new DialogOptions
        {
            CloseButton = false,
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true,
        };

        var dialog = await dialogs.ShowAsync<ConfirmDialog>(title, parameters, options);
        var result = await dialog.Result;
        return result is { Canceled: false };
    }
}
