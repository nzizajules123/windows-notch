using System.Text.Json;
using System.Windows.Threading;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>
/// The AI chats for you: "tell Mama I'm on my way", "what did Bro say?", "reply to Ana: see you at 8".
/// Nicknames map to people; messages go out through the official Instagram API (Business / Creator accounts with a
/// token), else the chat notification's own Reply box, else the person's chat is opened with the message ready.
/// Nothing is sent before the user has heard the exact message and said yes — the code enforces it, not just the prompt.
/// </summary>
public partial class NotchWindow
{
    private readonly ContactBook _contacts = ContactBook.Load();
    private InstagramApi? _igApi;
    private InstagramApi Ig => _igApi ??= new InstagramApi(() => VoiceService.Unprotect(_settings.InstagramToken));
    private readonly DispatcherTimer _igTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private bool _igFirstPoll = true;

    /// <summary>A message the AI read back to the user and is waiting for their yes on.</summary>
    private (string who, string text, DateTime until)? _pendingSend;

    private static object[] ChatTools() => new object[]
    {
        new { name = "send_message", description = "Send a chat message for the user to a person (WhatsApp, Instagram, Telegram, Messenger…). 'who' can be a nickname the user gave (\"Mama\", \"Bro\"), a name, or an Instagram username. ALWAYS two steps: first call it without confirmed — nothing is sent, you get the exact message back; read it to the user word for word with who it goes to and ask \"Send it?\". Only after a clear yes call it again with the SAME who and text and confirmed=true. Write the message in the user's voice (first person), in the language they'd use with that person.",
              parameters = Obj(new { who = Str("Who it's for: nickname, name or Instagram username"), text = Str("The exact message to send"),
                                     app = Choice("Which app, if the user said (else leave out)", "WhatsApp", "Instagram", "Telegram", "Messenger", "Signal"),
                                     confirmed = Bool("true only after the user heard this exact message and said yes") }, "who", "text") },
        new { name = "read_messages", description = "Read the latest messages from someone (e.g. 'what did Mama say?', 'any messages from Bro?'). Only messages that arrived while the notch was running (or Instagram DMs when the Instagram API is connected).",
              parameters = Obj(new { who = Str("Nickname, name or Instagram username") }, "who") },
        new { name = "list_chats", description = "Who wrote recently (unread first) and the nicknames the user has saved." },
        new { name = "remember_contact", description = "Save a nickname for a person so the user can say 'tell Mama…': e.g. 'Mama is Mukamana Alice on WhatsApp', 'Bro is @kevin_rw on Instagram'. Save the name exactly as it shows in that app's chats/notifications. Ask for missing details only if you need them.",
              parameters = Obj(new { nickname = Str("What the user calls them, e.g. Mama"), name = Str("Their name as it shows in the chat app"),
                                     app = Choice("Where they chat", "WhatsApp", "Instagram", "Telegram", "Messenger", "Signal"),
                                     instagram_username = Str("Instagram username, without @ (optional)"), phone = Str("Phone number with country code, for WhatsApp (optional)") }, "nickname") },
        new { name = "forget_contact", description = "Remove a saved nickname.", parameters = Obj(new { nickname = Str("The nickname") }, "nickname") },
    };

    // ------------------------------------------------------------------ Instagram API (optional)
    private async Task ConnectInstagramAsync(bool announce)
    {
        _igTimer.Stop();
        _igApi = null;
        if (!Ig.Ready) { if (announce) Say("Instagram disconnected", 2600, speak: false); return; }
        var me = await Ig.CheckAsync();
        if (me == null)
        {
            App.Log("instagram api: " + Ig.LastError);
            if (announce) Say("⚠ Instagram: " + (Ig.LastError ?? "the token didn't work"), 6000, speak: false);
            return;
        }
        App.Log("instagram api: connected as " + me);
        if (announce) Say($"Instagram connected · {me} 💬", 3200, speak: false);
        _igFirstPoll = true;
        if (!_igTimerHooked) { _igTimer.Tick += async (_, _) => await PollInstagramAsync(); _igTimerHooked = true; }
        _igTimer.Start();
        await PollInstagramAsync();
    }
    private bool _igTimerHooked;

    private async Task PollInstagramAsync()
    {
        if (!Ig.Ready) { _igTimer.Stop(); return; }
        var convs = await Ig.ConversationsAsync();
        foreach (var c in convs)
        {
            // learn the Instagram ID of people saved by username
            foreach (var k in _contacts.Items.Where(k => k.Instagram != null && k.Instagram.Equals(c.OtherName, StringComparison.OrdinalIgnoreCase) && k.IgId != c.OtherId))
            { k.IgId = c.OtherId; _contacts.Save(); }
            foreach (var m in Enumerable.Reverse(c.Messages))   // oldest first
            {
                if (m.FromId == Ig.MyId || m.Text.Length == 0) continue;
                if (_igFirstPoll) { _chats.SeenApi(m.Id); continue; }   // old messages: no pop-ups on start
                var thread = _chats.AddFromApi(c.OtherName, c.OtherId, m.Id, m.Text, m.Time, AppIconFor("Instagram"));
                if (thread == null) continue;
                _pendingChat = thread;
                UpdateChatsState();
                OnNotification("Instagram", thread.Title, m.Text, isChat: true);
            }
        }
        _igFirstPoll = false;
    }

    // ------------------------------------------------------------------ who is "Mama"?
    private (Contact? contact, ChatThread? thread) Resolve(string who, string app)
    {
        var c = _contacts.Find(who);
        var names = new List<string>();
        if (c != null) { names.Add(c.Name); if (c.Instagram != null) names.Add(c.Instagram); names.Add(c.Nickname); }
        names.Add(who);
        var wantApp = app.Length > 0 ? app : c?.App ?? "";
        ChatThread? t = null;
        foreach (var n in names.Where(n => n.Length > 0).Select(ContactBook.Norm))
        {
            var pool = _chats.Threads.Where(x => wantApp.Length == 0 || x.App.Equals(wantApp, StringComparison.OrdinalIgnoreCase)).ToList();
            t = pool.FirstOrDefault(x => ContactBook.Norm(x.Title) == n)
                ?? pool.FirstOrDefault(x => n.Length >= 3 && (ContactBook.Norm(x.Title).Contains(n) || n.Contains(ContactBook.Norm(x.Title))));
            if (t != null) break;
        }
        return (c, t);
    }

    private static string Who(Contact? c, ChatThread? t, string who) =>
        c != null ? (ContactBook.Norm(c.Nickname) == ContactBook.Norm(c.Name) ? c.Name : $"{c.Nickname} ({c.Name})") : t?.Title ?? who;

    /// <summary>How a message to this person would go out, in words the AI can repeat.</summary>
    private string RouteOf(Contact? c, ChatThread? t, string app)
    {
        var igId = t?.IgId ?? c?.IgId;
        if (Ig.Ready && igId != null) return "Instagram";
        if (t != null) return t.App;
        if (c?.Phone != null && (app.Length == 0 || app.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase)) && c.App is "" or "WhatsApp") return "WhatsApp";
        if (c?.Instagram != null) return "Instagram";
        return app.Length > 0 ? app : c?.App is { Length: > 0 } a ? a : "their chat app";
    }

    /// <summary>Chat actions. Null = not one of these.</summary>
    private async Task<(string, bool)?> RunChatActionAsync(string name, JsonElement args)
    {
        switch (name)
        {
            case "remember_contact":
                return (_contacts.Remember(Arg(args, "nickname"), Arg(args, "name"), Arg(args, "app"), Arg(args, "instagram_username"), Arg(args, "phone")), false);
            case "forget_contact":
                return (_contacts.Forget(Arg(args, "nickname")) ? "Forgot that nickname." : "No such nickname.", false);
            case "list_chats":
            {
                var recent = _chats.Threads.Take(10).Select(t => $"{t.Title} ({t.App}{(t.Unread > 0 ? $", {t.Unread} unread" : "")}): \"{t.LastText}\"").ToList();
                var nick = _contacts.Items.Select(c => $"{c.Nickname} = {c.Name}{(c.App.Length > 0 ? " on " + c.App : "")}").ToList();
                return ((recent.Count == 0 ? "No chats since the notch started." : "Recent chats:\n" + string.Join("\n", recent)) +
                        (nick.Count == 0 ? "\nNo nicknames saved yet." : "\nNicknames: " + string.Join("; ", nick)) +
                        (Ig.Ready ? "\nInstagram DMs are connected." : ""), false);
            }
            case "read_messages":
            {
                var who = Arg(args, "who");
                var (c, t) = Resolve(who, "");
                if (t == null)
                    return ($"No messages from {Who(c, null, who)} since the notch started (it only sees chats that arrive as notifications while it runs" +
                            (Ig.Ready ? ", plus Instagram DMs" : "") + ").", false);
                t.Unread = 0;
                UpdateChatsState();
                return ($"Latest with {t.Title} on {t.App}:\n" + string.Join("\n", t.Messages.TakeLast(8).Select(m => $"[{m.TimeText}] {(m.Mine ? "You" : m.From)}: {m.Text}")), false);
            }
            case "send_message":
            {
                var who = Arg(args, "who");
                var text = Arg(args, "text");
                var app = Arg(args, "app");
                if (text.Length == 0) return ("The message is empty.", false);
                var (c, t) = Resolve(who, app);
                if (c == null && t == null)
                    return ($"I don't know who \"{who}\" is yet: no chat from them since the notch started and no nickname saved. " +
                            "Ask the user for their name exactly as it shows in WhatsApp / Instagram (or their Instagram username, or phone number for WhatsApp), " +
                            "save it with remember_contact, then try again.", false);
                var label = Who(c, t, who);
                var route = RouteOf(c, t, app);
                var key = ContactBook.Norm(c?.Nickname ?? t?.Title ?? who);
                var ok = ArgBool(args, "confirmed", false) && _pendingSend is { } p && p.until > DateTime.Now && p.who == key &&
                         string.Equals(p.text.Trim(), text.Trim(), StringComparison.Ordinal);
                if (!ok)
                {
                    _pendingSend = (key, text, DateTime.Now.AddMinutes(3));
                    return ($"NOT SENT YET. Ready to send to {label} on {route}: \"{text}\". Read this exact message to the user and ask if you should send it. " +
                            "Only after a clear yes, call send_message again with the same who and text and confirmed=true. If they want changes, call it again (unconfirmed) with the new text.", false);
                }
                _pendingSend = null;
                return (await DeliverAsync(c, t, app, label, text), false);
            }
        }
        return null;
    }

    /// <summary>Sends it the best way available, and says honestly how it went.</summary>
    private async Task<string> DeliverAsync(Contact? c, ChatThread? t, string app, string label, string text)
    {
        // 1) the official Instagram API (Business / Creator account with a token)
        var igId = t?.IgId ?? c?.IgId;
        if (Ig.Ready && igId == null && c?.Instagram != null)
            igId = (await Ig.ConversationsAsync(1)).FirstOrDefault(x => x.OtherName.Equals(c.Instagram, StringComparison.OrdinalIgnoreCase))?.OtherId;
        string? igError = null;
        if (Ig.Ready && igId != null)
        {
            igError = await Ig.SendAsync(igId, text);
            if (igError == null)
            {
                if (t != null) _chats.AddMine(t, text);
                if (c != null && c.IgId != igId) { c.IgId = igId; _contacts.Save(); }
                Eyes.Express(EyeMood.Happy, 1000);
                return $"Sent to {label} on Instagram.";
            }
        }
        var note = igError != null ? $" (Instagram's API said: {igError})" : "";

        // 2) the chat notification's own Reply box
        if (t != null)
        {
            var r = await _chats.ReplyAsync(t, text);
            UpdateChatsState();
            if (r is ReplyResult.SentInline or ReplyResult.SentFromCenter) { Eyes.Express(EyeMood.Happy, 1000); return $"Sent to {label} on {t.App}{note}."; }
            if (r == ReplyResult.CopiedAndOpened)
                return $"Couldn't send it directly (their notification is gone){note}, so I copied the message and opened {t.App}: open the chat with {t.Title}, paste (Ctrl+V) and press send.";
        }

        // 3) through the linked phone: its notification Reply, else its WhatsApp / Instagram with the message ready
        if (t == null && await SendThroughPhoneAsync(c, c?.Name ?? label, text, app) is { } viaPhone && !viaPhone.StartsWith("I don't know", StringComparison.Ordinal))
            return "Through the phone: " + viaPhone + note;

        // 4) open their chat on this PC with the message ready
        try { System.Windows.Clipboard.SetText(text); } catch { }
        if (c?.Phone != null && (app.Length == 0 || app.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase)) && c.App is "" or "WhatsApp")
        {
            var digits = new string(c.Phone.Where(char.IsDigit).ToArray());
            PcControl.Shell($"https://wa.me/{digits}?text={Uri.EscapeDataString(text)}");
            return $"Opened WhatsApp with the message to {label} typed in{note}: the user just presses send.";
        }
        if (c?.Instagram != null)
        {
            PcControl.Shell($"https://ig.me/m/{Uri.EscapeDataString(c.Instagram)}");
            return $"Opened the Instagram chat with @{c.Instagram} and copied the message{note}: the user pastes it (Ctrl+V) and presses send.";
        }
        ChatService.OpenApp(app.Length > 0 ? app : c?.App ?? "");
        return $"Couldn't send it directly{note}. I copied the message: open the chat with {label}, paste (Ctrl+V) and press send. " +
               "Tip: saving their phone number (WhatsApp) or Instagram username with remember_contact lets me open the right chat next time.";
    }
}
