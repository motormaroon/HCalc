using System.Diagnostics;
using HCalc.App.Services;
using HCalc.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.VisualBasic.FileIO;
using Windows.System;

namespace HCalc.App.Views;

/// <summary>
/// The list of the saved tapes (§8.5): a search box, the tapes of the folder and the
/// actions of every tape. Clicking a tape opens it; Esc closes the list.
/// </summary>
public sealed partial class SavedTapesPanel : UserControl
{
    /// <summary>The tapes of the folder, unfiltered.</summary>
    private List<SavedTapeItem> _tapes = [];

    /// <summary>The tape the context menu of the list belongs to.</summary>
    private string _menuPath = "";

    public SavedTapesPanel() => InitializeComponent();

    /// <summary>The owner wants the panel closed: a tape was opened, or Esc was pressed.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The view model of the window.</summary>
    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>Reads the tapes of the folder again and applies the search to them.</summary>
    public void RefreshList()
    {
        _tapes = [.. Vm?.GetSavedTapeItems() ?? []];
        ApplyFilter();
    }

    /// <summary>Puts the cursor in the search box, so typing filters right away.</summary>
    public void FocusSearch() => SearchBox.Focus(FocusState.Programmatic);

    // ---- the search (§8.5) ----

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    /// <summary>Shows the tapes whose name contains the text of the search box.</summary>
    private void ApplyFilter()
    {
        var search = SearchBox.Text.Trim();
        var visible = search.Length == 0
            ? _tapes
            : [.. _tapes.Where(t => t.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))];
        TapeList.ItemsSource = visible;
    }

    // ---- closing the panel ----

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    // ---- the rows of the list ----

    private void OnTapeClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SavedTapeItem item)
        {
            Open(item.Path);
        }
    }

    private void OnTapeRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        _menuPath = (sender as FrameworkElement)?.DataContext is SavedTapeItem item ? item.Path : "";
    }

    private void OnMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem menu || _menuPath.Length == 0)
        {
            return;
        }

        switch (menu.Tag as string)
        {
            case "open":
                Open(_menuPath);
                break;

            case "rename":
                _ = RenameTapeAsync(_menuPath);
                break;

            case "delete":
                DeleteToRecycleBin(_menuPath);
                break;

            case "edit":
                OpenInTextEditor(_menuPath);
                break;

            case "show":
                ShowInFolder(_menuPath);
                break;
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SavedTapeItem item)
        {
            ClipboardHelper.Copy(item.CopyText);
        }
    }

    /// <summary>Opens a tape: the one that is open is already saved (§8.5).</summary>
    private void Open(string path)
    {
        Vm?.OpenTape(path);
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---- the actions of a row (§8.5) ----

    /// <summary>Asks for the new title and renames the tape's file.</summary>
    private async Task RenameTapeAsync(string path)
    {
        if (Vm is null)
        {
            return;
        }

        var box = new TextBox { Text = Vm.TapeTitleOf(path) ?? "" };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Rename tape",
            Content = box,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }
        catch (Exception)
        {
            // a dialog that cannot be shown must not stop the app
            return;
        }

        Vm.RenameTapeFile(path, box.Text);
        RefreshList();
    }

    /// <summary>Puts a tape in the Recycle Bin, so nothing is lost for good (§8.5).</summary>
    private void DeleteToRecycleBin(string path)
    {
        try
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        catch (Exception)
        {
            // the file may be gone or locked; the list shows what is there either way
        }

        RefreshList();
    }

    private static void OpenInTextEditor(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // no editor or no file: nothing to do about it here
        }
    }

    private static void ShowInFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception)
        {
            // the folder can always be opened by hand if this fails
        }
    }
}
