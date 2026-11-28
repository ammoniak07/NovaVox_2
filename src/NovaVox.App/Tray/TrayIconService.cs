using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Hardcodet.Wpf.TaskbarNotification;
using NovaVox.Core;
using NovaVox.Core.Localization;

namespace NovaVox.App.Tray;

/// <summary>
/// Icône NOVAVOX dans la barre des tâches Windows — port de
/// _start_system_tray (app.py). Le menu "Profil de commandes" (soumenu
/// dynamique, cases radio sur le profil actif) sera branché une fois
/// l'état applicatif des profils disponible côté WPF (voir tâche #11) ;
/// pour l'instant seuls Afficher/Quitter sont câblés.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly MenuItem _showItem;
    private readonly MenuItem _quitItem;
    private string _lang;

    public TrayIconService(Action onShow, Action onQuit, string? lang = null)
    {
        _lang = lang ?? UiLocalization.DefaultLanguage;
        _icon = new TaskbarIcon { ToolTipText = "NovaVox" };

        var iconPath = Path.Combine(NovaVoxPaths.BaseDirectory, "icon.ico");
        if (File.Exists(iconPath))
        {
            _icon.Icon = new Icon(iconPath);
        }

        var menu = new ContextMenu();
        var itemTemplate = BuildOpaqueMenuItemTemplate();

        _showItem = new MenuItem { Header = UiLocalization.T(_lang, "tray.show"), FontWeight = FontWeights.Bold, Template = itemTemplate };
        _showItem.Click += (_, _) => onShow();
        menu.Items.Add(_showItem);

        menu.Items.Add(new Separator());

        _quitItem = new MenuItem { Header = UiLocalization.T(_lang, "tray.quit"), Template = itemTemplate };
        _quitItem.Click += (_, _) => onQuit();
        menu.Items.Add(_quitItem);

        _icon.ContextMenu = menu;
        _icon.TrayMouseDoubleClick += (_, _) => onShow();
    }

    /// <summary>Langue de l'interface, pour les deux entrées du menu (Afficher/Quitter) — appelé par App quand MainWindow change de langue (ApplyUiTranslations).</summary>
    public void SetLanguage(string? lang)
    {
        _lang = lang ?? UiLocalization.DefaultLanguage;
        _showItem.Header = UiLocalization.T(_lang, "tray.show");
        _quitItem.Header = UiLocalization.T(_lang, "tray.quit");
    }

    /// <summary>
    /// Un simple Foreground/Background en valeur locale (priorité maximale
    /// en WPF) n'a pas suffi à rendre ce menu lisible en conditions
    /// réelles : signe que le vrai coupable est probablement une opacité
    /// réduite appliquée par un déclencheur du thème ambiant (état
    /// "inactif"/désactivé du nouveau thème Fluent par défaut de .NET 8),
    /// propriété qu'aucun Foreground/Background ne peut contrer. Ce
    /// template dédié remplace entièrement le rendu de l'élément — plus
    /// aucun déclencheur du thème d'origine ne s'applique, donc plus rien
    /// ne peut discrètement réduire l'opacité du texte.
    /// </summary>
    private static ControlTemplate BuildOpaqueMenuItemTemplate()
    {
        const string xaml = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                              TargetType="MenuItem">
                <Border x:Name="Bg" Background="White" Padding="16,7">
                    <TextBlock Text="{TemplateBinding Header}" Foreground="Black" FontWeight="{TemplateBinding FontWeight}" />
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsHighlighted" Value="True">
                        <Setter TargetName="Bg" Property="Background" Value="#CCE4F7" />
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
            """;
        return (ControlTemplate)XamlReader.Parse(xaml);
    }

    public void Dispose() => _icon.Dispose();
}
