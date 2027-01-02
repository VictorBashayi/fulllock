using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using F1Controller.Core;
using F1Controller.Transport;
using F1Controller.Validation;

namespace F1Controller.UI;

/// <summary>Before a race: is everything connected, the live steering, the DS4 tuning and the last race.</summary>
public partial class HomePage : UserControl
{
    private Engine? _engine;
    private StatusText? _shown;
    private Action? _action;
    private RaceLog? _last;

    public event Action? PairRequested;
    public event Action<RaceLog>? RaceRequested;

    public HomePage()
    {
        InitializeComponent();
        ActionButton.Click += (_, _) => _action?.Invoke();
    }

    public void Attach(Engine engine) => _engine = engine;

    public void Draw(Snapshot s, StatusText text)
    {
        Arc.Value = s.Steer;
        Throttle.Value = s.Throttle;
        Brake.Value = s.Brake;
        LockText.Text = $"{s.LockDeg:0}°";
        DeadzoneText.Text = s.DeadzoneDeg.ToString("0.0", CultureInfo.InvariantCulture) + "°";
        CurveText.Text = s.Curve.ToString("0.00", CultureInfo.InvariantCulture);

        if (text == _shown) return;
        _shown = text;
        TitleText.Text = text.Title;
        DetailText.Text = text.Detail;
        ControllerCheck.Content = text.Controller;
        GameCheck.Content = text.Game;
        DriverCheck.Content = text.Driver;
        WarningCheck.Content = new Check(CheckState.Problem, text.Warning ?? "", "");
        WarningRow.Visibility = Visible(text.Warning != null);
        GameHelp.Visibility = Visible(text.ShowGameHelp);

        (string? label, _action) = s.Status switch
        {
            _ when s.PhoneBlocked => ("Open Wi-Fi settings", PublicNetwork.OpenSettings),
            Status.DriverMissing => ("Get ViGEmBus", Drivers.OpenViGEmBusPage),
            Status.Pairing => ("Show pair code", () => PairRequested?.Invoke()),
            _ => ((string?)null, (Action?)null),
        };
        ActionButton.Content = label;
        ActionButton.Visibility = Visible(label != null);
    }

    public void ShowLastRace(RaceLog? race)
    {
        _last = race;
        LastRace.Visibility = Visible(race != null);
        if (race == null) return;
        var best = LapsView.BestOf(race);
        LastLabel.Text = "Last race";
        LastTrack.Text = TrackNames.Short(race.TrackId);
        LastWhen.Text = $"{LapsView.When(race.Started)}, {race.Laps.Count} {(race.Laps.Count == 1 ? "lap" : "laps")}";
        LastBest.Text = LapsView.Time(best?.Ms ?? 0);
        LastBestLap.Text = best == null ? "" : $"Lap {best.N}";
        var find = LapsView.TimeToFind(race);
        FindPanel.Visibility = Visible(find.Count > 0);
        FindMost.Text = find.ElementAtOrDefault(0) ?? "";
        FindNext.Text = find.Count > 1 ? "Then s" + find[1][1..] : "";
    }

    private static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    private void OpenRace_Click(object sender, RoutedEventArgs e) { if (_last != null) RaceRequested?.Invoke(_last); }

    private void Tune_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((FrameworkElement)sender).Tag;
        Nudge(tag[..^1], tag[^1] == '+' ? 1 : -1);
    }

    private void Tune_Wheel(object sender, MouseWheelEventArgs e)
    {
        Nudge((string)((FrameworkElement)sender).Tag, Math.Sign(e.Delta));
        e.Handled = true;
    }

    public void Nudge(string which, int steps)
    {
        switch (which)
        {
            case "lock": _engine?.NudgeLock(steps); break;
            case "deadzone": _engine?.NudgeDeadzone(steps); break;
            case "curve": _engine?.NudgeCurve(steps); break;
        }
    }
}
