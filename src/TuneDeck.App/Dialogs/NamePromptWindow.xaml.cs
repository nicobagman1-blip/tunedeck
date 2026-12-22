using System.Windows;
using TuneDeck.Core.Devices;
using TuneDeck.Core.Transfers;

namespace TuneDeck.App.Dialogs;

/// <summary>Asks for a file or folder name; the OK button names the action, so pressing it confirms it.</summary>
public partial class NamePromptWindow : Window
{
    /// <summary>Creates the dialog.</summary>
    /// <param name="title">Window title.</param>
    /// <param name="prompt">What to enter.</param>
    /// <param name="action">Text of the OK button, such as "Rename".</param>
    /// <param name="initial">Name to start with.</param>
    public NamePromptWindow(string title, string prompt, string action, string initial)
    {
        InitializeComponent();
        Title = title;
        Prompt.Text = prompt;
        OkButton.Content = action;
        NameBox.Text = initial;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            int stem = System.IO.Path.GetFileNameWithoutExtension(initial).Length;
            NameBox.Select(0, stem > 0 ? stem : initial.Length);
        };
    }

    /// <summary>The name entered, once the dialog was confirmed.</summary>
    public string EnteredName => NameBox.Text.Trim();

    private void OnTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        bool valid = DevicePath.IsValidNewName(EnteredName);
        OkButton.IsEnabled = valid;
        Problem.Text = valid ? string.Empty : TransferRules.InvalidName;
        Problem.Visibility = valid || EnteredName.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
