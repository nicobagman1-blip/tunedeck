using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TuneDeck.App.Dialogs;
using TuneDeck.App.ViewModels;
using TuneDeck.Core;
using TuneDeck.Core.Browsing;
using TuneDeck.Core.Logging;
using TuneDeck.Core.Tags;
using TuneDeck.Core.Trash;

namespace TuneDeck.App;

/// <summary>Main window: the player's tabs, Trash and Device pages and the transfer queue; follows plug and unplug.</summary>
public partial class MainWindow : Window
{
    private const int WmDeviceChange = 0x0219;

    private readonly MainViewModel _viewModel;

    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan FollowUpDelay = TimeSpan.FromSeconds(3);

    // Windows sends several device-change messages per plug; wait for the burst to settle.
    // A second pass catches a device that WPD still listed during the first one.
    private readonly DispatcherTimer _settle = new() { Interval = SettleDelay };
    private int _passesLeft;

    /// <summary>Creates the window.</summary>
    /// <param name="viewModel">The window's state.</param>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _settle.Tick += OnSettled;
        Loaded += async (_, _) => await _viewModel.RefreshAsync().ConfigureAwait(true);
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        _settle.Stop();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            _passesLeft = 2;
            _settle.Stop();
            _settle.Interval = SettleDelay;
            _settle.Start();
        }

        return IntPtr.Zero;
    }

    private async void OnSettled(object? sender, EventArgs e)
    {
        _settle.Stop();
        if (--_passesLeft > 0)
        {
            _settle.Interval = FollowUpDelay;
            _settle.Start();
        }

        await _viewModel.RefreshAsync().ConfigureAwait(true);
    }

    private async void OnRetryClick(object sender, RoutedEventArgs e) =>
        await _viewModel.RefreshAsync().ConfigureAwait(true);

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_viewModel.IsQueueRunning)
        {
            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            this,
            "Transfers are still running. If you close now, the file being copied is not finished; TuneDeck removes the unfinished copy the next time the player connects.\n\nClose anyway?",
            Product.Name,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        e.Cancel = answer != MessageBoxResult.Yes;
    }

    private static AreaViewModel? AreaOf(object sender) => (sender as FrameworkElement)?.DataContext as AreaViewModel;

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (AreaOf(sender) is { } area)
        {
            area.Selected = e.NewValue as NodeViewModel;
        }
    }

    // A selection made from the Device page may be off screen in a long tree.
    private void OnTreeItemSelected(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, e.OriginalSource) && sender is TreeViewItem item)
        {
            item.BringIntoView();
        }
    }

    private void OnRevealClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PlayerWarning warning && !_viewModel.Reveal(warning))
        {
            MessageBox.Show(this, $"{warning.Path} is no longer on the player.", "Show", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    // Export to PC (Q12): the selected recording or folder, or the whole tab; the player is only read.
    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { OffersExport: true, ExportScope: { } scope })
        {
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = $"Export {scope.Name} to a folder on this PC",
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.Export(scope, dialog.FolderName);
        }
    }

    private void OnTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            OnDeleteClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F2)
        {
            OnRenameClick(sender, e);
            e.Handled = true;
        }
    }

    private void OnAddFilesClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { CanAdd: true, TargetFolder: { } target })
        {
            return;
        }

        string patterns = string.Join(";", _viewModel.Formats.Select(f => "*." + f));
        var dialog = new OpenFileDialog
        {
            Title = $"Add files to {target}",
            Multiselect = true,
            Filter = $"Songs the player can play ({patterns})|{patterns}|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.Add(dialog.FileNames, target);
        }
    }

    private void OnAddWithTagsClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { CanAdd: true, HasTags: true, TargetFolder: { } target })
        {
            return;
        }

        string patterns = string.Join(";", TagRules.Formats.Select(f => "*." + f));
        var dialog = new OpenFileDialog
        {
            Title = $"Add files with tags to {target}",
            Multiselect = true,
            Filter = $"Songs ({patterns})|{patterns}",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var editor = new AddWithTagsWindow(dialog.FileNames, target, _viewModel.TagFiles, _viewModel.Log) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            _viewModel.AddWithTags(editor.Result, target);
        }
    }

    private void OnSaveTagsClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TagPanelViewModel panel || !panel.CanSave)
        {
            return;
        }

        if (panel.Mode == TagPanelMode.Folder)
        {
            MessageBoxResult answer = MessageBox.Show(
                this,
                $"Change the tags of {Counted.Of(panel.FolderSongs, "song")} in {panel.Heading}?\n\nThe player can't change files in place, so TuneDeck copies each song to this PC, changes it, uploads it again, and moves the old copy to the trash for {TrashStore.RetentionDays} days.",
                "Change tags",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        panel.Save();
    }

    private void OnNewFolderClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { CanAdd: true, TargetFolder: { } parent })
        {
            return;
        }

        var prompt = new NamePromptWindow("New folder", $"Name of the new folder in {parent}:", "Create", "New folder") { Owner = this };
        if (prompt.ShowDialog() == true)
        {
            _viewModel.NewFolder(parent, prompt.EnteredName);
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender)?.Selected is not { } node)
        {
            return;
        }

        var prompt = new NamePromptWindow("Rename", $"New name for {node.Path}:", "Rename", node.Name) { Owner = this };
        if (prompt.ShowDialog() == true && prompt.EnteredName != node.Name)
        {
            _viewModel.Rename(node, prompt.EnteredName);
        }
    }

    private void OnMoveClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { Selected: { } node, Root: { } root })
        {
            return;
        }

        var picker = new FolderPickerWindow("Move to", $"Choose the folder to move {node.Name} into:", "Move here", root) { Owner = this };
        if (picker.ShowDialog() != true || picker.PickedFolder is not { } target)
        {
            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            this,
            $"Move {node.Path} to {target}?\n\nThe player can't move files, so TuneDeck copies each file to its new place, checks the copy, and only then removes the original.",
            "Move",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            _viewModel.Move(node, target);
        }
    }

    // Tidy up (Q9): the selected folder, or the whole Music tab when a song or nothing is selected.
    private void OnTidyClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender) is not { OffersTidy: true, Root: { } root } area)
        {
            return;
        }

        if (_viewModel.IsQueueRunning)
        {
            MessageBox.Show(this, "Wait until the queue is done, so the preview shows the player as it is.", "Tidy up", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        FolderNode scope = area.Selected is { IsFolder: true } folder ? folder.Node : root.Node;
        if (_viewModel.StartTidy(root.Node, scope) is not { } tidy)
        {
            return;
        }

        var window = new TidyWindow(tidy) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _viewModel.ApplyTidy(window.ChosenChanges, window.ChosenFolders);
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (AreaOf(sender)?.Selected is not { } node)
        {
            return;
        }

        string what = node.IsFolder ? $"the folder {node.Path} and everything in it" : node.Path;
        MessageBoxResult answer = MessageBox.Show(
            this,
            $"Delete {what}?\n\nEach file is first copied to the trash on this PC and can be restored for {TrashStore.RetentionDays} days.",
            "Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            _viewModel.Delete(node);
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = files && AreaOf(sender) is { CanAdd: true } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (AreaOf(sender) is not { CanAdd: true, RootPath: { } root }
            || e.Data.GetData(DataFormats.FileDrop) is not string[] paths
            || paths.Length == 0)
        {
            return;
        }

        string target = FindNode(e.OriginalSource as DependencyObject)?.TargetFolder ?? root;
        _viewModel.Add(paths, target);
    }

    // The tree item under the mouse: the drop goes into that folder, or the folder of that file.
    private static NodeViewModel? FindNode(DependencyObject? element)
    {
        while (element is not null and not TreeViewItem)
        {
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }

        return (element as TreeViewItem)?.DataContext as NodeViewModel;
    }

    private void OnTrashSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        _viewModel.Trash.Select(TrashList.SelectedItems.OfType<TrashEntry>().ToList());

    private void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Trash.HasSelection)
        {
            _viewModel.Restore(_viewModel.Trash.Selection);
        }
    }

    private void OnOpenTrashClick(object sender, RoutedEventArgs e) => OpenFolder(_viewModel.Trash.FolderPath);

    private void OnOpenLogClick(object sender, RoutedEventArgs e) => OpenFolder(FileLog.DefaultDirectory);

    // The path is passed as one argument, never through a shell (A05).
    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(path);
        Process.Start(start)?.Dispose();
    }

    private void OnStopClick(object sender, RoutedEventArgs e) => _viewModel.StopQueue();

    private void OnClearFinishedClick(object sender, RoutedEventArgs e) => _viewModel.ClearFinished();
}
