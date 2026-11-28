using System.Windows;
using NovaVox.Core.Localization;

namespace NovaVox.App;

/// <summary>Petite boîte de dialogue "saisir un texte" (nom de profil...), WPF n'en fournit pas nativement.</summary>
public partial class InputDialog : Window
{
    public string InputText { get; private set; } = "";

    public InputDialog(string prompt, string initialValue = "", string? lang = null)
    {
        InitializeComponent();
        PromptText.Text = prompt;
        InputBox.Text = initialValue;
        InputBox.SelectAll();
        CancelButton.Content = UiLocalization.T(lang, "kb.cancel");
        OkButton.Content = UiLocalization.T(lang, "inputdialog.ok");
        Loaded += (_, _) => InputBox.Focus();
    }

    public static string? Show(Window owner, string prompt, string initialValue = "", string? lang = null)
    {
        var dialog = new InputDialog(prompt, initialValue, lang) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.InputText : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        InputText = InputBox.Text.Trim();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
