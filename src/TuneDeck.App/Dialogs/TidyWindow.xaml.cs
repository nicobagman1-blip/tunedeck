using System.Windows;
using TuneDeck.App.ViewModels;
using TuneDeck.Core;
using TuneDeck.Core.Arrange;
using TuneDeck.Core.Trash;

namespace TuneDeck.App.Dialogs;

/// <summary>
/// "Tidy up" (Q9): reads the songs' tags, then previews every change with a tick box. Apply asks once more and
/// closes with the ticked changes; the window itself never writes to the player.
/// </summary>
public partial class TidyWindow : Window
{
    private readonly TidyViewModel _viewModel;

    /// <summary>Creates the window; the scan starts when it opens and stops when it closes.</summary>
    /// <param name="viewModel">The tidy-up to show.</param>
    public TidyWindow(TidyViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await _viewModel.ScanAsync().ConfigureAwait(true);
        Closed += (_, _) => _viewModel.Dispose();
    }

    /// <summary>The ticked changes, once Apply was confirmed.</summary>
    public IReadOnlyList<SongChange> ChosenChanges { get; private set; } = [];

    /// <summary>The ticked empty folders, deepest first, once Apply was confirmed.</summary>
    public IReadOnlyList<string> ChosenFolders { get; private set; } = [];

    private void OnStopClick(object sender, RoutedEventArgs e) => _viewModel.Cancel();

    private void OnTickAllClick(object sender, RoutedEventArgs e) => _viewModel.Preview?.ChooseAll(true);

    private void OnUntickAllClick(object sender, RoutedEventArgs e) => _viewModel.Preview?.ChooseAll(false);

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Preview is not { HasChosen: true } preview)
        {
            return;
        }

        IReadOnlyList<SongChange> changes = preview.ChosenChanges;
        IReadOnlyList<string> folders = preview.ChosenFolders;
        int retagged = changes.Count(c => c.ChangesTags);
        string message = $"Apply {Counted.Of(changes.Count, "change")} and remove {Counted.Of(folders.Count, "empty folder")}?\n\n"
            + (retagged > 0
                ? $"{Counted.Of(retagged, "song")} {(retagged == 1 ? "gets" : "get")} new tags: the player can't change files in place, so TuneDeck copies each one to this PC, changes it, uploads it again, and moves the old copy to the trash for {TrashStore.RetentionDays} days.\n\n"
                : string.Empty)
            + "Moved songs are copied to their new place and checked before the old copy is removed. Nothing is overwritten.";
        if (MessageBox.Show(this, message, "Tidy up", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        ChosenChanges = changes;
        ChosenFolders = folders;
        DialogResult = true;
    }
}
