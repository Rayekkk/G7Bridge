using System.Diagnostics;
using G7Bridge.Core;

namespace G7Bridge.Windows;

// A calibration the service keeps in service.json: new values, or Reset back to the preset.
internal sealed record CalibrationChange(double[]? Bias,double? CountsPerDps,double? AlignXDegrees,bool Reset);

internal sealed record SessionStatus(long Packets,long TelemetryPackets,Telemetry? Telemetry,InputSnapshot Input,bool Connected,bool SteamActive,long Haptics,string Phase,bool GyroRequested,PadInfo Pad);

internal sealed class BridgeSession : IAsyncDisposable
{
    private readonly object sync=new();
    private readonly InputState input=new();
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private CancellationTokenSource? cancellation;
    private Task? running;
    private SteamOutput? steam;
    private BridgeSettings settings=new();
    private Telemetry? latest;
    private long packets,telemetryPackets,lastTelemetryAt;
    private long rumbleUpdates;
    private bool connected,exclusive;
    private string transportKind="";
    private bool gyroRequested,gyroInitialized;
    private string phase="No active input session";
    private bool startingSteam;
    private string nativeInstanceId="";
    private Task steamCreation=Task.CompletedTask;
    private PadConfigurator pad=new();
    private bool padAvailable;
    // Diagnostics: input rates and how much earlier Windows shows standard buttons than telemetry.
    private readonly ButtonRace race=new();
    private readonly GyroTurnMeter gyroMeter=new();
    // Gyro calibration (GyroCalibration.cs). The meter here is separate from the diagnostics one.
    private readonly GyroRestCalibration restCalibration=new();
    private readonly GyroScaleCalibration scaleCalibration=new();
    private readonly GyroTurnMeter calibrationMeter=new();
    private GyroCalibrationStatus calibration=new();
    private CalibrationChange? calibrationChange;
    private readonly MotionDiagnostics motionDiagnostics=new();
    // While the gyro diagnostics are armed: raw telemetry motion, written to gyro-trace.csv when disarmed.
    private readonly System.Text.StringBuilder gyroTrace=new();
    private int gyroTraceLines;
    private const int TraceLimit=400_000;
    private static readonly int[] TraceBytes=[5,6,7,8,51,52,53,54];
    public bool GyroArmed {get{lock(sync)return gyroMeter.Armed;}}
    private long nextMotionReport;
    public event Action<string>? Log;
    // Vibration strength applied to the physical motors (0-100 %), set by the service.
    public volatile int RumblePercent=100;
    // Gyro reconstruction lag (ms), set by the service.
    public volatile int GyroReconstructionMs=(int)new BridgeSettings().GyroReconstructionMilliseconds;

    public BridgeSettings Settings { get { lock(sync) return SettingsStore.Clone(settings); } set { ButtonLearning.Validate(value);lock(sync) settings=SettingsStore.Clone(value); } }
    public SessionStatus Status { get { lock(sync) return new(packets,telemetryPackets,latest,input.Snapshot(clock.ElapsedMilliseconds,settings),connected,steam is not null,steam?.HapticPackets??0,phase,gyroRequested,pad.Info); } }
    public bool IsRunning=>running is { IsCompleted:false };
    public string NativeInstanceId {get{lock(sync)return nativeInstanceId;}}
    public long OutputReports {get{lock(sync)return steam?.Reports??0;}}
    public PadButtons FastButtons {get{lock(sync)return input.Fast;}}
    public long RumbleUpdates=>Interlocked.Read(ref rumbleUpdates);
    public string LastOutputReport {get{lock(sync)return steam?.LastReport??"";}}
    public GyroCalibrationStatus Calibration {get{lock(sync){var preset=new BridgeSettings();return calibration with {Bias=(double[])settings.GyroBias.Clone(),CountsPerDps=settings.GyroCountsPerDps,AlignXDegrees=settings.GyroAlignXDegrees,
        Preset=settings.GyroBias.All(b=>b==0) && settings.GyroCountsPerDps==preset.GyroCountsPerDps && settings.GyroAlignXDegrees==preset.GyroAlignXDegrees};}}}
    // A calibration the service has to keep; taken once.
    public CalibrationChange? TakeCalibration(){lock(sync){var change=calibrationChange;calibrationChange=null;return change;}}
    public void CalibrationNotSaved(){lock(sync)calibration=calibration with {Step=CalibrationStep.Failed,Issue=CalibrationIssue.NotSaved};}

    public void Start(ControllerDevice device)
    {
        if(IsRunning) throw new InvalidOperationException("An input session is already running.");
        cancellation?.Dispose();cancellation=new();
        lock(sync) {
            input.Reset();latest=null;packets=telemetryPackets=0;
            pad=NewPad();padAvailable=false;
            gyroRequested=gyroInitialized=false;connected=false;transportKind=device.Transport;
            nativeInstanceId="";
            phase=device.Transport=="GameInput"?"Opening the Windows controller channel":"Opening receiver; USB takeover may briefly reconnect it";
        }
        Log?.Invoke($"Selected channel: {device.Name}.");
        running=Task.Run(()=>Run(device,cancellation.Token));
    }

    private async Task Run(ControllerDevice device,CancellationToken stop)
    {
        using var resolution=TimerResolution.Request(1);
        IControllerTransport? transport=null;
        try {
            transport=Open(device);
            bool heartbeatEnabled=G7DeviceCatalog.IsSessionIdentity(G7DeviceCatalog.Vendor,device.ProductId);
            lock(sync) { connected=true;exclusive=transport.Exclusive;nativeInstanceId=(transport as GameInputTransport)?.InstanceId??"";gyroInitialized=heartbeatEnabled;phase="Receiver connected — reading input"; }
            Log?.Invoke(heartbeatEnabled ? "Connected. Documented session heartbeats active; controller profiles are unchanged." :
                "Connected. Reading ordinary input. Gyro activation is requested by the controller service.");
            var data=new byte[64];long started=clock.ElapsedMilliseconds,nextHeartbeat=0,packetsAtStart=0,gyroAtStart=0,lastSubmit=long.MinValue/2;
            byte seq=0;
            bool beginPending=heartbeatEnabled;
            var monitor=new GyroWaitMonitor();
            uint lastRumble=0;long nextRumble=0,rumbleRetryAt=0;bool rumbleFailing=false;
            long nextBegin=0,beginDelay=1000;int unansweredBegins=0;
            // Controller settings are sent halfway between heartbeats, one at a time, once input flows.
            long nextConfig=0,nextPadRetry=0;bool padRead=false;int padRetries=0;var answer=new byte[64];
            long nextRates=clock.ElapsedMilliseconds+60_000,reportsAt=0;ulong[]? countersAt=null;PadButtons demoted=0;
            while(!stop.IsCancellationRequested) {
                bool initialize;lock(sync) initialize=gyroRequested && !gyroInitialized;
                if(initialize && clock.ElapsedMilliseconds-started>=G7SessionSetup.MinimumStableMilliseconds) {
                    lock(sync) { gyroInitialized=true;connected=false;input.Reset();phase="Starting GameSir session: brief reconnection expected"; }
                    (transport,device)=await InitializeGyro(device,transport,stop);
                    started=clock.ElapsedMilliseconds;nextHeartbeat=0;seq=0;monitor=new();heartbeatEnabled=true;beginPending=true;
                    nextConfig=0;padRead=false;padRetries=0;lock(sync){pad=NewPad();padAvailable=false;}
                    lock(sync) {
                        input.Reset();latest=null;packetsAtStart=packets;gyroAtStart=telemetryPackets;
                        connected=true;exclusive=transport.Exclusive;phase="GameSir session open — waiting for motion data";
                        nativeInstanceId=(transport as GameInputTransport)?.InstanceId??"";
                    }
                }
                stop.ThrowIfCancellationRequested();
                long now=clock.ElapsedMilliseconds;
                // Stale telemetry now neutralizes all input (InputState), so if the stream stops
                // while the session lives (controller slept and woke), ask for it again.
                if(heartbeatEnabled && !beginPending && telemetryPackets>gyroAtStart && now-lastTelemetryAt>1000 && now>=nextBegin) {
                    // Back off 1, 2, 4, 8, 10 s; after that the session ends so the service reopens it.
                    if(unansweredBegins>=5)throw new IOException("GameSir motion data stopped and did not resume; reopening the session.");
                    if(unansweredBegins==0)Log?.Invoke("GameSir motion data stopped; requesting it again.");
                    beginPending=true;unansweredBegins++;nextBegin=now+beginDelay;beginDelay=Math.Min(beginDelay*2,10_000);
                } else if(now-lastTelemetryAt<=1000 && unansweredBegins!=0) {
                    unansweredBegins=0;beginDelay=1000;Log?.Invoke("GameSir motion data resumed.");
                }
                if(heartbeatEnabled && now>=nextHeartbeat) {
                    try {
                        if(beginPending) {transport.Write(G7Protocol.BeginSession(++seq));beginPending=false;}
                        transport.Write(G7Protocol.Heartbeat(++seq));
                    } catch(IOException ex) when(device.Transport=="GameInput" && !GameInputTransport.IsDisconnected(ex)) {
                        heartbeatEnabled=false;
                        // Without heartbeats no telemetry will come; keep the Windows pad usable.
                        lock(sync){phase="Additional GameSir channel denied — ordinary input remains active";input.ExpectTelemetry=false;}
                        Log?.Invoke("Windows rejected the GameSir session message: "+ex.Message+" Input remains read-only; no USB takeover or automatic retry.");
                    }
                    nextHeartbeat=clock.ElapsedMilliseconds+250;
                    if(heartbeatEnabled)nextConfig=clock.ElapsedMilliseconds+125;
                }
                if(nextConfig!=0 && now>=nextConfig && transport is GameInputTransport vendor) {
                    nextConfig=0;byte[]? command;
                    lock(sync) {
                        if(pad.Info.ButtonsChecked && input.FastAllowed!=pad.Info.FastButtons)input.FastAllowed=pad.Info.FastButtons;
                        if(!padRead && now-started>=PadConfigurator.SettleMilliseconds && input.Snapshot(now,settings).HasTelemetry){padRead=true;padAvailable=true;pad.Refresh();}
                        // An unanswered automatic read is retried a little later (reads only).
                        else if(padRead && pad.Info.Access==PadAccess.Failed && !pad.Info.ButtonsChecked && padRetries<PadConfigurator.AutomaticRetries) {
                            if(nextPadRetry==0)nextPadRetry=now+PadConfigurator.RetryMilliseconds;
                            else if(now>=nextPadRetry){nextPadRetry=0;padRetries++;Log?.Invoke("Reading controller settings again.");pad.Refresh();}
                        }
                        command=pad.Tick(now);
                    }
                    if(command is not null)
                        try {vendor.SendConfig(command);}
                        catch(IOException ex) {lock(sync)pad.Fail("Sending failed: "+ex.Message);}
                }
                if(now>=nextRates && transport is GameInputTransport counted) {
                    nextRates=now+60_000;var counters=counted.Counters();long reports=OutputReports;string buttons;
                    lock(sync){buttons=race.Summary();race.Reset();}
                    if(counters is not null && countersAt is not null && counters[1]!=countersAt[1])
                        Log?.Invoke($"Input over 60 s: GIP pad messages {(counters[0]-countersAt[0])/60.0:0.#}/s ({(counters[1]-countersAt[1])/60.0:0.#}/s changed), telemetry {(counters[2]-countersAt[2])/60.0:0.#}/s, reports to Steam {(reports-reportsAt)/60.0:0.#}/s; standard buttons: {buttons}.");
                    countersAt=counters;reportsAt=reports;
                }
                if(transport is GameInputTransport answers) {
                    bool expecting;lock(sync)expecting=pad.Waiting;
                    while(expecting && answers.TryConfigAnswer(answer)) lock(sync){pad.Accept(answer.AsSpan(0,60));expecting=pad.Waiting;}
                }
                int count=transport.Read(data,stop);
                // One clock reading for the rate and the report timestamp.
                long micros=clock.Elapsed.Ticks/10;now=micros/1000;
                uint desiredRumble;SteamOutput? failedOutput=null;string outputError="";
                lock(sync) {
                    if(count>0) {
                        RecordPacket(data.AsSpan(0,count),now);
                        if(input.Demoted!=demoted){demoted=input.Demoted;Log?.Invoke($"Buttons {demoted} now come from telemetry: Windows and the physical controller disagreed (a remap, latch or profile change).");}
                        if(input.Snapshot(now,settings).HasTelemetry) phase="Receiver connected — receiving motion data";
                    }
                    // A missing optional gyro stream never closes an otherwise live USB session.
                    var notice=monitor.Observe(now-started,packets-packetsAtStart,telemetryPackets-gyroAtStart);
                    if(notice is not null) Log?.Invoke(notice==MissingTelemetryNotice.NoInput ?
                        "No input received yet. The input session remains open until stopped." :
                        gyroInitialized && !heartbeatEnabled ? "Ordinary input remains active; the additional GameSir channel was denied. Save diagnostics. No further mode switch is requested in this session.":
                        "Ordinary input received, no gyro yet. The service handles gyro activation.");
                    settings.GyroReconstructionMilliseconds=GyroReconstructionMs;
                    var current=input.Snapshot(now,settings);
                    // Microseconds, wrapping at 32 bits; Elapsed.Ticks avoids the multiply overflow after ~10 days.
                    // An output failure drops only the virtual controller; the service recreates it.
                    // At least 2 ms apart: the virtual device is polled every 1 ms and can merge closer frames.
                    if(micros-lastSubmit>=2000)
                    try {steam?.Submit(current,unchecked((uint)micros),latest);lastSubmit=micros;if(steam is not null && gyroMeter.Armed)motionDiagnostics.Report(now);}
                    catch(Exception ex) when(ex is not OperationCanceledException) {failedOutput=steam;steam=null;outputError=ex.Message;}
                    desiredRumble=current.HasTelemetry?ServiceCommands.ScaleRumble(steam?.CurrentRumble??0,RumblePercent):0;
                }
                if(failedOutput is not null) {
                    Log?.Invoke("Virtual output failed; closing it: "+outputError);
                    try{failedOutput.Dispose();}catch(Exception ex){Log?.Invoke("Closing virtual controller: "+ex.Message);}
                }
                // A failed write is retried later instead of disabling rumble, so a stop command is never lost.
                if(now>=rumbleRetryAt && transport is GameInputTransport motor && (desiredRumble!=lastRumble || (desiredRumble!=0 && now>=nextRumble))) {
                    try{motor.SetRumble(desiredRumble);Interlocked.Increment(ref rumbleUpdates);lastRumble=desiredRumble;nextRumble=now+40;rumbleFailing=false;}
                    catch(IOException ex){rumbleRetryAt=now+500;if(!rumbleFailing){rumbleFailing=true;Log?.Invoke("Rumble write failed; retrying: "+ex.Message);}}
                }
            }
        } catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
        catch(Exception ex) { Log?.Invoke("Input stopped: "+ex.Message); }
        finally {
            SteamOutput? old;
            lock(sync) {
                connected=false;input.Reset();old=steam;steam=null;phase="No active input session";
            }
            try { old?.Dispose(); } catch(Exception ex) { Log?.Invoke("Closing virtual controller: "+ex.Message); }
            if(transport is GameInputTransport motor){try{motor.SetRumble(0);}catch(IOException){ }}
            try { transport?.Dispose(); } catch(Exception ex) { Log?.Invoke("Releasing USB receiver: "+ex.Message); }
            Log?.Invoke(device.Transport=="GameInput"?"Windows input session closed; Xbox driver remains attached.":
                "Session closed; physical USB receiver released. Windows may briefly reconnect it.");
        }
    }

    private void RecordPacket(ReadOnlySpan<byte> packet,long now)
    {
        packets++;
        input.Accept(packet,now);
        if(G7Protocol.TryTelemetry(packet,out var t)) {
            latest=t;telemetryPackets++;lastTelemetryAt=now;race.Telemetry(t!.LowResolutionPad.Buttons,now);
            if(gyroMeter.Sample(t.GX,t.GY,t.GZ,t.AX,t.AY,t.AZ,now) is string turn)Log?.Invoke(turn);
            Calibrate(t,now);
            if(gyroMeter.Armed) {
                motionDiagnostics.Sample(t.GY,now);
                // T rows: raw motion, then the controller's processed sticks (bytes 5-8) and raw sticks (51-54).
                if(gyroTraceLines++<TraceLimit) {
                    gyroTrace.Append("T,").Append(clock.Elapsed.Ticks/10).Append(',').Append(t.GX).Append(',').Append(t.GY).Append(',').Append(t.GZ).Append(',').Append(t.AX).Append(',').Append(t.AY).Append(',').Append(t.AZ);
                    foreach(int at in TraceBytes)gyroTrace.Append(',').Append(t.Report[at]);
                    gyroTrace.Append('\n');
                }
                if(now>=nextMotionReport){if(nextMotionReport!=0)Log?.Invoke(motionDiagnostics.Summary());motionDiagnostics.Reset();nextMotionReport=now+10_000;}
            }
        }
        else if(G7Protocol.TryGamepad(packet,out var gip)) {
            race.Gip(gip.Buttons,now);
            // P rows: the Windows reading of the sticks, which carries the controller's own gyro-to-stick output.
            if(gyroMeter.Armed && gyroTraceLines++<TraceLimit)
                gyroTrace.Append("P,").Append(clock.Elapsed.Ticks/10).Append(',').Append(gip.LX).Append(',').Append(gip.LY).Append(',').Append(gip.RX).Append(',').Append(gip.RY).Append('\n');
        }
        if(packets<=5)Log?.Invoke($"Received: {packet.Length} bytes, report {packet[0]:X2}.");
    }

    // Caller holds the lock. T: us,gx,gy,gz,ax,ay,az,lx8,ly8,rx8,ry8,rawlx,rawly,rawrx,rawry. P: us,lx,ly,rx,ry.
    private void SaveTrace()
    {
        if(gyroTraceLines==0)return;
        try {File.WriteAllText(Path.Combine(ServiceFiles.DirectoryPath,"gyro-trace.csv"),gyroTrace.ToString());}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {Log?.Invoke("Gyro trace not saved: "+ex.Message);}
    }
    // Caller holds the lock. Feeds the raw sample to a running rest or turn calibration.
    private void Calibrate(Telemetry t,long now)
    {
        if(restCalibration.Sample(t.GX,t.GY,t.GZ,t.AX,t.AY,t.AZ,now,settings.AccelCountsPerG) is var (bias,restIssue)) {
            if(restIssue==CalibrationIssue.None){settings.GyroBias=bias;calibrationChange=new(bias,null,null,false);}
            calibration=calibration with {Step=restIssue==CalibrationIssue.None?CalibrationStep.Done:CalibrationStep.Failed,Issue=restIssue};
            Log?.Invoke(FormattableString.Invariant($"Gyro rest calibration: {restIssue}; bias {bias[0]/settings.GyroCountsPerDps:0.000}, {bias[1]/settings.GyroCountsPerDps:0.000}, {bias[2]/settings.GyroCountsPerDps:0.000} deg/s."));
        }
        if(calibrationMeter.Sample(t.GX,t.GY,t.GZ,t.AX,t.AY,t.AZ,now) is string turn) {
            Log?.Invoke("Calibration "+turn);
            if(calibrationMeter.FlatTurn is not {} integral)return;
            calibrationMeter.FlatTurn=null;
            if(scaleCalibration.Add(integral) is not var (scale,tilt,turnIssue)){calibration=calibration with {Turns=scaleCalibration.Count,Issue=CalibrationIssue.None};return;}
            if(turnIssue==CalibrationIssue.NotFlat){calibration=calibration with {Turns=0,Issue=turnIssue};return;}
            calibrationMeter.Armed=false;
            calibration=calibration with {Step=turnIssue==CalibrationIssue.None?CalibrationStep.Proposed:CalibrationStep.Failed,Issue=turnIssue,Turns=GyroScaleCalibration.Turns,ProposedCountsPerDps=scale,ProposedAlignXDegrees=tilt};
            Log?.Invoke(FormattableString.Invariant($"Gyro scale calibration: {turnIssue}; {scale:0.000} counts per deg/s, X tilt {tilt:0.00} degrees."));
        }
    }
    // Caller holds the lock.
    private string CalibrationCommand(int code)
    {
        restCalibration.Cancel();calibrationMeter.Armed=false;calibrationMeter.FlatTurn=null;
        switch(code) {
            case ServiceCommands.GyroRestCalibrate:
                restCalibration.Start();calibration=calibration with {Step=CalibrationStep.Resting,Issue=CalibrationIssue.None};
                return "Gyro rest calibration started: keep the controller flat and still.";
            case ServiceCommands.GyroScaleCalibrate:
                scaleCalibration.Start();calibrationMeter.Armed=true;
                calibration=calibration with {Step=CalibrationStep.Turning,Issue=CalibrationIssue.None,Turns=0};
                return "Gyro scale calibration started: three flat 360 degree turns.";
            case ServiceCommands.GyroCalibrationApply when calibration is {Step:CalibrationStep.Proposed,Issue:CalibrationIssue.None}:
                settings.GyroCountsPerDps=calibration.ProposedCountsPerDps;settings.GyroAlignXDegrees=calibration.ProposedAlignXDegrees;
                calibrationChange=new(null,calibration.ProposedCountsPerDps,calibration.ProposedAlignXDegrees,false);
                calibration=calibration with {Step=CalibrationStep.Done};
                return "Gyro scale calibration applied.";
            case ServiceCommands.GyroCalibrationReset:
                var preset=new BridgeSettings();
                settings.GyroBias=preset.GyroBias;settings.GyroCountsPerDps=preset.GyroCountsPerDps;settings.GyroAlignXDegrees=preset.GyroAlignXDegrees;
                calibrationChange=new(null,null,null,true);calibration=new GyroCalibrationStatus {Step=CalibrationStep.Done};
                return "Gyro calibration reset to the preset.";
            default:
                calibration=calibration with {Step=CalibrationStep.Idle,Issue=CalibrationIssue.None,Turns=0};
                return "Gyro calibration cancelled.";
        }
    }
    private PadConfigurator NewPad()=>new(){Log=message=>Log?.Invoke(message)};
    // From the service (PadCommands). Answers what happened, for the service log.
    public string PadCommand(int code)
    {
        lock(sync) {
            if(ServiceCommands.IsCalibration(code))return CalibrationCommand(code);
            if(code is ServiceCommands.GyroMeterOn or ServiceCommands.GyroMeterOff) {
                gyroMeter.Armed=code==ServiceCommands.GyroMeterOn;
                if(!gyroMeter.Armed)SaveTrace();
                gyroTrace.Clear();gyroTraceLines=0;
                return gyroMeter.Armed?"Gyro turn measurement armed: keep the controller still, turn it, then keep it still for a second.":"Gyro turn measurement off.";
            }
            if(!padAvailable)return "Controller settings are not available yet; wait until input is active.";
            if(code==PadCommands.Refresh){if(pad.Busy)return "Controller settings are busy; try again.";pad.Refresh();return "Reading controller settings.";}
            if(PadCommands.Parse(code) is not var (setting,value))return "Unknown controller setting command.";
            return pad.Set(setting,value)?$"Saving {setting} = {value} in the controller.":"Controller settings are busy; try again.";
        }
    }

    public void RequestGyro()
    {
        lock(sync) {
            if(!connected)throw new InvalidOperationException("Wait until the receiver is connected before requesting gyro activation.");
            if(!exclusive && transportKind!="GameInput")throw new InvalidOperationException("GameSir session start requires the Windows GameInput channel.");
            if(gyroRequested || gyroInitialized || input.Snapshot(clock.ElapsedMilliseconds,settings).HasTelemetry) {
                Log?.Invoke("GameSir session start was already requested or gyro is active. No second handshake will be sent.");return;
            }
            gyroRequested=true;phase="Gyro activation requested — waiting for USB to settle";
        }
        Log?.Invoke("GameSir session start requested. A single mode switch may briefly reconnect the receiver.");
    }

    private Task<(IControllerTransport Transport,ControllerDevice Device)> InitializeGyro(ControllerDevice original,IControllerTransport current,CancellationToken stop)
        =>current is GameInputTransport native?InitializeNativeGyro(original,native,stop):throw new InvalidOperationException("Gyro activation needs the Windows GameInput channel.");

    private IControllerTransport Open(ControllerDevice device)=>device.Transport=="GameInput"
        ?new GameInputTransport(device,message=>Log?.Invoke(message))
        :throw new InvalidOperationException("Unsupported controller transport: "+device.Transport);

    private async Task<(IControllerTransport Transport,ControllerDevice Device)> InitializeNativeGyro(ControllerDevice original,GameInputTransport current,CancellationToken stop)
    {
        if(original.ProductId!=0x100A)return(current,original);
        string key=current.PhysicalKey;
        _=G7SessionSetup.FindTransitionTarget(key,[]);
        Log?.Invoke("Single GameSir session start through Windows rumble. The same USB location must reappear as GIP.");
        bool completed=false;
        try {
            foreach(var packet in G7SessionSetup.HandshakePackets()) {
                stop.ThrowIfCancellationRequested();current.Write(packet);
                await Task.Delay(G7SessionSetup.HandshakeSpacingMilliseconds,stop);
            }
            completed=true;
        } finally {if(!completed)TryNeutralFlush(current);}
        var waiting=Stopwatch.StartNew();var buffer=new byte[64];bool disappeared=false;
        try {
            while(waiting.ElapsedMilliseconds<5_000) {
                stop.ThrowIfCancellationRequested();
                try {int n=current.Read(buffer,stop);if(n>0)lock(sync)RecordPacket(buffer.AsSpan(0,n),clock.ElapsedMilliseconds);}
                catch(IOException ex) when(GameInputTransport.IsDisconnected(ex)){disappeared=true;break;}
                await Task.Delay(10,stop);
            }
        } finally {if(!disappeared)TryNeutralFlush(current);}
        current.Dispose();
        var deadline=Stopwatch.StartNew();string? lastId=null,lastSeen=null;int stable=0;
        while(deadline.ElapsedMilliseconds<G7SessionSetup.ReenumerationTimeoutMilliseconds) {
            await Task.Delay(350,stop);
            var devices=GameInputTransport.Enumerate().Where(d=>d.PhysicalKey==key).ToArray();
            var candidates=devices.Where(d=>G7DeviceCatalog.IsSessionIdentity(G7DeviceCatalog.Vendor,d.ProductId)).ToArray();
            var seen=devices.Length==0?"temporarily absent":string.Join(", ",devices.Select(d=>$"3537:{d.ProductId:X4}"));
            if(seen!=lastSeen){lastSeen=seen;Log?.Invoke("Windows devices at the same USB location: "+seen);}
            if(candidates.Length!=1){stable=0;continue;}
            var target=candidates[0];stable=target.Key==lastId?stable+1:1;lastId=target.Key;
            if(stable<2)continue;
            IControllerTransport? opened=null;
            try {opened=Open(target);stop.ThrowIfCancellationRequested();return(opened,target);}
            catch {opened?.Dispose();throw;}
        }
        throw new IOException("The Windows startup request did not produce a stable GIP identity at the same USB location. Last seen: "+lastSeen+". Save diagnostics; this startup sequence will not be repeated.");
    }

    private void TryNeutralFlush(IControllerTransport transport)
    {
        try {transport.Write([0,8,0,0,0,0,0,0]);}
        catch(IOException ex){Log?.Invoke("Interrupted startup sequence could not receive a neutral flush: "+ex.Message);}
    }

    // Returns false when motion data is momentarily missing: not an output failure, try again later.
    public bool StartSteam(bool physicalInputHidden=false)
    {
        TaskCompletionSource finished;
        lock(sync) {
            if(steam is not null) return true;
            if(startingSteam) return false; // an earlier, timed-out creation is still running
            if(!connected || !input.Snapshot(clock.ElapsedMilliseconds,settings).HasTelemetry) return false;
            if(!exclusive && (!physicalInputHidden || !System.Security.Principal.WindowsIdentity.GetCurrent().IsSystem))
                throw new InvalidOperationException("Virtual output requires the service and a hidden physical legacy input interface to avoid duplicate input.");
            startingSteam=true;
            finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
            steamCreation=finished.Task;
        }
        SteamOutput? created=null;
        try {
            // Creation may take seconds; do not hold the input/status lock.
            created=new SteamOutput(unchecked((uint)(clock.Elapsed.Ticks/10)));
            lock(sync) {
                if(!connected || cancellation?.IsCancellationRequested!=false)
                    throw new IOException("The input session has stopped. Closing the virtual controller.");
                steam=created;created=null;
            }
        } finally {
            try {created?.Dispose();}
            finally {lock(sync) startingSteam=false;finished.TrySetResult();}
        }
        Log?.Invoke("Virtual Steam Controller 2026 connected; forwarding input.");
        return true;
    }
    public void StopSteam()
    {
        SteamOutput? old;lock(sync) {old=steam;steam=null;}
        old?.Dispose();Log?.Invoke("Steam output stopped.");
    }
    public async Task StopAsync()
    {
        cancellation?.Cancel();
        if(running is not null) await running;
        Task pending;lock(sync) pending=steamCreation;
        // A hung HIDMaestro creation must not block the service stop; StartSteam
        // disposes a controller that finishes after the session stopped.
        try {await pending.WaitAsync(TimeSpan.FromSeconds(10));}
        catch(TimeoutException) {Log?.Invoke("Virtual controller creation did not finish within 10 s; continuing shutdown.");}
    }
    public async ValueTask DisposeAsync()
    {
        await StopAsync();StopSteam();cancellation?.Dispose();
    }
}
