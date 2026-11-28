using System.ComponentModel;
using System.Runtime.CompilerServices;
using NovaVox.Core.GameLog;
using NovaVox.Core.Localization;

namespace NovaVox.App.ViewModels;

/// <summary>
/// Un schéma de fabrication reçu (Réglages > 📐 Schémas) — port de
/// AiConfig.SchemasReceived, enrichi (fabricant/type/description) via
/// SchemaDatabase quand ce nom y est reconnu. Les trois champs restent
/// null pour un nom inconnu de la base locale : la fiche n'affiche alors
/// que son nom, comme avant.
/// </summary>
public sealed class SchemaRowVm : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public required string Name { get; init; }

    /// <summary>Nom affiché : celui de la base quand le schéma a été reçu sous forme de clé brute ("@item_Name..."), sinon <see cref="Name"/> (nom enregistré, utilisé pour la suppression).</summary>
    public string DisplayName { get; init; } = "";
    public required string Category { get; init; }

    /// <summary>Partie du corps pour une armure ou un vêtement (Casque, Torse, Bras...), sinon null — voir SchemaCategories.SubcategoryOf.</summary>
    public string? Subcategory { get; init; }

    /// <summary>Texte du badge, traduit pour l'affichage : "Armor · Helmet", ou juste la catégorie — Category/Subcategory eux-mêmes restent la clé française stable (comparaison/filtre, voir RefreshSchemasSearchVisibility).</summary>
    public string CategoryLabel => Subcategory is null
        ? SchemaCategories.Translate(Category, Lang)
        : $"{SchemaCategories.Translate(Category, Lang)} · {SchemaCategories.Translate(Subcategory, Lang)}";
    public string? Subtitle { get; init; }
    public string? Stats { get; init; }
    public string? Description { get; init; }

    /// <summary>En-tête de la recette (« Recette (effet de la qualité du minerai, de 0 à 1000) : »).</summary>
    public string? RecipeHeader { get; init; }

    /// <summary>Recette, une ligne par ingrédient avec l'effet de sa qualité sur l'objet fabriqué, et en info-bulle le détail qualité par qualité — voir SchemaFrenchLabels.RecipeLines.</summary>
    public IReadOnlyList<SchemaRecipeLine> RecipeLines { get; init; } = Array.Empty<SchemaRecipeLine>();
    public string? ImagePath { get; init; }

    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);
    public bool HasStats => !string.IsNullOrEmpty(Stats);
    public bool HasDescription => !string.IsNullOrEmpty(Description);
    public bool HasRecipe => RecipeLines.Count > 0;
    public bool HasImage => ImagePath is not null;

    /// <summary>Correspond à la recherche du panneau Schémas — voir RefreshSchemasSearchVisibility, MainWindow.xaml.cs.</summary>
    private bool _isNew;
    public bool IsNew { get => _isNew; set { _isNew = value; Raise(); } }

    private bool _rowVisible = true;
    public bool RowVisible { get => _rowVisible; set { _rowVisible = value; Raise(); } }

    /// <summary>Langue de l'interface — DeleteLabel et NewTooltip (chrome UI) sont réactifs ; Subtitle/Stats/RecipeHeader/RecipeLines sont traduits via SchemaFrenchLabels/UiLocalization mais figés à la création (voir Create), comme Description (SchemaDatabase.Find) — une nouvelle fiche est recréée avec la bonne langue à chaque changement (voir RefreshSchema*/MainWindow.xaml.cs).</summary>
    private string _lang = UiLocalization.DefaultLanguage;
    public string Lang { get => _lang; set { _lang = value; Raise(nameof(DeleteLabel)); Raise(nameof(NewTooltip)); Raise(nameof(CategoryLabel)); } }
    public string DeleteLabel => UiLocalization.T(Lang, "schemas.row.deleteLabel");
    public string NewTooltip => UiLocalization.T(Lang, "schemas.row.newTooltip");

    /// <param name="language">Code langue de l'interface (ex. "fr") pour traduire la description — voir SchemaDatabase.Find. Null/anglais = description source.</param>
    public static SchemaRowVm Create(string name, string? language = null, bool isNew = false)
    {
        var info = SchemaDatabase.Find(name, language);
        return new SchemaRowVm
        {
            Lang = language ?? UiLocalization.DefaultLanguage,
            Name = name,
            DisplayName = name.StartsWith('@') && info is not null ? info.Name : name,
            IsNew = isNew,
            Category = SchemaCategories.Of(info?.Type),
            Subcategory = SchemaCategories.SubcategoryOf(info?.Type),
            Subtitle = BuildSubtitle(info, language),
            Stats = info?.Stats is { Count: > 0 } stats ? string.Join(" · ", stats.Select(s => SchemaFrenchLabels.Stat(s, language))) : null,
            Description = info?.Description,
            RecipeHeader = info is null ? null : info.QualityEffects is { Count: > 0 }
                ? UiLocalization.T(language ?? UiLocalization.DefaultLanguage, "schemas.row.recipeHeaderWithEffect")
                : UiLocalization.T(language ?? UiLocalization.DefaultLanguage, "schemas.row.recipeHeaderNoEffect"),
            RecipeLines = SchemaFrenchLabels.RecipeLines(info?.Ingredients, info?.QualityEffects, language) ?? Array.Empty<SchemaRecipeLine>(),
            ImagePath = info is null ? null : SchemaImages.FindPath(AppContext.BaseDirectory, info.Name),
        };
    }

    private static string? BuildSubtitle(SchemaInfo? info, string? language)
    {
        if (info is null) return null;
        var lang = language ?? UiLocalization.DefaultLanguage;
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(info.Manufacturer)) parts.Add(info.Manufacturer);
        if (!string.IsNullOrEmpty(info.ItemType)) parts.Add(SchemaFrenchLabels.ItemType(info.ItemType, language));
        else if (!string.IsNullOrEmpty(info.Type)) parts.Add(info.Type);
        if (info.DamageReductionPercent is { } reduction) parts.Add(string.Format(UiLocalization.T(lang, "schemas.row.damageResistance"), reduction));
        if (info.CapacityMicroScu is { } capacity) parts.Add(string.Format(UiLocalization.T(lang, "schemas.row.capacity"), (capacity / 1000.0).ToString("0.#", FrenchCulture)));
        if (info.Size is { } size) parts.Add(string.Format(UiLocalization.T(lang, "schemas.row.size"), size));
        if (!string.IsNullOrEmpty(info.Grade)) parts.Add(info.Grade == "Bespoke" ? UiLocalization.T(lang, "schemas.row.gradeCustom") : string.Format(UiLocalization.T(lang, "schemas.row.grade"), info.Grade));
        if (!string.IsNullOrEmpty(info.ComponentClass)) parts.Add(SchemaFrenchLabels.Class(info.ComponentClass, language));
        if (info.CraftTimeSeconds is { } seconds) parts.Add(FormatCraftTime(seconds, lang));
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static readonly System.Globalization.CultureInfo FrenchCulture = new("fr-FR");

    private static string FormatCraftTime(int seconds, string lang)
    {
        var minutes = seconds / 60;
        var rem = seconds % 60;
        return minutes > 0 ? string.Format(UiLocalization.T(lang, "schemas.row.craftTimeMinSec"), minutes, rem.ToString("D2")) : string.Format(UiLocalization.T(lang, "schemas.row.craftTimeSec"), rem);
    }
}
