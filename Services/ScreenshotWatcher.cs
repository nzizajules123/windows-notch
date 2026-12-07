using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WindowsNotch.Services;

/// <summary>
/// Notices when you take a screenshot: a new picture in your Screenshots folder (Win+PrtScn, and the Snipping Tool /
/// Win+Shift+S, which save there by default), or, when the Snipping Tool is set not to save, the picture it puts on the
/// clipboard (saved for you in the notch's own folder). Raises <see cref="Taken"/> on the UI thread with the file.
/// Only the Snipping Tool's clipboard pictures count: copying an image from a web page isn't a screenshot.
/// </summary>
public sealed class ScreenshotWatcher : IDisposable
{
    public event Action<string>? Taken;

    private static readonly HashSet<string> Snippers = new(StringComparer.OrdinalIgnoreCase) { "ScreenClippingHost", "SnippingTool", "ScreenSketch" };
    private static readonly string[] Pictures = { ".png", ".jpg", ".jpeg" };

    private readonly Dispatcher _ui;
    private FileSystemWatcher? _fsw;
    private HwndSource? _msg;
    private DateTime _lastFile = DateTime.MinValue;
    private string _lastPath = "";

    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();

    public ScreenshotWatcher(Dispatcher ui) { _ui = ui; }

    /// <summary>Your Screenshots folder (it can be moved, or live in OneDrive).</summary>
    public static string? Folder()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"), 0, IntPtr.Zero, out var p) == 0)
            {
                var s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        catch { }
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        return Directory.Exists(fallback) ? fallback : null;
    }

    public void Start()
    {
        try
        {
            var dir = Folder();
            if (dir != null)
            {
                Directory.CreateDirectory(dir);
                _fsw = new FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName, EnableRaisingEvents = true };
                _fsw.Created += (_, e) => { if (Pictures.Contains(Path.GetExtension(e.FullPath).ToLowerInvariant())) _ui.BeginInvoke(() => _ = FileArrivedAsync(e.FullPath)); };
                _fsw.Renamed += (_, e) => { if (Pictures.Contains(Path.GetExtension(e.FullPath).ToLowerInvariant())) _ui.BeginInvoke(() => _ = FileArrivedAsync(e.FullPath)); };
            }
            // a hidden message-only window that hears clipboard changes
            _msg = new HwndSource(new HwndSourceParameters("notch-screenshots") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
            _msg.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (m == 0x031D) _ = ClipboardChangedAsync();   // WM_CLIPBOARDUPDATE
                return IntPtr.Zero;
            });
            AddClipboardFormatListener(_msg.Handle);
            App.Log($"screenshots: watching {dir ?? "(no folder)"} and the Snipping Tool's clipboard");
        }
        catch (Exception ex) { App.Log("screenshots: " + ex.Message); }
    }

    private async Task FileArrivedAsync(string path)
    {
        if (path == _lastPath) return;   // Created and Renamed for the same file
        _lastPath = path;
        _lastFile = DateTime.Now;
        // wait until whoever is writing it has finished
        for (int i = 0; i < 25; i++)
        {
            try { using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { } break; }
            catch { await Task.Delay(120); }
        }
        if (File.Exists(path)) Taken?.Invoke(path);
    }

    private async Task ClipboardChangedAsync()
    {
        try
        {
            var owner = GetClipboardOwner();
            if (owner == IntPtr.Zero) return;
            Native.GetWindowThreadProcessId(owner, out var pid);
            if (pid == Environment.ProcessId) return;
            string name;
            try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { return; }
            if (!Snippers.Contains(name)) return;
            await Task.Delay(1600);   // if it's also saved to the Screenshots folder, that copy wins
            if (DateTime.Now - _lastFile < TimeSpan.FromSeconds(5)) return;
            if (!Clipboard.ContainsImage()) return;
            var img = Clipboard.GetImage();
            if (img == null) return;
            var dir = Path.Combine(App.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss}.png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var fs = File.Create(file)) enc.Save(fs);
            _lastFile = DateTime.Now;
            Taken?.Invoke(file);
        }
        catch (Exception ex) { App.Log("screenshots: clipboard " + ex.Message); }
    }

    public void Dispose()
    {
        _fsw?.Dispose();
        if (_msg != null) { RemoveClipboardFormatListener(_msg.Handle); _msg.Dispose(); }
    }
}
