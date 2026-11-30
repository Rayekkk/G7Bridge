using System.Numerics;

namespace G7Bridge.Core;

public readonly record struct InputSnapshot(PadState Pad,MotionState Motion,bool HasTelemetry,bool HasGamepad,Quaternion Orientation);

public sealed class InputState
{
    private Telemetry? telemetry;
    private PadState? gamepad;
    private long telemetryTime,gamepadTime;
    private readonly GyroOrientation orientation=new();
    private readonly GyroReconstruction lag=new();
    private MotionState latestMotion;
    private double samplePeriod=GyroReconstruction.DefaultRampMilliseconds;
    private Telemetry? laggedFrom;
    private long laggedAt=-1;
    // Telemetry arrives about every 16 ms; this tolerates one or two lost samples.
    public const long MotionFreshMilliseconds=40;
    public const long LinkLostMilliseconds=500;
    // False once the session knows the vendor stream will not come (heartbeat denied);
    // then telemetry silence is expected and must not neutralize the Windows pad.
    public bool ExpectTelemetry {get;set;}=true;
    // Standard buttons the controller's own tables show as not remapped (PadButtonTables); these
    // come from the Windows reading, about 5 ms sooner than telemetry. Empty until checked.
    public PadButtons FastAllowed {get;set;}
    // Buttons taken back to telemetry because Windows and the physical state disagreed.
    public PadButtons Demoted {get;private set;}
    public PadButtons Fast=>FastAllowed&~Demoted&ButtonRace.Standard;
    // Windows leads telemetry by at most about 16 ms; a disagreement this old is a remap.
    public const long FastCheckMilliseconds=50;
    private PadButtons windowsButtons;
    private readonly long[] windowsChangedAt=new long[32];
    public void Accept(ReadOnlySpan<byte> packet,long milliseconds)
    {
        if(G7Protocol.TryTelemetry(packet,out var t)) {
            telemetry=t;telemetryTime=milliseconds;
            if(gamepad is not null && milliseconds-gamepadTime<=150) {
                var differing=(windowsButtons^t!.LowResolutionPad.Buttons)&Fast;
                for(int bit=0;bit<32;bit++)
                    if(((uint)differing&(1u<<bit))!=0 && milliseconds-windowsChangedAt[bit]>=FastCheckMilliseconds)Demoted|=(PadButtons)(1u<<bit);
            }
        }
        if(G7Protocol.TryGamepad(packet,out var p)) {
            var changed=(uint)(p.Buttons^windowsButtons);
            for(int bit=0;bit<32;bit++)if((changed&(1u<<bit))!=0)windowsChangedAt[bit]=milliseconds;
            windowsButtons=p.Buttons;gamepad=p;gamepadTime=milliseconds;
        }
    }
    public InputSnapshot Snapshot(long milliseconds,BridgeSettings settings)
    {
        bool motionFresh=telemetry is not null && milliseconds>=telemetryTime && milliseconds-telemetryTime<=150;
        bool padFresh=gamepad is not null && milliseconds>=gamepadTime && milliseconds-gamepadTime<=150;
        // Windows repeats its last gamepad reading while the radio link stalls, so once
        // telemetry has been seen, its prolonged silence is the only reliable "link lost"
        // signal. Short gaps keep the Windows sticks (see the stale-trigger test).
        bool linkLost=ExpectTelemetry && telemetry is not null && milliseconds-telemetryTime>LinkLostMilliseconds;
        var pad=linkLost ? default : padFresh ? gamepad!.Value : motionFresh ? telemetry!.LowResolutionPad : default;
        // Keep Windows/GIP stick precision, but use physical trigger travel once
        // vendor telemetry is available. Never jump back to clipped profile values
        // during a telemetry gap; release these axes until their source recovers.
        if(telemetry is not null)pad=pad with {
            LT=motionFresh?telemetry.LowResolutionPad.LT:(ushort)0,
            RT=motionFresh?telemetry.LowResolutionPad.RT:(ushort)0
        };
        MotionState motion=default;
        if(motionFresh) {
            var fast=padFresh?Fast:0;
            var buttons=(telemetry!.LowResolutionPad.Buttons&~fast)|(padFresh?gamepad!.Value.Buttons&fast:0);
            foreach(var target in settings.Bindings.Keys) buttons&=~target;
            pad=pad with { Buttons=buttons|ButtonLearning.Apply(telemetry.Report,settings.Bindings) };
            // Gyro is a rate that Steam integrates over time: repeating a stale sample for the
            // whole 150 ms button window would keep turning the camera after a dropout.
            if(milliseconds-telemetryTime<=MotionFreshMilliseconds) {
                // A new G7 sample restarts the ramp; every snapshot (each report to Steam) evaluates it.
                if(!ReferenceEquals(laggedFrom,telemetry)) {
                    if(laggedAt<0 || telemetryTime-laggedAt>MotionFreshMilliseconds)lag.Reset();
                    // Follow the real sample period (smoothed), so a faster stream gets a shorter ramp.
                    else samplePeriod+=(Math.Clamp(telemetryTime-laggedAt,1,MotionFreshMilliseconds)-samplePeriod)/8;
                    latestMotion=MotionConversion.Convert(telemetry,settings);
                    // Receiver bursts pull the average below 16 now and then; only a clearly faster stream shortens the ramp.
                    lag.Sample(latestMotion,telemetryTime,settings.GyroReconstructionMilliseconds,samplePeriod<12?samplePeriod:GyroReconstruction.DefaultRampMilliseconds);
                    laggedFrom=telemetry;laggedAt=telemetryTime;
                }
                motion=lag.Value(milliseconds,settings.GyroReconstructionMilliseconds);
                orientation.Update(motion,milliseconds);
            }
            // During a short gap: no rotation, but keep gravity so Steam's player space stays valid.
            else {motion=latestMotion with {GX=0,GY=0,GZ=0};orientation.Update(motion,milliseconds);}
        }
        return new(pad,motion,motionFresh,padFresh,orientation.Value);
    }
    public void Reset() { telemetry=null;gamepad=null;ExpectTelemetry=true;orientation.Reset();lag.Reset();laggedFrom=null;laggedAt=-1;latestMotion=default;samplePeriod=GyroReconstruction.DefaultRampMilliseconds;FastAllowed=Demoted=0;windowsButtons=0;Array.Clear(windowsChangedAt); }
}

// The G7 sends gyro at 62.5 Hz. Holding each sample gives Steam a 16 ms staircase. The pad's own
// gyro-to-stick output (recorded with Nexus) ramps to each sample over one period and then lags by
// ~14 ms. Here the same ramp is followed by a short lag (default 4 ms): on the recorded traces this
// is 40% smoother than a pure 16 ms lag at less delay, and the total rotation stays within 0.1%.
public sealed class GyroReconstruction
{
    // The ramp lasts one sample period: 16 ms over the 2.4 GHz receiver, shorter if samples come faster (cable).
    public const double DefaultRampMilliseconds = 16, MinimumRampMilliseconds = 2;
    private double ramp = DefaultRampMilliseconds;
    private readonly double[] from = new double[3], to = new double[3], start = new double[3];
    private MotionState latest;
    private long since;
    private bool active;
    public void Reset() => active = false;
    public void Sample(MotionState raw, long now, double tau, double rampMilliseconds = DefaultRampMilliseconds)
    {
        double[] x = [raw.GX, raw.GY, raw.GZ];
        for (int k = 0; k < 3; k++) {
            // Continue from where the ramp and the lag are now, so a new sample never jumps.
            if (active) (from[k], start[k]) = At(k, now, tau); else from[k] = start[k] = x[k];
            to[k] = x[k];
        }
        latest = raw; since = now; active = true;
        ramp = Math.Clamp(rampMilliseconds, MinimumRampMilliseconds, DefaultRampMilliseconds);
    }
    public MotionState Value(long now, double tau)
    {
        if (!active) return default;
        return latest with { GX = Round(At(0, now, tau).Output), GY = Round(At(1, now, tau).Output), GZ = Round(At(2, now, tau).Output) };
    }
    // Closed form of a first-order lag (tau) following a ramp from `from` to `to` over `ramp` ms.
    private (double Ramp, double Output) At(int k, long now, double tau)
    {
        double dt = Math.Max(0, now - since), d = ramp, slope = (to[k] - from[k]) / d;
        if (tau <= 0) return dt < d ? (from[k] + slope * dt, from[k] + slope * dt) : (to[k], to[k]);
        double offset = start[k] - from[k] + slope * tau;
        if (dt <= d) { double ramp = from[k] + slope * dt; return (ramp, ramp - slope * tau + offset * Math.Exp(-dt / tau)); }
        double atEnd = to[k] - slope * tau + offset * Math.Exp(-d / tau);
        return (to[k], to[k] + (atEnd - to[k]) * Math.Exp(-(dt - d) / tau));
    }
    private static short Round(double v) => (short)Math.Clamp(Math.Round(v), short.MinValue, short.MaxValue);
}

public sealed class GyroOrientation
{
    public Quaternion Value { get; private set; } = Quaternion.Identity;
    private long? previous;
    public void Update(MotionState motion,long milliseconds)
    {
        var old=previous;
        // Snapshots come from the session and from Status; an earlier time must not rewind the clock.
        if(old is not null && milliseconds<=old) return;
        previous=milliseconds;
        if(old is null || milliseconds-old>150) return;
        double dt=(milliseconds-old.Value)/1000.0;
        var velocity=new Vector3(motion.GX,motion.GY,motion.GZ)*(float)(Math.PI/(180*16.384));
        float speed=velocity.Length();
        if(speed<0.000001f) return;
        var delta=Quaternion.CreateFromAxisAngle(velocity/speed,speed*(float)dt);
        Value=Quaternion.Normalize(Value*delta);
    }
    public void Reset() { previous=null;Value=Quaternion.Identity; }
}

// Diagnostics: how much earlier (positive ms) the Windows GIP reading shows a change of the
// standard buttons than vendor telemetry does. Paired when the second source reaches the same state.
public sealed class ButtonRace
{
    public const PadButtons Standard = PadButtons.A | PadButtons.B | PadButtons.X | PadButtons.Y | PadButtons.LB | PadButtons.RB |
        PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right | PadButtons.View | PadButtons.Menu | PadButtons.L3 | PadButtons.R3;
    private PadButtons gip, telemetry;
    private long gipAt = -1, telemetryAt = -1;
    private readonly List<long> leads = [];
    public IReadOnlyList<long> Leads => leads;
    public void Gip(PadButtons buttons, long now)
    {
        buttons &= Standard; if (buttons == gip) return;
        gip = buttons; gipAt = now;
        if (buttons == telemetry && telemetryAt >= 0) leads.Add(telemetryAt - now);
    }
    public void Telemetry(PadButtons buttons, long now)
    {
        buttons &= Standard; if (buttons == telemetry) return;
        telemetry = buttons; telemetryAt = now;
        if (buttons == gip && gipAt >= 0) leads.Add(now - gipAt);
    }
    public string Summary() => leads.Count == 0 ? "no changes" :
        $"{leads.Count} changes, Windows earlier by {leads.Average():0.#} ms on average (median {leads.Order().ElementAt(leads.Count / 2)}, min {leads.Min()}, max {leads.Max()})";
    public void Reset() => leads.Clear();
}

// Diagnostics: integrates raw gyro counts over each turn between two still periods, so a known
// physical rotation (e.g. 360 degrees flat on a table) gives the sensor's counts per degree/second.
public sealed class GyroTurnMeter
{
    public const int StillCounts = 60, StillMilliseconds = 1000, MinimumIntegral = 500;
    // Below this the gravity direction barely changes (a turn about the vertical).
    public const double MinimumTiltDegrees = 20;
    private readonly double[] bias = new double[3], sum = new double[3], restAccel = new double[3], endAccel = new double[3];
    private int restSamples, endSamples;
    private long last = -1, stillSince = -1, turnStarted = -1;
    private bool armed;
    // Arming starts from scratch, so a turn cut short by an earlier disarm is never carried over.
    public bool Armed { get => armed; set { if (value && !armed) { restSamples = 0; last = stillSince = turnStarted = -1; Array.Clear(sum); FlatTurn = null; } armed = value; } }
    // The raw integral of the last turn that kept gravity in place (a flat turn); the caller clears it.
    public double[]? FlatTurn { get; set; }
    public string? Sample(short gx, short gy, short gz, short ax, short ay, short az, long now)
    {
        if (!Armed) return null;
        double[] g = [gx, gy, gz], a = [ax, ay, az];
        double dt = last < 0 ? 0 : Math.Min(now - last, 100) / 1000.0;
        last = now;
        if (restSamples == 0) { g.CopyTo(bias, 0); a.CopyTo(restAccel, 0); restSamples = 1; return null; }
        bool still = Enumerable.Range(0, 3).All(i => Math.Abs(g[i] - bias[i]) < StillCounts);
        if (turnStarted < 0) {
            if (still) {
                restSamples++;
                for (int i = 0; i < 3; i++) { double w = 1.0 / Math.Min(restSamples, 200); bias[i] += (g[i] - bias[i]) * w; restAccel[i] += (a[i] - restAccel[i]) * w; }
                return null;
            }
            turnStarted = now; stillSince = -1; Array.Clear(sum);
        }
        for (int i = 0; i < 3; i++) sum[i] += (g[i] - bias[i]) * dt;
        if (!still) { stillSince = -1; return null; }
        if (stillSince < 0) { stillSince = now; endSamples = 0; Array.Clear(endAccel); }
        endSamples++; for (int i = 0; i < 3; i++) endAccel[i] += a[i];
        if (now - stillSince < StillMilliseconds) return null;
        double seconds = (stillSince - turnStarted) / 1000.0;
        turnStarted = -1;
        double[] end = endAccel.Select(v => v / endSamples).ToArray(), before = (double[])restAccel.Clone();
        end.CopyTo(restAccel, 0); restSamples = 2;   // the new pose is the next turn's start
        double size = Length(sum);
        if (sum.Max(Math.Abs) < MinimumIntegral) return null;
        string text = FormattableString.Invariant($"Gyro turn over {seconds:0.0} s: raw integral X {sum[0]:0}, Y {sum[1]:0}, Z {sum[2]:0} count*s (rest bias {bias[0]:0.0}, {bias[1]:0.0}, {bias[2]:0.0}).");
        double tilt = Angle(before, end);
        if (tilt < MinimumTiltDegrees) FlatTurn = (double[])sum.Clone();
        if (tilt < MinimumTiltDegrees) return text + " Gravity barely moved: for a flat 360 degree turn, counts per degree/second = |integral| / 360.";
        // Gravity is fixed in the world, so in the controller's frame it turns the opposite way.
        double[] axis = Cross(end, before), gyroAxis = sum.Select(v => v / size).ToArray();
        double axisLength = Length(axis);
        axis = axis.Select(v => v / axisLength).ToArray();
        return text + FormattableString.Invariant($" Gravity turned {tilt:0.0} degrees about ({axis[0]:0.000}, {axis[1]:0.000}, {axis[2]:0.000}); the gyro measured {size / tilt:0.00} counts per degree/second about ({gyroAxis[0]:0.000}, {gyroAxis[1]:0.000}, {gyroAxis[2]:0.000}), {Angle(axis, gyroAxis):0.0} degrees apart.");
    }
    private static double Length(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    private static double[] Cross(double[] p, double[] q) => [p[1] * q[2] - p[2] * q[1], p[2] * q[0] - p[0] * q[2], p[0] * q[1] - p[1] * q[0]];
    private static double Angle(double[] p, double[] q) =>
        Math.Acos(Math.Clamp(p.Zip(q, (x, y) => x * y).Sum() / (Length(p) * Length(q)), -1, 1)) * 180 / Math.PI;
}

// Diagnostics for slow aiming: telemetry gaps (over 40 ms the gyro is sent as zero) and sudden
// steps in the raw yaw reading while the controller turns slowly.
public sealed class MotionDiagnostics
{
    public const int SlowCounts = 430, StepCounts = 100;   // about 30 and 7 degrees/second
    private long last = -1, longest, lastReport = -1, longestReport;
    private int samples, over24, over40, slow, steps, largestStep, reportsOver10;
    private short previous;
    public void Sample(short yaw, long now)
    {
        if (last >= 0) {
            long gap = now - last; longest = Math.Max(longest, gap);
            if (gap > 24) over24++;
            if (gap > InputState.MotionFreshMilliseconds) over40++;
            if (Math.Abs((int)yaw) < SlowCounts && Math.Abs((int)previous) < SlowCounts) {
                slow++; int step = Math.Abs(yaw - previous); largestStep = Math.Max(largestStep, step);
                if (step > StepCounts) steps++;
            }
        }
        last = now; previous = yaw; samples++;
    }
    // Each report to Steam; a gap here freezes the camera even when the gyro stream is fine.
    public void Report(long now)
    {
        if (lastReport >= 0) { long gap = now - lastReport; longestReport = Math.Max(longestReport, gap); if (gap > 10) reportsOver10++; }
        lastReport = now;
    }
    public string Summary() => FormattableString.Invariant(
        $"Gyro timing: {samples} samples, gaps over 24 ms {over24}, over 40 ms {over40} (sent as no rotation), longest {longest} ms; reports to Steam: gaps over 10 ms {reportsOver10}, longest {longestReport} ms; slow turning: {slow} samples, largest step {largestStep} counts, {steps} steps over {StepCounts} counts.");
    public void Reset() { samples = over24 = over40 = slow = steps = largestStep = reportsOver10 = 0; longest = longestReport = 0; }
}
