using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>The link with your Android phone: battery and notifications here, find my phone, files / links both ways,
/// and the AI messaging people through the phone.</summary>
public partial class NotchWindow
{
    private PhoneLink? _phoneSvc;
    private bool _phoneWired;
    private int _lastPhoneAlert = -1;

    private PhoneLink Phone => _phoneSvc ??= new PhoneLink(
        () => VoiceService.Unprotect(_settings.PhoneToken),
        (token, name) =>
        {
            Dispatcher.Invoke(() =>
            {
                _settings.PhoneToken = VoiceService.Protect(token);
                _settings.PhoneName = name;
                _settings.Save();
            });
        });

    /// <summary>Starts listening for the phone — only once you've paired one (or are pairing), so nothing listens otherwise.</summary>
    private void StartPhoneLink()
    {
        if (!_phoneWired)
        {
            _phoneWired = true;
            Phone.StateChanged += () => Dispatcher.BeginInvoke(OnPhoneState);
            Phone.PairedWith += name => Dispatcher.BeginInvoke(() => { Say($"📱 Paired with {name}", 3200, speak: false); Eyes.Express(EyeMood.Love, 1400); });
            Phone.BatteryChanged += (pct, ch) => Dispatcher.BeginInvoke(() => OnPhoneBattery(pct, ch));
            Phone.Notification += (app, title, text, chat, canReply) => Dispatcher.BeginInvoke(() => OnPhoneNotification(app, title, text, chat, canReply));
            Phone.FileReceived += (name, bytes) => Dispatcher.BeginInvoke(() => OnPhoneFile(name, bytes));
            Phone.TextReceived += t => Dispatcher.BeginInvoke(() => OnPhoneText(t));
            _chats.PhoneReply = async (thread, text) =>
                (await Phone.AskAsync("reply", new { chat = thread.PhoneKey, text }))?.StartsWith("Sent", StringComparison.OrdinalIgnoreCase) == true;
        }
        Phone.Start();
        UpdatePhoneChip();
    }

    private void OnPhoneState()
    {
        UpdatePhoneChip();
        if (Phone.Connected)
        {
            Say($"📱 {Phone.PhoneName} connected" + (Phone.Battery >= 0 ? $" · {Phone.Battery}%" : ""), 3000, speak: false);
            Eyes.Express(EyeMood.Happy, 1000);
        }
    }

    private void UpdatePhoneChip()
    {
        PhoneChip.IsChecked = Phone.Connected;
        PhoneChipText.Text = Phone.Connected ? $"Phone · {(Phone.Battery >= 0 ? Phone.Battery + "%" : "on")}" : Phone.Paired ? "Phone · away" : "Phone";
    }

    private void OnPhoneBattery(int pct, bool charging)
    {
        UpdatePhoneChip();
        // only the moments that matter: low, and full while charging
        if (!charging && pct <= 15 && _lastPhoneAlert != 15) { _lastPhoneAlert = 15; Say($"📱 Your phone is low · {pct}%", 5000); Eyes.Express(EyeMood.Surprised, 1000); }
        else if (charging && pct >= 100 && _lastPhoneAlert != 100) { _lastPhoneAlert = 100; Say("📱 Your phone is fully charged 🔋", 4000, speak: false); }
        else if (pct > 20 && pct < 95) _lastPhoneAlert = -1;
    }

    private void OnPhoneNotification(string app, string title, string text, string? chatKey, bool canReply)
    {
        if (chatKey != null)
        {
            var thread = _chats.AddFromPhone(app, title, text, chatKey, AppIconFor(app));
            _pendingChat = thread;
            UpdateChatsState();
            OnNotification(app, thread.Title, text, isChat: true);
        }
        else OnNotification("📱 " + app, title, text);
    }

    private void OnPhoneFile(string name, byte[] bytes)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "From phone");
            Directory.CreateDirectory(dir);
            var safe = string.Concat(Path.GetFileName(name).Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
            if (safe.Length == 0) safe = "file";
            var path = Path.Combine(dir, safe);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(safe)} ({i}){Path.GetExtension(safe)}");
            File.WriteAllBytes(path, bytes);
            App.Log($"phone link: received {safe} ({bytes.Length / 1024} KB)");
            Eyes.Express(EyeMood.Happy, 1000);
            ShowNotif(new NotifData("📱 From your phone", Path.GetFileName(path), $"Saved in Downloads\\From phone · {Math.Max(1, bytes.Length / 1024)} KB", null, "", null,
                Color.FromRgb(0x30, 0xD1, 0x58), Act: () => FileWriter.Open(path), ActLabel: "Open"));
        }
        catch (Exception ex) { App.Log("phone file: " + ex.Message); }
    }

    private void OnPhoneText(string text)
    {
        try { Clipboard.SetText(text); } catch { }
        var isLink = Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
        ShowNotif(new NotifData("📱 From your phone", isLink ? u!.Host : "Text", text.Length > 120 ? text[..120] + "…" : text, null, "", null,
            Color.FromRgb(0x30, 0xD1, 0x58), Act: isLink ? () => OpenUrl(u!.AbsoluteUri) : null, ActLabel: isLink ? "Open" : "Copied"));
    }

    private void PhoneChip_Click(object sender, RoutedEventArgs e)
    {
        PhoneChip.IsChecked = Phone.Connected;
        OpenPhonePairing();
    }

    private void OpenPhonePairing()
    {
        StartPhoneLink();
        var w = new PhonePairWindow(Phone);
        w.ShowDialog();
        UpdatePhoneChip();
    }

    // ------------------------------------------------------------------ what the AI can do with the phone
    private static object[] PhoneTools() => new object[]
    {
        new { name = "ring_phone", description = "Find the user's phone: make the linked Android phone ring loudly (even on silent) for 30 seconds, or stop it. For 'where's my phone', 'find my phone', 'ring my phone'.",
              parameters = Obj(new { stop = Bool("true to stop the ringing") }) },
        new { name = "phone_status", description = "The linked phone's battery, whether it's charging, and whether it's connected." },
        new { name = "send_to_phone", description = "Send something to the user's linked phone: a link (opens there), a piece of text (copied there), or a file from the PC (saved in Downloads/Notch on the phone; find it first with find_files if needed).",
              parameters = Obj(new { url = Str("A web link to open on the phone"), text = Str("Text to put on the phone's clipboard"), path = Str("Full path of a file on the PC to send") }) },
        new { name = "call_on_phone", description = "Call someone right now using the user's connected Android phone (Notch Island). Use whenever the user says 'call Mom', 'call John', 'call +250...', etc.",
              parameters = Obj(new { who = Str("Contact name, nickname, or phone number to call"), phone = Str("Optional phone number if the user gave it directly") }, "who") },
        new { name = "schedule_phone_call", description = "Schedule a phone call on the user's connected Android phone for a specific time (e.g. 'call Mom at 5pm', 'call John in 20 minutes').",
              parameters = Obj(new { who = Str("Contact name, nickname, or phone number to call"), at_time = Str("Time to call, e.g. '17:30' or '5:30 PM'"), in_minutes = Int("Or: how many minutes from now"), phone = Str("Optional phone number if the user gave it directly") }, "who") },
        new { name = "pair_phone", description = "Open the window to link the user's Android phone (Notch Island app) with this PC, or to see the link's status / unpair it." },
    };

    private async Task<(string, bool)?> RunPhoneActionAsync(string name, JsonElement args)
    {
        switch (name)
        {
            case "pair_phone":
                _ = Dispatcher.BeginInvoke(OpenPhonePairing);
                return ("Opened the phone pairing window: the user opens Notch Island on the phone → Link with your PC, and types the code shown.", false);
            case "phone_status":
                if (!Phone.Paired) return ("No phone is linked yet (pair_phone opens the pairing window).", false);
                return (Phone.Connected
                    ? $"{Phone.PhoneName} is connected. Battery {(Phone.Battery >= 0 ? Phone.Battery + "%" : "unknown")}{(Phone.Charging ? ", charging" : "")}."
                    : $"{Phone.PhoneName} isn't connected right now (last seen {(Phone.LastSeen == default ? "not since the notch started" : Phone.LastSeen.ToString("HH:mm"))}). It needs to be on the same Wi-Fi with Notch Island running.", false);
            case "ring_phone":
            {
                if (!Phone.Connected) return (Phone.Paired ? "The phone isn't connected (not on the same Wi-Fi, or Notch Island isn't running), so I can't ring it." : "No phone is linked yet.", false);
                var stop = ArgBool(args, "stop", false);
                return (await Phone.RingAsync(!stop) ? (stop ? "Stopped the ringing." : $"Ringing {Phone.PhoneName} now, loudly, for 30 seconds.") : "Couldn't reach the phone.", false);
            }
            case "send_to_phone":
            {
                if (!Phone.Connected) return ("The phone isn't connected right now.", false);
                var url = Arg(args, "url"); var text = Arg(args, "text"); var path = Arg(args, "path");
                if (path.Length > 0)
                {
                    if (!File.Exists(path)) return ($"There's no file at {path}.", false);
                    var size = new FileInfo(path).Length;
                    if (size > 100L * 1024 * 1024) return ("That file is over 100 MB — too big to send this way.", false);
                    Say("📱 Sending " + Path.GetFileName(path) + "…", 2600, speak: false);
                    return (await Phone.SendFileAsync(path) ? $"Sent {Path.GetFileName(path)} to the phone (Downloads/Notch there)." : "The transfer didn't finish.", false);
                }
                if (url.Length > 0)
                {
                    if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
                    return (await Phone.SendAsync(new { type = "link", url }) ? "Opened it on the phone." : "Couldn't reach the phone.", false);
                }
                if (text.Length > 0) return (await Phone.SendTextAsync(text) ? "Put it on the phone's clipboard." : "Couldn't reach the phone.", false);
                return ("Nothing to send.", false);
            }
            case "call_on_phone":
            {
                if (!Phone.Connected)
                    return (Phone.Paired ? "Your phone isn't connected right now (make sure it's on the same Wi-Fi with Notch Island running), so I can't place the call." : "No Android phone is linked yet — use pair_phone to connect Notch Island on your phone.", false);
                var who = Arg(args, "who");
                var phone = Arg(args, "phone");
                var saved = _contacts.Find(who);
                var sendWho = saved != null && !string.IsNullOrWhiteSpace(saved.Name) ? saved.Name : who;
                var sendPhone = phone.Length > 0 ? phone : (saved?.Phone ?? "");
                Say($"📞 Calling {who} on {Phone.PhoneName}…", 2800, speak: false);
                var reply = await Phone.AskAsync("call_phone", new { who = sendWho, phone = sendPhone });
                return (reply ?? "Your phone didn't answer — make sure Notch Island is running there.", false);
            }
            case "schedule_phone_call":
            {
                if (!Phone.Connected)
                    return (Phone.Paired ? "Your phone isn't connected right now, so I can't schedule the call on it." : "No Android phone is linked yet — use pair_phone to connect Notch Island on your phone.", false);
                var who = Arg(args, "who");
                var phone = Arg(args, "phone");
                var atTime = Arg(args, "at_time");
                var inMin = ArgInt(args, "in_minutes", 0);
                var saved = _contacts.Find(who);
                var sendWho = saved != null && !string.IsNullOrWhiteSpace(saved.Name) ? saved.Name : who;
                var sendPhone = phone.Length > 0 ? phone : (saved?.Phone ?? "");
                var reply = await Phone.AskAsync("schedule_call", new { who = sendWho, phone = sendPhone, at_time = atTime, in_minutes = inMin });
                return (reply ?? "Your phone didn't answer — make sure Notch Island is running there.", false);
            }
        }
        return null;
    }

    /// <summary>For the chat feature: send a message through the phone (its notification Reply, or its WhatsApp). Null = not possible.</summary>
    private async Task<string?> SendThroughPhoneAsync(Contact? c, string who, string text, string app)
    {
        if (_phoneSvc == null || !Phone.Connected) return null;
        return await Phone.AskAsync("send_message", new
        {
            who = c?.Name ?? who, nickname = c?.Nickname ?? "", text, app = app.Length > 0 ? app : c?.App ?? "",
            instagram = c?.Instagram ?? "", phone = c?.Phone ?? "",
        });
    }
}
