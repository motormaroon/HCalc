using HCalc.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HCalc.App.Views;

/// <summary>
/// The keypad panel: the expression line, the display and the keys (§5, §11). The keys
/// send their key to the view model; the keyboard of the window does the same.
/// </summary>
public sealed partial class KeypadView : UserControl
{
    /// <summary>How long a press on the currency key lasts before it opens the currency menu.</summary>
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer _holdTimer = new() { Interval = HoldTime };

    /// <summary>True when a hold opened the menu: the click of the release is not a toggle.</summary>
    private bool _heldOpen;

    public KeypadView()
    {
        InitializeComponent();

        // WinUI raises Holding for touch and pen only; a mouse press is timed here. The button
        // handles the pointer events itself, so the handlers ask for handled ones too.
        _holdTimer.Tick += OnHoldTimerTick;
        CurrencyKey.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            _heldOpen = false;
            _holdTimer.Start();
        }), true);
        CurrencyKey.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => _holdTimer.Stop()), true);
        CurrencyKey.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => _holdTimer.Stop()), true);
        CurrencyKey.AddHandler(PointerExitedEvent, new PointerEventHandler((_, _) => _holdTimer.Stop()), true);
    }

    /// <summary>The currency key was clicked: amounts as money or plain.</summary>
    public event EventHandler? CurrencyToggled;

    /// <summary>A currency was picked from the menu of the currency key.</summary>
    public event EventHandler<Currency>? CurrencyChosen;

    /// <summary>
    /// Shows the currency on its key: the symbol, in the accent colour while amounts are shown
    /// as money. Called again after a theme change, which swaps the brushes.
    /// </summary>
    public void ShowCurrency(NumberDisplay numbers)
    {
        CurrencyKey.Content = NumberDisplay.SymbolOf(numbers.Currency);
        CurrencyKey.Foreground = (Brush)Application.Current.Resources[
            numbers.ShowCurrency ? "HcAccentText" : "HcText"];
        RupeeItem.IsChecked = numbers.Currency == Currency.Rupee;
        DollarItem.IsChecked = numbers.Currency == Currency.Dollar;
    }

    private void OnHoldTimerTick(object? sender, object e)
    {
        _holdTimer.Stop();
        _heldOpen = true;
        FlyoutBase.ShowAttachedFlyout(CurrencyKey);
    }

    private void OnCurrencyClick(object sender, RoutedEventArgs e)
    {
        _holdTimer.Stop();
        OnKeyClick(sender, e);

        if (_heldOpen)
        {
            _heldOpen = false;
            return;
        }

        CurrencyToggled?.Invoke(this, EventArgs.Empty);
    }

    private void OnCurrencyRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        _holdTimer.Stop();
        FlyoutBase.ShowAttachedFlyout(CurrencyKey);
        e.Handled = true;
    }

    private void OnCurrencyItemClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string tag && Enum.TryParse<Currency>(tag, out var currency))
        {
            CurrencyChosen?.Invoke(this, currency);
        }
    }

    /// <summary>
    /// A key was pressed. The keypad must not keep the keyboard: the window handles the
    /// keys of the calculator (§11), and a focused key would swallow the Enter.
    /// </summary>
    private void OnKeyClick(object sender, RoutedEventArgs e)
    {
        if (FindFocusHost(this) is FrameworkElement host)
        {
            host.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>The closest ancestor that can take the focus.</summary>
    private static FrameworkElement? FindFocusHost(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is FrameworkElement frameworkElement && frameworkElement.IsTabStop)
            {
                return frameworkElement;
            }

            element = (element as FrameworkElement)?.Parent;
        }

        return null;
    }
}
