using System.Windows;
using TuneDeck.App.ViewModels;

namespace TuneDeck.App.Dialogs;

/// <summary>Picks a folder within one tab, as the target of a move.</summary>
public partial class FolderPickerWindow : Window
{
    /// <summary>Creates the dialog.</summary>
    /// <param name="title">Window title.</param>
    /// <param name="prompt">What to pick.</param>
    /// <param name="action">Text of the OK button, such as "Move here".</param>
    /// <param name="root">The tab's folder; it and every folder below it can be picked.</param>
    public FolderPickerWindow(string title, string prompt, string action, NodeViewModel root)
    {
        InitializeComponent();
        Title = title;
        Prompt.Text = prompt;
        OkButton.Content = action;
        Folders.ItemsSource = new[] { root };
    }

    /// <summary>The folder picked, once the dialog was confirmed.</summary>
    public string? PickedFolder { get; private set; }

    private void OnSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        PickedFolder = (e.NewValue as NodeViewModel)?.Path;
        OkButton.IsEnabled = PickedFolder is not null;
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
