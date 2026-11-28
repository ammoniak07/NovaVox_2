using System.ComponentModel;
using System.Runtime.CompilerServices;
using NovaVox.Core.Localization;

namespace NovaVox.App.ViewModels;

/// <summary>Une ligne de l'éditeur de gabarits Game.log (Réglages > 🛰 Game.log > Entrées) — port de GAME_LOG_PHRASE_META (app.py).</summary>
public sealed class GameLogPhraseRowVm : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private string _lang = UiLocalization.DefaultLanguage;
    public string Lang { get => _lang; set { _lang = value; Raise(nameof(SaveLabel)); Raise(nameof(UnsavedLabel)); } }
    public string SaveLabel => UiLocalization.T(Lang, "gamelog.row.saveLabel");
    public string UnsavedLabel => UiLocalization.T(Lang, "gamelog.row.unsavedLabel");

    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string PlaceholderHint { get; init; }

    private string _text = "";
    public string Text { get => _text; set { _text = value; Raise(); } }

    /// <summary>Modifié depuis le dernier "Enregistrer" — cadre rouge tant que vrai, voir MainWindow.xaml.</summary>
    private bool _isDirty;
    public bool IsDirty { get => _isDirty; set { _isDirty = value; Raise(); } }

    /// <summary>Correspond à la recherche du Game.log (Label/Text) — voir RefreshGameLogSearchVisibility, MainWindow.xaml.cs.</summary>
    private bool _rowVisible = true;
    public bool RowVisible { get => _rowVisible; set { _rowVisible = value; Raise(); } }
}
