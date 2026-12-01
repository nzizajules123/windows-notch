using System.Text.Json;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>"What is this?" / "explain this": the AI looks at what the user highlighted, or — when nothing is
/// highlighted (a picture, a button, a video) — the user drags a box around it and the AI sees that part.</summary>
public partial class NotchWindow
{
    private bool _picking;

    private static object[] SelectionTools() => new object[]
    {
        new { name = "explain_selection", description = "See what the user means by 'this': first the text they highlighted in the app in front; if nothing is highlighted, they drag a box around the part of the screen they mean and you receive it as an image. Use it whenever they point at something: 'what is this?', 'explain this', 'what does this mean?', 'translate this', 'summarize this', 'is this right?', 'read this', 'what's this word / picture / error?'. Use mode='area' when they say 'let me show you', 'I'll select it', or mean a picture or something that can't be highlighted.",
              parameters = Obj(new
              {
                  question = Str("What they want: e.g. 'explain it simply', 'translate to French', 'is the answer right?'"),
                  mode = Choice("auto (highlighted text, else pick an area) — the default; area = always let them drag a box", "auto", "area"),
              }) },
    };

    private async Task<(string, bool)?> RunSelectionActionAsync(string name, JsonElement args)
    {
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

    private static string Friendly(string app) => app.ToLowerInvariant() switch
    {
        "" => "the app",
        "chrome" => "Chrome", "msedge" => "Edge", "firefox" => "Firefox", "brave" => "Brave", "opera" => "Opera",
        "code" => "VS Code", "winword" => "Word", "excel" => "Excel", "powerpnt" => "PowerPoint", "acrord32" or "acrobat" => "Acrobat",
        "notepad" => "Notepad", "windowsterminal" => "the terminal", "whatsapp" => "WhatsApp", "outlook" or "olk" => "Outlook",
        _ => app,
    };
}
