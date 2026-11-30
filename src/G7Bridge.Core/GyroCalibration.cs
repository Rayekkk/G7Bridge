namespace G7Bridge.Core;

public enum CalibrationStep { Idle, Resting, Turning, Proposed, Done, Failed }
public enum CalibrationIssue { None, Timeout, BiasTooLarge, NotFlat, Inconsistent, OutOfRange, NotSaved }

// What the user sees: the running step, a proposal from the 360 degree turns, and the values in use.
public sealed record GyroCalibrationStatus
{
    public CalibrationStep Step { get; init; }
    public CalibrationIssue Issue { get; init; }
    public int Turns { get; init; }
    public double ProposedCountsPerDps { get; init; }
    public double ProposedAlignXDegrees { get; init; }
    public double[] Bias { get; init; } = [0, 0, 0];   // raw counts
    public double CountsPerDps { get; init; }
    public double AlignXDegrees { get; init; }
    public bool Preset { get; init; } = true;
}

// Rest calibration: with the controller flat and untouched for 2 s, the mean raw gyro is the bias.
// Thresholds from the recorded traces (table noise peaks at 34 counts; hand-held is 3-7x worse).
// Timed, not counted, so it is the same 2 s at 62.5 Hz (receiver) and on a faster cable stream.
public sealed class GyroRestCalibration
{
    public const int RangeCounts = 48, MaxBiasCounts = 70, MinimumSamples = 60;
    public const long WindowMilliseconds = 2000, TimeoutMilliseconds = 10_000;
    private readonly List<short[]> window = [];
    private long started = -1, windowStart = -1;
    public bool Active { get; private set; }
    public void Start() { Active = true; window.Clear(); started = windowStart = -1; }
    public void Cancel() => Active = false;
    // Null while measuring; otherwise the bias and why it may not be used.
    public (double[] Bias, CalibrationIssue Issue)? Sample(short gx, short gy, short gz, short ax, short ay, short az, long now, double countsPerG)
    {
        if (!Active) return null;
        if (started < 0) started = now;
        if (now - started > TimeoutMilliseconds) { Active = false; return ([0, 0, 0], CalibrationIssue.Timeout); }
        if (window.Count == 0) windowStart = now;
        window.Add([gx, gy, gz, ax, ay, az]);
        double g = Math.Sqrt((double)ax * ax + (double)ay * ay + (double)az * az) / countsPerG;
        bool still = g is >= 0.95 and <= 1.05 && Enumerable.Range(0, 3).All(k => Spread(k) <= RangeCounts) &&
            Enumerable.Range(3, 3).All(k => Spread(k) <= 0.12 * countsPerG);
        if (!still) { window.Clear(); return null; }   // moved or tilted: start the 2 s again
        if (now - windowStart < WindowMilliseconds || window.Count < MinimumSamples) return null;
        Active = false;
        double[] bias = Enumerable.Range(0, 3).Select(k => window.Average(s => (double)s[k])).ToArray();
        return (bias, bias.Any(b => Math.Abs(b) > MaxBiasCounts) ? CalibrationIssue.BiasTooLarge : CalibrationIssue.None);
    }
    private double Spread(int k) => window.Max(s => s[k]) - window.Min(s => s[k]);
}

// Three flat 360 degree turns on a table: each turn's raw integral gives the scale (counts per
// deg/s = |integral| / 360) and the gyro's tilt about X (the share of the turn seen on Z).
public sealed class GyroScaleCalibration
{
    public const int Turns = 3;
    private readonly List<(double Scale, double Tilt)> turns = [];
    public int Count => turns.Count;
    public void Start() => turns.Clear();
    // Null until the third turn; then the median proposal and whether it can be applied.
    public (double Scale, double Tilt, CalibrationIssue Issue)? Add(double[] integral)
    {
        double size = Math.Sqrt(integral.Sum(v => v * v));
        // A flat turn on a table turns the controller about its Y axis; anything else is not a calibration turn.
        if (Math.Abs(integral[1]) < 0.9 * size) { turns.Clear(); return (0, 0, CalibrationIssue.NotFlat); }
        turns.Add((size / 360, Math.Atan(integral[2] / integral[1]) * 180 / Math.PI));
        if (turns.Count < Turns) return null;
        double[] scales = turns.Select(t => t.Scale).Order().ToArray(), tilts = turns.Select(t => t.Tilt).Order().ToArray();
        double scale = scales[1], tilt = tilts[1];
        turns.Clear();
        var issue = (scales[^1] - scales[0]) / scale > 0.015 || tilts[^1] - tilts[0] > 1 ? CalibrationIssue.Inconsistent :
            scale is < 12.5 or > 16.5 || Math.Abs(tilt) > 15 ? CalibrationIssue.OutOfRange : CalibrationIssue.None;
        return (scale, tilt, issue);
    }
}
