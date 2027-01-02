using System.Text.Json;

namespace F1Controller.UI;

/// <summary>The window's own choices, in window.json. A missing or bad file means the defaults; a failed save is ignored.</summary>
public sealed class WindowSettings
{
    /// <summary>Closing the window leaves FullLock running in the tray.</summary>
    public bool CloseToTray { get; set; } = true;
    /// <summary>The "still running" note was shown once.</summary>
    public bool TrayNoteShown { get; set; }

    public static WindowSettings Load(string path)
    {
        try { return JsonSerializer.Deserialize<WindowSettings>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(this)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* asked again next time */ }
    }
}
