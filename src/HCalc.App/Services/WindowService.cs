using System.Runtime.InteropServices;
using HCalc.Core;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace HCalc.App.Services;

/// <summary>
/// Thin wrapper around the WinUI window: always-on-top, the custom title bar and the
/// passthrough regions that keep title-bar buttons clickable inside the drag region.
/// </summary>
public sealed class WindowService
{
    private readonly Window _window;
    private readonly List<FrameworkElement> _passthroughButtons = [];
    private FrameworkElement? _dragRegion;
    private double _lastScale = double.NaN;

    public WindowService(Window window)
    {
        _window = window;
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        WindowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(Hwnd);
        AppWindow = AppWindow.GetFromWindowId(WindowId);

        AppWindow.Changed += OnAppWindowChanged;
    }

    /// <summary>The native window handle.</summary>
    public IntPtr Hwnd { get; }

    /// <summary>The WinUI window id (needed by <see cref="InputNonClientPointerSource"/>).</summary>
    public WindowId WindowId { get; }

    /// <summary>The WinUI <see cref="Microsoft.UI.Windowing.AppWindow"/>.</summary>
    public AppWindow AppWindow { get; }

    /// <summary>The window this service drives.</summary>
    public Window Window => _window;

    /// <summary>Raised whenever <see cref="IsPinned"/> changes.</summary>
    public event EventHandler? PinChanged;

    private bool _isPinned;

    /// <summary>Whether the window floats above other windows (wraps <c>OverlappedPresenter.IsAlwaysOnTop</c>).</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value)
            {
                return;
            }

            _isPinned = value;
            ApplyAlwaysOnTop(value);
            PinChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Turns always-on-top on or off. The presenter is fetched, changed and handed back to
    /// the window, so the change is applied whether the presenter is a live object or a copy.
    /// </summary>
    private void ApplyAlwaysOnTop(bool value)
    {
        var presenter = AppWindow.Presenter as OverlappedPresenter;
        if (presenter is null)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            presenter = AppWindow.Presenter as OverlappedPresenter;
        }

        if (presenter is null)
        {
            return;
        }

        presenter.IsAlwaysOnTop = value;
        AppWindow.SetPresenter(presenter);
    }

    /// <summary>Makes <paramref name="dragRegion"/> the window's drag region.</summary>
    public void UseCustomTitleBar(UIElement dragRegion)
    {
        _dragRegion = dragRegion as FrameworkElement;
        _window.ExtendsContentIntoTitleBar = true;
        _window.SetTitleBar(dragRegion);
    }

    /// <summary>
    /// Marks the given title-bar buttons as clickable: they are excluded from the caption
    /// (drag) region and declared as passthrough regions, in physical pixels.
    /// </summary>
    public void SetPassthroughRegions(IEnumerable<FrameworkElement> buttons)
    {
        _passthroughButtons.Clear();
        _passthroughButtons.AddRange(buttons);
        ApplyPassthroughRegions();
    }

    /// <summary>Recomputes the passthrough/caption regions (call after a size, DPI or zoom change).</summary>
    public void ApplyPassthroughRegions()
    {
        if (_passthroughButtons.Count == 0)
        {
            return;
        }

        var passthrough = new List<RectInt32>();
        foreach (var button in _passthroughButtons)
        {
            var rect = GetPhysicalRect(button);
            if (rect is not null)
            {
                passthrough.Add(rect.Value);
            }
        }

        if (passthrough.Count == 0)
        {
            return;
        }

        var source = InputNonClientPointerSource.GetForWindowId(WindowId);
        source.SetRegionRects(NonClientRegionKind.Passthrough, passthrough.ToArray());
        source.SetRegionRects(NonClientRegionKind.Caption, GetCaptionRects(passthrough).ToArray());
        _lastScale = CurrentScale();
    }

    /// <summary>The physical-pixel rect of <paramref name="element"/> relative to the window's top-left corner.</summary>
    private RectInt32? GetPhysicalRect(FrameworkElement element)
    {
        if (element.XamlRoot is null || element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            return null;
        }

        var origin = element.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
        var scale = element.XamlRoot.RasterizationScale;

        return new RectInt32(
            (int)Math.Round(origin.X * scale),
            (int)Math.Round(origin.Y * scale),
            (int)Math.Round(element.ActualWidth * scale),
            (int)Math.Round(element.ActualHeight * scale));
    }

    /// <summary>
    /// The caption (drag) region: the title row, minus the columns occupied by the
    /// passthrough buttons.
    /// </summary>
    private List<RectInt32> GetCaptionRects(List<RectInt32> passthrough)
    {
        var band = _dragRegion is null ? null : GetPhysicalRect(_dragRegion);
        if (band is null)
        {
            return [];
        }

        var rects = new List<RectInt32>();
        var ordered = passthrough.OrderBy(r => r.X).ToList();
        var left = band.Value.X;
        var right = band.Value.X + band.Value.Width;

        var cursor = left;
        foreach (var excluded in ordered)
        {
            if (excluded.X > cursor)
            {
                rects.Add(new RectInt32(cursor, band.Value.Y, excluded.X - cursor, band.Value.Height));
            }

            cursor = Math.Max(cursor, excluded.X + excluded.Width);
        }

        if (right > cursor)
        {
            rects.Add(new RectInt32(cursor, band.Value.Y, right - cursor, band.Value.Height));
        }

        return rects;
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        // the last normal place and size: what is saved even when the window is minimized
        // or maximized at the moment it closes
        if ((args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange) && IsNormalState())
        {
            _normalPlacement = CurrentPlacement();
        }

        if (args.DidSizeChange || CurrentScale() != _lastScale)
        {
            ApplyPassthroughRegions();
        }
    }

    // ---- the place and the size of the window (§5) ----

    /// <summary>The window width in effective pixels at 100 % zoom with the tape shown.</summary>
    public const int ExpandedWidthAt100 = 900;

    /// <summary>The window width in effective pixels at 100 % zoom with the tape hidden: the keypad.</summary>
    public const int CollapsedWidthAt100 = 324;

    /// <summary>The smallest expanded window in effective pixels at 100 % zoom: the tape stays readable.</summary>
    public const int MinExpandedWidthAt100 = 640;

    /// <summary>
    /// The buttons of the title bar in effective pixels: pin, swap, collapse and settings, 36
    /// each, minimize and close, 46 each, and a little room. They do not follow the zoom.
    /// </summary>
    private const int TitleButtonsWidth = 4 * 36 + 8 + 2 * 46 + 4;

    /// <summary>The smallest window height in effective pixels at 100 % zoom: the keypad stays usable.</summary>
    public const int MinHeightAt100 = 420;

    /// <summary>Raised when the tape changes sides.</summary>
    public event EventHandler<TapeSide>? TapeSideChanged;

    /// <summary>Raised when the tape is hidden or shown again.</summary>
    public event EventHandler<bool>? CollapsedChanged;

    private double _zoomFactor = 1.0;

    /// <summary>Which side the tape sits on (§5).</summary>
    public TapeSide TapeSide { get; private set; } = TapeSide.Left;

    /// <summary>True while the tape is hidden and only the keypad is shown (§5).</summary>
    public bool IsCollapsed { get; private set; }

    /// <summary>
    /// The window width in physical pixels with the tape shown: collapsing remembers it,
    /// expanding gives it back. Seeded from the settings before the first collapse.
    /// </summary>
    public int ExpandedWidth { get; set; }

    /// <summary>
    /// The number of physical pixels for one effective pixel: the window counts physical
    /// pixels, the layout effective ones.
    /// </summary>
    public double Scale
    {
        get
        {
            if (_window.Content is FrameworkElement root && root.XamlRoot is not null)
            {
                return root.XamlRoot.RasterizationScale;
            }

            // before the content is loaded the DPI of the monitor is the best guess
            return GetDpiForWindow(Hwnd) / 96.0;
        }
    }

    /// <summary>Moves the tape to the other side of the window (§5).</summary>
    public void SetTapeSide(TapeSide side)
    {
        if (TapeSide == side)
        {
            return;
        }

        TapeSide = side;
        TapeSideChanged?.Invoke(this, side);
    }

    /// <summary>
    /// Hides or shows the tape (§5). Collapsing shrinks the window to the width of the keypad
    /// and remembers the width it had; expanding gives that width back. The keypad stays
    /// where it is on the screen: the tape comes and goes on its own side.
    /// </summary>
    public void SetCollapsed(bool collapsed)
    {
        if (IsCollapsed == collapsed)
        {
            return;
        }

        IsCollapsed = collapsed;

        // where the window is now: the new minimum size below may already stretch it
        var before = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);

        int width;
        if (collapsed)
        {
            width = CollapsedWidth();
            if (before.Width > width)
            {
                ExpandedWidth = before.Width;
            }
        }
        else
        {
            var remembered = ExpandedWidth > 0 ? ExpandedWidth : Physical(ExpandedWidthAt100);
            width = Math.Max(remembered, Physical(MinExpandedWidthAt100));
        }

        ApplyMinimumSize();
        AppWindow.MoveAndResize(KeepKeypadInPlace(before, width, keepOnScreen: !collapsed));

        CollapsedChanged?.Invoke(this, collapsed);
    }

    /// <summary>
    /// The window at a new width with the keypad where it was: a tape on the left grows or
    /// shrinks the window to the left, a tape on the right to the right. A tape that would
    /// come out past the edge of the screen pushes the window back just enough to be seen.
    /// </summary>
    private RectInt32 KeepKeypadInPlace(RectInt32 before, int width, bool keepOnScreen)
    {
        var x = TapeSide == TapeSide.Left ? before.X + before.Width - width : before.X;

        if (keepOnScreen && IsNormalState())
        {
            var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            x = Math.Clamp(x, work.X, Math.Max(work.X, work.X + work.Width - width));
        }

        return new RectInt32(x, before.Y, width, before.Height);
    }

    /// <summary>
    /// Where the window is and how big it is (physical pixels). A minimized or maximized
    /// window gives its last normal place and size: Windows reports a minimized window at
    /// -32000, -32000 the size of its title bar, which is no place to come back to.
    /// </summary>
    public WindowPlacement SavePlacement()
    {
        if (IsNormalState())
        {
            _normalPlacement = CurrentPlacement();
        }

        return _normalPlacement ?? CurrentPlacement();
    }

    /// <summary>The last place and size the window had while it was neither minimized nor maximized.</summary>
    private WindowPlacement? _normalPlacement;

    private WindowPlacement CurrentPlacement()
    {
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        return new WindowPlacement(position.X, position.Y, size.Width, size.Height);
    }

    /// <summary>True when the window is shown as a normal window: not minimized, not maximized.</summary>
    private bool IsNormalState()
        => AppWindow.Presenter is not OverlappedPresenter presenter
            || presenter.State == OverlappedPresenterState.Restored;

    /// <summary>
    /// Puts the window back where it was (§5). A window that is no longer on a screen comes
    /// back on the nearest one, and it never hangs over the edge of the work area: the whole
    /// title bar stays reachable. A window larger than the work area is shrunk to fit.
    /// </summary>
    public void RestorePlacement(WindowPlacement? placement)
    {
        if (placement is null || !placement.IsUsable)
        {
            return;
        }

        // a collapsed window is as wide as the keypad, whatever width was saved: the keypad
        // keeps its place, as when the tape is collapsed
        if (IsCollapsed && placement.Width != CollapsedWidth())
        {
            var keypadWidth = CollapsedWidth();
            var keypadX = TapeSide == TapeSide.Left ? placement.X + placement.Width - keypadWidth : placement.X;
            placement = placement with { X = keypadX, Width = keypadWidth };
        }

        var wanted = new RectInt32(placement.X, placement.Y, placement.Width, placement.Height);
        var display = DisplayArea.GetFromRect(wanted, DisplayAreaFallback.Nearest);
        var work = display.WorkArea;

        var width = Math.Min(placement.Width, work.Width);
        var height = Math.Min(placement.Height, work.Height);
        var x = Math.Clamp(placement.X, work.X, work.X + work.Width - width);
        var y = Math.Clamp(placement.Y, work.Y, work.Y + work.Height - height);

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    /// <summary>
    /// The smallest the window may be, scaled with the zoom so the keypad stays legible at
    /// 200 % (§5). In physical pixels, as the presenter counts them.
    /// </summary>
    public void SetMinimumSize(int zoomPercent)
    {
        _zoomFactor = Math.Clamp(zoomPercent, 80, 200) / 100.0;
        ApplyMinimumSize();
    }

    /// <summary>
    /// The width of the collapsed window in physical pixels: the keypad, but never so narrow
    /// that the title bar buttons do not fit. A
    /// small calculator size leaves the window a little wider than the keypad, on the tape's side.
    /// </summary>
    public int CollapsedWidth()
    {
        var titleBar = (int)Math.Round(TitleButtonsWidth * Scale);
        return Math.Max(Physical(CollapsedWidthAt100), titleBar);
    }

    /// <summary>A size in effective pixels at 100 % zoom as physical pixels at the current zoom.</summary>
    private int Physical(double effectiveAt100) => (int)Math.Round(effectiveAt100 * _zoomFactor * Scale);

    /// <summary>
    /// Writes the minimum sizes to the presenter. The minimum width follows the collapse
    /// state: the collapsed window is as narrow as the keypad.
    /// </summary>
    private void ApplyMinimumSize()
    {
        var presenter = AppWindow.Presenter as OverlappedPresenter;
        if (presenter is null)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            presenter = AppWindow.Presenter as OverlappedPresenter;
        }

        if (presenter is null)
        {
            return;
        }

        // no maximize (§5): a calculator beside other work has no use for it. Windows keeps a
        // greyed maximize button while minimize is allowed, so its title bar goes altogether
        // (the border stays for resizing) and HCalc draws its own minimize and close: the
        // title bar then fits over the keypad at every calculator size
        presenter.IsMaximizable = false;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        presenter.PreferredMinimumWidth = IsCollapsed ? CollapsedWidth() : Physical(MinExpandedWidthAt100);

        // a collapsed window cannot be made wider: it would only add an empty strip
        presenter.PreferredMaximumWidth = IsCollapsed ? CollapsedWidth() : null;
        presenter.PreferredMinimumHeight = Physical(MinHeightAt100);
        AppWindow.SetPresenter(presenter);
    }

    private double CurrentScale() => Scale;

    /// <summary>
    /// Puts another window right beside this one (§14), on the side with more room on the
    /// screen: left of a window towards the right of the screen, right of one towards the
    /// left. Its top lines up with this window's when this window sits in the upper half of
    /// the screen, its bottom when in the lower half. It is made as tall as this window, so
    /// both line up anyway, unless the screen edge moves it. It always stays on the screen.
    /// The visible edges are lined up, not the window rectangles, which include the
    /// invisible resize borders.
    /// Call it before the other window is shown (its borders are then estimated from this
    /// window's) and again after (its own borders are known then).
    /// </summary>
    /// <param name="following">
    /// True when this window moved or changed size and the other follows it: the other keeps
    /// the side it is on, so it does not jump across while this window is dragged past the
    /// middle of the screen, and changes side only when there is no room left on it.
    /// </param>
    public void PlaceBeside(AppWindow other, IntPtr otherHwnd, bool following = false)
    {
        var me = VisibleBounds(Hwnd, out _);
        VisibleBounds(otherHwnd, out var insets);
        if (insets == default)
        {
            VisibleBounds(Hwnd, out var mine);
            insets = mine with { Top = 0 };
        }

        // as tall as this window, measured by what is seen
        var size = other.Size;
        var width = size.Width - insets.Left - insets.Right;
        var height = me.Bottom - me.Top;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

        var roomLeft = me.Left - work.X;
        var roomRight = work.X + work.Width - me.Right;
        var onLeft = following && _besideOnLeft is { } side
            ? (side ? roomLeft >= width || roomLeft >= roomRight : roomRight < width && roomLeft > roomRight)
            : roomLeft >= roomRight;
        _besideOnLeft = onLeft;
        var x = onLeft ? me.Left - width : me.Right;

        var upperHalf = (me.Top + me.Bottom) / 2 < work.Y + work.Height / 2;
        var y = upperHalf ? me.Top : me.Bottom - height;

        x = Math.Clamp(x, work.X, Math.Max(work.X, work.X + work.Width - width));
        y = Math.Clamp(y, work.Y, Math.Max(work.Y, work.Y + work.Height - height));
        // one call: moving and resizing apart would show the window half-way between the two
        other.MoveAndResize(new RectInt32(x - insets.Left, y - insets.Top, size.Width, height + insets.Top + insets.Bottom));
    }

    /// <summary>The side the window placed by <see cref="PlaceBeside"/> is on: left of this one, or right.</summary>
    private bool? _besideOnLeft;

    /// <summary>Whether the window is shown in its normal state: not minimized, not hidden in the tray.</summary>
    public bool IsShownNormally => AppWindow.IsVisible && IsNormalState();

    /// <summary>
    /// The part of a window that is seen, and how much of its rectangle around it is the
    /// invisible resize border. Without the frame bounds of DWM, the whole rectangle.
    /// </summary>
    private static Edges VisibleBounds(IntPtr hwnd, out Edges insets)
    {
        GetWindowRect(hwnd, out var rect);
        if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out var frame, Marshal.SizeOf<Edges>()) != 0
            || frame.Right <= frame.Left)
        {
            insets = default;
            return rect;
        }

        insets = new Edges(frame.Left - rect.Left, frame.Top - rect.Top, rect.Right - frame.Right, rect.Bottom - frame.Bottom);
        return frame;
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct Edges(int Left, int Top, int Right, int Bottom);

    private const int DwmwaExtendedFrameBounds = 9;

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Edges value, int size);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Edges rect);

    /// <summary>
    /// Minimizes or closes the window the way the buttons of Windows do: the close goes
    /// through the same closing event as Alt+F4, so the tray and the session save still apply.
    /// </summary>
    public void SystemCommand(SystemCommandKind command)
        => PostMessage(Hwnd, WmSysCommand, (IntPtr)(int)command, IntPtr.Zero);

    private const uint WmSysCommand = 0x0112;

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}

/// <summary>The window commands of Windows the title bar buttons send (WM_SYSCOMMAND).</summary>
public enum SystemCommandKind
{
    Minimize = 0xF020,
    Close = 0xF060,
}
