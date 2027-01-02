using System.Windows;
using F1Controller.Core;
using Forms = System.Windows.Forms;

namespace F1Controller.UI;

/// <summary>The app around the Engine: the window, the tray icon and its panel, and when it all ends.</summary>
public sealed class Desktop : IDisposable
{
    private readonly Application _app;
    private readonly AppPaths _paths;
    private readonly WindowSettings _settings;
    private readonly Forms.NotifyIcon _tray;

    public MainWindow Window { get; }
    public TrayPanel Panel { get; }

    public Desktop(Engine engine, AppPaths paths)
    {
        _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/FullLock;component/UI/Theme.xaml") });
        _app.SessionEnding += (_, _) => { Window!.Quitting = true; engine.Dispose(); };
        _app.DispatcherUnhandledException += (_, _) => { engine.Dispose(); _tray!.Dispose(); };
        _paths = paths;
        _settings = WindowSettings.Load(paths.WindowSettingsFile);

        Window = new MainWindow(engine, _settings);
        Window.QuitRequested += Quit;
        Window.SettingsChanged += () => _settings.Save(_paths.WindowSettingsFile);
        Window.HiddenToTray += NoteOnce;
        Panel = new TrayPanel(engine, Window);
        Panel.QuitRequested += Quit;

        using var icon = Application.GetResourceStream(new Uri("pack://application:,,,/FullLock;component/UI/FullLock.ico")).Stream;
        _tray = new Forms.NotifyIcon { Text = "FullLock", Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Visible = true };
        _tray.MouseClick += (_, _) => Panel.Toggle();
        _tray.BalloonTipClicked += (_, _) => Window.Reveal();
    }

    /// <summary>Another copy was started: come forward instead. Any thread.</summary>
    public void ShowFromOutside() => _app.Dispatcher.BeginInvoke(Window.Reveal);

    public void Run()
    {
        Window.Show();
        _app.Run();
    }

    public void Quit()
    {
        Window.Quitting = true;
        _tray.Visible = false; // or the icon stays until the pointer passes over it
        _app.Shutdown();
    }

    // Closing used to quit, so say once that it doesn't any more
    private void NoteOnce()
    {
        if (_settings.TrayNoteShown) return;
        _settings.TrayNoteShown = true;
        _settings.Save(_paths.WindowSettingsFile);
        _tray.ShowBalloonTip(5000, "FullLock is still running", "You can keep steering. Click the icon by the clock to open or quit it.", Forms.ToolTipIcon.None);
    }

    public void Dispose() => _tray.Dispose();
}
