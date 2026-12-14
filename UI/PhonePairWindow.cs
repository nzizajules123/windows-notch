using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WindowsNotch.Services;

namespace WindowsNotch.UI;

/// <summary>Link a phone: shows a 6-digit code to type in Notch Island on the phone, and the link's status.</summary>
public sealed class PhonePairWindow : Window
{
    private readonly PhoneLink _link;
    private readonly TextBlock _code = new(), _status = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private static readonly Brush Fg = Brushes.White;
    private static readonly Brush Dim = new SolidColorBrush(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF));

    public PhonePairWindow(PhoneLink link)
    {
        _link = link;
        Title = "Link a phone";
        Width = 420; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize; WindowStyle = WindowStyle.None; AllowsTransparency = true;
        Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = true;

        var p = new StackPanel { Margin = new Thickness(22) };
        p.Children.Add(new TextBlock { Text = "📱  Link your phone", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Fg });
        p.Children.Add(new TextBlock
        {
            Text = "On your Android phone: open Notch Island → Link with your PC → Find my PC (Wi-Fi & Bluetooth), pick this PC, and type the 6-digit code below.\n" +
                   "• Wi-Fi: phone & PC on the same Wi-Fi.\n" +
                   "• Bluetooth (no Wi-Fi needed): pair your PC in Android Bluetooth settings first, then pick it in Notch Island.",
            TextWrapping = TextWrapping.Wrap, Foreground = Dim, FontSize = 12, Margin = new Thickness(0, 6, 0, 14),
        });
        _code.FontSize = 40; _code.FontWeight = FontWeights.Bold; _code.Foreground = Fg; _code.HorizontalAlignment = HorizontalAlignment.Center;
        _code.FontFamily = new FontFamily("Consolas");
        p.Children.Add(_code);
        var ips = string.Join(", ", PhoneLink.LocalAddresses());
        p.Children.Add(new TextBlock
        {
            Text = $"This PC: {Environment.MachineName}" + (ips.Length > 0 ? $"  ·  {ips}" : ""),
            Foreground = Dim, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4),
        });
        _status.Foreground = Fg; _status.FontSize = 12.5; _status.TextWrapping = TextWrapping.Wrap; _status.HorizontalAlignment = HorizontalAlignment.Center;
        p.Children.Add(_status);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(Btn("Unpair", false, () =>
        {
            if (!_link.Paired) return;
            if (MessageBox.Show(this, "Forget the linked phone? You'd have to pair it again.", "Notch", MessageBoxButton.YesNo) == MessageBoxResult.Yes) _link.Unpair();
        }));
        buttons.Children.Add(Btn("Close", true, () => DialogResult = true));
        p.Children.Add(buttons);

        Content = new Border
        {
            CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromRgb(0x17, 0x17, 0x1C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Child = p,
        };
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is Border or StackPanel) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) DialogResult = true; };
        var code = _link.BeginPairing();
        _code.Text = code[..3] + " " + code[3..];
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _link.EndPairing(); };
        Refresh();
    }

    private void Refresh()
    {
        var bt = $"Bluetooth: {_link.BluetoothStatus}";
        if (_link.Connected)
        {
            var via = string.IsNullOrEmpty(_link.Transport) ? "" : $" via {_link.Transport}";
            var bat = _link.Battery >= 0 ? $" · battery {_link.Battery}%{(_link.Charging ? " ⚡" : "")}" : "";
            _status.Text = $"✓ Linked with {_link.PhoneName}{via}{bat}";
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0x30, 0xD1, 0x58));
            return;
        }
        _status.Text = _link.Paired
            ? $"Paired — waiting for the phone (Wi-Fi or {bt})…"
            : $"Waiting for your phone… ({bt})";
        _status.Foreground = Fg;
    }

    private static Button Btn(string text, bool primary, Action click)
    {
        var b = new Button
        {
            Content = text, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(16, 7, 16, 7), FontSize = 13,
            Foreground = primary ? Brushes.Black : Fg, Cursor = Cursors.Hand, BorderThickness = new Thickness(0),
            Background = primary ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
        };
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        b.Template = t;
        b.Click += (_, _) => click();
        return b;
    }
}
