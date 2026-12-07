using System.Text.Json;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>"What is this?" / "explain this": the AI looks at what the user highlighted, or — when nothing is
/// highlighted (a picture, a button, a video) — the user drags a box around it and the AI sees that part.</summary>
public partial class NotchWindow
{
    private bool _picking;
    // the text being rewritten in place: where it came from, so the new text goes back to the same window
    private (string text, string app, IntPtr hwnd, DateTime at)? _rewrite;

    private static object[] SelectionTools() => new object[]
    {
        new { name = "explain_selection", description = "See what the user means by 'this': first the text they highlighted in the app in front; if nothing is highlighted, they drag a box around the part of the screen they mean and you receive it as an image. Use it whenever they point at something: 'what is this?', 'explain this', 'what does this mean?', 'what does this say in English?', 'summarize this', 'is this right?', 'read this', 'what's this word / picture / error?'. Use mode='area' when they say 'let me show you', 'I'll select it', or mean a picture or something that can't be highlighted.",
              parameters = Obj(new
              {
                  question = Str("What they want: e.g. 'explain it simply', 'translate to French', 'is the answer right?'"),
                  mode = Choice("auto (highlighted text, else pick an area) — the default; area = always let them drag a box", "auto", "area"),
              }) },
        new { name = "rewrite_selection", description = "Change the text the user highlighted, right where it is (an email, a chat message, a document): 'make it more polite', 'fix the grammar', 'make it shorter', 'more formal', 'translate this to French' / 'write it in Spanish' (putting it into another language for them to send or keep), 'add emojis', 'rewrite this'. Step 1: this gives you the highlighted text. Step 2: you call replace_selection with the new text, which replaces it in their app. Use explain_selection instead when they only want to understand it (e.g. foreign text they're reading: 'what does this say?').",
              parameters = Obj(new { instruction = Str("How to change it, in their words: 'more polite', 'fix grammar and spelling', 'translate to French', 'shorter'") }, "instruction") },
        new { name = "replace_selection", description = "Step 2 of rewrite_selection: put your rewritten text in place of what the user highlighted. Pass only the finished text itself: no quotes, notes or explanations.",
              parameters = Obj(new { text = Str("The finished new text, exactly as it should appear (keep line breaks)") }, "text") },
    };

    private async Task<(string, bool)?> RunSelectionActionAsync(string name, JsonElement args)
    {
        if (name == "rewrite_selection") return await RewriteSelectionAsync(args);
        if (name == "replace_selection") return await ReplaceSelectionAsync(args);
        if (name != "explain_selection") return null;
        var q = Arg(args, "question");
        var ask = q.Length > 0 ? q : "what it is / what it means, simply";

        if (!Arg(args, "mode").Equals("area", StringComparison.OrdinalIgnoreCase))
        {
            var (text, app) = await SelectionGrab.GetAsync();
            if (text.Length > 0)
            {
                var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                Say($"✨ Got it · {words} word{(words == 1 ? "" : "s")} from {Friendly(app)}", 2600, speak: false);
                App.Log($"selection: {text.Length} chars from {app}");
                return ($"The user highlighted this in {Friendly(app)}:\n\"\"\"\n{text}\n\"\"\"\nAnswer them about it: {ask}. " +
                        "Speak naturally and keep it short unless they asked for detail; don't read the whole text back.", false);
            }
        }

        if (_picking) return ("The user is already picking an area of the screen.", false);
        _picking = true;
        try
        {
            Collapse();
            _ = _talk.SayToModelAsync("(The user is now dragging a box around what they mean. Say only a few words, like \"Sure, show me\", then wait for the image.)");
            var area = await RegionPicker.PickAsync(q.Length > 0 && q.Length < 60 ? $"Drag around it · {q}" : "Drag around what you want me to look at");
            if (area == null) return ("The user cancelled (pressed Esc). Nothing was picked; don't guess what they meant.", false);
            byte[] jpeg;
            try { jpeg = RegionPicker.Jpeg(area); }
            catch (Exception ex) { return ("Couldn't read that part of the screen: " + ex.Message, false); }
            await _talk.SendImageAsync(jpeg);
            Say("✨ Looking…", 1800, speak: false);
            App.Log($"selection: area {area.PixelWidth}x{area.PixelHeight}");
            return ("The part of the screen the user picked was just sent to you as an image. Look at it carefully and answer: " + ask +
                    ". Be specific about what you see; keep it short unless they asked for detail.", false);
        }
        finally { _picking = false; }
    }

    private async Task<(string, bool)> RewriteSelectionAsync(JsonElement args)
    {
        var how = Arg(args, "instruction");
        var (text, app, hwnd) = await SelectionGrab.GetWithWindowAsync();
        if (text.Length == 0)
            return ("Nothing is highlighted in the app in front. Ask them to highlight the text they want changed, then ask again.", false);
        if (text.EndsWith(" …")) return ("That's a lot of text (over 8000 characters). Ask them to highlight a smaller part.", false);
        _rewrite = (text, app, hwnd, DateTime.Now);
        Say($"✍️ Rewriting {Words(text)} from {Friendly(app)}…", 2600, speak: false);
        App.Log($"rewrite: {text.Length} chars from {app}");
        return ($"The user highlighted this in {Friendly(app)}:\n\"\"\"\n{text}\n\"\"\"\n" +
                $"Rewrite it as they asked: {(how.Length > 0 ? how : "improve it")}. Keep their meaning, their language (unless they asked to translate) " +
                "and the kind of text it is (a chat message stays casual unless asked otherwise). Then call replace_selection with ONLY the new text. " +
                "Don't read the new text out loud; once it's replaced, just say a few words like \"Done, have a look\".", false);
    }

    private async Task<(string, bool)> ReplaceSelectionAsync(JsonElement args)
    {
        var text = Arg(args, "text").Replace("\\n", "\n");   // the model sometimes writes line breaks as \n
        if (_rewrite is not { } r || DateTime.Now - r.at > TimeSpan.FromMinutes(5))
            return ("There's nothing waiting to be replaced. Call rewrite_selection first (while the text is highlighted).", false);
        if (text.Trim().Length == 0) return ("The new text is empty; nothing was replaced.", false);
        // back to the window the text came from, if something else came to the front meanwhile
        if (r.hwnd != IntPtr.Zero && Native.GetForegroundWindow() != r.hwnd)
        {
            AppsService.Focus(r.hwnd);
            await Task.Delay(350);
        }
        if (!await SelectionGrab.PasteAsync(text)) return ("Couldn't paste the new text (the clipboard was busy). Ask them to try again.", false);
        _rewrite = null;
        Say($"✍️ Rewritten in {Friendly(r.app)} · Ctrl+Z undoes it", 3200, speak: false);
        App.Log($"rewrite: replaced {r.text.Length} → {text.Length} chars in {r.app}");
        return ($"Done: the highlighted text in {Friendly(r.app)} was replaced ({text.Length} characters). Tell them in a few words; Ctrl+Z in that app undoes it.", false);
    }

    private static string Words(string text)
    {
        var n = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return $"{n} word{(n == 1 ? "" : "s")}";
    }

    private static string Friendly(string app) => app.ToLowerInvariant() switch
    {
        "" => "the app",
        "chrome" => "Chrome", "msedge" => "Edge", "firefox" => "Firefox", "brave" => "Brave", "opera" => "Opera",
        "code" => "VS Code", "winword" => "Word", "excel" => "Excel", "powerpnt" => "PowerPoint", "acrord32" or "acrobat" => "Acrobat",
        "notepad" => "Notepad", "windowsterminal" => "the terminal", "whatsapp" => "WhatsApp", "outlook" or "olk" => "Outlook",
        _ => app,
    };
}
