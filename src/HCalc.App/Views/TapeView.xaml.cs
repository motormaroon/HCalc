using HCalc.App.Services;
using HCalc.App.ViewModels;
using HCalc.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HCalc.App.Views;

/// <summary>
/// The tape panel: the header, the lines of the tape and the footer (§5). The lines can be
/// edited where they stand (§7.4), and the header renames the tape, copies its result and
/// opens the saved tapes (§8.5, §10).
/// </summary>
public sealed partial class TapeView : UserControl
{
    /// <summary>The line the menus of the tape belong to.</summary>
    private int _menuIndex = -1;

    /// <summary>The tag of the label box of the line that is being typed (Tab).</summary>
    private const string DraftTag = "draft";

    private MainViewModel? _watched;

    /// <summary>What a tape too narrow for all three columns keeps beside the entry.</summary>
    public NarrowTapeShows NarrowTapeShows
    {
        get => _narrowTapeShows;
        set
        {
            _narrowTapeShows = value;
            UpdateColumns();
        }
    }

    private NarrowTapeShows _narrowTapeShows = NarrowTapeShows.Names;

    /// <summary>
    /// Works out which columns fit the tape's width and hands them to the view model (§5).
    /// Called when the width, the tape text size or the setting changes.
    /// </summary>
    public void UpdateColumns()
    {
        if (Vm is null)
        {
            return;
        }

        var resources = Application.Current.Resources;
        double Size(string key) => resources[key] is double value ? value : 0;

        // the number columns fit the numbers on the tape (§7.5): they need the width of one
        // character of the number font at the tape text size
        Vm.SetTapeCharWidths(CharWidth(Size("HcTapeLineFontSize")), CharWidth(Size("HcTapeSmallFontSize")));

        // the entry: operator, value and the name's left margin; the total: its gap and column
        var entry = Size("HcTapeOpWidth") + Vm.ValueColumnWidth + 8;
        // the tape is narrow when its longest note does not fit (§5): a tape of short notes
        // or none still keeps about 7 characters for the name column
        var minName = Math.Max(Size("HcTapeSmallFontSize") * 4.5, NoteWidth(Vm.LongestNote, Size("HcTapeSmallFontSize")));
        var total = 10 + Vm.TotalColumnWidth;

        Vm.ApplyTapeColumns(TapeColumns.For(TapeList.ActualWidth, entry, minName, total, _narrowTapeShows));
    }

    public TapeView()
    {
        InitializeComponent();

        TapeList.SizeChanged += (_, _) => UpdateColumns();

        // Tab opens the label box of the line being typed (§7.3): it has to get the keyboard
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null)
            {
                _watched.PropertyChanged -= OnVmPropertyChanged;
            }

            _watched = Vm;
            if (_watched is not null)
            {
                _watched.PropertyChanged += OnVmPropertyChanged;
            }

            UpdateColumns();
        };
    }

    /// <summary>The width of one character of the tape's number font, which is monospaced.</summary>
    private double CharWidth(double fontSize)
    {
        if (fontSize <= 0)
        {
            return 0;
        }

        if (_charWidths.TryGetValue(fontSize, out var known))
        {
            return known;
        }

        var probe = new TextBlock
        {
            Text = "0000000000",
            FontSize = fontSize,
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Resources["TapeNumberFont"],
        };
        probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = probe.DesiredSize.Width / 10;
        _charWidths[fontSize] = width;
        return width;
    }

    private readonly Dictionary<double, double> _charWidths = [];

    /// <summary>How wide a note is drawn in the name column, at the given font size.</summary>
    private double NoteWidth(string note, double fontSize)
    {
        if (string.IsNullOrEmpty(note) || fontSize <= 0)
        {
            return 0;
        }

        if (_noteWidth.Note == note && _noteWidth.FontSize == fontSize)
        {
            return _noteWidth.Width;
        }

        var probe = new TextBlock { Text = note, FontSize = fontSize };
        probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        _noteWidth = (note, fontSize, Math.Ceiling(probe.DesiredSize.Width) + 2);
        return _noteWidth.Width;
    }

    private (string Note, double FontSize, double Width) _noteWidth = ("", 0, 0);

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // a wider or narrower number column changes what fits beside it
        if (e.PropertyName is nameof(MainViewModel.ValueColumnWidth) or nameof(MainViewModel.TotalColumnWidth)
            or nameof(MainViewModel.LongestNote))
        {
            UpdateColumns();
            return;
        }

        if (e.PropertyName == nameof(MainViewModel.InputMode) && Vm?.InputMode == InputMode.DraftLabel)
        {
            FocusEditor(DraftTag);
        }
    }

    /// <summary>The owner wants the list of the saved tapes (☰).</summary>
    public event EventHandler? SavedTapesRequested;

    /// <summary>The view model of the window.</summary>
    private MainViewModel? Vm => DataContext as MainViewModel;

    // ---- clicking a line ----

    private void OnValueTapped(object sender, TappedRoutedEventArgs e)
    {
        if (Vm is null || (sender as FrameworkElement)?.DataContext is not TapeLineViewModel line)
        {
            return;
        }

        Vm.BeginEditValue(line.Index);
        FocusEditor(line.Index);
    }

    private void OnLabelTapped(object sender, TappedRoutedEventArgs e)
    {
        if (Vm is null || (sender as FrameworkElement)?.DataContext is not TapeLineViewModel line)
        {
            return;
        }

        // the line being typed is not on the tape yet: its note is the draft label
        if (line.IsInProgress)
        {
            Vm.BeginDraftLabel();
            return;
        }

        Vm.BeginEditLabel(line.Index);
        FocusEditor(line.Index);
    }

    private void OnOpClick(object sender, RoutedEventArgs e)
    {
        _menuIndex = (sender as FrameworkElement)?.DataContext is TapeLineViewModel line ? line.Index : -1;
    }

    private void OnOpMenuClick(object sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not MenuFlyoutItem item || _menuIndex < 0)
        {
            return;
        }

        var op = (item.Tag as string) switch
        {
            "Add" => Op.Add,
            "Subtract" => Op.Subtract,
            "Multiply" => Op.Multiply,
            "Divide" => Op.Divide,
            "Start" => Op.Start,
            _ => (Op?)null,
        };

        if (op is null)
        {
            return;
        }

        Vm.EditOp(_menuIndex, op.Value);
    }

    private void OnLineRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        _menuIndex = (sender as FrameworkElement)?.DataContext is TapeLineViewModel line ? line.Index : -1;
    }

    private void OnLineMenuClick(object sender, RoutedEventArgs e)
    {
        if (Vm is null || sender is not MenuFlyoutItem item || _menuIndex < 0)
        {
            return;
        }

        switch (item.Tag as string)
        {
            case "insert-above":
                Vm.InsertEntry(_menuIndex);
                FocusEditor(_menuIndex);
                break;

            case "insert-below":
                Vm.InsertEntry(_menuIndex + 1);
                FocusEditor(_menuIndex + 1);
                break;

            case "total-above":
                Vm.InsertTotal(_menuIndex);
                break;

            case "total-below":
                Vm.InsertTotal(_menuIndex + 1);
                break;

            case "delete":
                Vm.DeleteLine(_menuIndex);
                break;

            case "copy-value":
                ClipboardHelper.Copy(Vm.CopyLineValue(_menuIndex));
                break;

            case "copy-tape":
                ClipboardHelper.Copy(Vm.CopyWholeTape());
                break;
        }
    }

    // ---- the header: rename, copy, saved tapes (§5, §8.5, §10) ----

    /// <summary>
    /// Opens the title editor of the tape: ✎ and F2 lead here (§8.2). The window routes
    /// F2 to this method.
    /// </summary>
    public void BeginRename()
    {
        if (Vm is null || Vm.InputMode != InputMode.Calculator)
        {
            return;
        }

        Vm.BeginRename();
        FocusRenameBox();
    }

    private void OnRenameClick(object sender, RoutedEventArgs e) => BeginRename();

    private void OnCopyResultClick(object sender, RoutedEventArgs e) => Vm?.CopyResult();

    private void OnUndoClick(object sender, RoutedEventArgs e) => Vm?.Undo();

    private void OnRedoClick(object sender, RoutedEventArgs e) => Vm?.Redo();

    private void OnSavedTapesClick(object sender, RoutedEventArgs e)
        => SavedTapesRequested?.Invoke(this, EventArgs.Empty);

    private void OnRenameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Vm is null || sender is not TextBox box)
        {
            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            Vm.RenameCurrent(box.Text);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            Vm.CancelRename();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Puts the cursor in the title editor. The editor only exists after the next layout
    /// pass, so the search is repeated until it shows up.
    /// </summary>
    private void FocusRenameBox()
    {
        var attempts = 0;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(50);

        timer.Tick += (sender, args) =>
        {
            if (RenameBox.Visibility == Visibility.Visible)
            {
                timer.Stop();
                RenameBox.Focus(FocusState.Programmatic);
                RenameBox.SelectAll();
            }
            else if (++attempts > 20)
            {
                timer.Stop();
            }
        };

        timer.Start();
    }

    // ---- the editors ----

    /// <summary>
    /// Ctrl+Delete in a line's editor deletes that line (§7.4). Caught before the box, which
    /// would otherwise delete the next word.
    /// </summary>
    private void OnEditorPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Vm is null || sender is not TextBox { Tag: int index } || e.Key != VirtualKey.Delete
            || (GetKeyState(0x11) & 0x8000) == 0)
        {
            return;
        }

        Vm.DeleteLine(index);
        e.Handled = true;
    }

    private void OnEditorKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Vm is null || sender is not TextBox box)
        {
            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            Vm.CommitEdit(box.Text);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            Vm.CancelEdit();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Saves what an open editor of the tape holds, as Enter does (Tab for the note of the
    /// line being typed, which keeps the note and goes back to the amount) (§7.3). The window
    /// calls it when a click lands outside the editor; it does nothing for an editor that is
    /// no longer open.
    /// </summary>
    public void SaveEditor(TextBox box)
    {
        if (Vm is null)
        {
            return;
        }

        if (box == RenameBox)
        {
            if (Vm.IsRenaming)
            {
                Vm.RenameCurrent(box.Text);
            }
        }
        else if (box.Tag is "draft")
        {
            if (Vm.InputMode == InputMode.DraftLabel)
            {
                Vm.LeaveDraftLabel(keep: true);
            }
        }
        else if (box.Tag is int index && (Vm.IsEditingLabelOf(index) || Vm.IsEditingValueOf(index)))
        {
            Vm.CommitEdit(box.Text);
        }
    }

    /// <summary>
    /// The focus moved elsewhere in HCalc (Tab, for one): the editor saves. When the focus
    /// leaves the window (a speech-to-text tool, another app), the editor stays open, so
    /// text typed into it when the window comes back still lands in it.
    /// </summary>
    private void OnEditorLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || !IsFocusInWindow(box))
        {
            return;
        }

        SaveEditor(box);
    }

    /// <summary>Whether HCalc is still the app in front: the focus moved within it.</summary>
    private static bool IsFocusInWindow(UIElement element)
    {
        if (element.XamlRoot is not { } root || FocusManager.GetFocusedElement(root) is null)
        {
            return false;
        }

        GetWindowThreadProcessId(GetForegroundWindow(), out var processId);
        return processId == (uint)Environment.ProcessId;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    private void OnNoteHintTapped(object sender, TappedRoutedEventArgs e) => Vm?.BeginDraftLabel();

    private void OnDraftLabelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        // Tab goes back to the amount and keeps the note; Esc drops the note (§7.3)
        if (e.Key is VirtualKey.Tab or VirtualKey.Escape)
        {
            Vm.LeaveDraftLabel(keep: e.Key == VirtualKey.Tab);
            e.Handled = true;
            return;
        }

        var key = DraftLabelKey(e.Key);
        if (key is null)
        {
            return;
        }

        Vm.CommitDraftLabel(key);
        e.Handled = true;
    }

    private void OnDraftLabelTextChanged(object sender, TextChangedEventArgs e)
    {
        // every row has this box (hidden) bound to its own label, and binding a row raises
        // TextChanged too: only the open box of the line being typed is the draft label
        if (Vm is null || sender is not TextBox box
            || box.DataContext is not TapeLineViewModel { IsInProgress: true, IsDraftLabelOpen: true })
        {
            return;
        }

        Vm.SetDraftLabel(box.Text);
    }

    /// <summary>
    /// The key that finishes the line that is being typed: Enter, the operator keys of the
    /// numpad, and the "+" and "=" of the main keyboard. The "-", "/" and "*" of the main
    /// keyboard are typed into the note, so "1/2 kg" or "Coupon - store" stays whole (§7.3).
    /// </summary>
    private static string? DraftLabelKey(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Enter:
                return "=";

            case VirtualKey.Add:
                return "+";

            case VirtualKey.Subtract:
                return "-";

            case VirtualKey.Multiply:
                return "*";

            case VirtualKey.Divide:
                return "/";
        }

        // the "=" key of the main keyboard: "=" alone, "+" with Shift
        if ((int)key == 0xBB)
        {
            return IsShiftDown() ? "+" : "=";
        }

        return null;
    }

    private static bool IsShiftDown()
        => (GetKeyState(0x10) & 0x8000) != 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    /// <summary>
    /// Puts the cursor in the editor of a line. The editor only exists after the next layout
    /// pass, so the search is repeated until it shows up.
    /// </summary>
    private void FocusEditor(object key)
    {
        var attempts = 0;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(50);

        timer.Tick += (sender, args) =>
        {
            var box = FindEditor(this, key);
            if (box is not null)
            {
                timer.Stop();
                box.Focus(FocusState.Programmatic);
                box.SelectAll();
            }
            else if (++attempts > 20)
            {
                timer.Stop();
            }
        };

        timer.Start();
    }

    /// <summary>The editor of the line with the given number, if it is there.</summary>
    private static TextBox? FindEditor(DependencyObject root, object key)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            // a line has several editors with the same tag: only the one that is shown counts
            if (child is TextBox box && Equals(box.Tag, key) && box.Visibility == Visibility.Visible)
            {
                return box;
            }

            var found = FindEditor(child, key);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}

/// <summary>True becomes visible, false becomes collapsed.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => value is Visibility.Visible;
}

/// <summary>True becomes collapsed, false becomes visible.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => value is Visibility.Collapsed;
}

/// <summary>True becomes bold, false the normal weight.</summary>
public sealed class BoolToFontWeightConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is true ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}

/// <summary>True becomes the error colour, false the normal border colour.</summary>
public sealed class ErrorBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var resources = Application.Current?.Resources;
        var key = value is true ? "HcError" : "HcBorder";
        return resources is not null && resources.ContainsKey(key)
            ? resources[key]
            : new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}
