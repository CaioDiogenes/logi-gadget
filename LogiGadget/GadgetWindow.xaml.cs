using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace LogiGadget;

public partial class GadgetWindow : Window
{
    private readonly IntPtr _desktop = FindWindow("Progman", null);
    private IntPtr _handle;

    public GadgetWindow()
    {
        InitializeComponent();
        // Owned by the desktop window: stays above the wallpaper even after Win+D.
        new WindowInteropHelper(this).Owner = _desktop;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    public bool IsAttachedToDesktop => IsWindow(_handle) && _desktop == FindWindow("Progman", null);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        // Never take focus (so clicks don't raise it), and stay out of Alt+Tab.
        var style = GetWindowLongPtr(_handle, GWL_EXSTYLE);
        SetWindowLongPtr(_handle, GWL_EXSTYLE, style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        RestorePosition();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        SendBehindWindows();
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        base.OnClosed(e);
    }

    private void SendBehindWindows() =>
        SetWindowPos(_handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);

    private void RestorePosition()
    {
        var area = SystemParameters.WorkArea;
        var saved = Settings.Load();
        Left = saved?.Left ?? area.Right - Width - 24;
        Top = saved?.Top ?? area.Top + 24;

        // The saved monitor may be gone.
        if (MonitorFromWindow(_handle, MONITOR_DEFAULTTONULL) == IntPtr.Zero)
        {
            Left = area.Right - Width - 24;
            Top = area.Top + 24;
        }
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(RestorePosition);

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        var (left, top) = (Left, Top);
        DragMove();
        SendBehindWindows();
        if (Left != left || Top != top) new Settings(Left, Top).Save();
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => (DataContext as GadgetViewModel)?.Refresh();

    private void OnMenuOpened(object sender, RoutedEventArgs e) => StartupItem.IsChecked = Startup.IsEnabled;

    private void OnToggleStartup(object sender, RoutedEventArgs e)
    {
        Startup.SetEnabled(StartupItem.IsChecked);
        StartupItem.IsChecked = Startup.IsEnabled;
    }

    private void OnExit(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    private const int GWL_EXSTYLE = -20;
    private const nint WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
    private const uint MONITOR_DEFAULTTONULL = 0;
    private static readonly IntPtr HWND_BOTTOM = 1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(IntPtr window, int index, nint value);
}
