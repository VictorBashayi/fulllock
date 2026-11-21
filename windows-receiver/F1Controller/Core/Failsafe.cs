namespace F1Controller.Core; // not .Engine: a namespace named like its class breaks lookups

/// <summary>
/// One failsafe for both inputs. A connected DS4 drives; otherwise the phone does. When the driving
/// input goes quiet, inputs are released once. A stale pad never hands control to the phone.
/// </summary>
public sealed class Failsafe
{
    private bool _released = true; // nothing has driven yet

    /// <summary>Phone packets reach the virtual pad only while no DS4 is connected.</summary>
    public static bool PhoneMayDrive(bool padConnected) => !padConnected;

    /// <summary>Called every 20 ms. True exactly once each time the driving source goes quiet.</summary>
    public bool Tick(bool padConnected, bool padStale, bool phoneReceiving)
    {
        bool live = padConnected ? !padStale : phoneReceiving;
        if (live) { _released = false; return false; }
        if (_released) return false;
        _released = true;
        return true;
    }
}
