using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using TuneDeck.App.ViewModels;
using TuneDeck.Core;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;

namespace TuneDeck.App.Dialogs;

/// <summary>
/// "Add with tags" (Q17): lists the chosen files with their tags, read from the PC files without changing
/// them, so they can be fixed before upload. The OK button adds them; edited tags go onto staging copies.
/// </summary>
public partial class AddWithTagsWindow : Window
{
    private readonly ObservableCollection<SongRowViewModel> _rows;
    private bool _loading = true;

    /// <summary>Creates the dialog and starts reading the files' tags.</summary>
    /// <param name="files">Files on the PC.</param>
    /// <param name="targetFolder">Folder on the player they go to.</param>
    /// <param name="tags">Reads tags (read-only).</param>
    /// <param name="log">Where read failures are recorded.</param>
    public AddWithTagsWindow(IReadOnlyList<string> files, string targetFolder, ITagFiles tags, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(files);
        InitializeComponent();
        Title = "Add with tags";
        Prompt.Text = $"Check or fix the tags of {Counted.Of(files.Count, "file")} before they are added to {targetFolder}. The files on this PC are not changed.";
        _rows = new ObservableCollection<SongRowViewModel>(files.Select(f => new SongRowViewModel(f)));
        Rows.ItemsSource = _rows;
        foreach (SongRowViewModel row in _rows)
        {
            row.PropertyChanged += (_, _) => UpdateOk();
        }

        Loaded += async (_, _) =>
        {
            foreach (SongRowViewModel row in _rows)
            {
                row.Show(await Task.Run(() => row.Load(tags, log)).ConfigureAwait(true));
            }

            _loading = false;
            UpdateOk();
        };
    }

    /// <summary>Each file with its tag change (null when unchanged), once the dialog was confirmed.</summary>
    public IReadOnlyList<(string File, TagEdit? Edit)> Result => _rows.Select(r => (r.Path, r.Edit())).ToList();

    private void UpdateOk()
    {
        bool valid = _rows.All(r => r.IsValid);
        OkButton.IsEnabled = !_loading && valid;
        Problem.Text = _loading ? "Reading tags…" : valid ? string.Empty : "Track numbers go from 1 to 999, or leave them empty.";
    }

    private void OnBeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        if (e.Row.Item is SongRowViewModel { IsEditable: false })
        {
            e.Cancel = true;
        }
    }

    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) => UpdateOk();

    private void OnFillClick(object sender, RoutedEventArgs e)
    {
        foreach (SongRowViewModel row in _rows.Where(r => r.IsEditable))
        {
            if (!string.IsNullOrWhiteSpace(ArtistForAll.Text))
            {
                row.Artist = ArtistForAll.Text;
            }

            if (!string.IsNullOrWhiteSpace(AlbumForAll.Text))
            {
                row.Album = AlbumForAll.Text;
            }
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        Rows.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
        DialogResult = true;
    }
}
