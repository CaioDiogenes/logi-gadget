using System.IO;
using System.Net.WebSockets;
using System.Text.Json;

namespace LogiGadget;

public record DeviceInfo(string Id, string Name, string Type, bool IsActive);

public record BatteryInfo(string DeviceId, int Percentage, double HoursLeft, bool Charging, bool FullyCharged);

/// <summary>
/// Reads device and battery state from G HUB's local WebSocket server.
/// The protocol is undocumented, so every field is treated as optional.
/// </summary>
public sealed class GHubClient(Uri uri)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private ClientWebSocket? _socket;
    private long _lastMessageTick;

    // Raised on background threads.
    public event Action<bool>? ConnectionChanged;
    public event Action<IReadOnlyList<DeviceInfo>>? DevicesReceived;
    public event Action<BatteryInfo>? BatteryReceived;

    public async Task RunAsync()
    {
        while (true)
        {
            using var session = new CancellationTokenSource();
            using var socket = new ClientWebSocket();
            Task? polling = null;
            try
            {
                socket.Options.AddSubProtocol("json");
                using (var timeout = new CancellationTokenSource(ReplyTimeout))
                    await socket.ConnectAsync(uri, timeout.Token).ConfigureAwait(false);

                _socket = socket;
                ConnectionChanged?.Invoke(true);
                await SendAsync("SUBSCRIBE", "/battery/state/changed", session.Token).ConfigureAwait(false);
                await SendAsync("SUBSCRIBE", "/devices/state/changed", session.Token).ConfigureAwait(false);

                polling = PollAsync(socket, session.Token);
                await ReceiveAsync(socket, session.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException)
            {
                // G HUB is closed, restarting, or stopped answering: retry below.
            }

            _socket = null;
            session.Cancel();
            if (polling is not null) await polling.ConfigureAwait(false);
            ConnectionChanged?.Invoke(false);
            await Task.Delay(ReconnectDelay).ConfigureAwait(false);
        }
    }

    public async Task RefreshAsync()
    {
        try { await SendAsync("GET", "/devices/list", CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) when (ex is WebSocketException or InvalidOperationException) { }
    }

    private async Task PollAsync(ClientWebSocket socket, CancellationToken token)
    {
        try
        {
            while (true)
            {
                var sentAt = Environment.TickCount64;
                await SendAsync("GET", "/devices/list", token).ConfigureAwait(false);
                await Task.Delay(ReplyTimeout, token).ConfigureAwait(false);
                if (Interlocked.Read(ref _lastMessageTick) < sentAt)
                {
                    socket.Abort(); // No answer: force a reconnect.
                    return;
                }
                await Task.Delay(PollInterval - ReplyTimeout, token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or InvalidOperationException)
        {
            socket.Abort();
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            message.SetLength(0);
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(), token).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, part.Count);
            } while (!part.EndOfMessage);

            Interlocked.Exchange(ref _lastMessageTick, Environment.TickCount64);
            try
            {
                using var json = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
                await HandleAsync(json.RootElement, token).ConfigureAwait(false);
            }
            catch (JsonException) { } // Skip a malformed message.
        }
    }

    private async Task HandleAsync(JsonElement root, CancellationToken token)
    {
        var path = Text(root, "path");
        var hasPayload = TryGet(root, "payload", JsonValueKind.Object, out var payload);

        if (path == "/devices/state/changed" && Text(root, "verb") != "SUBSCRIBE")
        {
            await SendAsync("GET", "/devices/list", token).ConfigureAwait(false);
        }
        else if (path == "/devices/list" && hasPayload
                 && TryGet(payload, "deviceInfos", JsonValueKind.Array, out var infos))
        {
            var devices = new List<DeviceInfo>();
            foreach (var info in infos.EnumerateArray())
            {
                var id = Text(info, "id");
                if (id == "" || !TryGet(info, "capabilities", JsonValueKind.Object, out var caps)
                    || !Flag(caps, "hasBatteryStatus")) continue;

                var name = Text(info, "extendedDisplayName");
                if (name == "") name = Text(info, "displayName");
                devices.Add(new DeviceInfo(id, name == "" ? id : name, Text(info, "deviceType"),
                    Text(info, "state") == "ACTIVE"));
            }
            DevicesReceived?.Invoke(devices);
            foreach (var device in devices.Where(d => d.IsActive))
                await SendAsync("GET", $"/battery/{device.Id}/state", token).ConfigureAwait(false);
        }
        else if (path.StartsWith("/battery/", StringComparison.Ordinal) && hasPayload
                 && Text(payload, "deviceId") is { Length: > 0 } deviceId
                 && TryGet(payload, "percentage", JsonValueKind.Number, out var percentage))
        {
            var hours = TryGet(payload, "mileage", JsonValueKind.Number, out var m) ? m.GetDouble() : 0;
            BatteryReceived?.Invoke(new BatteryInfo(deviceId,
                (int)Math.Clamp(Math.Round(percentage.GetDouble()), 0, 100), hours,
                Flag(payload, "charging"), Flag(payload, "fullyCharged")));
        }
    }

    private async Task SendAsync(string verb, string path, CancellationToken token)
    {
        if (_socket is not { } socket) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { msgId = "", verb, path });
        await _sendLock.WaitAsync(token).ConfigureAwait(false);
        try { await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token).ConfigureAwait(false); }
        finally { _sendLock.Release(); }
    }

    private static bool TryGet(JsonElement e, string name, JsonValueKind kind, out JsonElement value) =>
        e.TryGetProperty(name, out value) && value.ValueKind == kind;

    private static string Text(JsonElement e, string name) =>
        TryGet(e, name, JsonValueKind.String, out var v) ? v.GetString()! : "";

    private static bool Flag(JsonElement e, string name) => TryGet(e, name, JsonValueKind.True, out _);
}
