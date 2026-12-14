using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace WindowsNotch.Services;

/// <summary>
/// The link with your phone (Notch Island for Android) over your home Wi-Fi. The PC listens; the phone finds it with a
/// broadcast on the local network, pairs once with a 6-digit code shown on the PC, and from then on connects with a
/// secret key both keep. Only devices on the local network are accepted, and only with that key.
/// Carries: the phone's battery and notifications, "find my phone", files / links / text both ways, and chat messages
/// the PC's AI sends through the phone.
/// </summary>
public sealed class PhoneLink
{
    public const int Port = 47830, DiscoveryPort = 47831;
    /// <summary>Custom RFCOMM SPP service UUID so Android Notch can connect over Bluetooth without Wi-Fi.</summary>
    public static readonly Guid BluetoothServiceUuid = new("7d4b3f10-9e42-4c6a-b8d1-5f92a6e3c104");
    private TcpListener? _tcp;
    private UdpClient? _udp;
    private WebSocket? _ws;
    private RfcommServiceProvider? _btProvider;
    private StreamSocketListener? _btListener;
    private StreamSocket? _btSocket;
    private StreamWriter? _btWriter;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _waiting = new();
    private readonly Dictionary<string, (string name, MemoryStream data)> _incoming = new();
    private readonly Func<string?> _getToken;
    private readonly Action<string?, string?> _saveToken;   // (token, phone name)

    public PhoneLink(Func<string?> getToken, Action<string?, string?> saveToken) { _getToken = getToken; _saveToken = saveToken; }

    /// <summary>Where to listen (tests use loopback; the app listens on the local network).</summary>
    public IPAddress BindAddress { get; init; } = IPAddress.Any;
    public int TcpPort { get; init; } = Port;
    public int UdpPort { get; init; } = DiscoveryPort;

    public bool Connected => _ws?.State == WebSocketState.Open || _btWriter != null;
    public string Transport => _ws?.State == WebSocketState.Open ? "Wi-Fi" : _btWriter != null ? "Bluetooth" : "";
    public bool BluetoothReady => _btProvider != null;
    public string BluetoothStatus { get; private set; } = "Starting…";
    public bool Paired => !string.IsNullOrEmpty(_getToken());
    public string PhoneName { get; private set; } = "your phone";
    public int Battery { get; private set; } = -1;
    public bool Charging { get; private set; }
    public string PhoneMediaTitle { get; private set; } = "";
    public string PhoneMediaArtist { get; private set; } = "";
    public bool PhoneMediaPlaying { get; private set; }
    public string CallState { get; private set; } = "ended";
    public string CallCaller { get; private set; } = "";
    public string CallNumber { get; private set; } = "";
    public DateTime LastSeen { get; private set; }
    /// <summary>The code to type on the phone while the pairing window is open (null = not pairing).</summary>
    public string? PairCode { get; private set; }

    public event Action? StateChanged;
    public event Action<int, bool>? BatteryChanged;
    /// <summary>(app, title, text, chatKey or null, canReply)</summary>
    public event Action<string, string, string, string?, bool>? Notification;
    /// <summary>(file name, bytes)</summary>
    public event Action<string, byte[]>? FileReceived;
    /// <summary>A link or a piece of text shared from the phone.</summary>
    public event Action<string>? TextReceived;
    /// <summary>Universal clipboard sync text copied on the phone.</summary>
    public event Action<string>? ClipboardReceived;
    /// <summary>Detected OTP code from an incoming phone SMS/notification: (code, app, text).</summary>
    public event Action<string, string, string>? OtpReceived;
    /// <summary>Handoff URL bounced from the phone to continue on PC: (url, title).</summary>
    public event Action<string, string>? HandoffReceived;
    /// <summary>Now-playing media state on the phone: (title, artist, playing).</summary>
    public event Action<string, string, bool>? PhoneMediaChanged;
    /// <summary>Live phone call state: (state: ringing|active|ended, caller, number).</summary>
    public event Action<string, string, string>? CallStateChanged;
    /// <summary>A phone was just paired (its name).</summary>
    public event Action<string>? PairedWith;

    // ------------------------------------------------------------------ server
    public void Start()
    {
        if (_tcp != null) return;
        try
        {
            _tcp = new TcpListener(BindAddress, TcpPort);
            _tcp.Start();
            _ = Task.Run(AcceptLoop);
            _udp = new UdpClient(new IPEndPoint(BindAddress, UdpPort)) { EnableBroadcast = true };
            _ = Task.Run(DiscoveryLoop);
            _ = Task.Run(StartBluetoothAsync);
            App.Log($"phone link: listening on port {TcpPort} (+ Bluetooth RFCOMM)");
        }
        catch (Exception ex) { App.Log("phone link: can't listen: " + ex.Message); _tcp = null; }
    }

    private async Task StartBluetoothAsync()
    {
        if (_btProvider != null) return;
        try
        {
            var provider = await RfcommServiceProvider.CreateAsync(RfcommServiceId.FromUuid(BluetoothServiceUuid));
            var listener = new StreamSocketListener();
            listener.ConnectionReceived += (s, args) => { _ = Task.Run(() => HandleBluetoothClient(args.Socket)); };
            await listener.BindServiceNameAsync(provider.ServiceId.AsString(), SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
            provider.StartAdvertising(listener, true);
            _btProvider = provider;
            _btListener = listener;
            BluetoothStatus = "Ready";
            App.Log("phone link: Bluetooth RFCOMM service advertising");
        }
        catch (Exception ex)
        {
            BluetoothStatus = "Off / unavailable";
            App.Log("phone link: Bluetooth unavailable: " + ex.Message);
        }
    }

    private async Task HandleBluetoothClient(StreamSocket socket)
    {
        StreamWriter? writer = null;
        try
        {
            using var inStream = socket.InputStream.AsStreamForRead();
            using var outStream = socket.OutputStream.AsStreamForWrite();
            using var reader = new StreamReader(inStream, Encoding.UTF8, false, 8192, leaveOpen: true);
            writer = new StreamWriter(outStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

            async Task SendBt(object o)
            {
                await _sendLock.WaitAsync();
                try { await writer.WriteLineAsync(JsonSerializer.Serialize(o)); }
                finally { _sendLock.Release(); }
            }

            var first = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(first)) return;
            using (var d = JsonDocument.Parse(first))
            {
                var r = d.RootElement;
                var type = r.GetProperty("type").GetString();
                var device = r.TryGetProperty("device", out var dv) ? dv.GetString() ?? "phone" : "phone";
                if (type == "pair")
                {
                    var code = r.TryGetProperty("code", out var c) ? c.GetString() : null;
                    if (PairCode == null || code != PairCode)
                    {
                        await SendBt(new { type = "error", message = "Wrong or expired code — open Link a phone on the PC and use the code shown there." });
                        return;
                    }
                    var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    _saveToken(token, device);
                    PairCode = null;
                    await SendBt(new { type = "paired", token, pc = Environment.MachineName });
                    App.Log($"phone link (BT): paired with {device}");
                    PairedWith?.Invoke(device);
                }
                else if (type == "hello")
                {
                    var tok = r.TryGetProperty("token", out var t) ? t.GetString() : null;
                    var mine = _getToken();
                    if (string.IsNullOrEmpty(mine) || tok == null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(tok), Encoding.ASCII.GetBytes(mine)))
                    {
                        await SendBt(new { type = "error", message = "Not paired with this PC any more — pair again." });
                        return;
                    }
                }
                else return;
                PhoneName = device;
                ReadBattery(r);
            }

            try { _btSocket?.Dispose(); } catch { }
            _btSocket = socket;
            _btWriter = writer;
            LastSeen = DateTime.Now;
            App.Log($"phone link: {PhoneName} connected over Bluetooth");
            StateChanged?.Invoke();

            while (true)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;
                if (line.Length == 0) continue;
                LastSeen = DateTime.Now;
                try { Handle(line); } catch (Exception ex) { App.Log("phone link (BT): bad message: " + ex.Message); }
            }
        }
        catch (Exception ex) { App.Log("phone link (BT): " + ex.Message); }
        finally
        {
            if (writer != null && ReferenceEquals(_btWriter, writer))
            {
                _btWriter = null;
                _btSocket = null;
                App.Log("phone link: Bluetooth disconnected");
                StateChanged?.Invoke();
            }
            try { writer?.Dispose(); } catch { }
            try { socket.Dispose(); } catch { }
        }
    }

    public void Stop()
    {
        try { _tcp?.Stop(); } catch { }
        try { _udp?.Close(); } catch { }
        try { _ws?.Abort(); } catch { }
        try { _btProvider?.StopAdvertising(); } catch { }
        try { _btListener?.Dispose(); } catch { }
        try { _btSocket?.Dispose(); } catch { }
        _tcp = null; _udp = null; _ws = null;
        _btProvider = null; _btListener = null; _btSocket = null; _btWriter = null;
    }

    /// <summary>Shows a fresh code for the phone to type (valid while pairing is open).</summary>
    public string BeginPairing()
    {
        PairCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        return PairCode;
    }

    public void EndPairing() => PairCode = null;

    public void Unpair()
    {
        _saveToken(null, null);
        try { _ws?.Abort(); } catch { }
        try { _btSocket?.Dispose(); } catch { }
        _ws = null; _btSocket = null; _btWriter = null;
        StateChanged?.Invoke();
    }

    /// <summary>The PC's addresses on the local network, for the pairing window.</summary>
    public static IEnumerable<string> LocalAddresses() =>
        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsLocal(a) && !IPAddress.IsLoopback(a))
            .Select(a => a.ToString()).Distinct();

    private static bool IsLocal(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return true;
        var b = a.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
    }

    private async Task DiscoveryLoop()
    {
        while (_udp != null)
        {
            try
            {
                var r = await _udp.ReceiveAsync();
                if (!IsLocal(r.RemoteEndPoint.Address) || Encoding.UTF8.GetString(r.Buffer) != "NOTCH_DISCOVER") continue;
                var reply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { pc = Environment.MachineName, port = TcpPort, v = 1 }));
                await _udp.SendAsync(reply, reply.Length, r.RemoteEndPoint);
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex) { App.Log("phone link discovery: " + ex.Message); await Task.Delay(1000); }
        }
    }

    private async Task AcceptLoop()
    {
        while (_tcp != null)
        {
            TcpClient client;
            try { client = await _tcp.AcceptTcpClientAsync(); }
            catch { return; }
            _ = Task.Run(() => HandleClient(client));
        }
    }

    private async Task HandleClient(TcpClient client)
    {
        var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
        if (remote == null || !IsLocal(remote)) { client.Close(); return; }   // home network only
        WebSocket? ws = null;
        try
        {
            var stream = client.GetStream();
            // the WebSocket handshake (HTTP Upgrade)
            var head = new StringBuilder();
            var buf = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n") && head.Length < 8192)
            {
                if (await stream.ReadAsync(buf.AsMemory(0, 1)) == 0) { client.Close(); return; }
                head.Append((char)buf[0]);
            }
            var key = head.ToString().Split("\r\n").Select(l => l.Split(':', 2)).FirstOrDefault(p => p.Length == 2 && p[0].Trim().Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))?[1].Trim();
            if (key == null) { client.Close(); return; }
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var resp = Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n");
            await stream.WriteAsync(resp);
            ws = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(20) });

            // first message: hello (with the key) or pair (with the code shown on the PC)
            var first = await ReceiveAsync(ws);
            if (first == null) return;
            using (var d = JsonDocument.Parse(first))
            {
                var r = d.RootElement;
                var type = r.GetProperty("type").GetString();
                var device = r.TryGetProperty("device", out var dv) ? dv.GetString() ?? "phone" : "phone";
                if (type == "pair")
                {
                    var code = r.TryGetProperty("code", out var c) ? c.GetString() : null;
                    if (PairCode == null || code != PairCode) { await SendOn(ws, new { type = "error", message = "Wrong or expired code — open Link a phone on the PC and use the code shown there." }); return; }
                    var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    _saveToken(token, device);
                    PairCode = null;
                    await SendOn(ws, new { type = "paired", token, pc = Environment.MachineName });
                    App.Log($"phone link: paired with {device}");
                    PairedWith?.Invoke(device);
                }
                else if (type == "hello")
                {
                    var tok = r.TryGetProperty("token", out var t) ? t.GetString() : null;
                    var mine = _getToken();
                    if (string.IsNullOrEmpty(mine) || tok == null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(tok), Encoding.ASCII.GetBytes(mine)))
                    { await SendOn(ws, new { type = "error", message = "Not paired with this PC any more — pair again." }); return; }
                }
                else return;
                PhoneName = device;
                ReadBattery(r);
            }
            // one phone at a time: the newest connection wins
            try { _ws?.Abort(); } catch { }
            _ws = ws;
            LastSeen = DateTime.Now;
            App.Log($"phone link: {PhoneName} connected from {remote}");
            StateChanged?.Invoke();
            while (ws.State == WebSocketState.Open)
            {
                var msg = await ReceiveAsync(ws);
                if (msg == null) break;
                LastSeen = DateTime.Now;
                try { Handle(msg); } catch (Exception ex) { App.Log("phone link: bad message: " + ex.Message); }
            }
        }
        catch (Exception ex) { App.Log("phone link: " + ex.Message); }
        finally
        {
            // answer a polite goodbye with one (the phone otherwise sees the link as broken)
            if (ws?.State == WebSocketState.CloseReceived)
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch { }
            if (ws != null && ReferenceEquals(_ws, ws)) { _ws = null; App.Log("phone link: disconnected"); StateChanged?.Invoke(); }
            try { ws?.Dispose(); } catch { }
            client.Close();
        }
    }

    private static async Task<string?> ReceiveAsync(WebSocket ws)
    {
        var buf = new byte[64 * 1024];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, CancellationToken.None);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buf, 0, r.Count);
            if (ms.Length > 8 * 1024 * 1024) return null;   // nothing we expect is that big in one message
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    private void ReadBattery(JsonElement r)
    {
        if (r.TryGetProperty("battery", out var b) && b.TryGetInt32(out var pct))
        {
            var ch = r.TryGetProperty("charging", out var c) && c.ValueKind == JsonValueKind.True;
            if (pct != Battery || ch != Charging) { Battery = pct; Charging = ch; BatteryChanged?.Invoke(pct, ch); }
        }
    }

    private void Handle(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement;
        string S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        switch (S("type"))
        {
            case "battery": ReadBattery(r); break;
            case "notif":
                Notification?.Invoke(S("app"), S("title"), S("text"), S("chat").Length > 0 ? S("chat") : null, r.TryGetProperty("canReply", out var cr) && cr.ValueKind == JsonValueKind.True);
                break;
            case "text": TextReceived?.Invoke(S("text")); break;
            case "clipboard": ClipboardReceived?.Invoke(S("text")); break;
            case "otp": OtpReceived?.Invoke(S("code"), S("app"), S("text")); break;
            case "handoff": HandoffReceived?.Invoke(S("url"), S("title")); break;
            case "phone_media":
            {
                PhoneMediaTitle = S("title");
                PhoneMediaArtist = S("artist");
                PhoneMediaPlaying = r.TryGetProperty("playing", out var pl) && pl.ValueKind == JsonValueKind.True;
                PhoneMediaChanged?.Invoke(PhoneMediaTitle, PhoneMediaArtist, PhoneMediaPlaying);
                break;
            }
            case "call_state":
            {
                CallState = S("state");
                CallCaller = S("caller");
                CallNumber = S("number");
                CallStateChanged?.Invoke(CallState, CallCaller, CallNumber);
                break;
            }
            case "file":
            {
                var id = S("id");
                if (!_incoming.TryGetValue(id, out var f)) { f = (S("name"), new MemoryStream()); _incoming[id] = f; }
                var bytes = Convert.FromBase64String(S("data"));
                f.data.Write(bytes);
                if (f.data.Length > 100L * 1024 * 1024) { _incoming.Remove(id); break; }   // 100 MB at most
                if (r.TryGetProperty("last", out var last) && last.ValueKind == JsonValueKind.True)
                {
                    _incoming.Remove(id);
                    FileReceived?.Invoke(f.name, f.data.ToArray());
                }
                break;
            }
            case "result":
                if (_waiting.TryRemove(S("id"), out var tcs)) tcs.TrySetResult(S("text"));
                break;
        }
    }

    // ------------------------------------------------------------------ sending
    private async Task SendOn(WebSocket ws, object o)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o));
        await _sendLock.WaitAsync();
        try { await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None); }
        finally { _sendLock.Release(); }
    }

    public async Task<bool> SendAsync(object o)
    {
        var ws = _ws;
        if (ws?.State == WebSocketState.Open)
        {
            try { await SendOn(ws, o); return true; } catch { return false; }
        }
        var bt = _btWriter;
        if (bt != null)
        {
            await _sendLock.WaitAsync();
            try { await bt.WriteLineAsync(JsonSerializer.Serialize(o)); return true; }
            catch { return false; }
            finally { _sendLock.Release(); }
        }
        return false;
    }

    /// <summary>Asks the phone to do something and waits for its answer (text), or null if it didn't answer.</summary>
    public async Task<string?> AskAsync(string type, object payload, int timeoutMs = 20000)
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _waiting[id] = tcs;
        var json = JsonSerializer.SerializeToElement(payload);
        var dict = json.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value);
        dict["type"] = type;
        dict["id"] = id;
        if (!await SendAsync(dict)) { _waiting.TryRemove(id, out _); return null; }
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        _waiting.TryRemove(id, out _);
        return done == tcs.Task ? tcs.Task.Result : null;
    }

    public Task<bool> RingAsync(bool on) => SendAsync(new { type = on ? "ring" : "stop_ring" });
    public Task<bool> SendTextAsync(string text) => SendAsync(new { type = "text", text });

    /// <summary>Sends a file to the phone (Downloads/Notch there), in pieces.</summary>
    public async Task<bool> SendFileAsync(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > 100L * 1024 * 1024) return false;
        var id = Guid.NewGuid().ToString("N")[..12];
        var buf = new byte[192 * 1024];
        await using var fs = File.OpenRead(path);
        int n;
        long sent = 0;
        while ((n = await fs.ReadAsync(buf)) > 0)
        {
            sent += n;
            if (!await SendAsync(new { type = "file", id, name = info.Name, size = info.Length, data = Convert.ToBase64String(buf, 0, n), last = sent >= info.Length }))
                return false;
        }
        if (info.Length == 0) return await SendAsync(new { type = "file", id, name = info.Name, size = 0L, data = "", last = true });
        return true;
    }
}
