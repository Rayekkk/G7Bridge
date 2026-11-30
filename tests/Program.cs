using G7Bridge.Core;
using System.Buffers.Binary;
using System.Globalization;

UiLanguage.Initialize(CultureInfo.InvariantCulture);
var tests = new (string Name, Action Body)[] {
    ("A button watcher arms on release before accepting a new press and release, also after reconnect",()=>{
        var cycle=new G7Bridge.Validation.ButtonCycle();
        True(!cycle.Accept(true));True(!cycle.Accept(true));True(!cycle.PressSeen);
        True(!cycle.Accept(false));True(!cycle.PressSeen);
        True(!cycle.Accept(true));True(cycle.PressSeen);True(cycle.Accept(false));
        var reconnected=new G7Bridge.Validation.ButtonCycle();
        True(!reconnected.Accept(true));True(!reconnected.Accept(false));True(!reconnected.PressSeen);
        True(!reconnected.Accept(true));True(reconnected.Accept(false));
    }),
    ("Only the USB root of a supported GameSir receiver is selectable",()=>{
        True(ReceiverPresence.IsReceiverRoot(@"USB\VID_3537&PID_106B\0000DF3F3CCA6347"));
        True(ReceiverPresence.IsReceiverRoot(@"usb\vid_3537&pid_100a\00CC848C41"));
        True(!ReceiverPresence.IsReceiverRoot(@"USB\VID_3537&PID_100A&MI_00\8&31B07931&0&0000"));
        True(!ReceiverPresence.IsReceiverRoot(@"HID\VID_3537&PID_106B\0000"));
        True(!ReceiverPresence.IsReceiverRoot(@"USB\VID_3537&PID_0575\7&1441131D&0&4"));
        True(!ReceiverPresence.IsReceiverRoot(@"USB\VID_045E&PID_02FF&IG_00\00&00&0000DF3F3CCA6347"));
    }),
    ("A receiver without controller children reports no controller; captured 106B children do",()=>{
        True(!ReceiverPresence.HasController([]));
        True(ReceiverPresence.HasController([@"USB\VID_045E&PID_02FF&IG_00\00&00&0000DF3F3CCA6347",@"HID\VID_045E&PID_02FF&IG_00\9&1C728799&0&0000"]));
    }),
    ("Always-present 100A interfaces do not count as a connected controller",()=>{
        True(!ReceiverPresence.HasController([@"USB\VID_3537&PID_100A&MI_00\8&31B07931&0&0000",@"USB\VID_3537&PID_100A&MI_01\8&31B07931&0&0001",
            @"HID\VID_3537&PID_100A&MI_01&COL01\9&1DB5C6EA&0&0000",@"HID\VID_3537&PID_100A&MI_01&COL04\9&1DB5C6EA&0&0003"]));
        // Recorded by Windows on the development PC in the 100A window of 2026-09-28 18:32:53-18:33:02, controller on.
        True(ReceiverPresence.HasController([@"USB\VID_3537&PID_100A&MI_00\8&31B07931&0&0000",@"USB\VID_3537&PID_100A&IG_02\9&5F23AA5&0&02",@"HID\VID_3537&PID_100A&IG_02\A&2EE197D2&0&0000"]));
    }),
    ("The 1004 GIP identity of a later receiver is a session receiver like 106B",()=>{
        // Observed on a G7 Pro receiver on 2026-11-29 after the GameSir handshake.
        const string id=@"USB\VID_3537&PID_1004\0000959372F72EC3";
        True(ReceiverPresence.IsReceiverRoot(id));True(ReceiverPresence.IsSessionRoot(id));
        True(PhysicalHidePolicy.IsSelectedModel(id));True(G7DeviceCatalog.IsSessionIdentity(0x3537,0x1004));
        True(!PhysicalHidePolicy.IsSelectedModel(@"USB\VID_3537&PID_10040\X"));
    }),
    ("The cabled 1003 controller is a session identity like its 1004 dock",()=>{
        const string id=@"USB\VID_3537&PID_1003\0000959372F72EC3";
        True(ReceiverPresence.IsReceiverRoot(id));True(ReceiverPresence.IsSessionRoot(id));
        True(PhysicalHidePolicy.IsSelectedModel(id));True(PhysicalHidePolicy.IsSelectedModel(@"HID\VID_3537&PID_1003&IG_00\x"));
        True(G7DeviceCatalog.IsSessionIdentity(0x3537,0x1003));True(G7DeviceCatalog.IsSupported(0x3537,0x1003));
        True(!PhysicalHidePolicy.IsSelectedModel(@"USB\VID_3537&PID_10030\X"));True(!G7DeviceCatalog.IsSupported(0x3537,0x1005));
    }),
    ("A dock without its controller next to the cabled controller selects the cabled one",()=>{
        (string Id,bool Connected)[] both=[("dock",false),("cable",true)];
        Equal("cable",ReceiverPresence.Choose(both,r=>r.Item2).Single().Id);
        Equal(2,ReceiverPresence.Choose([("a",true),("b",true)],r=>r.Item2).Length);     // still ambiguous
        (string Id,bool Connected)[] stale=[(@"USB\VID_3537&PID_100A\1",true),(@"USB\VID_3537&PID_1003\2",true)];
        Equal(@"USB\VID_3537&PID_1003\2",ReceiverPresence.Choose(stale,r=>r.Item2,r=>ReceiverPresence.IsSessionRoot(r.Item1)).Single().Item1);  // a 100A dock with a stale controller child
        Equal(1,ReceiverPresence.Choose([("a",false),("b",false)],r=>r.Item2).Length);   // waits on one
        Equal(1,ReceiverPresence.Choose([("only",false)],r=>r.Item2).Length);
    }),
    ("Only the 106B session receiver has hideable paired controller children",()=>{
        True(ReceiverPresence.IsSessionRoot(@"USB\VID_3537&PID_106B\0000DF3F3CCA6347"));
        True(!ReceiverPresence.IsSessionRoot(@"USB\VID_3537&PID_100A\00CC848C41"));
    }),
    ("A present controller that Windows does not report within ten seconds counts as a failed session",()=>{
        var gate=new ConnectionGate();
        Equal(GateAction.Start,gate.Next(true,0));
        Equal(GateAction.Wait,gate.NotReported(9_999,hidingApplies:true));Equal(GateAction.Wait,gate.NotReported(10_000,true));
        Equal(GateAction.Wait,gate.NotReported(19_999,true));Equal(GateAction.Wait,gate.NotReported(20_000,true));True(gate.HoldHiding);
        Equal(GateAction.Wait,gate.NotReported(29_999,true));Equal(GateAction.Release,gate.NotReported(30_000,true));True(!gate.HoldHiding);
    }),
    ("A controller turned on again gets a fresh grace period",()=>{
        var gate=new ConnectionGate();
        Equal(GateAction.Start,gate.Next(true,0));Equal(GateAction.Wait,gate.NotReported(10_000,true));
        Equal(GateAction.Wait,gate.Next(false,11_000));Equal(GateAction.Start,gate.Next(true,50_000));
        Equal(GateAction.Wait,gate.NotReported(59_999,true));
        // Only failures after the re-arm count: the in-grace report above must not be one of them.
        Equal(GateAction.Start,gate.Next(true,60_000));Equal(GateAction.Wait,gate.SessionEnded(false));
        Equal(GateAction.Start,gate.Next(true,61_000));Equal(GateAction.Wait,gate.SessionEnded(false));
        Equal(GateAction.Start,gate.Next(true,62_000));Equal(GateAction.Release,gate.SessionEnded(false));
    }),
    ("The report grace period restarts after every session",()=>{
        var gate=new ConnectionGate();
        Equal(GateAction.Start,gate.Next(true,0));Equal(GateAction.Wait,gate.SessionEnded(true));
        // Silence right after the session is still within its own grace period, so release needs the full 3 x 10 s.
        Equal(GateAction.Start,gate.Next(true,100_000));Equal(GateAction.Wait,gate.NotReported(105_000,true));
        Equal(GateAction.Wait,gate.NotReported(115_000,true));Equal(GateAction.Wait,gate.NotReported(125_000,true));
        Equal(GateAction.Release,gate.NotReported(135_000,true));
    }),
    ("Failures on the 100A identity never release hiding because it does not apply there",()=>{
        var gate=new ConnectionGate();
        for(int i=0;i<6;i++){Equal(GateAction.Start,gate.Next(true,i*60_000L));Equal(GateAction.Wait,gate.SessionEnded(false,hidingApplies:false));}
        for(long t=400_000;t<500_000;t+=10_000)Equal(GateAction.Wait,gate.NotReported(t,false));
        True(gate.HoldHiding);True(!gate.Released);Equal(GateAction.Start,gate.Next(true,500_000));
    }),
    ("Waiting for an absent controller keeps hiding and never starts a session",()=>{
        var gate=new ConnectionGate();
        for(int i=0;i<20;i++){Equal(GateAction.Wait,gate.Next(controllerPresent:false));True(gate.HoldHiding);}
        Equal(GateAction.Start,gate.Next(controllerPresent:true));
    }),
    ("Three failed sessions with the controller present release hiding until it disconnects",()=>{
        var gate=new ConnectionGate();
        for(int i=1;i<=2;i++){Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Wait,gate.SessionEnded(receivedTelemetry:false));True(gate.HoldHiding);}
        Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Release,gate.SessionEnded(receivedTelemetry:false));
        True(!gate.HoldHiding);True(gate.Released);
        for(int i=0;i<5;i++)Equal(GateAction.Wait,gate.Next(true));
        Equal(GateAction.Wait,gate.Next(false));True(gate.HoldHiding);True(!gate.Released);
        Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Wait,gate.SessionEnded(false));True(gate.HoldHiding);
    }),
    ("A session that received telemetry resets the failure count",()=>{
        var gate=new ConnectionGate();
        foreach(bool worked in new[]{false,false,true,false,false}){Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Wait,gate.SessionEnded(worked));}
        True(gate.HoldHiding);True(!gate.Released);
    }),
    ("Battery alerts fire once at 20% and 10% while discharging",()=>{
        var alerts=new BatteryAlerts();
        byte?[] expected=new byte?[101];expected[20]=20;expected[10]=10;
        for(int level=100;level>=0;level--)Equal(expected[level],alerts.Observe((byte)level,charging:false));
    }),
    ("A controller first seen below 10% gets one alert, not both",()=>{
        var alerts=new BatteryAlerts();
        Equal((byte?)10,alerts.Observe(8,false));
        for(int level=7;level>=0;level--)Equal((byte?)null,alerts.Observe((byte)level,false));
    }),
    ("Battery jitter does not repeat an alert; charging or +5% re-arms it",()=>{
        var alerts=new BatteryAlerts();
        Equal((byte?)20,alerts.Observe(20,false));
        foreach(byte level in new byte[]{21,20,22,19,24,20})Equal((byte?)null,alerts.Observe(level,false));
        Equal((byte?)null,alerts.Observe(25,false));Equal((byte?)20,alerts.Observe(20,false));
        Equal((byte?)null,alerts.Observe(18,true));Equal((byte?)20,alerts.Observe(18,false));
    }),
    ("Unknown battery readings neither alert nor re-arm",()=>{
        var alerts=new BatteryAlerts();
        Equal((byte?)20,alerts.Observe(20,false));Equal((byte?)null,alerts.Observe(null,false));
        Equal((byte?)null,alerts.Observe(19,false));
    }),
    ("Autostart command quotes the installed path and starts in the tray",()=>{
        Equal("\"C:\\Program Files\\G7 InputBridge\\G7InputBridge.exe\" --tray",AutostartEntry.Command(@"C:\Program Files\G7 InputBridge\G7InputBridge.exe"));
    }),
    ("Autostart is enabled only for this executable and when Windows has not disabled it",()=>{
        string exe=@"C:\Program Files\G7 InputBridge\G7InputBridge.exe",command=AutostartEntry.Command(exe);
        True(AutostartEntry.IsEnabled(command,exe,null));
        True(AutostartEntry.IsEnabled(command.ToLowerInvariant(),exe,[2,0,0,0,0,0,0,0,0,0,0,0]));
        True(!AutostartEntry.IsEnabled(null,exe,null));
        True(!AutostartEntry.IsEnabled(AutostartEntry.Command(@"D:\Old\G7Bridge.exe"),exe,null));
        True(!AutostartEntry.IsEnabled(command,exe,[3,0,0,0,0,0,0,0,0,0,0,0]));
        True(!AutostartEntry.IsEnabled("\""+exe+"\"",exe,null));
    }),
    ("Tray view reflects service, readiness, attention and battery",()=>{
        Equal(TrayKind.Off,TrayView.From(running:false,current:false,ready:false,attention:"",battery:50,charging:false).Kind);
        Equal((byte?)null,TrayView.From(false,false,false,"",50,false).Battery);
        Equal(TrayKind.Waiting,TrayView.From(true,false,false,"",null,false).Kind);
        Equal(TrayKind.Waiting,TrayView.From(true,true,false,"",null,false).Kind);
        Equal(TrayKind.Attention,TrayView.From(true,true,false,"output",null,false).Kind);
        var active=TrayView.From(true,true,true,"",64,false);
        Equal(TrayKind.Active,active.Kind);Equal((byte?)64,active.Battery);
        Equal("G7 InputBridge — active · battery 64%",active.Tooltip);
        Equal("G7 InputBridge — active · charging 64%",TrayView.From(true,true,true,"",64,true).Tooltip);
        Equal("G7 InputBridge — waiting for the controller",TrayView.From(true,true,false,"",null,false).Tooltip);
        Equal("G7 InputBridge — off",TrayView.From(false,false,false,"",null,false).Tooltip);
        Equal("G7 InputBridge — attention needed",TrayView.From(true,true,false,"driver",null,false).Tooltip);
        True(TrayView.From(true,true,true,"",100,true).Tooltip.Length<=127);
    }),
    ("Captured partial LT uses its physical position instead of the saturated processed field",()=>{
        var report=Convert.FromHexString("1000003CE0808080800F0400FF000000001500FCFFF3FF5FEF0D0DECE1000000006100007F7F007F7F007F7F007F7F00000000858084850F0400006B00000000");
        Equal((byte)255,report[12]);Equal((byte)107,report[59]);
        True(G7Protocol.TryTelemetry(report,out var telemetry));
        Equal((ushort)(107*257),telemetry!.LowResolutionPad.LT);Equal((ushort)0,telemetry.LowResolutionPad.RT);
    }),
    ("Fresh physical triggers override later clipped Windows samples while preserving high-resolution sticks",()=>{
        var state=new InputState();var report=TelemetryFrame();report[12]=report[13]=255;report[59]=107;report[60]=64;
        state.Accept(report,1000);
        state.Accept(GameInputPackets.Gamepad(0,1,1,0.75f,-0.25f,-0.5f,0.5f),1008);
        var snapshot=state.Snapshot(1010,new());
        Equal((ushort)(107*257),snapshot.Pad.LT);Equal((ushort)(64*257),snapshot.Pad.RT);
        Equal((short)24575,snapshot.Pad.LX);Equal((short)-8192,snapshot.Pad.LY);True(snapshot.HasGamepad);
        var output=TritonProtocol.Encode(snapshot.Pad,snapshot.Motion,0,0);
        var monitor=new VirtualInputMonitor();True(monitor.Accept(output,1010));
        var received=monitor.Snapshot(1011).Pad;True(Math.Abs(VirtualPadState.Trigger(received.LT)-107/255f)<0.0001);
    }),
    ("All 256 physical trigger positions reach virtual output monotonically and independently",()=>{
        int previous=-1;
        for(int position=0;position<=255;position++) {
            var state=new InputState();var raw=TelemetryFrame();raw[12]=raw[13]=255;raw[59]=(byte)position;raw[60]=(byte)(255-position);
            state.Accept(GameInputPackets.Gamepad(0,1,1,0,0,0,0),0);state.Accept(raw,1);
            var input=state.Snapshot(2,new());var report=TritonProtocol.Encode(input.Pad,input.Motion,0,0);
            int left=BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(6)),right=BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(8));
            Equal(position*32767/255,left);Equal((255-position)*32767/255,right);True(left>previous);previous=left;
        }
    }),
    ("Stale physical trigger telemetry releases triggers rather than restoring clipped Windows values",()=>{
        var state=new InputState();var raw=TelemetryFrame();raw[59]=128;raw[60]=255;
        state.Accept(raw,1000);state.Accept(GameInputPackets.Gamepad(0,1,1,0.5f,0,0,0),1151);
        var lost=state.Snapshot(1151,new());True(lost.HasGamepad);True(!lost.HasTelemetry);
        Equal((ushort)0,lost.Pad.LT);Equal((ushort)0,lost.Pad.RT);Equal((short)16384,lost.Pad.LX);
        raw[59]=32;raw[60]=0;state.Accept(raw,1160);
        Equal((ushort)(32*257),state.Snapshot(1160,new()).Pad.LT);
    }),
    ("Ordinary gamepad triggers still work before any vendor telemetry has arrived",()=>{
        var state=new InputState();state.Accept(GameInputPackets.Gamepad(0,0.5f,0.25f,0,0,0,0),0);
        var pad=state.Snapshot(1,new()).Pad;True(pad.LT>32000 && pad.LT<33000);True(pad.RT>16000 && pad.RT<17000);
    }),
    ("Monitor targets only the bridge serial, never a physical or unrelated Steam Controller",()=>{
        Equal("HM6D9E1FC30E1E",VirtualControllerIdentity.UsbSerial);
        True(VirtualControllerIdentity.Matches(0x28DE,0x1302,0xFF00,54,"HM6D9E1FC30E1E"));
        True(!VirtualControllerIdentity.Matches(0x28DE,0x1302,0xFF00,54,"FXA996020001"));
        True(!VirtualControllerIdentity.Matches(0x3537,0x106B,0xFF00,54,"HM6D9E1FC30E1E"));
        True(!VirtualControllerIdentity.Matches(0x28DE,0x1302,1,54,"HM6D9E1FC30E1E"));
        True(!VirtualControllerIdentity.Matches(0x28DE,0x1302,0xFF00,64,"HM6D9E1FC30E1E"));
        True(!VirtualControllerIdentity.Matches(0x28DE,0x1302,0xFF00,54,null));
    }),
    ("Readback decodes independent extra buttons and signed axes from a Windows Triton report",()=>{
        var monitor=new VirtualInputMonitor();var report=new byte[54];
        byte[] header=[0x42,0xA7,0x91,0x00,0x06,0x00,0xFF,0x7F,0x00,0x40,0x00,0x80,0xFF,0x7F,0x34,0x12,0xCC,0xED];
        header.CopyTo(report,0);
        True(monitor.Accept(report,1000));var state=monitor.Snapshot(1001);
        True(state.Fresh);Equal(1L,state.Reports);
        Equal(PadButtons.A|PadButtons.Share|PadButtons.R4|PadButtons.L4|PadButtons.L5,state.Pad.Buttons);
        Equal(short.MinValue,state.Pad.LX);Equal(short.MaxValue,state.Pad.LY);
        Equal((short)0x1234,state.Pad.RX);Equal((short)-0x1234,state.Pad.RY);
        Equal((ushort)32767,state.Pad.LT);Equal((ushort)16384,state.Pad.RT);
        Equal(-1f,VirtualPadState.Axis(state.Pad.LX));Equal(1f,VirtualPadState.Trigger(state.Pad.LT));
    }),
    ("Battery and malformed reports cannot overwrite readback buttons; stale input clears",()=>{
        var monitor=new VirtualInputMonitor();var down=new byte[54];down[0]=0x42;down[2]=1;
        True(monitor.Accept(down,1000));True(!monitor.Accept(new byte[53],1010));
        var battery=new byte[54];battery[0]=0x43;battery[2]=99;True(!monitor.Accept(battery,1200));
        Equal(PadButtons.A,monitor.Snapshot(1250).Pad.Buttons);
        var stale=monitor.Snapshot(1600);True(!stale.Fresh);Equal(PadButtons.None,stale.Pad.Buttons);
        monitor.Clear();True(!monitor.Snapshot(1100).Fresh);
    }),
    ("Readback preserves a short press for the last-button label after release",()=>{
        var monitor=new VirtualInputMonitor();var down=new byte[54];down[0]=0x42;down[4]=2;
        True(monitor.Accept(down,1000));down[4]=0;True(monitor.Accept(down,1008));
        var state=monitor.Snapshot(1033);Equal(PadButtons.None,state.Pad.Buttons);Equal(PadButtons.L4,state.LastPressed);
    }),
    ("Gyro readback preserves signed sensor values and clears motion when input goes stale",()=>{
        var monitor=new VirtualInputMonitor();var report=new byte[54];report[0]=0x42;
        byte[] sensors=[0x00,0x40,0x00,0xC0,0x01,0x00,0x00,0x40,0x00,0xE0,0x00,0x80];
        sensors.CopyTo(report,34);True(monitor.Accept(report,100));
        var motion=monitor.Snapshot(101).Motion;
        Equal((short)16384,motion.GX);Equal((short)-8192,motion.GY);Equal(short.MinValue,motion.GZ);
        Equal((short)16384,motion.AX);Equal((short)-16384,motion.AY);Equal((short)1,motion.AZ);
        Equal(default(MotionState),monitor.Snapshot(700).Motion);
    }),
    ("Rumble test writes the known report and pads only to the HID output length",()=>{
        var report=RumbleTest.Report(0x4000,64);Equal(64,report.Length);
        Equal("80000000004000004000",Convert.ToHexString(report.AsSpan(0,10)));
        True(report.AsSpan(10).IndexOfAnyExcept((byte)0)<0);
        True(TritonFeedback.TryRumble(report[0],report.AsSpan(1,9),out var motors));Equal(0x40004000u,motors);
        True(RumbleTest.Report(0,64).AsSpan(1).IndexOfAnyExcept((byte)0)<0);
        bool rejected=false;try{RumbleTest.Report(1,9);}catch(ArgumentOutOfRangeException){rejected=true;}True(rejected);
    }),
    ("Cancelling a rumble test still sends neutral through a separate stop token",()=>{
        using var cancel=new CancellationTokenSource();var sent=new List<ushort>();
        try {
            RumbleTest.RunAsync((value,token)=>{sent.Add(value);if(value!=0)cancel.Cancel();else True(!token.IsCancellationRequested);return ValueTask.CompletedTask;},cancel.Token).GetAwaiter().GetResult();
        }catch(OperationCanceledException){ }
        True(sent.Count==2);Equal(RumbleTest.Strength,sent[0]);Equal((ushort)0,sent[^1]);
    }),
    ("A failed rumble write still attempts neutral; pre-cancelled tests send nothing",()=>{
        var sent=new List<ushort>();bool failed=false;
        try {RumbleTest.RunAsync((value,_)=>{sent.Add(value);if(value!=0)throw new IOException("disconnected");return ValueTask.CompletedTask;},CancellationToken.None).GetAwaiter().GetResult();}
        catch(IOException){failed=true;}
        True(failed);Equal((ushort)0,sent[^1]);
        sent.Clear();using var cancel=new CancellationTokenSource();cancel.Cancel();
        try {RumbleTest.RunAsync((value,_)=>{sent.Add(value);return ValueTask.CompletedTask;},cancel.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){ }
        Equal(0,sent.Count);
    }),
    ("A completed rumble test is bounded and ends with an explicit neutral command",()=>{
        var sent=new List<ushort>();
        RumbleTest.RunAsync((value,_)=>{sent.Add(value);return ValueTask.CompletedTask;},CancellationToken.None).GetAwaiter().GetResult();
        True(sent.Count>=2);True(sent.Take(sent.Count-1).All(value=>value==0x4000));Equal((ushort)0,sent[^1]);
        Equal(400,RumbleTest.DurationMilliseconds);Equal(40,RumbleTest.ResendMilliseconds);
    }),
    ("UI follows the Windows display language, with English as the fallback",()=>{
        foreach(string culture in new[]{"en-US","en-GB","de-DE","fr-FR","ja-JP",""})
            Equal("en",UiLanguage.Select(System.Globalization.CultureInfo.GetCultureInfo(culture)));
        foreach(string culture in new[]{"nl-NL","nl-BE","nl"})
            Equal("nl",UiLanguage.Select(System.Globalization.CultureInfo.GetCultureInfo(culture)));
        Equal("en",UiLanguage.Select(null));
    }),
    ("Service ownership compares the complete fixed executable command",()=>{
        const string exe=@"C:\Program Files\G7 InputBridge\G7InputBridge.exe";
        True(InstallationPolicy.OwnsService($"\"{exe}\" --service",exe));
        True(InstallationPolicy.OwnsService($"\"{exe.ToUpperInvariant()}\" --service",exe));
        foreach(var foreign in new[]{"other.exe --service",$"\"{exe}\" --service --extra",$"\"{exe}.other\" --service",exe})
            True(!InstallationPolicy.OwnsService(foreign,exe));
    }),
    ("Regional number formats cannot override the display language",()=>{
        var oldFormat=System.Globalization.CultureInfo.CurrentCulture;
        var oldUi=System.Globalization.CultureInfo.CurrentUICulture;
        try {
            System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("nl-NL");
            System.Globalization.CultureInfo.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Equal("English",UiLanguage.Text("English","Nederlands"));
            System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
            System.Globalization.CultureInfo.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("nl-BE");
            Equal("Nederlands",UiLanguage.Text("English","Nederlands"));
            System.Globalization.CultureInfo.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            Equal("English",UiLanguage.Text("English","Nederlands"));
        } finally {
            System.Globalization.CultureInfo.CurrentCulture=oldFormat;
            System.Globalization.CultureInfo.CurrentUICulture=oldUi;
        }
    }),
    ("Bridge-owned reports retain the fixed SDK idle repeat and deliver each input or battery submit",()=>{
        const string json="{\"extendedReport\":{\"id\":66,\"size\":54,\"send\":\"clock\",\"idleFrameIntervalMs\":4,\"alwaysArmed\":true}}";
        using var doc=System.Text.Json.JsonDocument.Parse(TritonIdentity.UseBridgeOwnedStream(json));
        var report=doc.RootElement.GetProperty("extendedReport");Equal(4,report.GetProperty("idleFrameIntervalMs").GetInt32());
        Equal("submit",report.GetProperty("send").GetString());
        Equal(54,report.GetProperty("size").GetInt32());True(report.GetProperty("alwaysArmed").GetBoolean());
    }),
    ("The 2.0.2 command-channel profile keeps existing Steam board and unit serials",()=>{
        const string json="""
        {"extendedReport":{"size":54,"send":"clock","idleFrameIntervalMs":4},"featureStubs":{"reports":[
          {"id":"0x01","message":{"at":1,"value":"AE"},"param":{"at":3,"value":"00"},"data":"01ae14004d584139393630323030303031","patch":[{"at":4,"length":13,"encoding":"ascii","source":"instanceSerial"}]},
          {"id":"0x01","message":{"at":1,"value":"AE"},"param":{"at":3,"value":"01"},"data":"01ae140146584139393630323030303031","patch":[{"at":4,"length":13,"encoding":"ascii","source":"instanceSerial"}]},
          {"id":"0x01","message":{"at":1,"value":"83"},"data":"018319010213000002000000000a2ef9d2680457d0186a0948000000","patch":[{"source":"steamUpdater","at":19,"length":4,"key":"TRITON_FW_TS"}]}
        ]}}
        """;
        using var doc=System.Text.Json.JsonDocument.Parse(TritonIdentity.UseBridgeOwnedStream(json));
        var reports=doc.RootElement.GetProperty("featureStubs").GetProperty("reports");
        Equal("01ae14004d584139393630323030303031",reports[0].GetProperty("data").GetString());
        Equal("01ae140146584139393630323030303031",reports[1].GetProperty("data").GetString());
        True(!reports[0].TryGetProperty("patch",out var boardPatches) || boardPatches.GetArrayLength()==0);
        True(!reports[1].TryGetProperty("patch",out var unitPatches) || unitPatches.GetArrayLength()==0);
        Equal("steamUpdater",reports[2].GetProperty("patch")[0].GetProperty("source").GetString());
    }),
    ("The 2.0.2 attributes match on the command byte and keep the firmware compatibility value",()=>{
        const string json="""
        {"featureStubs":{"reports":[{"id":"0x01","message":{"at":1,"value":"83"},"data":"018319010213000002000000000a2ef9d2680457d0186a0948000000"}]}}
        """;
        using var doc=System.Text.Json.JsonDocument.Parse(TritonIdentity.WithCompatibilityVersion(json,0x6ACFF323));
        Equal("018319010213000002000000000A2EF9D2680423F3CF6A0948000000",doc.RootElement.GetProperty("featureStubs").GetProperty("reports")[0].GetProperty("data").GetString());
    }),
    ("Xbox Menu and View keep Start and Back semantics in the stock SDL Triton decoder",()=>{
        True(G7Protocol.TryGamepad(GameInputPackets.Gamepad(1,0,0,0,0,0,0),out var menu));
        True(G7Protocol.TryGamepad(GameInputPackets.Gamepad(2,0,0,0,0,0,0),out var view));
        Equal(0x40u,BinaryPrimitives.ReadUInt32LittleEndian(TritonProtocol.Encode(menu,default,0,0).AsSpan(2)));
        Equal(0x4000u,BinaryPrimitives.ReadUInt32LittleEndian(TritonProtocol.Encode(view,default,0,0).AsSpan(2)));
    }),
    ("The shipped upstream profile retains the USB layout and Steam identity after preparation",()=>{
        using var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("TritonProfile.json")!;
        using var reader=new StreamReader(stream);
        using var source=System.Text.Json.JsonDocument.Parse(reader.ReadToEnd());
        using var result=System.Text.Json.JsonDocument.Parse(TritonIdentity.UseBridgeOwnedStream(TritonIdentity.WithCompatibilityVersion(source.RootElement.GetRawText(),0x6ACFF323)));
        Equal(source.RootElement.GetProperty("descriptor").GetString(),result.RootElement.GetProperty("descriptor").GetString());
        True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(source.RootElement.GetProperty("usbConfiguration").GetRawText()),System.Text.Json.Nodes.JsonNode.Parse(result.RootElement.GetProperty("usbConfiguration").GetRawText())));
        Equal("0x28DE",result.RootElement.GetProperty("vid").GetString());Equal("0x1302",result.RootElement.GetProperty("pid").GetString());
        Equal("submit",result.RootElement.GetProperty("extendedReport").GetProperty("send").GetString());
        Equal(4,result.RootElement.GetProperty("extendedReport").GetProperty("idleFrameIntervalMs").GetInt32());
        Equal("HM6D9E1FC30E1E",VirtualControllerIdentity.UsbSerial);
    }),
    ("Virtual Steam identity updates only the compatibility timestamp and preserves other attributes",()=>{
        const string json="{\"featureStubs\":{\"reports\":[{\"id\":\"0x83\",\"data\":\"018319010213000002000000000a2ef9d2680457d0186a0948000000\"}]}}";
        string updated=TritonIdentity.WithCompatibilityVersion(json,0x6A628345);
        using var document=System.Text.Json.JsonDocument.Parse(updated);
        string data=document.RootElement.GetProperty("featureStubs").GetProperty("reports")[0].GetProperty("data").GetString()!;
        Equal("018319010213000002000000000A2EF9D268044583626A0948000000",data);
        Equal(updated,TritonIdentity.WithCompatibilityVersion(updated,1));
    }),
    ("Triton rumble keeps separate motor strengths and rejects other output formats",()=>{
        byte[] payload=[0,0,0,0x34,0x12,0,0xCD,0xAB,0];
        True(TritonFeedback.TryRumble(0x80,payload,out var motors));Equal(0xABCD1234u,motors);
        True(!TritonFeedback.TryRumble(0x81,payload,out _));True(!TritonFeedback.TryRumble(0x80,payload.AsSpan(0,8),out _));
        payload[0]=1;True(!TritonFeedback.TryRumble(0x80,payload,out _));
    }),
    ("Battery reports expose measured percentage and charging without fabricated voltages",()=>{
        var report=TritonFeedback.Battery(39,false);Equal(15,report.Length);Equal((byte)0x43,report[0]);Equal((byte)1,report[1]);Equal((byte)39,report[2]);
        True(report.Skip(3).All(b=>b==0));Equal((byte)2,TritonFeedback.Battery(40,true)[1]);Equal((byte)4,TritonFeedback.Battery(100,true)[1]);
    }),
    ("Only the selected GameSir GIP model can receive a hide rule",()=>{
        True(PhysicalHidePolicy.IsSelectedModel(@"USB\VID_3537&PID_106B&MI_00\example"));
        True(PhysicalHidePolicy.IsSelectedModel(@"hid\vid_3537&pid_106b&ig_00\example"));
        foreach(var id in new[]{@"USB\VID_054C&PID_0CE6\example",@"USB\VID_28DE&PID_1302\example",@"USB\VID_3537&PID_100A\example",@"USB\VID_3537&PID_106B9\example","USB\\VID_3537&PID_106B\\bad\n"})True(!PhysicalHidePolicy.IsSelectedModel(id));
    }),
    ("Activating HidHide cannot activate disabled rules for unrelated devices",()=>{
        const string selected=@"USB\VID_3537&PID_106B\example";
        True(PhysicalHidePolicy.CanActivate(false,false,[],selected));
        True(!PhysicalHidePolicy.CanActivate(false,false,[@"HID\VID_054C&PID_0CE6\other"],selected));
        True(PhysicalHidePolicy.CanActivate(true,false,[@"HID\VID_054C&PID_0CE6\other"],selected));
        True(!PhysicalHidePolicy.CanActivate(true,true,[],selected));
    }),
    ("Missing GIP channel and provider interface do not advise reinstalling working GameInput", () => {
        foreach(uint code in new uint[]{0x80070490,0x80004002,0x80070034})
            True(!GameInputErrors.RecoveryHint(unchecked((int)code)).Contains("install",StringComparison.OrdinalIgnoreCase));
    }),
    ("Missing selected GameInput device does not recommend reinstalling the runtime", () => {
        var hint=GameInputErrors.RecoveryHint(unchecked((int)0x838A0002));
        True(hint.Contains("Turn it on",StringComparison.Ordinal));
        True(!hint.Contains("install",StringComparison.OrdinalIgnoreCase));
    }),
    ("Actual missing or incompatible GameInput runtime gets an installation hint", () => {
        foreach(uint code in new uint[]{0x80004002,0x8007007E,0x8007007F})
            True(GameInputErrors.RecoveryHint(unchecked((int)code),runtimeOperation:true).Contains("Reinstall G7 InputBridge",StringComparison.Ordinal));
    }),
    ("Native and Win32 disconnect errors are recognized without treating a lookup miss as unplugging", () => {
        True(GameInputErrors.IsDisconnected(unchecked((int)0x838A0001)));
        True(GameInputErrors.IsDisconnected(unchecked((int)0x8007048F)));
        True(!GameInputErrors.IsDisconnected(unchecked((int)0x838A0002)));
    }),
    ("Native GIP payload normalization preserves captured telemetry and rejects wrong framing", () => {
        var source=Convert.FromHexString(G7Bridge.Tests.NexusFixtures.Buttons[1].Hex);
        var result=GameInputPackets.Normalize(0x10,source.AsSpan(4));
        True(result is not null);Equal(Convert.ToHexString(source.AsSpan(4)),Convert.ToHexString(result!.AsSpan(4)));
        True(G7Protocol.TryTelemetry(result,out var t));Equal(PadButtons.L4,t!.LowResolutionPad.Buttons);
        True(GameInputPackets.Normalize(0x10,source.AsSpan(4,59)) is null);
        True(GameInputPackets.Normalize(0x11,source.AsSpan(4)) is null);
    }),
    ("Native gamepad state retains axis extremes and button identities", () => {
        var report=GameInputPackets.Gamepad(0x2045,1,0,-1,1,0.5f,-0.5f);
        True(G7Protocol.TryGamepad(report,out var p));Equal(short.MinValue,p.LX);Equal(short.MaxValue,p.LY);
        Equal(ushort.MaxValue,p.LT);Equal(PadButtons.Menu|PadButtons.A|PadButtons.Up|PadButtons.R3,p.Buttons);
    }),
    ("Session intro matches the captured five-byte command",()=>Equal("0F000101F2",Convert.ToHexString(G7Protocol.BeginSession(1)))),
    ("Nexus capture exposes four independent extras and Share including combinations", () => {
        foreach(var sample in G7Bridge.Tests.NexusFixtures.Buttons) {
            True(G7Protocol.TryTelemetry(Convert.FromHexString(sample.Hex),out var t));
            Equal(sample.Buttons,t!.LowResolutionPad.Buttons);
        }
    }),
    ("Physical telemetry buttons replace post-remap Xbox buttons without losing fine axes", () => {
        var state=new InputState();
        state.Accept(Convert.FromHexString("20000220100000000000c5c18c1d00000000000000000000000000000000000000000000"),1000);
        state.Accept(Convert.FromHexString(G7Bridge.Tests.NexusFixtures.Buttons[1].Hex),1000);
        var p=state.Snapshot(1010,new()).Pad;
        Equal(PadButtons.L4,p.Buttons);Equal((short)-15931,p.LX);True(p.HighResolution);
    }),
    ("Nexus 36-byte GIP input retains full axes and rejects a truncated declared payload", () => {
        var p=Convert.FromHexString("20000220000000000000c5c18c1d00000000000000000000000000000000000000000000");
        True(G7Protocol.TryGamepad(p,out var pad));Equal((short)-15931,pad.LX);Equal((short)7564,pad.LY);
        True(!G7Protocol.TryGamepad(p[..18],out _));p[1]=0x80;True(!G7Protocol.TryGamepad(p,out _));
    }),
    ("Analog trigger fields cannot become learned digital buttons", () => {
        var a=Enumerable.Range(0,8).Select(_=>TelemetryFrame()).ToArray();
        var b=Enumerable.Range(0,8).Select(_=>{var p=TelemetryFrame();p[59]=255;p[60]=255;return p;}).ToArray();
        Equal(0,ButtonLearning.Candidates(a,b).Count);
        var s=new BridgeSettings();s.Bindings[PadButtons.L4]=new(60,8,true);Throws(()=>ButtonLearning.Validate(s));
    }),
    ("Observed 100A to 106B transition is accepted only on the original USB port", () => {
        var target=new UsbDeviceIdentity("7:4",0x3537,0x106B);
        Equal<UsbDeviceIdentity?>(target,G7SessionSetup.FindTransitionTarget("7:4",[target,new("7:5",0x3537,0x109C)]));
        True(G7SessionSetup.FindTransitionTarget("7:5",[target]) is null);
    }),
    ("Observed 106B identity can be enumerated and starts session heartbeats", () => {
        True(G7DeviceCatalog.IsSupported(0x3537,0x106B));True(G7DeviceCatalog.IsSessionIdentity(0x3537,0x106B));
        True(!G7DeviceCatalog.IsSessionIdentity(0x3537,0x100A));
        True(!G7DeviceCatalog.IsSupported(0x1234,0x106B));True(!G7DeviceCatalog.IsSupported(0x3537,0x1005));
    }),
    ("Ordinary controller data without gyro keeps the session open after ten seconds", () => {
        var monitor=new GyroWaitMonitor();
        Equal<MissingTelemetryNotice?>(MissingTelemetryNotice.OrdinaryInputOnly,monitor.Observe(10_001,463,0));
        True(monitor.Observe(30_000,800,0) is null);
    }),
    ("No data produces one warning rather than repeated USB disconnects", () => {
        var monitor=new GyroWaitMonitor();True(monitor.Observe(9999,0,0) is null);
        Equal<MissingTelemetryNotice?>(MissingTelemetryNotice.NoInput,monitor.Observe(10_001,0,0));
        True(monitor.Observe(60_000,0,0) is null);
    }),
    ("A received gyro stream does not trigger the missing-gyro warning", () => {
        True(new GyroWaitMonitor().Observe(60_000,100,20) is null);
    }),
    ("Documented GameSir initialization uses five chunks and four flush packets", () => {
        var p=G7SessionSetup.HandshakePackets();Equal(9,p.Length);
        string[] expected=["0008006761000000","0008000000000000","0008006D65000000","0008000000000000",
            "0008007369000000","0008000000000000","0008007261000000","0008000000000000","0008007070000000"];
        for(int i=0;i<p.Length;i++)Equal(expected[i],Convert.ToHexString(p[i]));
    }),
    ("Reenumeration selection stays on the same physical port and expected G7 identities", () => {
        UsbDeviceIdentity[] devices=[new("7:5",0x3537,0x106B),new("7:4",0x3537,0x100A),new("7:4",0x1234,0x106B)];
        True(G7SessionSetup.FindTransitionTarget("7:4",devices) is null);
        var candidate=new UsbDeviceIdentity("7:4",0x3537,0x106B);
        Equal<UsbDeviceIdentity?>(candidate,G7SessionSetup.FindTransitionTarget("7:4",[..devices,candidate]));
        True(G7SessionSetup.FindTransitionTarget("7:4",[new("7:4",0x3537,0x1005)]) is null);
        Throws(()=>G7SessionSetup.FindTransitionTarget("7:address-4",devices));
        True(G7SessionSetup.FindTransitionTarget("7:4",[candidate,new("7:4",0x3537,0x106B)]) is null);
    }),
    ("Actual captured controller frames decode sticks, triggers and Y without inventing gyro", () => {
        var stick=Convert.FromHexString("0014000000001D93B3BC00000000000000000000");
        True(G7Protocol.TryGamepad(stick,out var p));Equal((short)-27875,p.LX);Equal((short)-17229,p.LY);
        var buttons=Convert.FromHexString("00140080FF000000000000000000000000000000");
        True(G7Protocol.TryGamepad(buttons,out p));Equal(PadButtons.Y,p.Buttons);Equal(ushort.MaxValue,p.LT);
        True(!G7Protocol.TryTelemetry(stick,out _));
    }),
    ("Signal timeout releases buttons, sticks and gyro", () => {
        var state=new InputState();var p=TelemetryFrame();p[57]=8;p[5]=255;p[17]=32;
        var settings=new BridgeSettings();settings.Bindings[PadButtons.L4]=new(57,8,true);
        state.Accept(p,1000);var live=state.Snapshot(1050,settings);
        True(live.HasTelemetry);Equal(PadButtons.L4,live.Pad.Buttons);
        var stale=state.Snapshot(1500,settings);True(!stale.HasTelemetry);
        Equal(default(PadState),stale.Pad);Equal(default(MotionState),stale.Motion);
    }),
    ("Gyro stops after 40 ms of silence while buttons stay held for 150 ms", () => {
        var state=new InputState();var p=TelemetryFrame();p[57]=8;p[17]=32;
        var settings=new BridgeSettings();settings.Bindings[PadButtons.L4]=new(57,8,true);
        state.Accept(p,1000);
        True(state.Snapshot(1040,settings).Motion!=default(MotionState));
        var gap=state.Snapshot(1100,settings);
        True(gap.HasTelemetry);Equal(PadButtons.L4,gap.Pad.Buttons);Equal(default(MotionState),gap.Motion);
    }),
    ("A stalled radio link releases the repeated Windows gamepad reading", () => {
        var state=new InputState();state.Accept(TelemetryFrame(),1000);
        // Windows keeps returning its last reading (stick held) although telemetry stopped.
        for(long t=1000;t<=1400;t+=8)state.Accept(GameInputPackets.Gamepad(0,0,0,1,0,0,0),t);
        True(state.Snapshot(1400,new()).Pad.LX!=0);
        for(long t=1408;t<=1600;t+=8)state.Accept(GameInputPackets.Gamepad(0,0,0,1,0,0,0),t);
        Equal(default(PadState),state.Snapshot(1600,new()).Pad);
    }),
    ("A denied vendor channel keeps the Windows gamepad usable after telemetry stops", () => {
        var state=new InputState();state.Accept(TelemetryFrame(),1000);state.ExpectTelemetry=false;
        state.Accept(GameInputPackets.Gamepad(0,0,0,1,0,0,0),1600);
        True(state.Snapshot(1600,new()).Pad.LX!=0);
        state.Reset();True(state.ExpectTelemetry);
    }),
    ("Repeated virtual output failures release hiding even though sessions received telemetry", () => {
        var gate=new ConnectionGate();
        for(int i=1;i<=2;i++){Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Wait,gate.OutputFailed());Equal(GateAction.Wait,gate.SessionEnded(true));}
        Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Release,gate.OutputFailed());
        Equal(GateAction.Wait,gate.SessionEnded(true));True(gate.Released);True(!gate.HoldHiding);
        Equal(GateAction.Wait,gate.Next(true));
        Equal(GateAction.Wait,gate.Next(false));Equal(GateAction.Start,gate.Next(true));Equal(GateAction.Wait,gate.OutputFailed());
        gate.OutputStarted();Equal(GateAction.Wait,gate.OutputFailed());Equal(GateAction.Wait,gate.OutputFailed());
    }),
    ("Disconnect reset cannot replay old controls after reconnect", () => {
        var state=new InputState();state.Accept(TelemetryFrame(),1000);state.Reset();
        True(!state.Snapshot(1001,new()).HasTelemetry);
    }),
    ("Gyro orientation integrates time and rejects a stale interval", () => {
        var o=new GyroOrientation();var m=new MotionState(0,0,1475,0,0,16384);
        o.Update(m,0);for(int i=1;i<=100;i++)o.Update(m,i*10);
        True(Math.Abs(o.Value.Z-0.7071)<0.005);True(Math.Abs(o.Value.W-0.7071)<0.005);
        var q=o.Value;o.Update(m,3000);Equal(q,o.Value);
    }),
    ("Heartbeat contains only the documented session command", () => {
        var p = G7Protocol.Heartbeat(255);
        Equal("0F00FF02F200", Convert.ToHexString(p));
    }),
    ("Reject truncated and unrelated telemetry", () => {
        True(!G7Protocol.TryTelemetry(new byte[28], out _));
        var p = TelemetryFrame(); p[4] = 5;
        True(!G7Protocol.TryTelemetry(p, out _));
    }),
    ("Decode signed motion without inventing battery or stick precision", () => {
        var p = TelemetryFrame(); p[17]=0x00; p[18]=0x80;
        p[19]=0xFF; p[20]=0x7F; p[23]=0x00; p[24]=0x20;
        p[33]=255; p[5]=0; p[6]=255;
        True(G7Protocol.TryTelemetry(p, out var t));
        Equal((short)-32768,t!.GX); Equal((short)32767,t.GY); Equal((short)8192,t.AX);
        True(t.Battery is null); True(!t.LowResolutionPad.HighResolution);
        Equal((short)-32768,t.LowResolutionPad.LX); Equal((short)-32767,t.LowResolutionPad.LY);
    }),
    ("Xbox 360 raw report keeps full stick values and button identity", () => {
        byte[] p = new byte[20]; p[1]=20; p[2]=0x81; p[3]=0x11;
        p[4]=255; p[6]=0x39; p[7]=0x30; p[8]=0; p[9]=0x80;
        True(G7Protocol.TryGamepad(p,out var v));
        Equal((short)12345,v.LX); Equal(short.MinValue,v.LY); Equal(ushort.MaxValue,v.LT);
        Equal(PadButtons.Up|PadButtons.R3|PadButtons.LB|PadButtons.A,v.Buttons);
        True(v.HighResolution);
        p[1]=19; True(!G7Protocol.TryGamepad(p,out _));
    }),
    ("Do not mistake telemetry or partial Xbox packets for ordinary input", () => {
        True(!G7Protocol.TryGamepad(TelemetryFrame(),out _));
        True(!G7Protocol.TryGamepad(new byte[]{0x20,0,1,14,0x10},out _));
    }),
    ("Triton frame preserves extremes, four grips and motion offsets", () => {
        var p = TritonProtocol.Encode(new(short.MinValue,12345,short.MaxValue,-7,65535,0,
            PadButtons.L4|PadButtons.R4|PadButtons.L5|PadButtons.R5,true),new(-100,200,-300,0,0,8192),7,0x12345678);
        Equal(54,p.Length); Equal((byte)0x42,p[0]); Equal((byte)7,p[1]);
        Equal(0x00060180u,BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)));
        Equal((short)32767,BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(6)));
        Equal(short.MinValue,BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(10)));
        Equal((short)12345,BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(12)));
        Equal(0x12345678u,BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(30)));
        Equal((short)-100,BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(40)));
        Equal((short)8192,BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(38)));
    }),
    ("Learning ignores moving gyro bytes and requires stable button changes", () => {
        var a = Enumerable.Range(0,10).Select(_=>TelemetryFrame()).ToArray();
        var b = Enumerable.Range(0,10).Select(i=>{var p=TelemetryFrame();p[57]=0x08;p[17]=(byte)i;return p;}).ToArray();
        var c = ButtonLearning.Candidates(a,b);
        Equal(1,c.Count); Equal(new BitBinding(57,8,true),c[0]);
        b[3][57]=0; Equal(0,ButtonLearning.Candidates(a,b).Count);
    }),
    ("Ambiguous learning stays ambiguous and short captures cannot map", () => {
        var a=Enumerable.Range(0,8).Select(_=>TelemetryFrame()).ToArray();
        var b=Enumerable.Range(0,8).Select(_=>{var p=TelemetryFrame();p[57]=0x18;return p;}).ToArray();
        Equal(2,ButtonLearning.Candidates(a,b).Count);
        Equal(0,ButtonLearning.Candidates(a[..2],b[..2]).Count);
    }),
    ("Bindings reject duplicate bits, sensor offsets and zero sensitivity", () => {
        var s=new BridgeSettings(); s.Bindings[PadButtons.L4]=new(57,8,true);
        ButtonLearning.Validate(s);
        s.Bindings[PadButtons.R4]=new(57,8,false); Throws(()=>ButtonLearning.Validate(s));
        s.Bindings.Clear(); s.Bindings[PadButtons.L4]=new(17,1,true); Throws(()=>ButtonLearning.Validate(s));
        s.Bindings.Clear(); s.GyroCountsPerDps=0; Throws(()=>ButtonLearning.Validate(s));
    }),
    ("Mapped buttons are released by a neutral raw report", () => {
        var p=TelemetryFrame(); p[57]=8;
        var bindings=new Dictionary<PadButtons,BitBinding>{{PadButtons.L4,new(57,8,true)}};
        Equal(PadButtons.L4,ButtonLearning.Apply(p,bindings)); p[57]=0;
        Equal(PadButtons.None,ButtonLearning.Apply(p,bindings));
    }),
    ("Holding View + Menu for 2 s toggles once and must be released before the next toggle", () => {
        var combo=new HoldCombo(PadButtons.View|PadButtons.Menu,2000);
        var both=PadButtons.View|PadButtons.Menu;
        True(!combo.Observe(both,0));True(!combo.Observe(both,1999));True(combo.Observe(both,2000));
        True(!combo.Observe(both,6000));                      // a long hold fires only once
        True(!combo.Observe(PadButtons.View,6100));             // one button alone resets it
        True(!combo.Observe(both,6200));True(combo.Observe(both|PadButtons.A,8200));
    }),
    ("Vibration commands map to 0-100 % and scale both motors", () => {
        Equal(140,ServiceCommands.RumbleCommand(0));Equal(150,ServiceCommands.RumbleCommand(100));Equal(145,ServiceCommands.RumbleCommand(50));
        Equal<int?>(50,ServiceCommands.RumblePercent(145));Equal<int?>(null,ServiceCommands.RumblePercent(ServiceCommands.Pause));Equal<int?>(null,ServiceCommands.RumblePercent(151));
        Equal(0x7FFF4000u,ServiceCommands.ScaleRumble(0xFFFF8000u,50));
        Equal(0u,ServiceCommands.ScaleRumble(0xFFFFFFFFu,0));Equal(0xFFFFFFFFu,ServiceCommands.ScaleRumble(0xFFFFFFFFu,100));
    }),
    ("A paused bridge shows its own tray state", () => {
        var paused=TrayView.From(true,true,false,"",80,false,paused:true);
        Equal(TrayKind.Paused,paused.Kind);Equal("G7 InputBridge — paused",paused.Tooltip);
        Equal(TrayKind.Off,TrayView.From(false,false,false,"",null,false,paused:true).Kind);
    }),
    ("Polish follows the Windows display language and falls back to English", () => {
        try {
            UiLanguage.Initialize(CultureInfo.GetCultureInfo("pl-PL"));
            Equal("Włącz",UiLanguage.Text("Turn on","Aanzetten"));
            Equal("Untranslated text",UiLanguage.Text("Untranslated text","Niet vertaald"));
            UiLanguage.Initialize(CultureInfo.GetCultureInfo("nl-BE"));
            Equal("Aanzetten",UiLanguage.Text("Turn on","Aanzetten"));
        } finally { UiLanguage.Initialize(CultureInfo.InvariantCulture); }
    }),
    ("Every interface text in the sources has a Polish translation", () => {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null && !Directory.Exists(Path.Combine(root.FullName,"src","G7Bridge.Core")))root=root.Parent;
        True(root is not null);
        var call=new System.Text.RegularExpressions.Regex(@"(?:\bL|UiLanguage)\.Text\(""((?:[^""\\]|\\.)*)""");
        var used=Directory.EnumerateFiles(Path.Combine(root!.FullName,"src"),"*.cs",SearchOption.AllDirectories)
            .SelectMany(f=>call.Matches(File.ReadAllText(f)).Select(m=>System.Text.RegularExpressions.Regex.Unescape(m.Groups[1].Value)))
            .ToHashSet(StringComparer.Ordinal);
        var missing=used.Where(english=>!PolishText.Strings.ContainsKey(english)).ToArray();
        if(missing.Length!=0)throw new Exception("Missing Polish text: "+string.Join(" | ",missing));
        var unused=PolishText.Strings.Keys.Where(english=>!used.Contains(english)).ToArray();
        if(unused.Length!=0)throw new Exception("Unused Polish text: "+string.Join(" | ",unused));
    }),
    ("Release tags compare as versions and pre-releases are never offered", () => {
        Equal(new Version(1,2,3),UpdateCheck.ParseTag("v1.2.3"));Equal(new Version(1,2,0),UpdateCheck.ParseTag("1.2"));
        True(UpdateCheck.ParseTag("v1.3.0-rc.2") is null);True(UpdateCheck.ParseTag("latest") is null);True(UpdateCheck.ParseTag("") is null);
        True(UpdateCheck.IsNewer(new(1,0,0),new(1,0,1)));True(!UpdateCheck.IsNewer(new(1,0,0,0),new(1,0,0)));True(!UpdateCheck.IsNewer(new(1,2,0),new(1,1,9)));
    }),
    ("A GitHub release yields its x64 installer and checksum file over HTTPS only", () => {
        const string json="""
        {"tag_name":"v1.1.0","html_url":"https://github.com/Rayekkk/G7InputBridge/releases/tag/v1.1.0","draft":false,"prerelease":false,"body":"Notes",
         "assets":[{"name":"G7InputBridge-1.1.0-Setup-x64.exe","browser_download_url":"https://github.com/Rayekkk/G7InputBridge/releases/download/v1.1.0/G7InputBridge-1.1.0-Setup-x64.exe"},
                   {"name":"SHA256SUMS.txt","browser_download_url":"https://github.com/Rayekkk/G7InputBridge/releases/download/v1.1.0/SHA256SUMS.txt"},
                   {"name":"Other.zip","browser_download_url":"https://github.com/x/y"}]}
        """;
        var release=UpdateCheck.Parse(json)!;
        Equal(new Version(1,1,0),release.Version);Equal("G7InputBridge-1.1.0-Setup-x64.exe",release.InstallerName);True(release.ChecksumsUrl is not null);
        True(UpdateCheck.Parse(json.Replace("\"draft\":false","\"draft\":true")) is null);
        True(UpdateCheck.Parse(json.Replace("\"prerelease\":false","\"prerelease\":true")) is null);
        True(UpdateCheck.Parse(json.Replace("https://github.com/Rayekkk/G7InputBridge/releases/download/v1.1.0/G7InputBridge","http://example.com/G7InputBridge")) is null);
        True(UpdateCheck.Parse("""{"tag_name":"v1.1.0","html_url":"https://github.com/a","assets":[]}""") is null);
        // Only this repository's releases, and only the installer that carries the tag's version.
        True(UpdateCheck.Parse(json.Replace("Rayekkk/G7InputBridge/releases/download","someone/G7InputBridge/releases/download")) is null);
        True(UpdateCheck.Parse(json.Replace("Rayekkk/G7InputBridge/releases/tag","Rayekkk/G7Bridge/releases/tag")) is null);
        True(UpdateCheck.Parse(json.Replace("\"name\":\"G7InputBridge-1.1.0-Setup-x64.exe\"","\"name\":\"G7InputBridge-1.0.9-Setup-x64.exe\"")) is null);
        True(UpdateCheck.Parse(json.Replace("\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"https://github.com/Rayekkk/","\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"https://github.com/evil/"))!.ChecksumsUrl is null);
        Equal("https://api.github.com/repos/Rayekkk/G7InputBridge/releases/latest",UpdateCheck.LatestReleaseApi.AbsoluteUri);
    }),
    ("The checksum file is matched to the installer by exact name", () => {
        string hash=new string('a',64),sums=hash+"  G7InputBridge-1.1.0-Setup-x64.exe\r\n"+new string('b',64)+"  Other.exe\n";
        Equal(hash,UpdateCheck.ExpectedHash(sums,"G7InputBridge-1.1.0-Setup-x64.exe"));
        True(UpdateCheck.ExpectedHash(sums,"G7InputBridge-1.0.0-Setup-x64.exe") is null);
        True(UpdateCheck.ExpectedHash("xyz  G7InputBridge-1.1.0-Setup-x64.exe","G7InputBridge-1.1.0-Setup-x64.exe") is null);
    }),
    ("Controller setting payloads follow the documented vendor layout", () => {
        True(PadProtocol.Query(0x09).SequenceEqual(new byte[]{0x09}));
        True(PadProtocol.Read(0x20,0x1F6,4).SequenceEqual(new byte[]{4,0x20,1,0xF6,4}));
        var write=PadProtocol.Write(2,0x30,1);
        Equal(60,write.Length);True(write.Take(6).SequenceEqual(new byte[]{3,2,0,0x30,1,1}));True(write.Skip(6).All(b=>b==0));
        Equal(0x1F9,(int)PadProtocol.Targets(PadSetting.DockLight,1)[0].Address);
        Equal(2,PadProtocol.Targets(PadSetting.Vibration,3).Length);Equal((byte)3,PadProtocol.Targets(PadSetting.Vibration,3)[1].Bank);
        True(PadProtocol.IsAllowed(PadSetting.ReportRate,1));True(!PadProtocol.IsAllowed(PadSetting.ReportRate,2));
        True(!PadProtocol.IsAllowed(PadSetting.Vibration,30));True(!PadProtocol.IsAllowed(PadSetting.Sleep,0));True(!PadProtocol.IsAllowed(PadSetting.DockAuto,2));
    }),
    ("Controller answers match their request; telemetry and stale answers are ignored", () => {
        var firmware=PadAnswer(0x0A,"02440152\0"u8.ToArray().SelectMany(b=>new byte[]{b,0}).ToArray());
        Equal("2.4.4",PadProtocol.Firmware(PadProtocol.Answer(firmware,PadProtocol.Query(0x09))!));
        True(PadProtocol.Answer(firmware,PadProtocol.Query(0x0B)) is null);
        var read=PadAnswer(0x05,[0x20,1,0xF6,4,1,10,1,50]);
        True(PadProtocol.Answer(read,PadProtocol.Read(0x20,0x1F6,4))!.SequenceEqual(new byte[]{1,10,1,50}));
        True(PadProtocol.Answer(read,PadProtocol.Read(1,0x1F6,4)) is null);
        True(PadProtocol.Answer(TelemetryFrame().AsSpan(4,60),PadProtocol.Query(0x09)) is null);
        Equal("",PadProtocol.Firmware("ab\0"u8.ToArray()));
    }),
    ("Reading controller settings sends one command per tick and fills every value", () => {
        var pad=new PadConfigurator();pad.Refresh();long now=0;
        True(pad.Tick(now)!.SequenceEqual(new byte[]{0x09}));True(pad.Tick(now+=250) is null);
        pad.Accept(PadAnswer(0x0A,"0244"u8.ToArray().SelectMany(b=>new byte[]{b,0}).ToArray()));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{0x0B}));pad.Accept(PadAnswer(0x0C,[2]));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{4,2,0,0x20,0x11}));
        var block=new byte[]{2,0,0x20,0x11}.Concat(new byte[17]).ToArray();block[4]=75;block[5]=75;block[4+16]=1;pad.Accept(PadAnswer(0x05,block));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{4,0x20,1,0xF6,4}));pad.Accept(PadAnswer(0x05,[0x20,1,0xF6,4,1,10,1,100]));
        True(!pad.Info.ButtonsChecked);
        var banks=new List<byte>();
        for(var command=pad.Tick(now+=250);command is not null;command=pad.Tick(now+=250)) {
            Equal((byte)4,command[0]);banks.Add(command[1]);
            pad.Accept(PadAnswer(0x05,command.Skip(1).Concat(new byte[command[4]]).ToArray()));
        }
        True(banks.SequenceEqual(new byte[]{2,2,2,2,5,5,5,5,2,2,2}));
        var info=pad.Info;True(info.ButtonsChecked);Equal(ButtonRace.Standard,info.FastButtons);Equal(PadAccess.Ready,info.Access);Equal("2.4.4",info.Firmware);Equal(2,info.Profile);
        Equal(1,info.ReportRate);Equal(75,info.VibrationLeft);Equal(75,info.VibrationRight);Equal(1,info.DockAuto);Equal(10,info.SleepMinutes);Equal(100,info.DockLight);
    }),
    ("A profile setting is written to the active profile and confirmed by read-back", () => {
        var pad=new PadConfigurator();long now=0;
        True(pad.Set(PadSetting.Vibration,50));True(!pad.Set(PadSetting.DockLight,0));
        True(pad.Tick(now)!.SequenceEqual(new byte[]{0x0B}));pad.Accept(PadAnswer(0x0C,[3]));
        var left=pad.Tick(now+=250)!;True(left.Take(6).SequenceEqual(new byte[]{3,3,0,0x20,1,50}));
        var right=pad.Tick(now+=250)!;True(right.Take(6).SequenceEqual(new byte[]{3,3,0,0x21,1,50}));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{4,3,0,0x20,0x11}));
        var block=new byte[]{3,0,0x20,0x11}.Concat(new byte[17]).ToArray();block[4]=50;block[5]=50;
        pad.Accept(PadAnswer(0x05,block));True(pad.Tick(now+=250) is null);
        Equal(PadAccess.Ready,pad.Info.Access);Equal(50,pad.Info.VibrationRight);
        True(pad.Set(PadSetting.DockLight,25));True(pad.Tick(now+=250)!.Take(6).SequenceEqual(new byte[]{3,0x20,1,0xF8,1,1}));
        True(pad.Tick(now+=250)!.Take(6).SequenceEqual(new byte[]{3,0x20,1,0xF9,1,25}));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{4,0x20,1,0xF6,4}));pad.Accept(PadAnswer(0x05,[0x20,1,0xF6,4,1,10,1,25]));
        True(pad.Tick(now+=250) is null);Equal(PadAccess.Ready,pad.Info.Access);Equal(25,pad.Info.DockLight);
        Equal(100,PadProtocol.WithDockBlock(new(),[1,10,0,25]).DockLight);
        True(pad.Set(PadSetting.Sleep,20));True(pad.Tick(now+=250)!.Take(6).SequenceEqual(new byte[]{3,0x20,1,0xF7,1,20}));
        True(pad.Tick(now+=250)!.SequenceEqual(new byte[]{4,0x20,1,0xF6,4}));pad.Accept(PadAnswer(0x05,[0x20,1,0xF6,4,1,10,1,100]));
        Equal(PadAccess.Failed,pad.Info.Access);True(pad.Tick(now+=250) is null);
        Throws(()=>pad.Set(PadSetting.DockLight,60));
    }),
    ("A controller that stops answering ends the operation without further commands", () => {
        var pad=new PadConfigurator();pad.Refresh();
        True(pad.Tick(0) is not null);True(pad.Tick(PadConfigurator.AnswerTimeoutMilliseconds+1) is null);
        Equal(PadAccess.Failed,pad.Info.Access);True(!pad.Busy);True(pad.Tick(10_000) is null);
        pad.Refresh();True(pad.Tick(10_000)!.SequenceEqual(new byte[]{0x09}));
        pad.Accept(PadAnswer(0x0A,[]));True(pad.Tick(10_250)!.SequenceEqual(new byte[]{0x0B}));
        pad.Accept(PadAnswer(0x0C,[9]));Equal(PadAccess.Failed,pad.Info.Access);True(pad.Tick(10_500) is null);
    }),
    ("Button tables mark a remapped slot and the button it produces; native records stay fast", () => {
        var table=new byte[PadButtonTables.Length];
        void Slot(int n,byte code){table[n*7]=1;table[n*7+1]=code;}
        Slot(8,0x09);Slot(9,0x0A);   // A and B explicitly native
        Equal((PadButtons)0,PadButtonTables.Remapped(table));
        Slot(16,0x09);               // L4 produces A
        Equal(PadButtons.A,PadButtonTables.Remapped(table));
        Slot(10,0x5C);               // X sends the keyboard key A
        Equal(PadButtons.A|PadButtons.X,PadButtonTables.Remapped(table));
        table[PadButtonTables.LtKeycode-PadButtonTables.First]=0x0C;   // LT produces Y
        True(PadButtonTables.Remapped(table).HasFlag(PadButtons.Y));
        var clean=new byte[PadButtonTables.Length];
        Equal(ButtonRace.Standard,PadButtonTables.Fast(clean,clean,false,1,2));
        Equal(ButtonRace.Standard&~(PadButtons.Up|PadButtons.Down|PadButtons.Left|PadButtons.Right),PadButtonTables.Fast(clean,clean,true,1,2));
        Equal((PadButtons)0,PadButtonTables.Fast(clean,clean,false,3,2));
        Equal(ButtonRace.Standard&~(PadButtons.A|PadButtons.X|PadButtons.Y),PadButtonTables.Fast(clean,table,false,1,2));
    }),
    ("Allowed standard buttons come from Windows; a lasting disagreement hands one back to telemetry", () => {
        var input=new InputState();var settings=new BridgeSettings();
        byte[] Windows(ushort buttons){var p=new byte[64];p[0]=0x20;p[3]=14;BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(4),buttons);return p;}
        byte[] Physical(byte face){var p=TelemetryFrame();p[55]=face;return p;}
        input.Accept(Physical(15),0);input.Accept(Windows(16),2);   // Windows already shows A (bit 16)
        True(!input.Snapshot(3,settings).Pad.Buttons.HasFlag(PadButtons.A));   // not allowed yet
        input.FastAllowed=ButtonRace.Standard;
        True(input.Snapshot(3,settings).Pad.Buttons.HasFlag(PadButtons.A));
        input.Accept(Physical(15|0x20),16);True(input.Snapshot(16,settings).Pad.Buttons.HasFlag(PadButtons.A));
        input.Accept(Windows(0),40);input.Accept(Windows(16),44);input.Accept(Windows(0),48);   // a quick tap telemetry never saw
        input.Accept(Physical(15),64);Equal((PadButtons)0,input.Demoted);
        input.Accept(Windows(16),70);                                // A from a remapped paddle
        input.Accept(Physical(15),80);input.Accept(Physical(15),112);Equal((PadButtons)0,input.Demoted);
        input.Accept(Physical(15),128);Equal(PadButtons.A,input.Demoted);
        True(!input.Snapshot(130,settings).Pad.Buttons.HasFlag(PadButtons.A));
        input.Reset();Equal((PadButtons)0,input.Demoted|input.FastAllowed);
    }),
    ("Button timing pairs the same state from both sources and measures which came first", () => {
        var race=new ButtonRace();
        race.Gip(PadButtons.A,100);race.Telemetry(PadButtons.A|PadButtons.L4,112);
        race.Telemetry(PadButtons.None,200);race.Gip(PadButtons.None,204);
        race.Gip(PadButtons.Guide,300);
        True(race.Leads.SequenceEqual(new long[]{12,-4}));True(race.Summary().StartsWith("2 changes"));
        race.Reset();Equal("no changes",race.Summary());
    }),
    ("A gyro turn between two still periods is integrated once, with the rest bias removed", () => {
        var meter=new GyroTurnMeter();True(meter.Sample(0,0,500,0,8192,0,0) is null);
        meter.Armed=true;long t=0;string? report=null;
        for(int i=0;i<60;i++)report??=meter.Sample(-16,0,-12,0,8192,0,t+=16);   // still, bias -16/0/-12
        for(int i=0;i<250;i++)report??=meter.Sample(-16,0,(short)(1600-12),0,8192,0,t+=16);   // 100 dps at 16 counts for 4 s
        for(int i=0;i<80;i++)report??=meter.Sample(-16,0,-12,0,8192,0,t+=16);
        True(report is not null && report.Contains("Z 64")&&report.Contains("X 0"));
        report=null;for(int i=0;i<200;i++)report??=meter.Sample(-16,0,-12,0,8192,0,t+=16);True(report is null);
        // Tipping 90 degrees about Z moves gravity from Y to X; the gyro axis and scale are compared with it.
        for(int i=0;i<63;i++)report??=meter.Sample(-16,0,(short)(1286-12),0,8192,0,t+=16);
        for(int i=0;i<80;i++)report??=meter.Sample(-16,0,-12,8192,0,0,t+=16);
        True(report is not null && report.Contains("Gravity turned 90.0 degrees about (0.000, 0.000, 1.000)") && report.Contains("0.0 degrees apart"));
    }),
    ("Motion diagnostics count late telemetry and sudden steps during slow turns", () => {
        var d=new MotionDiagnostics();long t=0;
        foreach(var (yaw,gap) in new (short,int)[]{(10,0),(20,16),(30,16),(250,30),(260,50),(5000,16)})d.Sample(yaw,t+=gap);
        var text=d.Summary();
        True(text.Contains("gaps over 24 ms 2, over 40 ms 1")&&text.Contains("longest 50 ms")&&text.Contains("largest step 220 counts, 1 steps"));
    }),
    ("Gyro reconstruction ramps to each sample over one period, then lags, and keeps the total turn", () => {
        var linear=new GyroReconstruction();
        linear.Sample(new MotionState(0,0,0,0,0,0),0,0);linear.Sample(new MotionState(1000,0,0,0,0,0),16,0);
        Equal((short)0,linear.Value(16,0).GX);Equal((short)500,linear.Value(24,0).GX);Equal((short)1000,linear.Value(32,0).GX);Equal((short)1000,linear.Value(60,0).GX);
        var step=new GyroReconstruction();const double tau=4;
        step.Sample(new MotionState(0,0,0,0,0,0),0,tau);step.Sample(new MotionState(1000,0,0,0,0,0),16,tau);
        True(step.Value(24,tau).GX is > 250 and < 400);                    // behind the ramp, never ahead of it
        True(step.Value(16+16+12,tau).GX>=950);                            // 95 % by about D + 3 tau
        // A constant turn starting and ending at rest keeps its total rotation.
        var turn=new GyroReconstruction();double sum=0,input=0;
        for(int t=0;t<3000;t+=2){
            if(t%16==0){short v=(short)(t is >= 160 and < 1760?500:0);turn.Sample(new MotionState(v,0,0,0,0,0),t,tau);}
            sum+=turn.Value(t,tau).GX*0.002;input+=(t is >= 160 and < 1760?500:0)*0.002;
        }
        True(Math.Abs(sum-input)<=input*0.001+1);
        // A new sample mid-ramp continues from the current value instead of jumping.
        var mid=new GyroReconstruction();mid.Sample(new MotionState(0,0,0,0,0,0),0,0);mid.Sample(new MotionState(1000,0,0,0,0,0),16,0);
        mid.Sample(new MotionState(0,0,0,0,0,0),24,0);Equal((short)500,mid.Value(24,0).GX);
    }),
    ("A faster sample stream gets a shorter ramp, so a cabled controller is not slowed down", () => {
        var input=new InputState();var settings=new BridgeSettings{GyroReconstructionMilliseconds=0};
        byte[] Frame(short gy){var f=TelemetryFrame();BinaryPrimitives.WriteInt16LittleEndian(f.AsSpan(19),gy);return f;}
        long t=0;for(int i=0;i<40;i++){input.Accept(Frame(0),t);input.Snapshot(t,settings);t+=4;}   // 250 Hz, at rest
        input.Accept(Frame(1000),t);input.Snapshot(t,settings);
        True(input.Snapshot(t+4,settings).Motion.GZ>900);    // a 4 ms ramp has reached the sample; a 16 ms one would be at 25 %
        var rest=new GyroRestCalibration();rest.Start();(double[] Bias,CalibrationIssue Issue)? result=null;t=0;
        for(int i=0;i<1000 && result is null;i++)result=rest.Sample(0,0,0,0,8192,0,t+=4,8192);
        True(result is not null && t>=2000);                 // still 2 s, not 125 samples
    }),
    ("During a short telemetry gap the gyro is zero but gravity stays", () => {
        var input=new InputState();var settings=new BridgeSettings();var frame=TelemetryFrame();
        BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(19),400);BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(25),8192);
        input.Accept(frame,0);True(input.Snapshot(10,settings).Motion.GZ!=0);
        var gap=input.Snapshot(80,settings).Motion;
        Equal((short)0,gap.GX);Equal((short)0,gap.GY);Equal((short)0,gap.GZ);Equal((short)16384,gap.AZ);
    }),
    ("Rest calibration averages two still seconds and starts again after movement", () => {
        var rest=new GyroRestCalibration();rest.Start();(double[] Bias,CalibrationIssue Issue)? result=null;long t=0;
        for(int i=0;i<60;i++)result??=rest.Sample(3,-2,1,0,8192,0,t+=16,8192);
        result??=rest.Sample(300,0,0,0,8192,0,t+=16,8192);                // a bump: the window restarts
        True(result is null);
        for(int i=0;i<125;i++){True(rest.Sample(3,-2,1,0,8192,0,t+=16,8192) is null);}
        result=rest.Sample(3,-2,1,0,8192,0,t+=16,8192);
        True(result is {Issue:CalibrationIssue.None});True(result!.Value.Bias.SequenceEqual(new double[]{3,-2,1}));True(!rest.Active);
        var tilted=new GyroRestCalibration();tilted.Start();result=null;t=0;
        for(int i=0;i<1000 && result is null;i++)result=tilted.Sample(0,0,0,0,6000,0,t+=16,8192);   // 0.73 g: not flat
        True(result is {Issue:CalibrationIssue.Timeout});
        var drifting=new GyroRestCalibration();drifting.Start();result=null;t=0;
        for(int i=0;i<200 && result is null;i++)result=drifting.Sample(90,0,0,0,8192,0,t+=16,8192);
        True(result is {Issue:CalibrationIssue.BiasTooLarge});
    }),
    ("Three flat 360 degree turns propose the median scale and tilt; bad turns are refused", () => {
        var scale=new GyroScaleCalibration();
        True(scale.Add([16,-5060,-723]) is null);True(scale.Add([17,-5075,-725]) is null);
        var proposal=scale.Add([11,-5130,-729]);
        True(proposal is {Issue:CalibrationIssue.None});
        True(Math.Abs(proposal!.Value.Scale-Math.Sqrt(5075.0*5075+725*725+17*17)/360)<0.001);True(Math.Abs(proposal.Value.Tilt-8.13)<0.05);
        True(scale.Add([3000,-500,100]) is {Issue:CalibrationIssue.NotFlat});Equal(0,scale.Count);
        scale.Add([0,-5068,-724]);scale.Add([0,-4500,-640]);True(scale.Add([0,-5068,-724]) is {Issue:CalibrationIssue.Inconsistent});
        scale.Add([0,-2534,-362]);scale.Add([0,-2534,-362]);True(scale.Add([0,-2534,-362]) is {Issue:CalibrationIssue.OutOfRange});   // a half turn
    }),
    ("Re-arming the turn meter drops a turn that was cut short", () => {
        var meter=new GyroTurnMeter{Armed=true};long t=0;
        for(int i=0;i<60;i++)meter.Sample(0,0,0,0,8192,0,t+=16);
        for(int i=0;i<40;i++)meter.Sample(0,-1440,0,0,8192,0,t+=16);      // half a turn, then cancelled
        meter.Armed=false;meter.Armed=true;string? report=null;
        for(int i=0;i<200;i++)report??=meter.Sample(0,0,0,0,8192,0,t+=16);
        True(report is null && meter.FlatTurn is null);
    }),
    ("The turn meter keeps the integral of flat turns for the calibration", () => {
        var meter=new GyroTurnMeter{Armed=true};long t=0;
        for(int i=0;i<60;i++)meter.Sample(0,0,0,0,8192,0,t+=16);
        for(int i=0;i<100;i++)meter.Sample(0,-1440,-200,0,8192,0,t+=16);
        for(int i=0;i<80;i++)meter.Sample(0,0,0,0,8192,0,t+=16);
        True(meter.FlatTurn is {Length:3} turn && turn[1] < -2000 && turn[2] < 0);
    }),
    ("Gyro reconstruction and calibration service codes map correctly and never overlap", () => {
        foreach(int ms in ServiceCommands.GyroReconstructionSteps)Equal(ms,ServiceCommands.GyroReconstructionMs(ServiceCommands.GyroReconstructionCommand(ms)));
        Equal(12,ServiceCommands.SnapReconstruction(16));Equal(4,ServiceCommands.SnapReconstruction((int)new BridgeSettings().GyroReconstructionMilliseconds));
        True(ServiceCommands.GyroReconstructionSteps.Contains((int)new BridgeSettings().GyroReconstructionMilliseconds));
        var codes=Enumerable.Range(0,ServiceCommands.GyroReconstructionSteps.Length).Select(i=>ServiceCommands.GyroReconstructionBase+i)
            .Concat(Enumerable.Range(ServiceCommands.GyroRestCalibrate,5)).ToArray();
        Equal(codes.Length,codes.Distinct().Count());
        True(codes.All(c=>c<=255 && PadCommands.Parse(c) is null && c!=PadCommands.Refresh && c!=ServiceCommands.GyroMeterOn && c!=ServiceCommands.GyroMeterOff && ServiceCommands.RumblePercent(c) is null));
        True(Enumerable.Range(ServiceCommands.GyroRestCalibrate,5).All(ServiceCommands.IsCalibration) && !ServiceCommands.IsCalibration(ServiceCommands.GyroMeterOff));
    }),
    ("Controller setting service codes are unique user codes that do not overlap other commands", () => {
        var codes=PadCommands.Codes.ToArray();
        Equal(codes.Length,codes.Distinct().Count());
        True(codes.All(c=>c is >=128 and <=255 && c!=ServiceCommands.Pause && c!=ServiceCommands.Resume && c!=ServiceCommands.GyroMeterOn && c!=ServiceCommands.GyroMeterOff && ServiceCommands.RumblePercent(c) is null));
        foreach(var setting in Enum.GetValues<PadSetting>())
            foreach(int value in Enumerable.Range(0,101).Where(v=>PadProtocol.IsAllowed(setting,v)))
                Equal((setting,value),PadCommands.Parse(PadCommands.Code(setting,value))!.Value);
        True(PadCommands.Parse(PadCommands.Refresh) is null);True(PadCommands.Parse(140) is null);
    }),
    ("Gyro conversion removes bias, uses physical scales and clamps", () => {
        var s=new BridgeSettings { GyroCountsPerDps=16, GyroBias=[16,0,0], GyroAlignXDegrees=0 };
        Throws(()=>ButtonLearning.Validate(new BridgeSettings{GyroReconstructionMilliseconds=-1}));
        // Flat on a table: gravity on G7 Y, a turn on G7 Y; Triton wants both on Z and roll negated on Y.
        var t=new Telemetry(32,48,16,0,8192,0,50,false,default,TelemetryFrame());
        var m=MotionConversion.Convert(t,s);
        Equal((short)16,m.GX); Equal((short)49,m.GZ); Equal((short)-16,m.GY);
        Equal((short)16384,m.AZ); Equal((short)0,m.AY);
        s.GyroCountsPerDps=0.001;
        Equal(short.MaxValue,MotionConversion.Convert(t,s).GX);
        // The measured flat turn (Y -5068, Z -724 per second) becomes pure yaw with the 8.1 degree alignment.
        var turn=MotionConversion.Convert(new Telemetry(0,-5068,-724,0,8192,0,50,false,default,TelemetryFrame()),new BridgeSettings());
        True(Math.Abs(turn.GY)<=5 && Math.Abs(turn.GZ+5871)<=5);
    })
};
int failed=0;
foreach(var test in tests) {
    try { test.Body(); Console.WriteLine("PASS " + test.Name); }
    catch(Exception ex) { failed++; Console.WriteLine("FAIL " + test.Name + ": " + ex.Message); }
}
Console.WriteLine($"{tests.Length-failed}/{tests.Length} offline unit tests passed (no device access).");
return failed == 0 ? 0 : 1;

static byte[] PadAnswer(byte kind,byte[] rest) { var p=new byte[60]; p[0]=kind; rest.CopyTo(p,1); return p; }
static byte[] TelemetryFrame() { var p=new byte[64]; p[0]=0x10;p[3]=60;p[4]=0xE0;p[55]=15; p[5]=p[6]=p[7]=p[8]=128; return p; }
static void True(bool value) { if(!value) throw new Exception("Expected true"); }
static void Equal<T>(T expected,T actual) { if(!EqualityComparer<T>.Default.Equals(expected,actual)) throw new Exception($"Expected {expected}, got {actual}"); }
static void Throws(Action action) { try { action(); } catch(ArgumentException) { return; } throw new Exception("Expected ArgumentException"); }
