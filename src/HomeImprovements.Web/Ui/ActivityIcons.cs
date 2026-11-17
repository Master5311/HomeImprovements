using MudBlazor;

namespace HomeImprovements.Web.Ui;

/// <summary>One icon an activity can have. <see cref="Key"/> is what is stored in the database.</summary>
public sealed record ActivityIcon(string Key, string Svg, string Label);

/// <summary>
/// The icons offered for activities (cleaning, kitchen, laundry, garden, pets, shopping, repairs, kids, car...).
/// The database stores only the short key, so an icon can be swapped here without touching the data.
/// </summary>
public static class ActivityIcons
{
    /// <summary>Shown for an activity without an icon, or whose stored key is no longer in the catalogue.</summary>
    public static readonly ActivityIcon Fallback = new("TaskAlt", Icons.Material.Filled.TaskAlt, "Obecná činnost");

    public static readonly IReadOnlyList<ActivityIcon> All =
    [
        Fallback,

        // cleaning
        new("CleaningServices", Icons.Material.Filled.CleaningServices, "Úklid"),
        new("Sanitizer", Icons.Material.Filled.Sanitizer, "Dezinfekce"),
        new("Window", Icons.Material.Filled.Window, "Okna"),
        new("Weekend", Icons.Material.Filled.Weekend, "Obývák"),
        new("Bed", Icons.Material.Filled.Bed, "Ustýlání"),

        // laundry
        new("LocalLaundryService", Icons.Material.Filled.LocalLaundryService, "Praní prádla"),
        new("Iron", Icons.Material.Filled.Iron, "Žehlení"),
        new("DryCleaning", Icons.Material.Filled.DryCleaning, "Čištění oděvů"),
        new("Checkroom", Icons.Material.Filled.Checkroom, "Úklid šatníku"),

        // bathroom
        new("Bathtub", Icons.Material.Filled.Bathtub, "Koupelna"),
        new("Shower", Icons.Material.Filled.Shower, "Sprcha"),
        new("Wc", Icons.Material.Filled.Wc, "Toaleta"),

        // kitchen
        new("Kitchen", Icons.Material.Filled.Kitchen, "Kuchyně"),
        new("SoupKitchen", Icons.Material.Filled.SoupKitchen, "Vaření"),
        new("BakeryDining", Icons.Material.Filled.BakeryDining, "Pečení"),
        new("LocalDining", Icons.Material.Filled.LocalDining, "Prostírání"),
        new("Soap", Icons.Material.Filled.Soap, "Mytí nádobí"),

        // waste and shopping
        new("DeleteOutline", Icons.Material.Filled.DeleteOutline, "Odpadky"),
        new("Recycling", Icons.Material.Filled.Recycling, "Třídění odpadu"),
        new("ShoppingCart", Icons.Material.Filled.ShoppingCart, "Nákup"),

        // pets, garden
        new("Pets", Icons.Material.Filled.Pets, "Zvířata"),
        new("Grass", Icons.Material.Filled.Grass, "Sekání trávy"),
        new("Yard", Icons.Material.Filled.Yard, "Zahrada"),
        new("LocalFlorist", Icons.Material.Filled.LocalFlorist, "Květiny"),
        new("WaterDrop", Icons.Material.Filled.WaterDrop, "Zalévání"),

        // repairs
        new("Hardware", Icons.Material.Filled.Hardware, "Opravy"),
        new("Handyman", Icons.Material.Filled.Handyman, "Kutění"),
        new("Plumbing", Icons.Material.Filled.Plumbing, "Instalace"),
        new("FormatPaint", Icons.Material.Filled.FormatPaint, "Malování"),

        // car, kids
        new("DirectionsCar", Icons.Material.Filled.DirectionsCar, "Auto"),
        new("LocalCarWash", Icons.Material.Filled.LocalCarWash, "Mytí auta"),
        new("ChildCare", Icons.Material.Filled.ChildCare, "Péče o děti"),
        new("MenuBook", Icons.Material.Filled.MenuBook, "Domácí úkoly"),
    ];

    private static readonly Dictionary<string, ActivityIcon> ByKey = All.ToDictionary(i => i.Key, StringComparer.Ordinal);

    public static bool IsKnown(string? key) => key is not null && ByKey.ContainsKey(key);

    /// <summary>The icon for a stored key. Never null: an empty or unknown key gives the fallback.</summary>
    public static ActivityIcon Get(string? key) => key is not null && ByKey.TryGetValue(key, out var icon) ? icon : Fallback;
}
