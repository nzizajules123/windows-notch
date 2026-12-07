using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace WindowsNotch.Services;

/// <summary>
/// Gets the text the user has highlighted in the app in front, for "what is this?" / "explain this".
/// First it asks the app politely through UI Automation (no side effects). If the app doesn't say, it presses
/// Ctrl+C and reads what was copied, then puts the user's clipboard back. Terminals never get Ctrl+C (it would stop
/// the running program there).
/// </summary>
public static class SelectionGrab
{
    public const int MaxChars = 8000;

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    private static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
    { "WindowsTerminal", "wt", "cmd", "powershell", "pwsh", "conhost", "OpenConsole", "mintty", "alacritty", "wezterm-gui", "putty", "kitty", "Hyper", "Tabby" };

    // code editors that copy the whole current line when nothing is selected
    private static readonly HashSet<string> LineCopiers = new(StringComparer.OrdinalIgnoreCase)
    { "Code", "Code - Insiders", "Cursor", "Windsurf", "devenv", "sublime_text", "idea64", "pycharm64", "webstorm64", "rider64", "studio64", "clion64", "goland64" };

    /// <summary>The app in front (its process name, or "" when it's the notch itself / nothing).</summary>
    public static string ForegroundApp(out IntPtr hwnd)
    {
        hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return "";
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == Environment.ProcessId) return "";
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; } catch { return ""; }
    }

    /// <summary>The highlighted text in the app in front (trimmed, at most <see cref="MaxChars"/>), or "" when nothing is
    /// highlighted. Call on the UI thread (the clipboard needs it).</summary>
    public static async Task<(string text, string app)> GetAsync()
    {
        var (text, app, _) = await GetWithWindowAsync();
        return (text, app);
    }

    /// <summary>Like <see cref="GetAsync"/>, plus the window it came from (to paste a rewrite back into).</summary>
    public static async Task<(string text, string app, IntPtr hwnd)> GetWithWindowAsync()
    {
        var app = ForegroundApp(out var hwnd);
        if (app.Length == 0) return ("", "", IntPtr.Zero);

        var text = await ViaAutomationAsync(hwnd);
        if (text.Length == 0 && !Terminals.Contains(app))
            text = await ViaCopyAsync(LineCopiers.Contains(app));
        text = text.Trim();
        if (text.Length > MaxChars) text = text[..MaxChars] + " …";
        return (text, app, hwnd);
    }

    /// <summary>
    /// Pastes <paramref name="text"/> into the app in front, replacing what's highlighted there, then puts the user's own
    /// clipboard back (and keeps our text out of Windows' clipboard history). Call on the UI thread.
    /// </summary>
    public static async Task<bool> PasteAsync(string text)
    {
        var saved = Save();
        var ok = false;
        for (int i = 0; i < 3 && !ok; i++)
        {
            try
            {
                var d = new DataObject();
                d.SetData(DataFormats.UnicodeText, text);
                d.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[] { 0, 0, 0, 0 }));
                Clipboard.SetDataObject(d, true);
                ok = true;
            }
            catch (COMException) { await Task.Delay(40); }
            catch { break; }
        }
        if (!ok) return false;
        await Task.Delay(60);
        if (!PcControl.Keys("ctrl+v")) { Restore(saved); return false; }
        await Task.Delay(350);   // let the app read the clipboard before we put the old one back
        Restore(saved);
        return true;
    }

    // ---- 1: UI Automation (Word, Edge/Chrome pages, Notepad, Windows Terminal, many others)
    private static async Task<string> ViaAutomationAsync(IntPtr hwnd)
    {
        var work = Task.Run(() =>
        {
            try
            {
                var el = AutomationElement.FocusedElement;
                if (el == null) return "";
                Native.GetWindowThreadProcessId(hwnd, out var pid);
                if (el.Current.ProcessId != pid) return "";
                if (!el.TryGetCurrentPattern(TextPattern.Pattern, out var p)) return "";
                var parts = ((TextPattern)p).GetSelection().Select(r => r.GetText(MaxChars + 1)).Where(s => !string.IsNullOrWhiteSpace(s));
                return string.Join("\n", parts);
            }
            catch { return ""; }
        });
        // some apps answer UI Automation very slowly: don't keep the user waiting
        return await Task.WhenAny(work, Task.Delay(1500)) == work ? work.Result : "";
    }

    // ---- 2: Ctrl+C, then the user's clipboard goes back the way it was
    private static readonly string[] KeepFormats =
    {
        DataFormats.UnicodeText, DataFormats.Text, DataFormats.Rtf, DataFormats.Html, DataFormats.CommaSeparatedValue,
        DataFormats.FileDrop, DataFormats.Bitmap, "PNG",
    };

    private static async Task<string> ViaCopyAsync(bool lineCopier)
    {
        var saved = Save();
        var before = GetClipboardSequenceNumber();
        if (!PcControl.Keys("ctrl+c")) return "";
        var changed = false;
        for (int i = 0; i < 12 && !changed; i++)
        {
            await Task.Delay(50);
            changed = GetClipboardSequenceNumber() != before;
        }
        if (!changed) return "";   // nothing highlighted: the app copied nothing
        await Task.Delay(60);      // let the app finish writing all its formats
        var text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
        Restore(saved);
        // VS Code & co. copy the current line when nothing is selected: that isn't a selection
        if (lineCopier && text.EndsWith('\n') && text.TrimEnd('\r', '\n').IndexOf('\n') < 0) return "";
        return text;
    }

    private static DataObject? Save()
    {
        try
        {
            var src = Clipboard.GetDataObject();
            if (src == null) return null;
            var copy = new DataObject();
            var any = false;
            foreach (var f in KeepFormats)
            {
                try
                {
                    if (!src.GetDataPresent(f, false)) continue;
                    var d = src.GetData(f, false);
                    if (d == null) continue;
                    copy.SetData(f, d);
                    any = true;
                }
                catch { }
            }
            return any ? copy : null;
        }
        catch { return null; }
    }

    private static void Restore(DataObject? saved)
    {
        for (int i = 0; i < 3; i++)
        {
            try
            {
                if (saved == null) { Clipboard.Clear(); return; }
                // keep our put-back out of Windows' clipboard history (Win+V)
                saved.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[] { 0, 0, 0, 0 }));
                Clipboard.SetDataObject(saved, true);
                return;
            }
            catch (COMException) { Thread.Sleep(40); }   // someone else has the clipboard open for a moment
            catch { return; }
        }
    }
}
