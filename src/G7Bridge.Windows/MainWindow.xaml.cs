using System.ComponentModel;
using System.IO;
using System.ServiceProcess;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using G7Bridge.Core;
using L = G7Bridge.Core.UiLanguage;
using Forms = System.Windows.Forms;

namespace G7Bridge.Windows;

// Status window. Owns the tray icon and drives the service; the service owns the
// controller session and the HidHide rule, so this window only starts/stops it.
public partial class MainWindow : Window
{
    internal const string ShowSignal="Local\\G7GyroLink.Show";
    private readonly EventWaitHandle? showSignal;
    private RegisteredWaitHandle? showWait;
    private readonly Forms.NotifyIcon tray=new(){Text="G7 GyroLink"};
    private readonly Forms.ToolStripMenuItem autostartItem=new(L.Text("Start with Windows","Starten met Windows")){CheckOnClick=true};
    private readonly Forms.ToolStripMenuItem pauseItem=new(L.Text("Pause (use controller directly)","Pauzeren (controller direct gebruiken)"));
    private static readonly int[] VibrationLevels=[0,25,50,75,100];
    private bool syncingVibration,steamRunning=true;
    private long nextSteamCheck;
    private readonly DispatcherTimer statusTimer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    private readonly DispatcherTimer inputTimer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    private readonly bool previewMode;
    private readonly VirtualControllerClient? controller;
    private readonly BatteryAlerts batteryAlerts=new();
    private bool busy,closing,closeConfirmed,rumbleBusy,autoHide=true,serviceRunning,syncingAutostart;
    private string? lastProblem;
    private ServiceSnapshot? last;
    private TrayView? trayView;
    private string pendingAttention="",notifiedAttention="";
    private long attentionSince;

    internal MainWindow(bool startAutomatically=true,bool trayOnly=false)
    {
        InitializeComponent();
        previewMode=!startAutomatically;
        Power.Content=L.Text("Turn on","Aanzetten");
        Rumble.Content=L.Text("Test rumble (0.4 s)","Triltest (0,4 s)");
        Save.Content=L.Text("Save diagnostics","Diagnose opslaan");
        AutostartBox.Content=L.Text("Start with Windows","Starten met Windows");
        RumbleResult.Text=L.Text("The test briefly vibrates both main motors.","De test laat beide hoofdmotoren kort trillen.");
        Hint.Text=L.Text("Minimize to keep playing. Closing the window stops the bridge. Configure game actions in Steam Input. Hold View + Menu for 2 s to pause the bridge and use the controller directly, e.g. in games outside Steam.","Minimaliseren laat de bridge aan. Sluiten stopt de bridge. Spelacties stel je in via Steam Input. Houd View + Menu 2 s ingedrukt om de bridge te pauzeren en de controller direct te gebruiken, bijvoorbeeld in games buiten Steam.");
        Pause.Content=L.Text("Pause","Pauzeren");
        VibrationLabel.Text=L.Text("Vibration","Trillen");
        foreach(int level in VibrationLevels)Vibration.Items.Add(level==0?L.Text("Off","Uit"):$"{level}%");
        Vibration.SelectedIndex=VibrationLevels.Length-1;
        About.Inlines.Add(new System.Windows.Documents.Run($"G7 GyroLink {Version} · Rayekkk · "));
        var link=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("GitHub")){NavigateUri=new Uri(RepositoryUrl)};
        link.RequestNavigate+=(_,e)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri){UseShellExecute=true});}catch(Win32Exception){ }e.Handled=true;};
        About.Inlines.Add(link);
        About.Inlines.Add(new System.Windows.Documents.Run(" · "+L.Text("based on G7 Bridge by link007113 (MIT)","gebaseerd op G7 Bridge van link007113 (MIT)")));
        Readback.Text=L.Text("Waiting for virtual controller input","Wachten op invoer van de virtuele controller");
        Diagram.Labels=(L.Text("Independent extra buttons","Onafhankelijke extra knoppen"),L.Text("Gyro · angular speed (°/s)","Gyro · draaisnelheid (°/s)"));
        if(previewMode)return;

        controller=new VirtualControllerClient();
        showSignal=new(false,EventResetMode.AutoReset,ShowSignal);
        tray.Icon=TrayIcons.Create(new(TrayKind.Waiting,null,false));tray.Visible=true;
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add(L.Text("Open G7 GyroLink","G7 GyroLink openen"),null,(_,_)=>ShowWindow());
        menu.Items.Add(L.Text("Turn off","Uitschakelen"),null,async(_,_)=>await Toggle(false));
        pauseItem.Click+=async(_,_)=>await TogglePause();
        menu.Items.Add(pauseItem);
        menu.Items.Add(autostartItem);
        menu.Items.Add(L.Text("Exit","Afsluiten"),null,(_,_)=>Close());
        menu.Opening+=(_,_)=>{
            SyncAutostart();
            bool paused=Current && last!.Paused;
            pauseItem.Text=paused?L.Text("Resume the bridge","Bridge hervatten"):L.Text("Pause (use controller directly)","Pauzeren (controller direct gebruiken)");
            pauseItem.Enabled=serviceRunning && Current && !busy;
        };
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>ShowWindow();
        AutostartBox.Click+=(_,_)=>SetAutostart(AutostartBox.IsChecked==true);
        autostartItem.CheckedChanged+=(_,_)=>SetAutostart(autostartItem.Checked);
        Power.Click+=async(_,_)=>await Toggle(GetState()!=ServiceControllerStatus.Running);
        Rumble.Click+=async(_,_)=>await TestRumble();
        Pause.Click+=async(_,_)=>await TogglePause();
        Vibration.SelectionChanged+=async(_,_)=>{
            if(syncingVibration || Vibration.SelectedIndex<0)return;
            await SendCommand(ServiceCommands.RumbleCommand(VibrationLevels[Vibration.SelectedIndex]));
        };
        Save.Click+=(_,_)=>Export();
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)Hide();};
        IsVisibleChanged+=(_,_)=>{inputTimer.IsEnabled=IsVisible;UpdateReadback();};
        Closing+=OnClosing;
        statusTimer.Tick+=(_,_)=>RefreshStatus();inputTimer.Tick+=(_,_)=>UpdateReadback();
        statusTimer.Start();Autostart.InitializeOnce();SyncAutostart();
        // Windows sign-out/shutdown: never hold it up (see OnSessionEnding).
        System.Windows.Application.Current.SessionEnding+=OnSessionEnding;
        // Steam's desktop layout may send Enter/Space/arrows; they must not press our buttons.
        PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Space or Key.Left or Key.Right or Key.Up or Key.Down)e.Handled=true;};
        showWait=ThreadPool.RegisterWaitForSingleObject(showSignal,(_,_)=>Dispatcher.BeginInvoke(ShowWindow),null,Timeout.Infinite,false);
        // A sign-in start stays in the tray and never asks for elevation by itself.
        if(trayOnly)Dispatcher.BeginInvoke(async()=>await Toggle(true,allowSetup:false));
        else {Show();Dispatcher.BeginInvoke(async()=>await Toggle(true));}
    }

    // null = not installed. Access denied (installed by another user) is reported separately,
    // so it never offers a reinstall that would take the service away from that user.
    private static bool accessDenied;
    private static ServiceControllerStatus? GetState()
    {
        accessDenied=false;
        try{using var svc=new ServiceController(ServiceFiles.Name);return svc.Status;}
        catch(InvalidOperationException ex){accessDenied=ex.InnerException is Win32Exception{NativeErrorCode:5};return null;}
    }
    private static string AccessDeniedText=>L.Text("This Windows account may not control the G7 GyroLink service. Run the G7 GyroLink installer once to allow all local users.","Dit Windows-account mag de G7 GyroLink-dienst niet bedienen. Voer de G7 GyroLink-installer eenmaal uit om alle lokale gebruikers toegang te geven.");
    private bool Current=>last is not null && (DateTimeOffset.Now-last.Updated).TotalSeconds is >=0 and <3;
    private bool Ready=>serviceRunning && Current && last!.VirtualController && last.TelemetryFresh && last.OutputReports>3;

    private enum Tone {Neutral,Good,Caution,Critical}
    private void ShowStatus(string phase,string details,Tone tone)
    {
        Phase.Text=phase;Details.Text=details;
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,tone switch {
            Tone.Good=>"SystemFillColorSuccessBrush",Tone.Critical=>"SystemFillColorCriticalBrush",
            Tone.Caution=>"SystemFillColorCautionBrush",_=>"ControlStrongStrokeColorDefaultBrush"});
    }
    private void Attention(string details)=>ShowStatus(L.Text("Attention needed","Aandacht nodig"),details,Tone.Critical);

    private async Task Toggle(bool start,bool allowSetup=true)
    {
        if(previewMode || busy || closing)return;
        busy=true;Power.IsEnabled=false;lastProblem=null;
        if(!start){controller?.SetEnabled(false);Rumble.IsEnabled=false;}
        try {
            if(GetState() is null && accessDenied)throw new UnauthorizedAccessException(AccessDeniedText);
            if(GetState() is null && !allowSetup)
                throw new IOException(L.Text("G7 GyroLink setup is not finished. Open G7 GyroLink to complete it.","De installatie van G7 GyroLink is niet af. Open G7 GyroLink om die te voltooien."));
            if(GetState() is null) {
                ShowStatus(L.Text("One-time setup","Eenmalige installatie"),L.Text("Windows will ask for permission to install the controller service and required drivers.","Windows vraagt eenmalig toestemming voor de controllerdienst en de benodigde drivers."),Tone.Caution);
                string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
                using var setup=Program.StartElevated("--install-service "+sid)??throw new IOException(L.Text("Setup could not start.","Installatie kon niet starten."));
                await setup.WaitForExitAsync();
                if(setup.ExitCode==3010)throw new IOException(L.Text("Restart Windows to finish driver installation, then open G7 GyroLink.","Herstart Windows om de driverinstallatie te voltooien en open daarna G7 GyroLink."));
                if(setup.ExitCode!=0)throw new IOException(L.Text("Setup did not finish. See setup-error.txt in %ProgramData%\\G7GyroLink.","Installatie niet voltooid. Zie setup-error.txt in %ProgramData%\\G7GyroLink."));
            }
            await Task.Run(()=>{
                using var svc=new ServiceController(ServiceFiles.Name);
                // Let a pending start/stop finish first, so the button acts on a settled state.
                if(svc.Status==ServiceControllerStatus.StopPending)svc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20));
                if(svc.Status==ServiceControllerStatus.StartPending)svc.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(20));
                if(start && svc.Status==ServiceControllerStatus.Stopped){svc.Start();svc.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(20));}
                if(!start && svc.Status!=ServiceControllerStatus.Stopped){svc.Stop(stopDependentServices:false);svc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20));}
            });
            if(!start)autoHide=false;
        } catch(Exception ex){autoHide=false;lastProblem=ex.Message;Attention(ex.Message);}
        finally{busy=false;Power.IsEnabled=true;RefreshStatus();}
    }

    private void RefreshStatus()
    {
        if(closing || previewMode)return;
        try {
            var state=GetState();serviceRunning=state==ServiceControllerStatus.Running;
            if(!serviceRunning){Pause.IsEnabled=Vibration.IsEnabled=false;}
            Power.Content=serviceRunning?L.Text("Turn off","Uitzetten"):state is null && !accessDenied?L.Text("Install","Installeren"):L.Text("Turn on","Aanzetten");
            if(lastProblem is not null && !serviceRunning){Attention(lastProblem);return;}
            if(state is null && accessDenied){last=null;Attention(AccessDeniedText);return;}
            if(state is null){last=null;if(!busy)ShowStatus(L.Text("Not installed yet","Nog niet geïnstalleerd"),L.Text("Install the bridge once. After that, just open it.","Installeer de bridge één keer. Daarna hoef je hem alleen te openen."),Tone.Neutral);return;}
            if(state==ServiceControllerStatus.Stopped){
                last=null;
                // A service that died before cleanup leaves its HidHide rule; say so instead of "available".
                if(PhysicalHideLease.RecordPending){Attention(L.Text("The physical controller is still hidden after an interrupted session. Turn the bridge on once, then off, to release it.","De fysieke controller is nog verborgen na een onderbroken sessie. Zet de bridge één keer aan en weer uit om hem vrij te geven."));return;}
                ShowStatus(L.Text("Turned off","Uitgeschakeld"),L.Text("The physical controller is available for normal use.","De fysieke controller is beschikbaar voor normaal gebruik."),Tone.Neutral);return;
            }
            using(var file=File.Open(ServiceFiles.StatusPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                last=JsonSerializer.Deserialize<ServiceSnapshot>(file);
            if(last is null)return;
            // An earlier start/stop error is history once the bridge is ready again.
            if(lastProblem is not null){if(Ready)lastProblem=null;else{Attention(lastProblem);return;}}
            SyncServiceControls();
            if(Environment.TickCount64>=nextSteamCheck){nextSteamCheck=Environment.TickCount64+2000;steamRunning=SteamRunning();}
            if(last.Paused && Current)ShowStatus(L.Text("Paused","Gepauzeerd"),L.Text("The controller works directly in games, without Steam Input. Resume here, from the tray menu, or hold View + Menu for 2 s.","De controller werkt direct in games, zonder Steam Input. Hervat hier, via het systeemvakmenu of houd View + Menu 2 s ingedrukt."),Tone.Neutral);
            else if(Ready && !steamRunning)ShowStatus(L.Text("Ready — start Steam","Klaar — start Steam"),L.Text("Steam is not running. The virtual controller works through Steam Input, so start Steam to play.","Steam draait niet. De virtuele controller werkt via Steam Input, dus start Steam om te spelen."),Tone.Caution);
            else if(Ready)ShowStatus(L.Text("Ready to play","Klaar om te spelen"),L.Text("Extra buttons and gyro can be assigned in Steam Input.","Extra knoppen en gyro kun je in Steam Input toewijzen."),Tone.Good);
            else if(!Current)ShowStatus(L.Text("Waiting for the controller service","De controllerdienst reageert nog niet"),L.Text("Connection and gyro activation are handled automatically.","Verbinden en gyrostart worden automatisch afgehandeld."),Tone.Caution);
            else if(last.Connected)ShowStatus(L.Text("Preparing controller…","Controller voorbereiden…"),L.Text("Connection and gyro activation are handled automatically.","Verbinden en gyrostart worden automatisch afgehandeld."),Tone.Caution);
            else ShowStatus(L.Text("Waiting for the G7 Pro","Wachten op de G7 Pro"),L.Text("Turn on the controller and keep its 2.4 GHz receiver connected.","Zet de controller aan en laat de 2,4GHz-dongle aangesloten."),Tone.Caution);
            if(!Ready && !last.Paused && last.Attention.Length!=0) Attention(last.Attention switch {
                "close-nexus"=>L.Text("Close GameSir Nexus so the bridge can connect.","Sluit GameSir Nexus zodat de bridge verbinding kan maken."),
                "multiple-controllers"=>L.Text("More than one GameSir receiver was found. Connect only the receiver you want to use.","Er is meer dan één GameSir-ontvanger gevonden. Sluit alleen de gewenste ontvanger aan."),
                "driver"=>L.Text("The controller drivers are not ready. Restart Windows after installation. Save diagnostics if this persists.","De controllerdrivers zijn nog niet beschikbaar. Herstart Windows na installatie. Sla de diagnose op als dit blijft gebeuren."),
                "connection"=>L.Text("The bridge could not connect three times, so the physical controller works normally again. Turn the controller off and on to retry.","De bridge kon drie keer geen verbinding maken, dus de fysieke controller werkt weer gewoon. Zet de controller uit en weer aan om het opnieuw te proberen."),
                _=>L.Text("The virtual controller could not start. Save diagnostics for the error details.","De virtuele controller kon niet starten. Sla de diagnose op voor de foutdetails.")
            });
            if(autoHide && Ready){autoHide=false;Hide();}
        } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(JsonException) { }
        finally {UpdateTray();UpdateReadback();}
    }

    private void UpdateTray()
    {
        bool current=serviceRunning && Current;
        var view=lastProblem is not null?new TrayView(TrayKind.Attention,null,false):
            TrayView.From(serviceRunning,current,Ready,current?last!.Attention:"",current?last!.Battery:null,current && last!.Charging,current && last!.Paused);
        if(view!=trayView) {
            trayView=view;
            var old=tray.Icon;tray.Icon=TrayIcons.Create(view);old?.Dispose();
            tray.Text=view.Tooltip;
        }
        if(batteryAlerts.Observe(current?last!.Battery:null,current && last!.Charging) is not null && last?.Battery is byte battery)
            Notify(string.Format(L.Text("Controller battery at {0}%","Accu van de controller op {0}%"),battery),L.Text("Charge the G7 Pro soon.","Laad de G7 Pro binnenkort op."),Forms.ToolTipIcon.Warning);
        // A cause that persists for five seconds is announced once while the window is hidden,
        // and not again until the bridge has worked; retry cycles briefly clear the service's cause.
        string attention=view.Kind==TrayKind.Attention?lastProblem??last?.Attention??"":"";
        if(attention!=pendingAttention){pendingAttention=attention;attentionSince=Environment.TickCount64;}
        if(Ready)notifiedAttention="";
        else if(attention.Length!=0 && attention!=notifiedAttention && !IsVisible && Environment.TickCount64-attentionSince>=5000) {
            notifiedAttention=attention;
            Notify(L.Text("G7 GyroLink needs attention","G7 GyroLink heeft aandacht nodig"),Details.Text,Forms.ToolTipIcon.Warning);
        }
    }
    private void Notify(string title,string text,Forms.ToolTipIcon icon)
    {
        if(!previewMode && !closing)tray.ShowBalloonTip(10000,title,text.Length==0?title:text,icon);
    }
    private void SyncAutostart()
    {
        if(previewMode)return;
        syncingAutostart=true;
        try {
            bool enabled=Autostart.Enabled;
            AutostartBox.IsChecked=autostartItem.Checked=enabled;
            AutostartBox.IsEnabled=autostartItem.Enabled=Autostart.Available;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {
            AutostartBox.IsEnabled=autostartItem.Enabled=false;
        } finally {syncingAutostart=false;}
    }
    private void SetAutostart(bool enabled)
    {
        if(syncingAutostart || previewMode)return;
        try {Autostart.Set(enabled);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException) {
            System.Windows.MessageBox.Show(this,L.Text("Start with Windows could not be changed: ","Starten met Windows kon niet worden gewijzigd: ")+ex.Message,"G7 GyroLink");
        }
        SyncAutostart();
    }

    private void UpdateReadback()
    {
        if(previewMode || closing || controller is null)return;
        controller.SetEnabled(IsVisible && serviceRunning && Current && last!.VirtualController && !busy);
        var observed=controller.Observation;Diagram.Frame=observed.Input;
        Rumble.IsEnabled=!busy && !rumbleBusy && Ready && observed.CanRumble;
        Readback.Text=observed.Input.Fresh?L.Text("Virtual Steam Controller · Windows input","Virtuele Steam Controller · Windows-invoer"):
            observed.Error is null?L.Text("Waiting for virtual controller input","Wachten op invoer van de virtuele controller"):
            L.Text("Virtual input unavailable — save diagnostics for details","Virtuele invoer niet beschikbaar — sla de diagnose op voor details");
        string buttons=observed.Input.Fresh && observed.Input.LastPressed!=PadButtons.None?observed.Input.LastPressed.ToString():"—";
        LastPress.Text=$"{L.Text("Last press","Laatste knop")}: {buttons}";
        BatteryText.Text=Current && last?.Battery is byte percent?(last.Charging?string.Format(L.Text("{0}% · charging","{0}% · opladen"),percent):$"{percent}%"):"—";
    }

    private async Task TestRumble()
    {
        if(previewMode || rumbleBusy || controller is null || !Ready || !controller.Observation.CanRumble)return;
        rumbleBusy=true;Rumble.IsEnabled=false;
        RumbleResult.Text=L.Text("Testing both main motors…","Beide hoofdmotoren testen…");
        try {
            await controller.TestRumbleAsync();
            if(!closing)RumbleResult.Text=L.Text("Rumble test sent. The pulse has finished.","Triltest verzonden. De puls is afgelopen.");
        } catch(OperationCanceledException){if(!closing)RumbleResult.Text=L.Text("Rumble test stopped.","Triltest gestopt.");}
        catch(Exception ex){if(!closing)RumbleResult.Text=L.Text("Rumble test failed: ","Triltest mislukt: ")+ex.Message;}
        finally{rumbleBusy=false;if(!closing)UpdateReadback();}
    }

    private static string Version=>(System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute),false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion??"").Split('+')[0];
    private const string RepositoryUrl="https://github.com/Rayekkk/G7Bridge";

    private static bool SteamRunning()
    {
        var found=System.Diagnostics.Process.GetProcessesByName("steam");
        foreach(var p in found)p.Dispose();
        return found.Length!=0;
    }
    // Pause button, tray item and vibration list follow the service's published state.
    private void SyncServiceControls()
    {
        bool live=serviceRunning && Current && !busy;
        Pause.IsEnabled=live;Vibration.IsEnabled=live;
        Pause.Content=last?.Paused==true?L.Text("Resume","Hervatten"):L.Text("Pause","Pauzeren");
        if(last is null || Vibration.IsDropDownOpen)return;
        int index=Array.IndexOf(VibrationLevels,VibrationLevels.MinBy(level=>Math.Abs(level-last.RumblePercent)));
        if(Vibration.SelectedIndex==index)return;
        syncingVibration=true;Vibration.SelectedIndex=index;syncingVibration=false;
    }
    private async Task TogglePause()
    {
        if(!serviceRunning || !Current)return;
        await SendCommand(last!.Paused?ServiceCommands.Resume:ServiceCommands.Pause);
    }
    // User-defined service controls; the service owns the state and publishes it back.
    private async Task SendCommand(int command)
    {
        if(previewMode || closing)return;
        try {await Task.Run(()=>{using var svc=new ServiceController(ServiceFiles.Name);svc.ExecuteCommand(command);});}
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception) {
            lastProblem=L.Text("The bridge did not accept the command. Reinstall G7 GyroLink if this persists: ","De bridge accepteerde de opdracht niet. Installeer G7 GyroLink opnieuw als dit blijft gebeuren: ")+ex.Message;
            Attention(lastProblem);
        }
        RefreshStatus();
    }

    private void ShowWindow(){if(closing)return;autoHide=false;Show();WindowState=WindowState.Normal;Activate();Diagram.Focus();}

    private void Export()
    {
        var save=new Microsoft.Win32.SaveFileDialog{FileName=L.Text("G7GyroLink-diagnostics.json","G7GyroLink-diagnose.json"),Filter=L.Text("Diagnostics|*.json","Diagnose|*.json")};
        if(save.ShowDialog(this)!=true)return;
        try {File.WriteAllText(save.FileName,JsonSerializer.Serialize(new{Service=last,VirtualController=controller?.Observation},new JsonSerializerOptions{WriteIndented=true}));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            System.Windows.MessageBox.Show(this,L.Text("Diagnostics could not be saved: ","De diagnose kon niet worden opgeslagen: ")+ex.Message,"G7 GyroLink");
        }
    }

    private void OnSessionEnding(object? sender,SessionEndingCancelEventArgs e)
    {
        // Request the stop and let Windows continue; the service removes its hiding rule itself.
        try {if(GetState() is { } state && state!=ServiceControllerStatus.Stopped && state!=ServiceControllerStatus.StopPending){using var svc=new ServiceController(ServiceFiles.Name);svc.Stop(stopDependentServices:false);}}
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception) { }
        closing=closeConfirmed=true;tray.Visible=false;
    }

    private async void OnClosing(object? sender,CancelEventArgs e)
    {
        if(previewMode || closeConfirmed)return;
        e.Cancel=true;
        if(closing)return; // a second close request waits for the first one
        closing=true;statusTimer.Stop();inputTimer.Stop();IsEnabled=false;
        try {
            // Stop the service first: it owns the hiding rule, so this must not be skipped.
            await Task.Run(()=>{
                if(GetState() is not { } state || state==ServiceControllerStatus.Stopped)return;
                using var svc=new ServiceController(ServiceFiles.Name);
                if(state!=ServiceControllerStatus.StopPending)svc.Stop(stopDependentServices:false);
                svc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20));
            });
        } catch(Exception ex){System.Windows.MessageBox.Show(this,L.Text("The service could not be stopped cleanly: ","De dienst kon niet netjes worden gestopt: ")+ex.Message,"G7 GyroLink");}
        try {if(controller is not null)await controller.StopAsync();} catch(Exception) { /* read-back monitor only */ }
        finally{
            tray.Visible=false;tray.Icon?.Dispose();tray.Dispose();
            showWait?.Unregister(null);showSignal?.Dispose();
            closeConfirmed=true;Close();System.Windows.Application.Current.Shutdown();
        }
    }

    // --render-ui: sample frame for layout review, rendered without touching the controller or service.
    internal void RenderPreview(string path)
    {
        ShowStatus(L.Text("Ready to play","Klaar om te spelen"),L.Text("Extra buttons and gyro can be assigned in Steam Input.","Extra knoppen en gyro kun je in Steam Input toewijzen."),Tone.Good);
        Readback.Text=L.Text("Virtual Steam Controller · sample input","Virtuele Steam Controller · voorbeeldinvoer");
        Diagram.Frame=new(true,new(PadButtons.A|PadButtons.L4|PadButtons.R5|PadButtons.RB|PadButtons.R3,-16384,8192,12000,-14000,24000,8000),120,PadButtons.L4,new(1311,-819,410,0,16384,0));
        LastPress.Text=L.Text("Last press: L4","Laatste knop: L4");BatteryText.Text="75%";
        Power.Content=L.Text("Turn off","Uitzetten");Rumble.IsEnabled=true;AutostartBox.IsChecked=true;Pause.IsEnabled=Vibration.IsEnabled=true;Vibration.SelectedIndex=3;
        Page.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,"SolidBackgroundFillColorBaseBrush");
        var size=new System.Windows.Size(Width-16,Height-40); // approximate client area
        Page.Measure(size);Page.Arrange(new Rect(size));Page.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(Page);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(path);encoder.Save(stream);
    }
}
