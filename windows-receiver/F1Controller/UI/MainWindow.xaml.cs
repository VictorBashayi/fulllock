using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using F1Controller.Core;
using F1Controller.Security;

namespace F1Controller.UI;

/// <summary>Draws the Engine's snapshot. No logic beyond mapping state to rows and keys to tuning.</summary>
public partial class MainWindow : Window
{
    private const double Track = 150;
    private static readonly Brush Green = Freeze("#00D95F"), Red = Freeze("#E10600"), Yellow = Freeze("#FFD700"),
        Grey = Freeze("#4A4A50"), Text = Freeze("#E8E8E8"), Dim = Freeze("#5A5A60");

    private readonly Engine _engine;
    private readonly DispatcherTimer _timer;
    private bool _showQr;
    private Snapshot? _last;

    public MainWindow(Engine engine)
    {
        _engine = engine;
        InitializeComponent();

        var code = engine.Snapshot.PairCode;
        PairCodeText.Text = PairingCode.Format(code);
        QrCodeText.Text = PairingCode.Format(code);
        QrImg.Source = QrImage.Render(PairingCode.ToQrText(code));

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => Draw(_engine.Snapshot), Dispatcher);
        Loaded += (_, _) => { Draw(_engine.Snapshot); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
        PreviewKeyDown += Window_PreviewKeyDown;
        SourceInitialized += (_, _) => DarkTitleBar(new WindowInteropHelper(this).Handle);
    }

    private void Draw(Snapshot s)
    {
        if (s == _last) return;
        _last = s;

        bool pairing = s.Status == Status.Pairing || (_showQr && s.Rows == Source.Phone);
        bool driverMissing = s.Status == Status.DriverMissing;
        DriverPanel.Visibility = driverMissing ? Visibility.Visible : Visibility.Collapsed;
        QrPanel.Visibility = pairing && !driverMissing ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = !pairing && !driverMissing ? Visibility.Visible : Visibility.Collapsed;
        if (List.Visibility != Visibility.Visible) return;

        (string word, Brush dot) = s.Status switch
        {
            Status.Phone => ("Phone", Green),
            Status.Pad => ("DualShock 4", Green),
            Status.Calibrating => ("Hold still", Yellow),
            Status.SignalLost => ("Signal lost", Red),
            _ => ("Waiting", Grey),
        };
        StateText.Text = word;
        Dot.Fill = s.Warning != null ? Yellow : dot;
        RightText.Text = s.Warning ?? (s.PadBattery is byte b ? $"{b}%" : "");
        RightText.Foreground = s.Warning != null ? Text : (Brush)FindResource("Secondary");

        bool live = s.Status is Status.Pad or Status.Phone;
        foreach (var name in new[] { SteerName, ThrottleName, BrakeName }) name.Foreground = live ? Text : Dim;

        double half = Track / 2, steer = s.Steer * half;
        Canvas.SetLeft(SteerBar, steer >= 0 ? half : half + steer);
        SteerBar.Width = Math.Abs(steer);
        ThrottleBar.Width = s.Throttle * Track;
        BrakeBar.Width = s.Brake * Track;

        bool pad = s.Rows == Source.Pad;
        PairRow.Visibility = pad ? Visibility.Collapsed : Visibility.Visible;
        TuneRows.Visibility = pad ? Visibility.Visible : Visibility.Collapsed;
        Set(LockRow, LockText, "Lock", $"{s.LockDeg:0}°", $"{s.LockDeg:0} degrees");
        Set(DeadzoneRow, DeadzoneText, "Deadzone", $"{s.DeadzoneDeg:0.0}°", $"{s.DeadzoneDeg:0.0} degrees");
        Set(CurveRow, CurveText, "Curve", s.Curve.ToString("0.00", CultureInfo.InvariantCulture), s.Curve.ToString("0.00", CultureInfo.InvariantCulture));
        AutomationProperties.SetName(PairRow, "Pair code " + PairCodeText.Text);
    }

    private static void Set(Border row, TextBlock text, string name, string shown, string spoken)
    {
        text.Text = shown;
        AutomationProperties.SetName(row, $"{name} {spoken}");
    }

    private void Nudge(string? which, int steps)
    {
        switch (which)
        {
            case "lock": _engine.NudgeLock(steps); break;
            case "deadzone": _engine.NudgeDeadzone(steps); break;
            case "curve": _engine.NudgeCurve(steps); break;
        }
        Draw(_engine.Snapshot);
    }

    private void TuneRow_Down(object sender, MouseButtonEventArgs e) => ((Border)sender).Focus();

    private void TuneRow_KeyDown(object sender, KeyEventArgs e)
    {
        int steps = e.Key switch { Key.Left => -1, Key.Right => 1, _ => 0 };
        if (steps == 0) return;
        Nudge((string)((Border)sender).Tag, steps);
        e.Handled = true;
    }

    private void TuneRow_Wheel(object sender, MouseWheelEventArgs e)
    {
        Nudge((string)((Border)sender).Tag, Math.Sign(e.Delta));
        e.Handled = true;
    }

    // The console's keys keep working anywhere in the window
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _showQr) { ShowQr(false); e.Handled = true; return; }
        if (_last?.Rows != Source.Pad) return;
        (string? which, int steps) = e.Key switch
        {
            Key.OemOpenBrackets => ("lock", -1), Key.OemCloseBrackets => ("lock", 1),
            Key.OemMinus => ("deadzone", -1), Key.OemPlus => ("deadzone", 1),
            Key.OemComma => ("curve", -1), Key.OemPeriod => ("curve", 1),
            _ => ((string?)null, 0),
        };
        if (which == null) return;
        Nudge(which, steps);
        e.Handled = true;
    }

    private void PairRow_Click(object sender, MouseButtonEventArgs e) => ShowQr(true);

    private void PairRow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space) { ShowQr(true); e.Handled = true; }
    }

    private void QrPanel_Click(object sender, MouseButtonEventArgs e) => ShowQr(false);

    private void ShowQr(bool show)
    {
        _showQr = show;
        _last = null;
        Draw(_engine.Snapshot);
        if (!show) PairRow.Focus();
    }

    private void Install_Click(object sender, RoutedEventArgs e) => Drivers.OpenViGEmBusPage();

    private static SolidColorBrush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    // Dark title bar (Windows 10 20H1+), and on Windows 11 the caption in the window's own colour
    private static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1, caption = 0x00100E0E; // COLORREF is 0x00BBGGRR for #0E0E10
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
