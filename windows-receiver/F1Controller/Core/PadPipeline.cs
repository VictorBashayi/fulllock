using System.Diagnostics;
using F1Controller.Pad;

namespace F1Controller.Core;

/// <summary>
/// DS4 report → steer: a 1 s gyro-bias window on every new connection, then the steering filter.
/// Called on the reader thread only.
/// </summary>
public sealed class PadPipeline(PadSteering steering)
{
    public const double BiasSeconds = 1.0;

    private long _biasUntil;
    private bool _calibrated;
    private long _previousReport;

    public bool IsCalibrating => !_calibrated;

    /// <summary>A pad was (re)opened: it may be a different pad, or the same one warmed up, so measure the bias again.</summary>
    public void OnConnected()
    {
        _biasUntil = 0;
        _calibrated = false;
        steering.ResetBias();
    }

    /// <returns>Steer for the virtual pad; 0 while calibrating.</returns>
    public short Process(Ds4Report r, long nowTicks)
    {
        // Back from a dropout: start from this report's gravity, not the lean held before it
        if (PadMode.IsStale(_previousReport, nowTicks)) steering.ResetFilter();
        _previousReport = nowTicks;

        if (!_calibrated)
        {
            if (_biasUntil == 0) _biasUntil = nowTicks + (long)(BiasSeconds * Stopwatch.Frequency);
            if (nowTicks < _biasUntil) { steering.AddBiasSample(r); return 0; }
            steering.FinishBias();
            _calibrated = true;
        }
        return steering.Process(r, nowTicks);
    }
}
