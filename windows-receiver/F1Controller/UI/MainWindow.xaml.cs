using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using F1Controller.Core;
using F1Controller.Security;
using F1Controller.Transport;
using F1Controller.Validation;

namespace F1Controller.UI;

/// <summary>One line of the sidebar. Key is the race or track it opens; a heading has none.</summary>
public sealed record NavItem(string Label, string Detail, object? Key, DrivenWith With = DrivenWith.Unknown)
{
    public bool IsHome => Key is "home";
    public string WithIcon => With switch { DrivenWith.Phone => "\uE8EA", DrivenWith.Gamepad => "\uE7FC", _ => "" };
    public bool Selectable => Key != null;
    public string Spoken => (Detail == "" ? Label : $"{Label}, {Detail}") + (With == DrivenWith.Unknown ? "" : $", {With}");
}

/// <summary>The full window: Home, past races, Time Trial laps. It only reads the Engine, and stops drawing while hidden.</summary>
public partial class MainWindow : Window
{
    private static readonly NavItem HomeItem = new("Home", "", "home");

    private readonly Engine _engine;
    private readonly WindowSettings _settings;
    private readonly DispatcherTimer _timer;
    private FrameworkElement _page;
    private object? _openKey;      // what Laps shows: a race's start time or a track id
    private RaceLog? _unseen;      // finished this run and not opened yet
    private bool _pairingOpened;   // the pair page opened by itself, so it also leaves by itself
    private bool _filling;

    /// <summary>The user asked to quit, from here or the tray.</summary>
    public event Action? QuitRequested;
    /// <summary>The window was closed and FullLock stays in the tray.</summary>
    public event Action? HiddenToTray;
    /// <summary>Set before the app shuts down: closing then really closes.</summary>
    public bool Quitting { get; set; }

    public event Action? SettingsChanged;

    public MainWindow(Engine engine, WindowSettings settings)
    {
        _engine = engine;
        _settings = settings;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 16);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        _page = Home;

        Home.Attach(engine);
        Home.PairRequested += () => Open(Pair);
        Home.RaceRequested += r => OpenKey(r.Started);
        Laps.WithChosen += (row, with) => { if (_openKey is sbyte track) engine.TimeTrialLaps.SetWith(track, row.Wet, row.Saved, with); };
        var code = engine.Snapshot.PairCode;
        PairCodeText.Text = PairingCode.Format(code);
        QrImg.Source = QrImage.Render(PairingCode.ToQrText(code));
        CloseToTray.IsChecked = settings.CloseToTray;
        VersionText.Text = "FullLock " + (typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "");

        engine.Races.Changed += OnRaceChanged;
        engine.TimeTrialLaps.Changed += OnTrackChanged;
        Closed += (_, _) => { engine.Races.Changed -= OnRaceChanged; engine.TimeTrialLaps.Changed -= OnTrackChanged; _timer!.Stop(); };

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Draw();
        IsVisibleChanged += (_, _) => DrawOnlyWhenSeen();
        StateChanged += (_, _) =>
        {
            DrawOnlyWhenSeen();
            bool max = WindowState == WindowState.Maximized;
            Shell.Margin = max ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : default; // Windows puts the edge off-screen
            MaximiseButton.Content = max ? "\uE923" : "\uE922";
        };
        Closing += OnClosing;
        PreviewKeyDown += OnKey;

        Refresh();
        Draw();
    }

    // ---- Opening and closing ----

    /// <summary>Bring the window forward from the tray, or from behind other windows. A race finished meanwhile opens first.</summary>
    public void Reveal()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (_page == Home) OpenUnseen();
    }

    public void RevealRace(RaceLog race)
    {
        OpenKey(race.Started);
        Reveal();
    }

    public void RevealPair()
    {
        Open(Pair);
        Reveal();
    }

    public void RevealSettings()
    {
        Open(Settings);
        Reveal();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (Quitting) return;
        e.Cancel = true;
        if (_settings.CloseToTray) { Hide(); HiddenToTray?.Invoke(); }
        else Dispatcher.BeginInvoke(() => QuitRequested?.Invoke()); // not from inside Closing
    }

    private void DrawOnlyWhenSeen()
    {
        if (IsVisible && WindowState != WindowState.Minimized) { Draw(); _timer.Start(); }
        else _timer.Stop();
    }

    // ---- Drawing ----

    private void Draw()
    {
        var s = _engine.Snapshot;
        var text = StatusText.For(s, _engine.Game);

        if (s.Status == Status.Pairing && !_pairingOpened && _page == Home) { _pairingOpened = true; Open(Pair); }
        else if (_pairingOpened && _page == Pair && s.Status is Status.Phone or Status.Pad) { _pairingOpened = false; Open(Home); }

        if (_page == Home) { Home.Draw(s, text); return; }
        PairBlocked.Visibility = s.PhoneBlocked ? Visibility.Visible : Visibility.Collapsed;
        SideArc.Value = s.Steer;
        Side(SideController, SideControllerIcon, text.Controller);
        Side(SideGame, SideGameIcon, text.Game);
    }

    private void Side(TextBlock label, TextBlock icon, Check check)
    {
        var words = check.State == CheckState.Ok ? check.Name + (check.Name.StartsWith("F1") ? " sending data" : " connected") : $"{check.Name}: {char.ToLowerInvariant(check.Detail[0])}{check.Detail[1..]}";
        if (label.Text == words) return;
        label.Text = words;
        (icon.Text, string brush) = check.State switch
        {
            CheckState.Ok => ("\uE73E", "Green"),
            CheckState.Problem => ("\uE7BA", "Yellow"),
            _ => ("\uE823", "Faint"),
        };
        icon.Foreground = (Brush)FindResource(brush);
    }

    // ---- Pages ----

    private void Open(FrameworkElement page)
    {
        foreach (var p in new FrameworkElement[] { Home, Laps, Pair, Engineer, Settings })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        _page = page;
        PairButton.IsChecked = page == Pair;
        EngineerButton.IsChecked = page == Engineer;
        SettingsButton.IsChecked = page == Settings;
        Live.Visibility = page == Home ? Visibility.Collapsed : Visibility.Visible;
        if (page != Laps) { _openKey = null; Select(page == Home ? HomeItem.Key : null); }
        Draw();
    }

    private void OpenKey(object key)
    {
        LapsView view;
        if (key is DateTime started)
        {
            if (_engine.Races.All().FirstOrDefault(r => r.Started == started) is not { } race) return;
            if (_unseen?.Started == started) _unseen = null;
            view = LapsView.Of(race);
        }
        else view = LapsView.Of(_engine.TimeTrialLaps.Get((sbyte)key));

        Laps.Show(view, keepPlace: Equals(key, _openKey));
        _openKey = key;
        Select(key);
        if (_page != Laps) Open(Laps);
    }

    private void OpenUnseen() { if (_unseen != null) OpenKey(_unseen.Started); }

    private void Refresh()
    {
        var races = _engine.Races.All();
        var tracks = _engine.TimeTrialLaps.All().Where(t => t.Dry.Count + t.Wet.Count > 0).OrderBy(t => TrackNames.Order(t.TrackId)).ToList();
        var items = new List<NavItem> { HomeItem };
        if (races.Count > 0) items.Add(new("Races", "", null));
        items.AddRange(races.Select(r => new NavItem(TrackNames.Short(r.TrackId), LapsView.When(r.Started), r.Started)));
        if (tracks.Count > 0) items.Add(new("Time Trial bests", "", null));
        items.AddRange(tracks.Select(t =>
        {
            var best = (t.Dry.Count > 0 ? t.Dry : t.Wet)[0];
            return new NavItem(TrackNames.Short(t.TrackId), LapsView.Time(best.Ms), t.TrackId, best.With);
        }));

        _filling = true;
        if (Nav.ItemsSource is not List<NavItem> old || !old.SequenceEqual(items)) Nav.ItemsSource = items;
        _filling = false;
        Select(_page == Home ? HomeItem.Key : _openKey);
        Home.ShowLastRace(races.FirstOrDefault());
    }

    private void Select(object? key)
    {
        _filling = true;
        Nav.SelectedItem = key == null ? null : Nav.Items.Cast<NavItem>().FirstOrDefault(i => Equals(i.Key, key));
        _filling = false;
    }

    private void Nav_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Nav.SelectedItem is not NavItem { Key: { } key }) return;
        if (Equals(key, HomeItem.Key)) Open(Home);
        else OpenKey(key);
    }

    // ---- Changes from the engine's threads ----

    private void OnRaceChanged(RaceLog race) => Dispatcher.BeginInvoke(() =>
    {
        // Put raises this in order, but read the store: a later change may already be in
        bool finished = race.Finished && _unseen?.Started != race.Started && !_finishedSeen.Contains(race.Started);
        if (finished) { _finishedSeen.Add(race.Started); _unseen = race; }
        Refresh();
        if (_page == Laps && Equals(_openKey, race.Started)) OpenKey(race.Started);
        else if (finished && _page == Home && IsVisible) OpenUnseen();
    });
    private readonly HashSet<DateTime> _finishedSeen = new();

    private void OnTrackChanged(sbyte track) => Dispatcher.BeginInvoke(() =>
    {
        Refresh();
        if (_page == Laps && Equals(_openKey, track)) OpenKey(track);
    });

    // ---- Clicks and keys ----

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _page != Home) { Open(Home); e.Handled = true; return; }
        // The tuning keys work anywhere in the window while a DS4 drives
        if (Keyboard.Modifiers != ModifierKeys.None || _engine.Snapshot.Rows != Source.Pad) return;
        (string? which, int steps) = e.Key switch
        {
            Key.OemOpenBrackets => ("lock", -1), Key.OemCloseBrackets => ("lock", 1),
            Key.OemMinus => ("deadzone", -1), Key.OemPlus => ("deadzone", 1),
            Key.OemComma => ("curve", -1), Key.OemPeriod => ("curve", 1),
            _ => ((string?)null, 0),
        };
        if (which == null) return;
        Home.Nudge(which, steps);
        e.Handled = true;
    }

    private void Pair_Click(object sender, RoutedEventArgs e) { _pairingOpened = false; Open(Pair); }
    private void WifiSettings_Click(object sender, RoutedEventArgs e) => PublicNetwork.OpenSettings();
    private void Engineer_Click(object sender, RoutedEventArgs e) => Open(Engineer);
    private void Settings_Click(object sender, RoutedEventArgs e) => Open(Settings);
    private void Minimise_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximise_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Quit_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke();

    private void CloseToTray_Click(object sender, RoutedEventArgs e)
    {
        _settings.CloseToTray = CloseToTray.IsChecked == true;
        SettingsChanged?.Invoke();
    }
}
