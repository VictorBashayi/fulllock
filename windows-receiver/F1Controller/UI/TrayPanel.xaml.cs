using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using F1Controller.Core;
using F1Controller.Validation;

namespace F1Controller.UI;

/// <summary>The small panel by the clock: what's connected before a race, the laps and answers after it. Hides when you click elsewhere.</summary>
public partial class TrayPanel : Window
{
    private const int LapsShown = 5, AnswersShown = 2;
    private const double Gap = 12, TaskbarHeight = 48;

    private readonly Engine _engine;
    private readonly MainWindow _main;
    private readonly DispatcherTimer _timer;
    private RaceLog? _race; // from this run; older ones are in the full window
    private RaceLog? _drawn;
    private StatusText? _text;
    private long _hiddenAt;

    public event Action? QuitRequested;

    public TrayPanel(Engine engine, MainWindow main)
    {
        _engine = engine;
        _main = main;
        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Draw();
        IsVisibleChanged += (_, _) => { if (IsVisible) _timer.Start(); else _timer.Stop(); };
        Deactivated += (_, _) => HidePanel();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        Action<RaceLog> onRace = race => Dispatcher.BeginInvoke(() => _race = race);
        engine.Races.Changed += onRace;
        Closed += (_, _) => { engine.Races.Changed -= onRace; _timer.Stop(); };
        SourceInitialized += (_, _) =>
        {
            int round = 2; // Windows 11 rounds the corners and adds its shadow
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, sizeof(int));
        };
        SizeChanged += (_, _) => Place();
    }

    /// <summary>A click on the tray icon. The same click already hid an open panel by taking the focus from it.</summary>
    public void Toggle()
    {
        if (IsVisible) { HidePanel(); return; }
        if (_hiddenAt != 0 && Stopwatch.GetElapsedTime(_hiddenAt).TotalMilliseconds < 300) return;
        Open();
    }

    internal void Open()
    {
        GetCursorPos(out _click);
        Draw();
        Show();
        Place();
        Activate();
    }

    private POINT _click;

    // Above the click, inside the screen. A taskbar that hides itself isn't left out of the work area, so leave room for it.
    private void Place()
    {
        if (!IsVisible) return;
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(_click.X, _click.Y));
        var px = VisualTreeHelper.GetDpi(this);
        double left = screen.WorkingArea.Left / px.DpiScaleX, top = screen.WorkingArea.Top / px.DpiScaleY;
        double right = screen.WorkingArea.Right / px.DpiScaleX, bottom = screen.WorkingArea.Bottom / px.DpiScaleY;
        if (screen.WorkingArea == screen.Bounds) bottom -= TaskbarHeight;
        Left = Math.Clamp(_click.X / px.DpiScaleX - ActualWidth / 2, left + Gap, Math.Max(left + Gap, right - ActualWidth - Gap));
        Top = Math.Max(top + Gap, bottom - ActualHeight - Gap);
    }

    private void HidePanel()
    {
        if (!IsVisible) return;
        _hiddenAt = Stopwatch.GetTimestamp();
        Hide();
    }

    private void Draw()
    {
        var s = _engine.Snapshot;
        var text = StatusText.For(s, _engine.Game);
        Arc.Value = s.Steer;
        if (text == _text && ReferenceEquals(_race, _drawn)) return;
        _text = text;
        _drawn = _race;

        bool finished = _race is { Finished: true } && s.Status is not (Status.DriverMissing or Status.Calibrating);
        TitleText.Text = finished ? "Race finished" : text.Title;
        DetailText.Text = finished ? LapsView.Of(_race!).Title + ", " + _race!.Laps.Count + (_race.Laps.Count == 1 ? " lap" : " laps") : text.Detail;

        bool allGood = text is { Controller.State: CheckState.Ok, Game.State: CheckState.Ok, Driver.State: CheckState.Ok, Warning: null };
        Checks.Visibility = Seen(!finished && !(allGood && _race != null) || text.Warning != null);
        ControllerCheck.Content = text.Controller;
        GameCheck.Content = text.Game;
        DriverCheck.Content = text.Driver;
        WarningCheck.Content = new Check(CheckState.Problem, text.Warning ?? "", "");
        WarningCheck.Visibility = Seen(text.Warning != null);
        GameHelp.Visibility = Seen(text.ShowGameHelp && s.Status is Status.Phone or Status.Pad);

        RaceBox.Visibility = Seen(_race != null);
        AskedBox.Visibility = Seen(_race is { Asked.Count: > 0 });
        PairButton.Visibility = Seen(_race == null);
        OpenButton.Content = _race == null ? "Open FullLock" : "All laps";
        if (_race == null) return;
        var laps = LapsView.Of(_race).Rows.Where(r => r.Time != "–").ToList();
        var best = laps.FirstOrDefault(r => r.Best);
        var shown = laps.Take(LapsShown).ToList();
        if (best != null && !shown.Contains(best)) shown.Add(best);
        LapList.ItemsSource = shown;
        AskedList.ItemsSource = _race.Asked.Reverse().Take(AnswersShown).Select(LapsView.Row).ToList();
    }

    private static Visibility Seen(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        HidePanel();
        if (_race != null) _main.RevealRace(_race);
        else _main.Reveal();
    }

    private void Pair_Click(object sender, RoutedEventArgs e) { HidePanel(); _main.RevealPair(); }
    private void Settings_Click(object sender, RoutedEventArgs e) { HidePanel(); _main.RevealSettings(); }
    private void Quit_Click(object sender, RoutedEventArgs e) { HidePanel(); QuitRequested?.Invoke(); }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
