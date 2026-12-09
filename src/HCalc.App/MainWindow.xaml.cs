using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using HCalc.App.Services;
using HCalc.App.ViewModels;
using HCalc.App.Views;
using HCalc.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace HCalc.App;

/// <summary>
/// The application window: the title bar with the pin, the tape on the left and the keypad
/// on the right. It starts the app up (first run, recovery, session state), routes the
/// keyboard and saves the session when the window closes.
/// </summary>
public sealed partial class MainWindow : Window
{
    private const int VirtualKeyShift = 0x10;
    private const int VirtualKeyControl = 0x11;

    /// <summary>The size of the window in effective pixels: the tape and the keypad.</summary>
    private const int DefaultWidth = 900;
    private const int DefaultHeight = 560;

    private readonly WindowService _windowService;
    private readonly SeeThroughService _seeThrough;
    private readonly ThemeService _themeService = new();
    private readonly DispatcherQueueTimer _saveTimer;
    private readonly DispatcherQueueTimer _copyNoticeTimer;

    private AppSettings _settings;
    private CalcEngine? _engine;
    private TapeSession? _session;
    private MainViewModel? _vm;
    private SettingsWindow? _settingsWindow;
    private double _lastRightInset = double.NaN;

    // ---- the quick switch (§8.6) ----

    private bool _quickSwitchActive;
    private int _quickSwitchIndex;
    private IReadOnlyList<TapeSummary> _quickSwitchItems = [];
    private InputMode _modeBeforeQuickSwitch;

    // ---- the saved tapes list (§8.5) ----

    private InputMode _modeBeforePanel;

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();
        AddOemAccelerators();

        _settings = settings;
        _windowService = new WindowService(this);
        _seeThrough = new SeeThroughService(_windowService);

        _windowService.UseCustomTitleBar(TitleRow);

        // the smallest the window may be, scaled with the zoom (§5)
        _windowService.SetMinimumSize(_settings.ZoomPercent);

        // the layout events come first: the restore below has to reach the grid
        _windowService.TapeSideChanged += OnTapeSideChanged;
        _windowService.CollapsedChanged += OnCollapsedChanged;

        // the window remembers its layout between launches (§5): the side, the collapse,
        // the pin, the see-through. The side and the collapse come before the place: the
        // collapse sets the smallest width, and the saved place is already the collapsed one
        _windowService.ExpandedWidth = _settings.ExpandedWidth ?? 0;
        _windowService.SetTapeSide(_settings.TapeSide);
        if (!_settings.TapeVisible)
        {
            _windowService.SetCollapsed(true);
            if (_settings.ExpandedWidth is int remembered)
            {
                _windowService.ExpandedWidth = remembered;
            }
        }

        // the window comes back where it was (§5); the first run gets the default size
        if (_settings.Placement is null)
        {
            _windowService.AppWindow.Resize(InitialSize());
        }
        else
        {
            _windowService.RestorePlacement(_settings.Placement);
        }

        _windowService.IsPinned = _settings.Pinned;
        _seeThrough.OpacityPercent = (byte)_settings.SeeThroughPercent;

        // the icon in the tray and the window know each other (§13)
        var app = (App)Application.Current;
        app.IsPinned = _settings.Pinned;
        app.Tray?.SetPinned(_settings.Pinned);
        app.OpenSettings = OpenSettings;
        app.TogglePinAction = TogglePin;

        // the controls of Windows itself follow the theme of the app (§6)
        RootGrid.RequestedTheme = ThemeService.ElementThemeFor(_settings.Theme);
        UpdatePinButton(_settings.Pinned);

        UpdateTitleBarInsets();

        RootGrid.SizeChanged += OnRootSizeChanged;
        RootGrid.Loaded += OnRootLoaded;

        // a click outside an open editor of the tape closes it and saves it (§7.3)
        RootGrid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnRootPointerPressed), true);
        _windowService.AppWindow.Changed += OnAppWindowChanged;
        _windowService.AppWindow.Closing += OnAppWindowClosing;
        Activated += OnWindowActivated;

        _saveTimer = DispatcherQueue.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromSeconds(30);
        _saveTimer.IsRepeating = true;
        _saveTimer.Tick += OnSaveTimerTick;

        // the "Copied" notice shows for a moment and then hides itself (§10)
        _copyNoticeTimer = DispatcherQueue.CreateTimer();
        _copyNoticeTimer.Interval = TimeSpan.FromSeconds(1.5);
        _copyNoticeTimer.IsRepeating = false;
        _copyNoticeTimer.Tick += OnCopyNoticeTick;

        TapePanel.SavedTapesRequested += OnSavedTapesRequested;
        SavedTapes.CloseRequested += OnSavedTapesClose;
    }

    /// <summary>
    /// The size of the window in physical pixels. AppWindow.Resize counts physical
    /// pixels, so the size of the layout has to be scaled with the display.
    /// </summary>
    private SizeInt32 InitialSize()
    {
        var scale = GetDpiForWindow(_windowService.Hwnd) / 96.0;
        return new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale));
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        UpdateTitleBarInsets();

        // the settings window stays beside the app when the app is moved, resized, or its
        // tape slides in or out (§14); a minimized or hidden app leaves it where it is
        if (_settingsWindow is not null && (args.DidPositionChange || args.DidSizeChange)
            && _windowService.IsShownNormally)
        {
            _windowService.PlaceBeside(_settingsWindow.AppWindow, WinRT.Interop.WindowNative.GetWindowHandle(_settingsWindow), following: true);
        }
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;
        _lastRightInset = double.NaN;
        UpdateTitleBarInsets();
        _windowService.SetPassthroughRegions([SwapButton, CollapseButton, SettingsButton, PinButton, MinimizeButton, CloseButton]);

        // see-through waits until the window is up: a pinned window must not fade while
        // it is still coming up
        _seeThrough.Enabled = _settings.SeeThrough;

        // the window handles the keys of the calculator, so it needs the focus
        RootGrid.Focus(FocusState.Programmatic);

        await StartAsync();
        await CheckForUpdatesAsync();
    }

    /// <summary>
    /// Starts the app up: the tapes folder, the recovery copies, the tape of the last
    /// session and the entry that was being typed.
    /// </summary>
    private async Task StartAsync()
    {
        var folder = await EnsureTapesFolderAsync();
        _settings = _settings with { TapesFolder = folder };
        SaveSettings();

        var store = new TapeStore(folder, TimeProvider.System);
        var session = new TapeSession(store, App.RecoveryFolder);
        session.Banner += OnSessionBanner;

        var recovered = store.RecoverFrom(App.RecoveryFolder);
        if (recovered.Count > 0)
        {
            ShowBanner($"Recovered {recovered.Count} tape(s).");
        }

        var state = JsonStore.Load(
            App.SessionPath,
            () => new SessionState(null, null, "", "", false, false, ImmutableList<string>.Empty));
        var recentTapes = state.RecentTapes ?? ImmutableList<string>.Empty;

        // a tape that was ended with C starts empty again; a tape that is gone does too
        var tape = Tape.Empty(TimeProvider.System.GetLocalNow().LocalDateTime);
        if (!state.EndedWithClear && !string.IsNullOrEmpty(state.OpenTapePath))
        {
            if (session.Open(state.OpenTapePath))
            {
                tape = session.Current.Tape;
            }
        }

        var calcState = new CalcState(tape, state.Pending, state.Entry, state.EntryLabel, state.EntryIsPercent);
        var engine = new CalcEngine(TimeProvider.System, calcState);

        var viewModel = new MainViewModel(engine, session, _settings.Numbers, TimeProvider.System, recentTapes);
        viewModel.EndedWithClear = state.EndedWithClear;
        viewModel.ResultCopied += OnResultCopied;
        viewModel.Notice += OnNotice;

        // when an editor closes, focus would move to the next tab stop and the next Enter
        // would go to that control, not to "=" (§11): the window takes the keyboard back
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.InputMode) && viewModel.InputMode == InputMode.Calculator)
            {
                DispatcherQueue.TryEnqueue(() => RootGrid.Focus(FocusState.Programmatic));
            }

            // the tape's ".00" button is remembered for every tape
            if (args.PropertyName == nameof(MainViewModel.UniformAmounts) && viewModel.UniformAmounts != _settings.UniformAmounts)
            {
                _settings = _settings with { UniformAmounts = viewModel.UniformAmounts };
                SaveSettings();
            }
        };
        viewModel.ApplyUniformLeadingZeros(_settings.UniformLeadingZeros);
        viewModel.UniformAmounts = _settings.UniformAmounts;

        _engine = engine;
        _session = session;
        _vm = viewModel;

        RootGrid.DataContext = viewModel;
        TapePanel.NarrowTapeShows = _settings.NarrowTapeShows;
        KeypadPanel.ShowCurrency(_settings.Numbers);
        KeypadPanel.CurrencyToggled += (_, _) =>
            SetNumbers(_settings.Numbers with { ShowCurrency = !_settings.Numbers.ShowCurrency });
        KeypadPanel.CurrencyChosen += (_, currency) =>
            SetNumbers(_settings.Numbers with { Currency = currency, ShowCurrency = true });
        _saveTimer.Start();

        // the icon in the tray needs the view model for its "New tape" entry (§13)
        ((App)Application.Current).Tray?.Attach(viewModel);
    }

    /// <summary>
    /// The folder the tapes live in. On the first run the owner is asked for one (§8.1).
    /// </summary>
    private async Task<string> EnsureTapesFolderAsync()
    {
        if (!string.IsNullOrWhiteSpace(_settings.TapesFolder))
        {
            var folder = _settings.TapesFolder;
            if (!TryCreateFolder(folder))
            {
                ShowBanner("The tapes folder cannot be written. Your tape is kept safe and saved as soon as it works again.");
            }

            return folder;
        }

        var suggested = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "HCalc Tapes");

        var chosen = await AskForTapesFolderAsync(suggested);
        if (string.IsNullOrWhiteSpace(chosen))
        {
            chosen = suggested;
        }

        if (!TryCreateFolder(chosen))
        {
            ShowBanner("The tapes folder cannot be written. Your tape is kept safe and saved as soon as it works again.");
        }

        return chosen;
    }

    /// <summary>
    /// The dialog of the first run: it suggests a folder and lets the owner pick another
    /// one.
    /// </summary>
    private async Task<string?> AskForTapesFolderAsync(string suggested)
    {
        var pathText = new TextBlock
        {
            Text = suggested,
            Foreground = (Brush?)Application.Current?.Resources["HcText"] ?? new SolidColorBrush(Microsoft.UI.Colors.White),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };

        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = "HCalc keeps every tape in a folder on this computer. You can change it later in the settings.",
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(pathText);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Where should HCalc keep your tapes?",
            Content = content,
            PrimaryButtonText = "OK",
            SecondaryButtonText = "Browse…",
            // the three buttons share the width of the dialog: a longer text is cut off
            CloseButtonText = "Use suggested",
            DefaultButton = ContentDialogButton.Primary,
        };

        dialog.SecondaryButtonClick += async (_, args) =>
        {
            // the dialog stays open, so the owner can look at the folder first
            args.Cancel = true;

            var picked = await PickFolderAsync();
            if (!string.IsNullOrEmpty(picked))
            {
                pathText.Text = picked;
            }
        };

        try
        {
            await dialog.ShowAsync();
        }
        catch (Exception)
        {
            // a dialog that cannot be shown must not stop the app
        }

        return pathText.Text;
    }

    /// <summary>Lets the owner pick a folder for the tapes.</summary>
    private async Task<string?> PickFolderAsync()
    {
        try
        {
            // the classic picker, as in the settings window: the App SDK picker
            // (Microsoft.Windows.Storage.Pickers) left its owner window unable to close
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
            };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));

            var result = await picker.PickSingleFolderAsync();
            return result?.Path;
        }
        catch (Exception)
        {
            // a picker that cannot be shown: the owner keeps the suggested folder
            return null;
        }
    }

    private static bool TryCreateFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The currency key changed how numbers are shown (§9): the tape,
    /// the key and an open settings window show it, and it is saved.
    /// </summary>
    private void SetNumbers(NumberDisplay numbers)
    {
        _settings = _settings with { Numbers = numbers };
        _vm?.ApplyNumbers(numbers);
        KeypadPanel.ShowCurrency(numbers);
        _settingsWindow?.ShowNumbers(numbers);
        SaveSettings();
    }

    private void SaveSettings()
    {
        try
        {
            JsonStore.Save(App.SettingsPath, _settings);
        }
        catch (Exception)
        {
            // the settings are not worth crashing over
        }
    }

    /// <summary>Writes the state of the app, so the next launch continues where this one stopped.</summary>
    private void SaveSessionState()
    {
        if (_vm is null)
        {
            return;
        }

        try
        {
            JsonStore.Save(App.SessionPath, _vm.BuildSessionState());
        }
        catch (Exception)
        {
            // the session state is a convenience, never a reason to crash
        }
    }

    private void OnSessionBanner(object? sender, string message) => ShowBanner(message);

    private void OnNotice(object? sender, string message) => ShowBanner(message);

    private void OnResultCopied(object? sender, EventArgs e) => ShowCopyNotice();

    /// <summary>Shows the "Copied" notice for a moment (§10).</summary>
    private void ShowCopyNotice()
    {
        CopyNotice.Visibility = Visibility.Visible;
        _copyNoticeTimer.Stop();
        _copyNoticeTimer.Start();
    }

    private void OnCopyNoticeTick(DispatcherQueueTimer sender, object args)
        => CopyNotice.Visibility = Visibility.Collapsed;

    private void ShowBanner(string message)
    {
        _bannerUpdate = null;
        BannerBar.ActionButton = null;
        BannerBar.Message = message;
        BannerBar.Visibility = Visibility.Visible;
        BannerBar.IsOpen = true;
    }

    private void OnBannerClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        BannerBar.Visibility = Visibility.Collapsed;

        // the owner closed the banner of a new version: it does not come back for that one (§14)
        if (_bannerUpdate is { } update && args.Reason == InfoBarCloseReason.CloseButton)
        {
            _updateState = _updateState with { DismissedVersion = update.Version };
            SaveUpdateState();
        }

        _bannerUpdate = null;
    }

    // ---- the update check (§14) ----

    /// <summary>What the update check knows, from update.json.</summary>
    private UpdateState _updateState = UpdateState.None;

    /// <summary>The new version the banner shows, while it shows one.</summary>
    private AvailableUpdate? _bannerUpdate;

    /// <summary>
    /// Once a day, when the setting is on, asks GitHub for the latest release. A newer one is
    /// shown in a banner, unless that version's banner was closed, and in Settings › About.
    /// HCalc only links to the release page: it never downloads or installs anything.
    /// </summary>
    private async Task CheckForUpdatesAsync()
    {
        _updateState = JsonStore.Load(App.UpdatePath, () => UpdateState.None);
        if (!_settings.CheckForUpdates)
        {
            return;
        }

        var now = DateTimeOffset.Now;
        if (UpdateCheck.IsDue(_updateState, now) && await UpdateService.FetchLatestAsync() is { } latest)
        {
            _updateState = _updateState with { LastCheck = now, LatestVersion = latest.Version, LatestUrl = latest.Url };
            SaveUpdateState();
        }

        // the setting may have been turned off while GitHub was answering
        if (!_settings.CheckForUpdates)
        {
            return;
        }

        _settingsWindow?.ShowUpdate(UpdateCheck.ToShow(_updateState, UpdateService.CurrentVersion, forBanner: false));
        _settingsWindow?.ShowUpdateStatus(DescribeUpdate(failed: false));
        if (UpdateCheck.ToShow(_updateState, UpdateService.CurrentVersion, forBanner: true) is { } update
            && !BannerBar.IsOpen)
        {
            ShowUpdateBanner(update);
        }
    }

    /// <summary>
    /// Check now in Settings: asks GitHub at once, whether the daily check is on or not, and
    /// shows what it found there. A newer version also gets its link in About; the banner is
    /// left to the daily check.
    /// </summary>
    private async void OnCheckNowRequested(object? sender, EventArgs e)
    {
        var latest = await UpdateService.FetchLatestAsync();
        if (latest is not null)
        {
            _updateState = _updateState with
            {
                LastCheck = DateTimeOffset.Now,
                LatestVersion = latest.Version,
                LatestUrl = latest.Url,
            };
            SaveUpdateState();
        }

        _settingsWindow?.ShowUpdate(UpdateCheck.ToShow(_updateState, UpdateService.CurrentVersion, forBanner: false));
        _settingsWindow?.ShowUpdateStatus(DescribeUpdate(failed: latest is null));
    }

    private string DescribeUpdate(bool failed)
        => UpdateCheck.Describe(_updateState, UpdateService.CurrentVersion, DateTimeOffset.Now, failed, CultureInfo.CurrentCulture);

    private void ShowUpdateBanner(AvailableUpdate update)
    {
        ShowBanner($"HCalc {update.Version} is available.");
        BannerBar.ActionButton = new HyperlinkButton
        {
            Content = "Download",
            NavigateUri = new Uri(update.Url),
        };
        _bannerUpdate = update;
    }

    /// <summary>The setting was turned off: the banner of a new version goes, without counting as closed.</summary>
    private void HideUpdate()
    {
        if (_bannerUpdate is not null)
        {
            _bannerUpdate = null;
            BannerBar.IsOpen = false;
            BannerBar.Visibility = Visibility.Collapsed;
        }

        _settingsWindow?.ShowUpdate(null);
    }

    private void SaveUpdateState()
    {
        try
        {
            JsonStore.Save(App.UpdatePath, _updateState);
        }
        catch (Exception)
        {
            // the update check is not worth crashing over
        }
    }

    /// <summary>
    /// Most of HCalc cannot take the focus (the display, the empty tape, the keypad keys), so
    /// a click there would leave an editor of the tape open. The window takes the focus
    /// instead, and the editor saves what it holds when it loses it (§7.3).
    /// </summary>
    private void OnRootPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (FocusManager.GetFocusedElement(RootGrid.XamlRoot) is not TextBox editor
            || !IsWithin(editor, TapePanel)
            || IsWithin(e.OriginalSource as DependencyObject, editor))
        {
            return;
        }

        // saved now, before the click opens another editor (the focus events come later)
        TapePanel.SaveEditor(editor);
        RootGrid.Focus(FocusState.Programmatic);
    }

    private static bool IsWithin(DependencyObject? element, DependencyObject container)
    {
        for (var node = element; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node == container)
            {
                return true;
            }
        }

        return false;
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            // the window lost the keyboard, so Ctrl will never be released here: the
            // quick switch is closed without opening anything (§8.6)
            EndQuickSwitch(commit: false);
            return;
        }

        // a save that failed earlier gets another try (§8.1)
        _vm?.RetryPendingSave();

        // a tape that was changed outside HCalc is reloaded (§8.4)
        _vm?.ReloadFromDisk();
    }

    private void OnSaveTimerTick(DispatcherQueueTimer sender, object args) => _vm?.RetryPendingSave();

    /// <summary>
    /// The ✕ of the window does not close the app: it hides the window when the owner
    /// wants HCalc in the tray, and leaves the app otherwise (§13).
    /// </summary>
    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        RememberWindow();
        SaveSettings();
        SaveSessionState();

        if (App.IsExiting)
        {
            // the app is on its way out: the window may go
            return;
        }

        args.Cancel = true;

        if (_settings.CloseToTray)
        {
            sender.Hide();
            return;
        }

        App.ExitApp();
    }

    /// <summary>
    /// Writes the state of the app into the settings and the session file. The app calls
    /// this before it closes the window: `Window.Close()` does not raise
    /// `AppWindow.Closing`, so the state would be lost on that way out.
    /// </summary>
    public void SaveState()
    {
        RememberWindow();
        SaveSettings();
        SaveSessionState();
    }

    /// <summary>
    /// Writes the state of the window into the settings: where it is, how wide it is with the
    /// tape shown, and whether it is pinned (§5). A window that is collapsed remembers the
    /// width it had before it was collapsed.
    /// </summary>
    private void RememberWindow()
    {
        var placement = _windowService.SavePlacement();
        _settings = _settings with
        {
            Pinned = _windowService.IsPinned,
            Placement = placement,
            ExpandedWidth = _windowService.IsCollapsed ? _windowService.ExpandedWidth : placement.Width,
        };
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateTitleBarInsets();
    }

    private void UpdateTitleBarInsets()
    {
        // AppWindow.TitleBar.RightInset is in physical pixels; XAML layout is in effective pixels.
        var rightInset = _windowService.AppWindow.TitleBar.RightInset;
        var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
        var inset = rightInset / scale;

        if (Math.Abs(inset - _lastRightInset) < 0.5)
        {
            return;
        }

        _lastRightInset = inset;
        TitleRow.Padding = new Thickness(0, 0, inset + 4, 0);
    }

    private void OnPinClick(object sender, RoutedEventArgs e) => TogglePin();

    private void OnPinAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        TogglePin();
        args.Handled = true;
    }

    // ---- the layout buttons of the title bar (§5) ----

    private void OnSwapClick(object sender, RoutedEventArgs e)
        => _windowService.SetTapeSide(_windowService.TapeSide == TapeSide.Left ? TapeSide.Right : TapeSide.Left);

    /// <summary>The tape changes sides: the panels swap their grid columns.</summary>
    private void OnTapeSideChanged(object? sender, TapeSide side)
    {
        var left = side == TapeSide.Left;
        Grid.SetColumn(TapeBorder, left ? 0 : 1);
        Grid.SetColumn(KeypadPanel, left ? 1 : 0);
        BodyGrid.ColumnDefinitions[0].Width = left ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        BodyGrid.ColumnDefinitions[1].Width = left ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        TapeBorder.BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);

        _settings = _settings with { TapeSide = side };
        SaveSettings();
    }

    private void OnCollapseClick(object sender, RoutedEventArgs e)
        => _windowService.SetCollapsed(!_windowService.IsCollapsed);

    private void OnCollapseAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        _windowService.SetCollapsed(!_windowService.IsCollapsed);
        args.Handled = true;
    }

    /// <summary>The tape is hidden or shown again: the window follows the keypad (§5).</summary>
    private void OnCollapsedChanged(object? sender, bool collapsed)
    {
        TapeBorder.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (collapsed && IsSavedTapesOpen)
        {
            HideSavedTapes();
        }

        _settings = _settings with { TapeVisible = !collapsed };
        SaveSettings();
    }

    // ---- the zoom (§6, §11) ----

    /// <summary>
    /// Ctrl+, (settings) and Ctrl+= / Ctrl+− (zoom) on the main keyboard (§11). These are OEM
    /// keys with no <see cref="VirtualKey"/> name, which XAML cannot parse, so they are added here.
    /// </summary>
    private void AddOemAccelerators()
    {
        void Add(int key, Windows.Foundation.TypedEventHandler<KeyboardAccelerator, KeyboardAcceleratorInvokedEventArgs> handler)
        {
            var accelerator = new KeyboardAccelerator { Key = (VirtualKey)key, Modifiers = VirtualKeyModifiers.Control };
            accelerator.Invoked += handler;
            RootGrid.KeyboardAccelerators.Add(accelerator);
        }

        Add(188, OnSettingsAcceleratorInvoked); // VK_OEM_COMMA
        Add(187, OnZoomInAcceleratorInvoked);   // VK_OEM_PLUS (the = / + key)
        Add(189, OnZoomOutAcceleratorInvoked);  // VK_OEM_MINUS
    }

    // Ctrl +, Ctrl − and Ctrl 0 change the tape text size; the calculator size is set in
    // Settings only (§6)

    private void OnZoomInAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SetTapeTextPercent(_settings.TapeTextPercent + 10);
        args.Handled = true;
    }

    private void OnZoomOutAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SetTapeTextPercent(_settings.TapeTextPercent - 10);
        args.Handled = true;
    }

    private void OnZoomResetAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SetTapeTextPercent(100);
        args.Handled = true;
    }

    /// <summary>Sizes the tape's text in steps of 10 % between 80 % and 200 %; the window keeps its size.</summary>
    private void SetTapeTextPercent(int percent)
    {
        percent = Math.Clamp(percent, 80, 200);
        if (percent == _settings.TapeTextPercent)
        {
            return;
        }

        _settings = _settings with { TapeTextPercent = percent };
        _themeService.SetTapeTextSize(percent);
        RefreshThemeResources();
        TapePanel.UpdateColumns();
        _settingsWindow?.ShowTapeTextSize(percent);
        SaveSettings();
    }

    /// <summary>
    /// The window scales with the zoom: the resources are looked up again, the window grows
    /// and shrinks with them, and the title-bar buttons keep their passthrough regions.
    /// </summary>
    private void ScaleWindow(int oldPercent, int newPercent)
    {
        RefreshThemeResources();

        var factor = newPercent / (double)oldPercent;
        if (_windowService.ExpandedWidth > 0)
        {
            _windowService.ExpandedWidth = (int)Math.Round(_windowService.ExpandedWidth * factor);
        }

        // a collapsed window is as wide as a collapsed window at the new zoom
        var size = _windowService.AppWindow.Size;
        _windowService.SetMinimumSize(newPercent);
        var width = _windowService.IsCollapsed
            ? _windowService.CollapsedWidth()
            : (int)Math.Round(size.Width * factor);
        _windowService.AppWindow.Resize(new SizeInt32(width, (int)Math.Round(size.Height * factor)));

        // a bigger window must stay on its display: the same clamp as on launch (§12)
        _windowService.RestorePlacement(_windowService.SavePlacement());

        RootGrid.UpdateLayout();
        _windowService.ApplyPassthroughRegions();
    }

    /// <summary>
    /// Makes the XAML look every ThemeResource up again. Replacing a value in the application
    /// resources does not reach the references on its own, but a theme change does: the theme
    /// is flipped to the opposite and back within one layout pass, so nothing of it is seen.
    /// </summary>
    private void RefreshThemeResources()
    {
        var wanted = ThemeService.ElementThemeFor(_settings.Theme);
        var opposite = RootGrid.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        RootGrid.RequestedTheme = opposite;
        RootGrid.RequestedTheme = wanted;
        _settingsWindow?.RefreshTheme(wanted);

        // the pin's and the currency key's colours are set in code, so they do not follow
        // the swapped brushes alone
        UpdatePinButton(_windowService.IsPinned);
        KeypadPanel.ShowCurrency(_settings.Numbers);
    }

    // ---- the settings window (§14) ----

    private void OnSettingsClick(object sender, RoutedEventArgs e) => ToggleSettings();

    // ---- minimize and close: the title bar of Windows is gone, so HCalc draws its own ----

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => _windowService.SystemCommand(SystemCommandKind.Minimize);

    /// <summary>Close takes the same way as Alt+F4: to the tray or out, as the settings say (§13).</summary>
    private void OnCloseClick(object sender, RoutedEventArgs e) => _windowService.SystemCommand(SystemCommandKind.Close);

    /// <summary>F1: the settings window, open at the keyboard shortcuts (§11).</summary>
    private void OnHelpAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        OpenSettings();
        _settingsWindow?.ShowShortcuts();
        args.Handled = true;
    }

    private void OnSettingsAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ToggleSettings();
        args.Handled = true;
    }

    /// <summary>
    /// ⚙ and Ctrl+, open the settings window, and close it when it is open (§14). Every change
    /// is already applied and saved, so closing loses nothing.
    /// </summary>
    private void ToggleSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Close();
            return;
        }

        OpenSettings();
    }

    /// <summary>The settings window: small, not modal, in the theme of the app (§14).</summary>
    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(_settings);
        if (_settings.CheckForUpdates)
        {
            window.ShowUpdate(UpdateCheck.ToShow(_updateState, UpdateService.CurrentVersion, forBanner: false));
        }

        window.ShowUpdateStatus(DescribeUpdate(failed: false));
        window.CheckNowRequested += OnCheckNowRequested;

        window.SettingsChanged += OnSettingsChanged;
        window.TapesFolderChanged += OnSettingsTapesFolderChanged;
        window.Closed += OnSettingsClosed;
        _settingsWindow = window;

        // it opens right beside the app, on the side with more room (§14): placed once before it shows, and
        // once more when its own borders are known
        var settingsHwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        _windowService.PlaceBeside(window.AppWindow, settingsHwnd);
        window.Activate();
        _windowService.PlaceBeside(window.AppWindow, settingsHwnd);
    }

    private void OnSettingsClosed(object sender, WindowEventArgs args)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.SettingsChanged -= OnSettingsChanged;
            _settingsWindow.TapesFolderChanged -= OnSettingsTapesFolderChanged;
            _settingsWindow.CheckNowRequested -= OnCheckNowRequested;
            _settingsWindow.Closed -= OnSettingsClosed;
        }

        _settingsWindow = null;
    }

    /// <summary>Every change of the settings is applied at once and saved (§14).</summary>
    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        var old = _settings;

        // the ".00" button belongs to the tape, not the Settings window: keep its state
        _settings = settings with { UniformAmounts = old.UniformAmounts };

        _themeService.Apply(_settings);
        RefreshThemeResources();

        if (old.ZoomPercent != _settings.ZoomPercent)
        {
            ScaleWindow(old.ZoomPercent, _settings.ZoomPercent);
        }

        if (old.TapeSide != _settings.TapeSide)
        {
            _windowService.SetTapeSide(_settings.TapeSide);
        }

        if (old.CheckForUpdates != _settings.CheckForUpdates)
        {
            if (_settings.CheckForUpdates)
            {
                _ = CheckForUpdatesAsync();
            }
            else
            {
                HideUpdate();
            }
        }

        if (old.TapeVisible != _settings.TapeVisible)
        {
            _windowService.SetCollapsed(!_settings.TapeVisible);
        }

        if (old.Numbers != _settings.Numbers)
        {
            _vm?.ApplyNumbers(_settings.Numbers);
            KeypadPanel.ShowCurrency(_settings.Numbers);
        }

        if (old.NarrowTapeShows != _settings.NarrowTapeShows)
        {
            TapePanel.NarrowTapeShows = _settings.NarrowTapeShows;
        }

        if (old.UniformLeadingZeros != _settings.UniformLeadingZeros)
        {
            _vm?.ApplyUniformLeadingZeros(_settings.UniformLeadingZeros);
        }

        if (old.SeeThrough != _settings.SeeThrough)
        {
            _seeThrough.Enabled = _settings.SeeThrough;
        }

        if (old.SeeThroughPercent != _settings.SeeThroughPercent)
        {
            _seeThrough.OpacityPercent = (byte)_settings.SeeThroughPercent;
        }

        // the list of the programs Windows starts is the truth (§13)
        if (old.StartWithWindows != _settings.StartWithWindows)
        {
            StartupService.SetEnabled(_settings.StartWithWindows, ExecutablePath);
        }

        SaveSettings();
    }

    /// <summary>The exe of the app; the registry needs the whole path.</summary>
    private static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "HCalc.App.exe");

    /// <summary>
    /// The tapes folder changed (§8.1): the old tape stays where it is, a fresh tape is
    /// started in the new folder and the saved tapes list leaves the screen.
    /// </summary>
    private void OnSettingsTapesFolderChanged(object? sender, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || _vm is null)
        {
            return;
        }

        _vm.SwitchTapesFolder(folder);
        _settings = _settings with { TapesFolder = folder };
        HideSavedTapes();

        if (!TryCreateFolder(folder))
        {
            ShowBanner("The tapes folder cannot be written. Your tape is kept safe and saved as soon as it works again.");
        }

        SaveSettings();
    }

    // ---- the saved tapes list (§8.5) ----

    private void OnSavedTapesAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ToggleSavedTapes();
        args.Handled = true;
    }

    /// <summary>☰ in the tape header asks for the list; Ctrl+O toggles it.</summary>
    private void OnSavedTapesRequested(object? sender, EventArgs e) => ShowSavedTapes();

    private void OnSavedTapesClose(object? sender, EventArgs e) => HideSavedTapes();

    private bool IsSavedTapesOpen => SavedTapesOverlay.Visibility == Visibility.Visible;

    private void ToggleSavedTapes()
    {
        if (IsSavedTapesOpen)
        {
            HideSavedTapes();
        }
        else
        {
            ShowSavedTapes();
        }
    }

    /// <summary>
    /// Overlays the tape with the list of the saved tapes. The list takes the keyboard
    /// (Panel mode) and hands it back when it closes.
    /// </summary>
    private void ShowSavedTapes()
    {
        if (_vm is null || IsSavedTapesOpen)
        {
            return;
        }

        _modeBeforePanel = _vm.InputMode;
        _vm.InputMode = InputMode.Panel;
        SavedTapes.RefreshList();
        SavedTapesOverlay.Visibility = Visibility.Visible;
        SavedTapes.FocusSearch();
    }

    private void HideSavedTapes()
    {
        if (!IsSavedTapesOpen)
        {
            return;
        }

        SavedTapesOverlay.Visibility = Visibility.Collapsed;

        // a tape that was opened from the list has already taken the mode back to
        // Calculator; only an untouched panel gives back the mode it took away
        if (_vm is not null && _vm.InputMode == InputMode.Panel)
        {
            _vm.InputMode = _modeBeforePanel;
        }

        // the calculator takes the keyboard back
        RootGrid.Focus(FocusState.Programmatic);
    }

    // ---- the quick switch (§8.6) ----

    private void OnQuickSwitchAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;

        if (_vm is null)
        {
            return;
        }

        var backwards = IsShiftDown();
        if (_quickSwitchActive)
        {
            CycleQuickSwitch(backwards);
        }
        else
        {
            BeginQuickSwitch(backwards);
        }
    }

    /// <summary>
    /// Ctrl+Tab shows the tapes that were used last and highlights one of them, like
    /// Alt+Tab: the tape that is open sits at the top and the highlight starts past it.
    /// Releasing Ctrl opens the highlighted tape.
    /// </summary>
    private void BeginQuickSwitch(bool backwards)
    {
        if (_vm is null || _session is null)
        {
            return;
        }

        var items = new List<TapeSummary>();
        var byPath = _session.Store.List().ToDictionary(s => s.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var path in _vm.RecentTapes)
        {
            if (byPath.TryGetValue(path, out var summary))
            {
                items.Add(summary);
            }
        }

        // there has to be a tape to switch to
        var currentPath = _session.Current.Path;
        if (!items.Any(s => !string.Equals(s.Path, currentPath, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        _quickSwitchItems = items;
        _quickSwitchActive = true;
        _modeBeforeQuickSwitch = _vm.InputMode;
        _vm.InputMode = InputMode.Panel;

        var currentAtTop = currentPath is not null
            && string.Equals(items[0].Path, currentPath, StringComparison.OrdinalIgnoreCase);
        _quickSwitchIndex = backwards ? items.Count - 1 : currentAtTop ? 1 : 0;

        QuickSwitchList.ItemsSource = items.Select(s => s.DisplayName).ToList();
        QuickSwitchOverlay.Visibility = Visibility.Visible;
        UpdateQuickSwitchSelection();
    }

    private void CycleQuickSwitch(bool backwards)
    {
        if (_quickSwitchItems.Count == 0)
        {
            return;
        }

        _quickSwitchIndex = backwards
            ? (_quickSwitchIndex - 1 + _quickSwitchItems.Count) % _quickSwitchItems.Count
            : (_quickSwitchIndex + 1) % _quickSwitchItems.Count;
        UpdateQuickSwitchSelection();
    }

    private void UpdateQuickSwitchSelection()
    {
        QuickSwitchList.SelectedIndex = _quickSwitchIndex;
        if (_quickSwitchIndex >= 0 && _quickSwitchIndex < QuickSwitchList.Items.Count)
        {
            QuickSwitchList.ScrollIntoView(QuickSwitchList.Items[_quickSwitchIndex]);
        }
    }

    /// <summary>Releasing Ctrl opens the highlighted tape; Esc and a lost window cancel.</summary>
    private void EndQuickSwitch(bool commit)
    {
        if (!_quickSwitchActive)
        {
            return;
        }

        _quickSwitchActive = false;
        QuickSwitchOverlay.Visibility = Visibility.Collapsed;

        var path = _quickSwitchIndex >= 0 && _quickSwitchIndex < _quickSwitchItems.Count
            ? _quickSwitchItems[_quickSwitchIndex].Path
            : null;
        _quickSwitchItems = [];

        // a tape that was opened has already taken the mode back to Calculator
        if (_vm is not null && _vm.InputMode == InputMode.Panel)
        {
            _vm.InputMode = _modeBeforeQuickSwitch;
        }

        if (commit && path is not null && _vm is not null && _session is not null
            && !string.Equals(path, _session.Current.Path, StringComparison.OrdinalIgnoreCase))
        {
            _vm.OpenTape(path);
        }
    }

    /// <summary>
    /// Shows the pin state on the title bar button: an outline pin when not pinned, a filled
    /// pin in the accent colour when pinned, and a tooltip that says what a click will do.
    /// </summary>
    private void UpdatePinButton(bool pinned)
    {
        PinIcon.Glyph = pinned ? "" : "";
        PinButton.Foreground = (Brush)Application.Current.Resources[
            pinned ? "HcAccentText" : "HcSecondaryText"];
        ToolTipService.SetToolTip(PinButton, pinned ? "Unpin (Ctrl+T)" : "Pin on top (Ctrl+T)");
    }

    private void TogglePin()
    {
        _windowService.IsPinned = !_windowService.IsPinned;
        UpdatePinButton(_windowService.IsPinned);

        // the pin is part of what the window remembers (§5)
        _settings = _settings with { Pinned = _windowService.IsPinned };
        SaveSettings();

        // the icon in the tray shows the same state (§13)
        var app = (App)Application.Current;
        app.IsPinned = _windowService.IsPinned;
        app.Tray?.SetPinned(_windowService.IsPinned);
    }

    // ---- the rename of the open tape (F2) ----

    private void OnRenameAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        TapePanel.BeginRename();
        args.Handled = true;
    }

    /// <summary>
    /// The keys of the calculator (§11). The window only handles them in Calculator mode:
    /// in the other modes the focused text box or panel takes them. The overlays take Esc
    /// first, whatever has the focus.
    /// </summary>
    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        if (_quickSwitchActive && e.Key == VirtualKey.Escape)
        {
            EndQuickSwitch(commit: false);
            e.Handled = true;
            return;
        }

        if (IsSavedTapesOpen && e.Key == VirtualKey.Escape)
        {
            HideSavedTapes();
            e.Handled = true;
            return;
        }

        if (_vm.InputMode != InputMode.Calculator)
        {
            return;
        }

        var command = CommandForKey(e.Key);
        if (command is null)
        {
            return;
        }

        // the clipboard keys are the window's business: the text is read before it is pasted
        if (command == "copy")
        {
            _vm.CopyResult();
            e.Handled = true;
            return;
        }

        if (command == "paste")
        {
            ReadClipboardAndPaste();
            e.Handled = true;
            return;
        }

        _vm.KeyCommand.Execute(command);
        e.Handled = true;
    }

    private void OnRootKeyUp(object sender, KeyRoutedEventArgs e)
    {
        // the quick switch opens the highlighted tape when Ctrl is released (§8.6)
        if (!_quickSwitchActive || e.Key != VirtualKey.Control)
        {
            return;
        }

        e.Handled = true;
        EndQuickSwitch(commit: true);
    }

    /// <summary>Reads the clipboard and pastes the numbers it holds (§10).</summary>
    private async void ReadClipboardAndPaste()
    {
        if (_vm is null)
        {
            return;
        }

        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text))
            {
                return;
            }

            var text = await content.GetTextAsync();
            _vm.PasteFromClipboard(text);
        }
        catch (Exception)
        {
            // the clipboard can be held by another window; pasting is never worth a crash
        }
    }

    /// <summary>The key of the keypad that belongs to a key of the keyboard, or null.</summary>
    private static string? CommandForKey(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Escape:
                return "C";

            case VirtualKey.Delete:
                // Ctrl+Delete deletes the last line of the tape (§7.4); Delete alone is CE
                return IsControlDown() ? "delete-last" : "CE";

            case VirtualKey.Back:
                return "back";

            case VirtualKey.Enter:
                return "=";

            case VirtualKey.F9:
                return "neg";

            case VirtualKey.Decimal:
                return ".";

            case VirtualKey.Add:
                return "+";

            case VirtualKey.Subtract:
                return "-";

            case VirtualKey.Multiply:
                return "*";

            case VirtualKey.Divide:
                return "/";

            case VirtualKey.Separator:
                // the comma is the thousands separator: it is ignored in an entry
                return null;

            case VirtualKey.N:
                // Ctrl+N is a new tape, like C (§11)
                return IsControlDown() ? "C" : null;

            case VirtualKey.C:
                // Ctrl+C copies the result (§10)
                return IsControlDown() ? "copy" : null;

            case VirtualKey.V:
                // Ctrl+V pastes numbers in (§10)
                return IsControlDown() ? "paste" : null;

            case VirtualKey.Z:
                // Ctrl+Z steps back in the tape (§7.4)
                return IsControlDown() ? "undo" : null;

            case VirtualKey.Y:
                // Ctrl+Y steps forward again (§7.4)
                return IsControlDown() ? "redo" : null;

            case VirtualKey.Tab:
                // Tab edits the label of the line that is being typed (§7.3)
                return "label";
        }

        // the keys of the keyboard layout that have no name of their own: the "=", the "-"
        // and the "." of most layouts
        switch ((int)key)
        {
            case 0xBB:
                return IsShiftDown() ? "+" : "=";

            case 0xBD:
                return "-";

            case 0xBE:
                return ".";

            case 0xBF:
                // "/" divides; Shift+"/" is "?" and does nothing
                return IsShiftDown() ? null : "/";
        }

        // the digits of the main keyboard and of the numpad
        var code = (int)key;
        if (code is >= 0x30 and <= 0x39)
        {
            return DigitKey(code - 0x30);
        }

        if (code is >= 0x60 and <= 0x69)
        {
            return DigitKey(code - 0x60);
        }

        return null;
    }

    /// <summary>
    /// A digit of the keyboard. The shifted digits are the symbols: the percent sign and
    /// the times sign.
    /// </summary>
    private static string? DigitKey(int digit)
    {
        if (!IsShiftDown())
        {
            return digit.ToString(CultureInfo.InvariantCulture);
        }

        return digit switch
        {
            5 => "%",
            8 => "*",
            _ => null,
        };
    }

    private static bool IsShiftDown() => IsKeyDown(VirtualKeyShift);

    private static bool IsControlDown() => IsKeyDown(VirtualKeyControl);

    private static bool IsKeyDown(int virtualKey) => (GetKeyState(virtualKey) & 0x8000) != 0;

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
