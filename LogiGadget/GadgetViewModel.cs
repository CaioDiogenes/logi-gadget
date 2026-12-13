using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace LogiGadget;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    // An empty name tells WPF to refresh every binding on the object.
    protected void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
}

public static class Palette
{
    public static readonly Brush Green = Frozen(0x5B, 0xD6, 0x8A);
    public static readonly Brush Amber = Frozen(0xF5, 0xB9, 0x42);
    public static readonly Brush Red = Frozen(0xFF, 0x6B, 0x6B);

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class GadgetViewModel : Observable
{
    private readonly GHubClient _client;
    private readonly string _usagePath;
    private readonly DispatcherTimer _usageTimer;
    private bool _connected;
    private bool _listReceived;

    public GadgetViewModel(GHubClient client, Dispatcher dispatcher, string usagePath)
    {
        _client = client;
        _usagePath = usagePath;
        LoadUsage();
        _usageTimer = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background,
            (_, _) => LoadUsage(), dispatcher);

        client.ConnectionChanged += connected => dispatcher.BeginInvoke(() => SetConnected(connected));
        client.DevicesReceived += devices => dispatcher.BeginInvoke(() => SetDevices(devices));
        client.BatteryReceived += battery => dispatcher.BeginInvoke(() =>
            Devices.FirstOrDefault(d => d.Id == battery.DeviceId)?.SetBattery(battery));
    }

    public ObservableCollection<DeviceViewModel> Devices { get; } = [];

    /// <summary>Claude plan usage; empty until Claude Code has reported some.</summary>
    public IReadOnlyList<UsageViewModel> Usage { get; private set; } = [];

    public string Status =>
        !_connected ? "Waiting for G HUB…"
        : _listReceived && Devices.Count == 0 ? "No battery devices found"
        : "";

    public void Refresh()
    {
        LoadUsage();
        _ = _client.RefreshAsync();
    }

    private void LoadUsage()
    {
        var usage = ClaudeUsage.Load(_usagePath);
        var rows = new List<UsageViewModel>();
        if (usage?.FiveHour is { } fiveHour) rows.Add(new UsageViewModel("Claude 5-hour", "\uE823", fiveHour));
        if (usage?.SevenDay is { } sevenDay) rows.Add(new UsageViewModel("Claude weekly", "\uE787", sevenDay));
        Usage = rows;
        NotifyAll();
    }

    private void SetConnected(bool connected)
    {
        _connected = connected;
        if (!connected)
        {
            _listReceived = false;
            foreach (var device in Devices) device.SetOnline(false);
        }
        NotifyAll();
    }

    private void SetDevices(IReadOnlyList<DeviceInfo> infos)
    {
        _listReceived = true;
        foreach (var gone in Devices.Where(d => infos.All(i => i.Id != d.Id)).ToList())
            Devices.Remove(gone);
        foreach (var info in infos)
        {
            var device = Devices.FirstOrDefault(d => d.Id == info.Id);
            if (device is null) Devices.Add(device = new DeviceViewModel(info));
            device.SetOnline(info.IsActive);
        }
        NotifyAll();
    }
}

public sealed partial class DeviceViewModel(DeviceInfo info) : Observable
{
    private BatteryInfo? _battery;
    private bool _online = info.IsActive;

    public string Id => info.Id;
    public string FullName => info.Name;
    public string ShortName => GenericWords().Replace(info.Name, "") is { Length: > 0 } s ? s : info.Name;

    // Segoe Fluent Icons / Segoe MDL2 Assets code points.
    public string Icon => info.Type switch
    {
        "HEADSET" => "",
        "KEYBOARD" => "",
        "MOUSE" => "",
        _ => "",
    };

    public int Level => _battery?.Percentage ?? 0;
    public string LevelText => _battery is null ? "–" : $"{_battery.Percentage}%";
    public double RowOpacity => _online ? 1 : 0.45;
    public Brush LevelBrush => Level <= 20 ? Palette.Red : Level <= 40 ? Palette.Amber : Palette.Green;

    public string Detail =>
        !_online ? "Offline"
        : _battery is null ? ""
        : _battery.FullyCharged ? "Full"
        : _battery.Charging ? "⚡ Charging"
        : _battery.HoursLeft <= 0 ? ""
        : _battery.HoursLeft < 10 ? $"{_battery.HoursLeft:0.0} h left"
        : $"{_battery.HoursLeft:0} h left";

    public void SetOnline(bool online) { _online = online; NotifyAll(); }
    public void SetBattery(BatteryInfo battery) { _battery = battery; NotifyAll(); }

    // "G915 TKL Wireless RGB Mechanical Gaming Keyboard" -> "G915 TKL"
    [GeneratedRegex(@"\s+(Wireless|Lightspeed|RGB|Mechanical|Gaming|Headset|Keyboard|Mouse)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex GenericWords();
}
