using System.Windows;
using System.Windows.Threading;

namespace LogiGadget;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private GadgetViewModel? _viewModel;
    private GadgetWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\LogiGadget", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        // Optional arguments, for testing: another server address, another Claude usage file.
        var url = e.Args.Length > 0 ? e.Args[0] : "ws://127.0.0.1:9010";
        var client = new GHubClient(new Uri(url));
        _viewModel = new GadgetViewModel(client, Dispatcher,
            e.Args.Length > 1 ? e.Args[1] : ClaudeUsage.DefaultPath);
        _ = client.RunAsync();

        ShowGadget();

        // The gadget is owned by Explorer's desktop window, so it disappears if
        // Explorer restarts. Recreate it whenever it is gone or has a stale owner.
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        watchdog.Tick += (_, _) =>
        {
            if (_window is { IsAttachedToDesktop: true }) return;
            try { _window?.Close(); } catch (InvalidOperationException) { }
            ShowGadget();
        };
        watchdog.Start();
    }

    private void ShowGadget()
    {
        _window = new GadgetWindow { DataContext = _viewModel };
        _window.Show();
    }
}
