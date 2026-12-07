using System.Text;
using System.Text.Json;

namespace WindowsNotch;

/// <summary>"What did I miss?": the AI sums up the notifications that came in while you were away (behind the privacy
/// screen, on a break, or simply not at the PC), leading with what needs you.</summary>
public partial class NotchWindow
{
    /// <summary>When you last went away (privacy / standby screen or a break started), for "what did I miss?".</summary>
    private DateTime? _awaySince;

    private static object[] MissedTools() => new object[]
    {
        new { name = "what_did_i_miss", description = "Sum up the notifications that came in while the user was away: 'what did I miss?', 'anything new?', 'did anyone message me?', 'catch me up'. By default it covers the time since they last left (privacy screen, standby or a break), else the last 3 hours.",
              parameters = Obj(new { minutes = Num("Optional: only the last N minutes, when they say e.g. 'in the last hour' (60)") }) },
    };

    private static object Num(string description) => new { type = "NUMBER", description };

    private Task<(string, bool)?> RunMissedActionAsync(string name, JsonElement args)
    {
        if (name != "what_did_i_miss") return Task.FromResult<(string, bool)?>(null);
        var now = DateTime.Now;
        var mins = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("minutes", out var m) && m.TryGetDouble(out var d) && d > 0 ? d : 0;
        var since = mins > 0 ? now.AddMinutes(-mins)
                  : _awaySince is { } a && now - a < TimeSpan.FromHours(16) ? a
                  : now.AddHours(-3);
        var items = _history.Where(e => e.Time >= since).OrderBy(e => e.Time).ToList();
        var span = Ago(now - since);
        if (items.Count == 0)
            return Task.FromResult<(string, bool)?>(($"No notifications came in during the last {span}. Tell them nothing new arrived.", false));

        var sb = new StringBuilder();
        sb.AppendLine($"{items.Count} notification{(items.Count == 1 ? "" : "s")} came in during the last {span} (oldest first):");
        foreach (var e in items.TakeLast(40))
        {
            var n = e.Data;
            var body = n.Body.Length > 220 ? n.Body[..220] + "…" : n.Body;
            sb.AppendLine($"- [{Ago(now - e.Time)} ago] {n.App}: {n.Title}{(body.Length > 0 ? " — " + body : "")}");
        }
        if (items.Count > 40) sb.AppendLine($"(and {items.Count - 40} older ones)");
        sb.Append("Catch them up in a few spoken sentences: first what needs them (messages from people, by name, and what they want; " +
                  "reminders; anything urgent), then sum up the rest briefly (e.g. \"plus 6 updates from Slack, Yelp and LinkedIn, nothing urgent\"). " +
                  "Don't read everything word for word. If someone wrote to them, offer to read the message or reply.");
        App.Log($"missed: {items.Count} since {since:HH:mm}");
        return Task.FromResult<(string, bool)?>((sb.ToString(), false));
    }

    private static string Ago(TimeSpan t) =>
        t.TotalMinutes < 1 ? "moment" : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" : t.TotalHours < 2 ? "1 hour" : $"{(int)t.TotalHours} hours";
}
