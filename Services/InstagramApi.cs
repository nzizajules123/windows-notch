using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace WindowsNotch.Services;

/// <summary>
/// Instagram's official messaging API ("Instagram API with Instagram Login", graph.instagram.com) for Business / Creator
/// accounts: reads recent DMs (polled, so no web server is needed) and sends replies. Needs an access token with
/// instagram_business_basic + instagram_business_manage_messages from your own Meta app, and "Allow access to messages"
/// on in Instagram (Settings › Messages and story replies › Connected tools). Without App Review Meta only lets the app
/// message people who have a role on it, and replies only go to people who messaged you first.
/// </summary>
public sealed class InstagramApi
{
    private const string Base = "https://graph.instagram.com/v21.0";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly Func<string?> _token;

    public sealed record Msg(string Id, string FromId, string FromName, string Text, DateTime Time);
    public sealed record Conversation(string Id, string OtherId, string OtherName, List<Msg> Messages);

    public InstagramApi(Func<string?> token) => _token = token;
    public bool Ready => !string.IsNullOrWhiteSpace(_token());
    public string? MyId { get; private set; }
    public string? MyUsername { get; private set; }
    public string? LastError { get; private set; }

    private async Task<JsonDocument?> GetAsync(string pathAndQuery)
    {
        var t = _token();
        if (string.IsNullOrWhiteSpace(t)) return null;
        using var req = new HttpRequestMessage(HttpMethod.Get, Base + pathAndQuery);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", t.Trim());
        using var res = await Http.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) { LastError = ErrorOf(body) ?? res.StatusCode.ToString(); return null; }
        LastError = null;
        return JsonDocument.Parse(body);
    }

    private static string? ErrorOf(string body)
    {
        try { return JsonDocument.Parse(body).RootElement.GetProperty("error").GetProperty("message").GetString(); } catch { return null; }
    }

    /// <summary>Checks the token: returns "@username" or null (see LastError).</summary>
    public async Task<string?> CheckAsync()
    {
        try
        {
            using var d = await GetAsync("/me?fields=user_id,username");
            if (d == null) return null;
            MyId = d.RootElement.TryGetProperty("user_id", out var id) ? id.ToString() : d.RootElement.GetProperty("id").GetString();
            MyUsername = d.RootElement.TryGetProperty("username", out var u) ? u.GetString() : null;
            return "@" + MyUsername;
        }
        catch (Exception ex) { LastError = ex.Message; return null; }
    }

    /// <summary>Recent conversations with their latest messages (newest first).</summary>
    public async Task<List<Conversation>> ConversationsAsync(int messages = 5)
    {
        var list = new List<Conversation>();
        try
        {
            if (MyId == null && await CheckAsync() == null) return list;
            using var d = await GetAsync($"/me/conversations?platform=instagram&fields=participants,messages.limit({messages}){{id,message,from,created_time}}");
            if (d == null || !d.RootElement.TryGetProperty("data", out var data)) return list;
            foreach (var c in data.EnumerateArray())
            {
                string otherId = "", otherName = "";
                if (c.TryGetProperty("participants", out var ps) && ps.TryGetProperty("data", out var pd))
                    foreach (var p in pd.EnumerateArray())
                    {
                        var pid = p.TryGetProperty("id", out var x) ? x.GetString() ?? "" : "";
                        if (pid == MyId || p.TryGetProperty("username", out var un) && un.GetString() == MyUsername) continue;
                        otherId = pid;
                        otherName = p.TryGetProperty("username", out var n) ? n.GetString() ?? "" : "";
                    }
                var msgs = new List<Msg>();
                if (c.TryGetProperty("messages", out var ms) && ms.TryGetProperty("data", out var md))
                    foreach (var m in md.EnumerateArray())
                    {
                        var from = m.TryGetProperty("from", out var f) ? f : default;
                        msgs.Add(new Msg(
                            m.TryGetProperty("id", out var mid) ? mid.GetString() ?? "" : "",
                            from.ValueKind == JsonValueKind.Object && from.TryGetProperty("id", out var fid) ? fid.GetString() ?? "" : "",
                            from.ValueKind == JsonValueKind.Object && from.TryGetProperty("username", out var fu) ? fu.GetString() ?? "" : "",
                            m.TryGetProperty("message", out var tx) ? tx.GetString() ?? "" : "",
                            m.TryGetProperty("created_time", out var ct) && DateTime.TryParse(ct.GetString(), out var when) ? when.ToLocalTime() : DateTime.Now));
                    }
                if (otherId.Length > 0) list.Add(new Conversation(c.GetProperty("id").GetString() ?? "", otherId, otherName, msgs));
            }
        }
        catch (Exception ex) { LastError = ex.Message; App.Log("instagram api: " + ex.Message); }
        return list;
    }

    /// <summary>Sends a text DM to an Instagram-scoped user ID. Null = sent, else the reason it wasn't.</summary>
    public async Task<string?> SendAsync(string igsid, string text)
    {
        var t = _token();
        if (string.IsNullOrWhiteSpace(t)) return "Instagram isn't connected.";
        if (Encoding.UTF8.GetByteCount(text) > 1000) return "Instagram messages can be at most 1000 bytes; make it shorter.";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Base + "/me/messages");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", t.Trim());
            req.Content = new StringContent(JsonSerializer.Serialize(new { recipient = new { id = igsid }, message = new { text } }), Encoding.UTF8, "application/json");
            using var res = await Http.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            if (res.IsSuccessStatusCode) { App.Log("instagram api: sent"); return null; }
            var err = ErrorOf(body) ?? res.StatusCode.ToString();
            App.Log("instagram api: send failed: " + err);
            return err;
        }
        catch (Exception ex) { return ex.Message; }
    }
}
