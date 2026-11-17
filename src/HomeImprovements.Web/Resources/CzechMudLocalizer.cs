using System.Globalization;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace HomeImprovements.Web.Resources;

/// <summary>
/// Czech texts for MudBlazor's built-in component strings (pager, pickers, dialogs, validation...).
/// Keys come from MudBlazor's LanguageResource. A key that isn't listed falls back to English.
/// </summary>
public sealed class CzechMudLocalizer : MudLocalizer
{
    private static readonly Dictionary<string, string> Texts = new()
    {
        // Converters / validation
        ["Converter_ConversionError"] = "Chyba převodu: {0}",
        ["Converter_ConversionFailed"] = "Převod z {0} na {1} selhal: {2}",
        ["Converter_ConversionNotImplemented"] = "Převod na typ {0} není podporován",
        ["Converter_InvalidBoolean"] = "Neplatná logická hodnota",
        ["Converter_InvalidDateTime"] = "Neplatné datum a čas",
        ["Converter_InvalidGUID"] = "Neplatný identifikátor GUID",
        ["Converter_InvalidNumber"] = "Neplatné číslo",
        ["Converter_InvalidTimeSpan"] = "Neplatný časový interval",
        ["Converter_InvalidType"] = "Neplatná hodnota typu {0}",
        ["Converter_NotValueOf"] = "Není hodnotou {0}",
        ["Converter_UnableToConvert"] = "Nelze převést na {0} z typu {1}",
        ["MudFormComponent_Required"] = "Povinné pole",

        // General controls
        ["MudAlert_Close"] = "Zavřít",
        ["MudBreadcrumbs_Label"] = "Drobečková navigace",
        ["MudChip_Close"] = "Zavřít",
        ["MudDialog_Close"] = "Zavřít",
        ["MudSnackbar_Close"] = "Zavřít",
        ["MudInput_Clear"] = "Vymazat",
        ["MudInput_Decrement"] = "Snížit",
        ["MudInput_Increment"] = "Zvýšit",
        ["MudNavGroup_ToggleExpand"] = "Rozbalit/sbalit {0}",
        ["MudSelect_SelectAll"] = "Vybrat vše",
        ["MudRating_Label"] = "Hodnocení",
        ["MudRatingItem_Label"] = "Hodnocení {0}",
        ["MudRangeInput_Start"] = "Od",
        ["MudRangeInput_End"] = "Do",
        ["MudExitPrompt_Title"] = "Opustit stránku",
        ["MudExitPrompt_Text"] = "Opustit stránku? Provedené změny nemusí být uloženy.",
        ["MudExitPrompt_Exit"] = "OK",
        ["MudExitPrompt_Cancel"] = "Zrušit",

        // Date / time pickers
        ["MudBaseDatePicker_Open"] = "Otevřít",
        ["MudBaseDatePicker_NextMonth"] = "Další měsíc {0}",
        ["MudBaseDatePicker_PrevMonth"] = "Předchozí měsíc {0}",
        ["MudBaseDatePicker_NextYear"] = "Další rok {0}",
        ["MudBaseDatePicker_PrevYear"] = "Předchozí rok {0}",
        ["MudDateRangePicker_Start"] = "Datum od",
        ["MudDateRangePicker_End"] = "Datum do",
        ["MudTimePicker_Open"] = "Otevřít",

        // Table + pager
        ["MudTable_Loading"] = "Načítám…",
        ["MudTable_SelectAllRows"] = "Vybrat všechny řádky",
        ["MudTable_SelectRow"] = "Vybrat řádek",
        ["MudTable_SelectGroup"] = "Vybrat skupinu",
        ["MudTable_EditRow"] = "Upravit řádek",
        ["MudTable_CommitRow"] = "Uložit úpravy",
        ["MudTable_CancelEditRow"] = "Zrušit úpravy",
        ["MudTable_ExpandGroup"] = "Rozbalit skupinu",
        ["MudTable_CollapseGroup"] = "Sbalit skupinu",
        ["MudTablePager_FirstPage"] = "První stránka",
        ["MudTablePager_PreviousPage"] = "Předchozí stránka",
        ["MudTablePager_NextPage"] = "Další stránka",
        ["MudTablePager_LastPage"] = "Poslední stránka",

        // Data grid + pager
        ["MudDataGrid_Loading"] = "Načítám…",
        ["MudDataGrid_Apply"] = "Použít",
        ["MudDataGrid_Cancel"] = "Zrušit",
        ["MudDataGrid_Clear"] = "Vymazat",
        ["MudDataGrid_Save"] = "Uložit",
        ["MudDataGrid_Filter"] = "Filtr",
        ["MudDataGrid_AddFilter"] = "Přidat filtr",
        ["MudDataGrid_ClearFilter"] = "Zrušit filtr",
        ["MudDataGrid_RemoveFilter"] = "Odebrat filtr",
        ["MudDataGrid_OpenFilters"] = "Otevřít filtry",
        ["MudDataGrid_FilterValue"] = "Hodnota filtru",
        ["MudDataGrid_Column"] = "Sloupec",
        ["MudDataGrid_Columns"] = "Sloupce",
        ["MudDataGrid_Operator"] = "Operátor",
        ["MudDataGrid_Value"] = "Hodnota",
        ["MudDataGrid_Sort"] = "Seřadit",
        ["MudDataGrid_Unsort"] = "Zrušit řazení",
        ["MudDataGrid_Hide"] = "Skrýt",
        ["MudDataGrid_HideAll"] = "Skrýt vše",
        ["MudDataGrid_ShowAll"] = "Zobrazit vše",
        ["MudDataGrid_Contains"] = "obsahuje",
        ["MudDataGrid_NotContains"] = "neobsahuje",
        ["MudDataGrid_Equals"] = "rovná se",
        ["MudDataGrid_NotEquals"] = "nerovná se",
        ["MudDataGrid_StartsWith"] = "začíná na",
        ["MudDataGrid_EndsWith"] = "končí na",
        ["MudDataGrid_IsEmpty"] = "je prázdné",
        ["MudDataGrid_IsNotEmpty"] = "není prázdné",
        ["MudDataGrid_Is"] = "je",
        ["MudDataGrid_IsNot"] = "není",
        ["MudDataGrid_IsAfter"] = "je po",
        ["MudDataGrid_IsBefore"] = "je před",
        ["MudDataGrid_IsOnOrAfter"] = "je v nebo po",
        ["MudDataGrid_IsOnOrBefore"] = "je v nebo před",
        ["MudDataGrid_IsAnyOf"] = "je jedno z",
        ["MudDataGrid_True"] = "ano",
        ["MudDataGrid_False"] = "ne",
        ["MudDataGridPager_AllItems"] = "Vše",
        ["MudDataGridPager_FirstPage"] = "První stránka",
        ["MudDataGridPager_PreviousPage"] = "Předchozí stránka",
        ["MudDataGridPager_NextPage"] = "Další stránka",
        ["MudDataGridPager_LastPage"] = "Poslední stránka",
        ["MudDataGridPager_InfoFormat"] = "{0}–{1} z {2}",
        ["MudDataGridPager_RowsPerPage"] = "Řádků na stránku:",

        // Pagination
        ["MudPagination_FirstPage"] = "První stránka",
        ["MudPagination_PreviousPage"] = "Předchozí stránka",
        ["MudPagination_NextPage"] = "Další stránka",
        ["MudPagination_LastPage"] = "Poslední stránka",
        ["MudPagination_CurrentPage"] = "Aktuální stránka {0}",
        ["MudPagination_PageIndex"] = "Stránka {0}",

        // Tabs, stepper, misc
        ["MudTabs_AddTab"] = "Přidat záložku",
        ["MudTabs_CloseTab"] = "Zavřít záložku",
        ["MudTabs_ScrollLeft"] = "Posunout záložky doleva",
        ["MudTabs_ScrollRight"] = "Posunout záložky doprava",
        ["MudTabs_ScrollUp"] = "Posunout záložky nahoru",
        ["MudTabs_ScrollDown"] = "Posunout záložky dolů",
        ["MudStepper_Next"] = "Další",
        ["MudStepper_Previous"] = "Zpět",
        ["MudStepper_Complete"] = "Dokončit",
        ["MudStepper_Reset"] = "Začít znovu",
        ["MudStepper_Skip"] = "Přeskočit",
        ["MudTreeView_ExpandItem"] = "Rozbalit",
        ["MudTreeView_CollapseItem"] = "Sbalit",
        ["MudFileUpload_Button"] = "Vybrat soubory",
        ["MudFileUpload_DragAndDrop"] = "Přetáhněte soubory sem nebo klikněte pro výběr",
        ["MudFileUpload_FileSizeError"] = "Soubor „{0}“ překračuje maximální povolenou velikost {1} bajtů.",
        ["MudFileUpload_MaximumFileCountExceeded"] = "Vybráno {0} souborů, maximum je {1}",
    };

    public override LocalizedString this[string key] =>
        Texts.TryGetValue(key, out var value)
            ? new LocalizedString(key, value)
            : new LocalizedString(key, key, resourceNotFound: true);

    public override LocalizedString this[string key, params object[] arguments] =>
        Texts.TryGetValue(key, out var value)
            ? new LocalizedString(key, string.Format(CultureInfo.CurrentCulture, value, arguments))
            : new LocalizedString(key, key, resourceNotFound: true);
}
