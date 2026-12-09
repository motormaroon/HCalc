using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using HCalc.App.Services;
using HCalc.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace HCalc.App.Views;

/// <summary>
/// The settings of the app (§14): a small window that is not modal and shares the theme of
/// the app. Every change is handed to the main window at once, which applies it and saves it.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>The width of the window in effective pixels; no size setting changes it.</summary>
    private const int BaseWidth = 360;

    /// <summary>The height of the window in effective pixels until it is placed beside the calculator, which gives it the calculator's height; the content scrolls.</summary>
    private const int BaseHeight = 480;

    /// <summary>The preset accents the owner can pick (§6).</summary>
    private static readonly string[] PresetAccents =
    [
        "#4CC2FF",
        "#0078D4",
        "#00B7C3",
        "#107C10",
        "#498205",
        "#CA5010",
        "#D13438",
        "#8764B8",
    ];

    private AppSettings _current;
    private string _accentHexDraft = "";

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();

        _current = settings;
        _accentHexDraft = settings.AccentHex ?? "";

        // the controls of Windows itself follow the theme of the app (§6), and so does the
        // title bar of the window: it would otherwise follow the mode of Windows
        RootGrid.RequestedTheme = ThemeService.ElementThemeFor(_current.Theme);
        ApplyTitleBarTheme(RootGrid.RequestedTheme);

        var presenter = AppWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter;
        if (presenter is not null)
        {
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            AppWindow.SetPresenter(presenter);
        }

        RootGrid.Loaded += OnLoaded;
        FillShortcuts();
        var scale = DpiScale();
        AppWindow.Resize(new SizeInt32((int)Math.Round(BaseWidth * scale), (int)Math.Round(BaseHeight * scale)));
    }

    /// <summary>The owner changed something: the new settings are handed over at once.</summary>
    public event EventHandler<AppSettings>? SettingsChanged;

    /// <summary>The owner chose another folder for the tapes (§8.1).</summary>
    public event EventHandler<string>? TapesFolderChanged;

    /// <summary>Shows the given zoom, without raising a change for it.</summary>
    public void ShowZoom(int percent)
    {
        ZoomSlider.ValueChanged -= OnZoomChanged;
        ZoomSlider.Value = Math.Clamp(percent, 80, 200);
        ZoomText.Text = $"{ZoomSlider.Value} %";
        ZoomSlider.ValueChanged += OnZoomChanged;
    }

    /// <summary>Shows a change the currency key made, without raising a change for it.</summary>
    public void ShowNumbers(NumberDisplay numbers)
    {
        _current = _current with { Numbers = numbers };
        ShowCurrencySwitch.Toggled -= OnSettingChanged;
        CurrencyCombo.SelectionChanged -= OnSelectionChanged;
        ShowCurrencySwitch.IsOn = numbers.ShowCurrency;
        CurrencyCombo.SelectedIndex = numbers.Currency == Currency.Dollar ? 1 : 0;
        ShowCurrencySwitch.Toggled += OnSettingChanged;
        CurrencyCombo.SelectionChanged += OnSelectionChanged;
    }

    /// <summary>Shows the tape text size, without raising a change for it (Ctrl + and Ctrl − change it too).</summary>
    public void ShowTapeTextSize(int percent)
    {
        TapeTextSlider.ValueChanged -= OnTapeTextChanged;
        TapeTextSlider.Value = Math.Clamp(percent, 80, 200);
        TapeTextText.Text = $"{TapeTextSlider.Value} %";
        TapeTextSlider.ValueChanged += OnTapeTextChanged;
    }

    /// <summary>
    /// Makes the XAML look every ThemeResource up again: the theme is flipped to the opposite
    /// and back within one layout pass, so nothing of it is seen.
    /// </summary>
    public void RefreshTheme(ElementTheme wanted)
    {
        var opposite = RootGrid.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        RootGrid.RequestedTheme = opposite;
        RootGrid.RequestedTheme = wanted;
        ApplyTitleBarTheme(wanted);
    }

    /// <summary>The title bar of the window in the theme of the app.</summary>
    private void ApplyTitleBarTheme(ElementTheme theme)
        => AppWindow.TitleBar.PreferredTheme = theme switch
        {
            ElementTheme.Dark => Microsoft.UI.Windowing.TitleBarTheme.Dark,
            ElementTheme.Light => Microsoft.UI.Windowing.TitleBarTheme.Light,
            _ => Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode,
        };

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnLoaded;

        ThemeCombo.SelectedIndex = _current.Theme switch
        {
            ThemeChoice.Light => 1,
            ThemeChoice.System => 2,
            _ => 0,
        };

        UseWindowsAccent.IsOn = string.IsNullOrWhiteSpace(_current.AccentHex);
        AccentHexBox.Text = _current.AccentHex ?? "";
        BuildSwatches();

        ShowZoom(_current.ZoomPercent);
        ShowTapeTextSize(_current.TapeTextPercent);

        TapeSideCombo.SelectedIndex = _current.TapeSide == TapeSide.Right ? 1 : 0;
        NarrowTapeCombo.SelectedIndex = (int)_current.NarrowTapeShows;

        ThousandsSeparators.IsOn = _current.Numbers.ThousandsSeparators;
        PlacesCombo.SelectedIndex = _current.Numbers.Places == DecimalPlaces.Fixed2 ? 1 : 0;
        ShowCurrencySwitch.IsOn = _current.Numbers.ShowCurrency;
        CurrencyCombo.SelectedIndex = _current.Numbers.Currency == Currency.Dollar ? 1 : 0;
        LeadingZerosSwitch.IsOn = _current.UniformLeadingZeros;

        TapesFolderText.Text = _current.TapesFolder ?? "Not chosen yet";
        ToolTipService.SetToolTip(TapesFolderText, _current.TapesFolder);

        SeeThroughSwitch.IsOn = _current.SeeThrough;
        OpacitySlider.Value = _current.SeeThroughPercent;
        OpacityText.Text = $"{_current.SeeThroughPercent} %";

        CloseToTraySwitch.IsOn = _current.CloseToTray;
        StartWithWindowsSwitch.IsOn = _current.StartWithWindows;
        CheckForUpdatesSwitch.IsOn = _current.CheckForUpdates;

        VersionText.Text = "HCalc " + Version();

        // the states are in place: from here on, every change is a change of the owner
        ThemeCombo.SelectionChanged += OnSelectionChanged;
        TapeSideCombo.SelectionChanged += OnSelectionChanged;
        NarrowTapeCombo.SelectionChanged += OnSelectionChanged;
        PlacesCombo.SelectionChanged += OnSelectionChanged;
        CurrencyCombo.SelectionChanged += OnSelectionChanged;
        ShowCurrencySwitch.Toggled += OnSettingChanged;
        LeadingZerosSwitch.Toggled += OnSettingChanged;
        UseWindowsAccent.Toggled += OnAccentModeChanged;
        AccentHexBox.TextChanged += OnAccentHexChanged;
        ZoomSlider.ValueChanged += OnZoomChanged;
        ThousandsSeparators.Toggled += OnSettingChanged;
        SeeThroughSwitch.Toggled += OnSettingChanged;
        OpacitySlider.ValueChanged += OnOpacityChanged;
        CloseToTraySwitch.Toggled += OnSettingChanged;
        StartWithWindowsSwitch.Toggled += OnSettingChanged;
        CheckForUpdatesSwitch.Toggled += OnSettingChanged;
    }

    /// <summary>The version of the app, as the assembly knows it.</summary>
    private static string Version()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "0.1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    /// <summary>The buttons with the preset accent colours.</summary>
    private void BuildSwatches()
    {
        AccentSwatches.Children.Clear();

        foreach (var hex in PresetAccents)
        {
            var button = new Button
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(
                    255,
                    byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))),
                Tag = hex,
            };

            ToolTipService.SetToolTip(button, hex);
            button.Click += OnSwatchClick;
            AccentSwatches.Children.Add(button);
        }
    }

    private void OnSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string hex)
        {
            return;
        }

        UseWindowsAccent.Toggled -= OnAccentModeChanged;
        AccentHexBox.TextChanged -= OnAccentHexChanged;

        UseWindowsAccent.IsOn = false;
        AccentHexBox.Text = hex;

        UseWindowsAccent.Toggled += OnAccentModeChanged;
        AccentHexBox.TextChanged += OnAccentHexChanged;

        _accentHexDraft = hex;
        AccentHexError.Visibility = Visibility.Collapsed;
        Apply();
    }

    private void OnAccentModeChanged(object sender, RoutedEventArgs e)
    {
        // picking the Windows accent clears the custom colour
        if (UseWindowsAccent.IsOn)
        {
            AccentHexBox.TextChanged -= OnAccentHexChanged;
            AccentHexBox.Text = "";
            _accentHexDraft = "";
            AccentHexError.Visibility = Visibility.Collapsed;
            AccentHexBox.TextChanged += OnAccentHexChanged;
        }

        Apply();
    }

    private void OnAccentHexChanged(object sender, TextChangedEventArgs e)
    {
        _accentHexDraft = (AccentHexBox.Text ?? "").Trim();

        if (_accentHexDraft.Length == 0)
        {
            // an empty field means the Windows accent, like the toggle
            AccentHexError.Visibility = Visibility.Collapsed;
            if (UseWindowsAccent.IsOn)
            {
                Apply();
            }

            return;
        }

        try
        {
            _accentHexDraft = Rgb.Parse(_accentHexDraft).ToHex();
            AccentHexError.Visibility = Visibility.Collapsed;
        }
        catch (FormatException)
        {
            // a colour that cannot be read keeps the one before it
            AccentHexError.Visibility = Visibility.Visible;
            return;
        }

        if (UseWindowsAccent.IsOn)
        {
            UseWindowsAccent.Toggled -= OnAccentModeChanged;
            UseWindowsAccent.IsOn = false;
            UseWindowsAccent.Toggled += OnAccentModeChanged;
        }

        Apply();
    }

    private void OnZoomChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        ZoomText.Text = $"{ZoomSlider.Value} %";
        Apply();
    }

    private void OnTapeTextChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        TapeTextText.Text = $"{TapeTextSlider.Value} %";
        Apply();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Apply();

    private void OnOpacityChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        OpacityText.Text = $"{OpacitySlider.Value} %";
        Apply();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e) => Apply();

    /// <summary>
    /// Puts the new settings together and hands them over. A hex colour that cannot be read
    /// keeps the accent the way it was.
    /// </summary>
    private void Apply()
    {
        var theme = ThemeCombo.SelectedIndex switch
        {
            1 => ThemeChoice.Light,
            2 => ThemeChoice.System,
            _ => ThemeChoice.Dark,
        };
        var side = TapeSideCombo.SelectedIndex == 1 ? TapeSide.Right : TapeSide.Left;
        var places = PlacesCombo.SelectedIndex == 1 ? DecimalPlaces.Fixed2 : DecimalPlaces.Auto;

        string? accent = null;
        if (!UseWindowsAccent.IsOn)
        {
            if (_accentHexDraft.Length == 0)
            {
                // neither the Windows accent nor a custom colour: keep what there was
                accent = _current.AccentHex;
            }
            else
            {
                try
                {
                    accent = Rgb.Parse(_accentHexDraft).ToHex();
                }
                catch (FormatException)
                {
                    accent = _current.AccentHex;
                }
            }
        }

        var settings = _current with
        {
            Theme = theme,
            AccentHex = accent,
            ZoomPercent = (int)ZoomSlider.Value,
            TapeTextPercent = (int)TapeTextSlider.Value,
            TapeSide = side,
            NarrowTapeShows = NarrowTapeCombo.SelectedIndex switch
            {
                1 => NarrowTapeShows.RunningTotals,
                2 => NarrowTapeShows.EntriesOnly,
                _ => NarrowTapeShows.Names,
            },
            Numbers = new NumberDisplay(
                ThousandsSeparators.IsOn,
                places,
                ShowCurrencySwitch.IsOn,
                CurrencyCombo.SelectedIndex == 1 ? Currency.Dollar : Currency.Rupee),
            UniformLeadingZeros = LeadingZerosSwitch.IsOn,
            SeeThrough = SeeThroughSwitch.IsOn,
            SeeThroughPercent = (int)OpacitySlider.Value,
            CloseToTray = CloseToTraySwitch.IsOn,
            StartWithWindows = StartWithWindowsSwitch.IsOn,
            CheckForUpdates = CheckForUpdatesSwitch.IsOn,
        };

        if (settings == _current)
        {
            return;
        }

        _current = settings;
        SettingsChanged?.Invoke(this, settings);
    }

    /// <summary>Lets the owner choose the folder of the tapes, as the first run does (§8.1).</summary>
    private async void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        string? picked;

        try
        {
            // the classic picker: after the App SDK picker (Microsoft.Windows.Storage.Pickers)
            // had been open once, Close() left this window behind as an empty black frame
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
            };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            picked = folder?.Path;
        }
        catch (Exception)
        {
            // the picker needs a window that is ready; without it nothing changes
            return;
        }

        if (string.IsNullOrWhiteSpace(picked)
            || string.Equals(picked, _current.TapesFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        TapesFolderText.Text = picked;
        ToolTipService.SetToolTip(TapesFolderText, picked);
        _current = _current with { TapesFolder = picked };
        TapesFolderChanged?.Invoke(this, picked);
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        var folder = _current.TapesFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // no file manager: nothing to do about it here
        }
    }

    /// <summary>The owner asked for an update check now (§14).</summary>
    public event EventHandler? CheckNowRequested;

    private void OnCheckNowClick(object sender, RoutedEventArgs e)
    {
        CheckNowButton.IsEnabled = false;
        UpdateStatusText.Text = "Checking…";
        CheckNowRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The line under "Check for updates": what the last check found and when. Ends a check now.</summary>
    public void ShowUpdateStatus(string text)
    {
        UpdateStatusText.Text = text;
        CheckNowButton.IsEnabled = true;
    }

    /// <summary>A newer version in About, as a link to its release page; null hides it (§14).</summary>
    public void ShowUpdate(AvailableUpdate? update)
    {
        UpdateLink.Visibility = update is null ? Visibility.Collapsed : Visibility.Visible;
        if (update is not null)
        {
            UpdateLink.Content = $"HCalc {update.Version} is available: download";
            UpdateLink.NavigateUri = new Uri(update.Url);
        }
    }

    /// <summary>The keyboard shortcuts of §11: the keys on the left, what they do on the right.</summary>
    private void FillShortcuts()
    {
        var keyBrush = (Brush)Application.Current.Resources["HcText"];
        var actionBrush = (Brush)Application.Current.Resources["HcSecondaryText"];
        var row = 0;

        foreach (var shortcut in KeyboardShortcuts.All)
        {
            ShortcutsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var keys = new TextBlock
            {
                Text = shortcut.KeysText,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = keyBrush,
            };
            var action = new TextBlock
            {
                Text = shortcut.Action,
                FontSize = 12,
                Foreground = actionBrush,
                TextWrapping = TextWrapping.Wrap,
            };

            Grid.SetRow(keys, row);
            Grid.SetRow(action, row);
            Grid.SetColumn(action, 1);
            ShortcutsGrid.Children.Add(keys);
            ShortcutsGrid.Children.Add(action);
            row++;
        }
    }

    /// <summary>
    /// Scrolls to the keyboard shortcuts (F1, here or in the calculator). A window that has just
    /// opened scrolls once its content is laid out.
    /// </summary>
    public void ShowShortcuts()
    {
        void Scroll() => ShortcutsTitle.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0,
            AnimationDesired = false,
        });

        if (ShortcutsTitle.IsLoaded)
        {
            Scroll();
            return;
        }

        void OnTitleLoaded(object sender, RoutedEventArgs e)
        {
            ShortcutsTitle.Loaded -= OnTitleLoaded;
            DispatcherQueue.TryEnqueue(Scroll);
        }

        ShortcutsTitle.Loaded += OnTitleLoaded;
    }

    private void OnHelpInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ShowShortcuts();
    }

    /// <summary>Esc closes the window; every change is already applied and saved (§14).</summary>
    private void OnEscapeInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        Close();
    }

    /// <summary>The DPI scale of the monitor the window is on.</summary>
    private double DpiScale()
        => GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
