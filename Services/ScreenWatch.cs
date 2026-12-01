using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WindowsNotch.Services;

/// <summary>
/// Watch-and-help: while it's on, the screen is looked at every few seconds — only when it has changed — by a fast
/// Gemini model that answers one question: is there a clear problem worth interrupting for (an error, a failing build,
/// a bug or typo in code, a wrong answer)? Only then does it raise <see cref="Found"/>. Minor or uncertain things are
/// ignored and the same issue is never said twice. Stops by itself after an hour.
/// </summary>
public sealed class ScreenWatch
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Func<string?> _key;
    private CancellationTokenSource? _cts;
    private string? _model;
    private readonly List<string> _said = new();

    public ScreenWatch(Func<string?> key) => _key = key;

    public bool On => _cts != null;
    public string Focus { get; private set; } = "";
    public DateTime Until { get; private set; }
    /// <summary>A problem worth telling the user about (raised on a background thread).</summary>
    public event Action<string>? Found;
    /// <summary>Watching stopped by itself (time limit, or the key stopped working): the reason.</summary>
    public event Action<string>? Stopped;
    /// <summary>Is the PC locked (no point watching the lock screen).</summary>
    public Func<bool>? Paused { get; set; }

    public void Start(string focus, int minutes = 60)
    {
        Stop();
        Focus = focus.Trim();
        Until = DateTime.Now.AddMinutes(Math.Clamp(minutes, 5, 180));
        _said.Clear();
        var cts = new CancellationTokenSource();
        _cts = cts;
        _ = Task.Run(() => LoopAsync(cts.Token));
        App.Log($"watch: on ({(Focus.Length > 0 ? Focus : "anything")}) until {Until:HH:mm}");
    }

    public void Stop()
    {
        if (_cts == null) return;
        _cts.Cancel();
        _cts = null;
        App.Log("watch: off");
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        byte[]? lastThumb = null;
        var lastLook = DateTime.MinValue;
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(4000, ct); } catch (OperationCanceledException) { return; }
            if (DateTime.Now > Until) { Finish("time's up"); return; }
            if (Paused?.Invoke() == true) continue;
            try
            {
                var shot = PcControl.CaptureScreen();
                var thumb = Thumb(shot);
                // only look when the screen has really changed, and at most every 9 s
                if (lastThumb != null && Diff(thumb, lastThumb) < 2.2) continue;
                if (DateTime.Now - lastLook < TimeSpan.FromSeconds(9)) continue;
                lastThumb = thumb;
                lastLook = DateTime.Now;
                var said = await LookAsync(Jpeg(shot), ct);
                failures = 0;
                if (said != null) Found?.Invoke(said);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                App.Log("watch: " + ex.Message);
                if (++failures >= 5) { Finish("the screen check kept failing (" + ex.Message + ")"); return; }
            }
        }
    }

    private void Finish(string why)
    {
        _cts = null;
        App.Log("watch: stopped — " + why);
        Stopped?.Invoke(why);
    }

    /// <summary>Asks Gemini about one screenshot: the sentence to say, or null when there's nothing worth saying.</summary>
    private async Task<string?> LookAsync(byte[] jpeg, CancellationToken ct)
    {
        var key = _key();
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("no Gemini key");
        _model ??= await PickModelAsync(key);
        var already = _said.Count == 0 ? "nothing yet" : string.Join(" | ", _said.TakeLast(6));
        var prompt =
            "You are a helpful assistant glancing at the user's screen while they " + (Focus.Length > 0 ? Focus : "work") + ". " +
            "Is there a CLEAR problem worth interrupting them for right now? For example: an error message or exception, a failing build or test, " +
            "a red squiggle / obvious bug or typo in the visible code (say the line number if you can see it), a wrong answer in their homework or exercise, " +
            "a warning dialog they may have missed. Ignore anything minor, cosmetic, uncertain, or just unfinished work in progress. " +
            "Don't comment on what they're doing if nothing is wrong. You already told them: " + already + " — never repeat those. " +
            "Answer only with JSON: {\"issue\": true or false, \"say\": \"one short, friendly, specific sentence (max 25 words) saying what's wrong and where, and the fix if it's obvious\"}.";
        var body = new
        {
            contents = new[] { new { parts = new object[] { new { text = prompt }, new { inline_data = new { mime_type = "image/jpeg", data = Convert.ToBase64String(jpeg) } } } } },
            generationConfig = new { responseMimeType = "application/json", temperature = 0.2 },
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent");
        req.Headers.Add("x-goog-api-key", key.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var res = await Http.SendAsync(req, ct);
        var json = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Gemini {(int)res.StatusCode}");
        using var doc = JsonDocument.Parse(json);
        var text = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString() ?? "";
        using var ans = JsonDocument.Parse(text);
        if (!ans.RootElement.TryGetProperty("issue", out var issue) || issue.ValueKind != JsonValueKind.True) return null;
        var say = ans.RootElement.TryGetProperty("say", out var s) ? s.GetString()?.Trim() ?? "" : "";
        if (say.Length == 0 || _said.Any(x => Similar(x, say))) return null;
        _said.Add(say);
        App.Log("watch: noticed — " + say);
        return say;
    }

    private static bool Similar(string a, string b)
    {
        var wa = a.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();
        var wb = b.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();
        if (wa.Count == 0 || wb.Count == 0) return a.Equals(b, StringComparison.OrdinalIgnoreCase);
        return wa.Intersect(wb).Count() >= Math.Min(wa.Count, wb.Count) * 0.6;
    }

    private static async Task<string> PickModelAsync(string key)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=200");
            req.Headers.Add("x-goog-api-key", key.Trim());
            using var res = await Http.SendAsync(req);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var names = doc.RootElement.GetProperty("models").EnumerateArray()
                .Where(m => m.TryGetProperty("supportedGenerationMethods", out var g) && g.EnumerateArray().Any(x => x.GetString() == "generateContent"))
                .Select(m => m.GetProperty("name").GetString()!.Replace("models/", "")).ToList();
            // fast and cheap first: it runs every few seconds
            foreach (var want in new[] { "gemini-flash-lite-latest", "gemini-2.5-flash-lite", "gemini-flash-latest", "gemini-2.5-flash" })
                if (names.Contains(want)) return want;
            return names.FirstOrDefault(n => n.Contains("flash-lite") && !n.Contains("preview") && !n.Contains("tts"))
                ?? names.FirstOrDefault(n => n.Contains("flash") && !n.Contains("live") && !n.Contains("tts") && !n.Contains("image") && !n.Contains("audio"))
                ?? "gemini-2.5-flash-lite";
        }
        catch { return "gemini-2.5-flash-lite"; }
    }

    // ---- change detection: a tiny greyscale copy of the screen
    private static byte[] Thumb(BitmapSource src)
    {
        var small = new TransformedBitmap(src, new ScaleTransform(64.0 / src.PixelWidth, 36.0 / src.PixelHeight));
        var gray = new FormatConvertedBitmap(small, PixelFormats.Gray8, null, 0);
        var px = new byte[gray.PixelWidth * gray.PixelHeight];
        gray.CopyPixels(px, gray.PixelWidth, 0);
        return px;
    }

    private static double Diff(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return 255;
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (double)sum / a.Length;
    }

    private static byte[] Jpeg(BitmapSource img)
    {
        if (img.PixelWidth > 1600)
        {
            var s = 1600.0 / img.PixelWidth;
            img = new TransformedBitmap(img, new ScaleTransform(s, s));
        }
        var enc = new JpegBitmapEncoder { QualityLevel = 75 };
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new System.IO.MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
