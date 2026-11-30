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

namespace G7Bridge.Windows;

// Status window. Owns the tray icon and drives the service; the service owns the
// controller session and the HidHide rule, so this window only starts/stops it.
// Settings, diagnostics and updates are the second page of this window (SettingsPanel).
public partial class MainWindow : Window
{
    internal const string ShowSignal="Local\\G7InputBridge.Show";
    private readonly EventWaitHandle? showSignal;
    private RegisteredWaitHandle? showWait;
    private TrayIcon? tray;
    private IntPtr menuBitmap;
    private bool steamRunning=true;
    private long nextSteamCheck;
    private readonly DispatcherTimer statusTimer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    private readonly DispatcherTimer inputTimer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    private readonly bool previewMode;
    private readonly VirtualControllerClient? controller;
    private readonly BatteryAlerts batteryAlerts=new();
    private bool busy,closing,closeConfirmed,rumbleBusy,autoHide=true,serviceRunning;
    private string? lastProblem;
    private ServiceSnapshot? last;
    private TrayView? trayView;
    private string pendingAttention="",notifiedAttention="";
    private long attentionSince;
    internal ReleaseInfo? AvailableUpdate {get;private set;}

    internal MainWindow(bool startAutomatically=true,bool trayOnly=false)
    {
        InitializeComponent();
        previewMode=!startAutomatically;
        AppIcon.Source=new BitmapImage(new Uri("pack://application:,,,/AppIcon.png"));
        Subtitle.Text=L.Text("GameSir G7 Pro → Steam Input","GameSir G7 Pro → Steam Input");
        Power.Content=L.Text("Turn on","Aanzetten");
        Pause.Content=L.Text("Pause","Pauzeren");
        UpdateShow.Content=L.Text("Details","Details");
        Hint.Text=L.Text("Minimize to keep playing; closing the window stops the bridge. Set up each game in Steam Input. Hold View + Menu for 2 s to pause the bridge and use the controller directly, e.g. in games outside Steam.","Minimaliseren laat de bridge aan; sluiten stopt de bridge. Stel elke game in via Steam Input. Houd View + Menu 2 s ingedrukt om de bridge te pauzeren en de controller direct te gebruiken, bijvoorbeeld in games buiten Steam.");
        Readback.Text=L.Text("Waiting for virtual controller input","Wachten op invoer van de virtuele controller");
        Diagram.Labels=(L.Text("Independent extra buttons","Onafhankelijke extra knoppen"),L.Text("Gyro · angular speed (°/s)","Gyro · draaisnelheid (°/s)"));
        ShowPage(settingsPage:false);
        SettingsView.Attach(this,previewMode);
        if(previewMode)return;

        controller=new VirtualControllerClient();
        showSignal=new(false,EventResetMode.AutoReset,ShowSignal);
        tray=new TrayIcon();menuBitmap=TrayIcons.CreateMenuBitmap();
        tray.Update(TrayIcons.CreateHandle(new(TrayKind.Waiting,null,false)),"G7 InputBridge");
        tray.Activated+=ShowWindow;tray.MenuItems=TrayMenu;
        Power.Click+=async(_,_)=>await Toggle(GetState()!=ServiceControllerStatus.Running);
        Pause.Click+=async(_,_)=>await TogglePause();
        PageSwitch.Click+=(_,_)=>ShowPage(settingsPage:SettingsView.Visibility!=Visibility.Visible);
        UpdateShow.Click+=(_,_)=>ShowPage(settingsPage:true);
        // Minimizing hides to the tray only when the user keeps that option on.
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized && AppPreferences.Load().MinimizeToTray)Hide();};
        IsVisibleChanged+=(_,_)=>{inputTimer.IsEnabled=IsVisible;UpdateReadback();};
        Closing+=OnClosing;
        statusTimer.Tick+=(_,_)=>RefreshStatus();inputTimer.Tick+=(_,_)=>UpdateReadback();
        statusTimer.Start();Autostart.InitializeOnce();
        // Windows sign-out/shutdown: never hold it up (see OnSessionEnding).
        System.Windows.Application.Current.SessionEnding+=OnSessionEnding;
        // Steam's desktop layout may send Enter/Space/arrows; they must not press our buttons.
        PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Enter or Key.Space or Key.Left or Key.Right or Key.Up or Key.Down)e.Handled=true;};
        showWait=ThreadPool.RegisterWaitForSingleObject(showSignal,(_,_)=>Dispatcher.BeginInvoke(ShowWindow),null,Timeout.Infinite,false);
        // A sign-in start stays in the tray and never asks for elevation by itself.
        if(trayOnly)Dispatcher.BeginInvoke(async()=>await Toggle(true,allowSetup:false));
        else {Show();Dispatcher.BeginInvoke(async()=>await Toggle(true));}
        Dispatcher.BeginInvoke(async()=>await CheckForUpdateAtStart());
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
    private static string AccessDeniedText=>L.Text("This Windows account may not control the G7 InputBridge service. Run the G7 InputBridge installer once to allow all local users.","Dit Windows-account mag de G7 InputBridge-dienst niet bedienen. Voer de G7 InputBridge-installer eenmaal uit om alle lokale gebruikers toegang te geven.");
    private bool Current=>last is not null && (DateTimeOffset.Now-last.Updated).TotalSeconds is >=0 and <3;
    private bool Ready=>serviceRunning && Current && last!.VirtualController && last.TelemetryFresh && last.OutputReports>3;

    // For SettingsWindow.
    internal bool ServiceLive=>serviceRunning && Current && !busy;
    internal int? RumblePercent=>ServiceLive?last!.RumblePercent:null;
    internal bool CanTestRumble=>!previewMode && !busy && !rumbleBusy && Ready && controller?.Observation.CanRumble==true;
    internal Task SetVibrationAsync(int percent)=>SendCommand(ServiceCommands.RumbleCommand(percent));
    internal int? GyroReconstructionMs=>ServiceLive?last!.GyroReconstructionMs:null;
    internal Task SetGyroReconstructionAsync(int ms)=>SendCommand(ServiceCommands.GyroReconstructionCommand(ms));
    internal GyroCalibrationStatus? GyroCalibration=>ServiceLive && last!.TelemetryFresh?last.GyroCalibration:null;
    internal Task SendCalibrationAsync(int command)=>SendCommand(command);
    internal PadInfo? Pad=>ServiceLive && last!.TelemetryFresh?last.Pad:null;
    internal Task SendPadCommandAsync(int code)=>SendCommand(code);
    internal PadButtons FastButtons=>last?.FastButtons??0;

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
        if(!start)controller?.SetEnabled(false);
        try {
            if(GetState() is null && accessDenied)throw new UnauthorizedAccessException(AccessDeniedText);
            if(GetState() is null && !allowSetup)
                throw new IOException(L.Text("G7 InputBridge setup is not finished. Open G7 InputBridge to complete it.","De installatie van G7 InputBridge is niet af. Open G7 InputBridge om die te voltooien."));
            if(GetState() is null) {
                ShowStatus(L.Text("One-time setup","Eenmalige installatie"),L.Text("Windows will ask for permission to install the controller service and required drivers.","Windows vraagt eenmalig toestemming voor de controllerdienst en de benodigde drivers."),Tone.Caution);
                string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
                using var setup=Program.StartElevated("--install-service "+sid)??throw new IOException(L.Text("Setup could not start.","Installatie kon niet starten."));
                await setup.WaitForExitAsync();
                if(setup.ExitCode==3010)throw new IOException(L.Text("Restart Windows to finish driver installation, then open G7 InputBridge.","Herstart Windows om de driverinstallatie te voltooien en open daarna G7 InputBridge."));
                if(setup.ExitCode!=0)throw new IOException(L.Text("Setup did not finish. See setup-error.txt in %ProgramData%\\G7InputBridge.","Installatie niet voltooid. Zie setup-error.txt in %ProgramData%\\G7InputBridge."));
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
            Power.Content=serviceRunning?L.Text("Turn off","Uitzetten"):state is null && !accessDenied?L.Text("Install","Installeren"):L.Text("Turn on","Aanzetten");
            if(!serviceRunning)Pause.IsEnabled=false;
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
            Pause.IsEnabled=ServiceLive;
            Pause.Content=last.Paused?L.Text("Resume","Hervatten"):L.Text("Pause","Pauzeren");
            if(Environment.TickCount64>=nextSteamCheck){nextSteamCheck=Environment.TickCount64+2000;steamRunning=SteamRunning();}
            if(last.Paused && Current)ShowStatus(L.Text("Paused","Gepauzeerd"),L.Text("The controller works directly in games, without Steam Input. Resume here, from the tray menu, or hold View + Menu for 2 s.","De controller werkt direct in games, zonder Steam Input. Hervat hier, via het systeemvakmenu of houd View + Menu 2 s ingedrukt."),Tone.Neutral);
            else if(Ready && !steamRunning)ShowStatus(L.Text("Ready — start Steam","Klaar — start Steam"),L.Text("Steam is not running. The virtual controller works through Steam Input, so start Steam to play.","Steam draait niet. De virtuele controller werkt via Steam Input, dus start Steam om te spelen."),Tone.Caution);
            else if(Ready)ShowStatus(L.Text("Ready to play","Klaar om te spelen"),L.Text("Extra buttons and gyro can be assigned in Steam Input.","Extra knoppen en gyro kun je in Steam Input toewijzen."),Tone.Good);
            else if(!Current)ShowStatus(L.Text("Waiting for the controller service","De controllerdienst reageert nog niet"),L.Text("Connection and gyro activation are handled automatically.","Verbinden en gyrostart worden automatisch afgehandeld."),Tone.Caution);
            else if(last.Connected)ShowStatus(L.Text("Preparing controller…","Controller voorbereiden…"),L.Text("Connection and gyro activation are handled automatically.","Verbinden en gyrostart worden automatisch afgehandeld."),Tone.Caution);
            else ShowStatus(L.Text("Waiting for the G7 Pro","Wachten op de G7 Pro"),L.Text("Turn on the controller and keep its 2.4 GHz receiver connected.","Zet de controller aan en laat de 2,4GHz-dongle aangesloten."),Tone.Caution);
            if(!Ready && !last.Paused && last.Attention.Length!=0) Attention(last.Attention switch {
                "close-nexus"=>L.Text("Close GameSir Nexus so the bridge can connect.","Sluit GameSir Nexus zodat de bridge verbinding kan maken."),
                "multiple-controllers"=>L.Text("More than one GameSir receiver or cabled controller was found. Connect only the one you want to use.","Er is meer dan één GameSir-ontvanger of bekabelde controller gevonden. Sluit alleen de gewenste aan."),
                "driver"=>L.Text("The controller drivers are not ready. Restart Windows after installation. Save diagnostics if this persists.","De controllerdrivers zijn nog niet beschikbaar. Herstart Windows na installatie. Sla de diagnose op als dit blijft gebeuren."),
                "connection"=>L.Text("The bridge could not connect three times, so the physical controller works normally again. Turn the controller off and on to retry.","De bridge kon drie keer geen verbinding maken, dus de fysieke controller werkt weer gewoon. Zet de controller uit en weer aan om het opnieuw te proberen."),
                _=>L.Text("The virtual controller could not start. Save diagnostics for the error details.","De virtuele controller kon niet starten. Sla de diagnose op voor de foutdetails.")
            });
            // Hiding after the first connection is opt-in (Settings → Window and start-up).
            if(autoHide && Ready){autoHide=false;if(AppPreferences.Load().HideWhenReady)Hide();}
        } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(JsonException) { }
        finally {UpdateTray();UpdateReadback();SettingsView.Refresh();}
    }

    private void UpdateTray()
    {
        bool current=serviceRunning && Current;
        var view=lastProblem is not null?new TrayView(TrayKind.Attention,null,false):
            TrayView.From(serviceRunning,current,Ready,current?last!.Attention:"",current?last!.Battery:null,current && last!.Charging,current && last!.Paused);
        if(view!=trayView) {
            trayView=view;
            tray?.Update(TrayIcons.CreateHandle(view),view.Tooltip);
        }
        if(batteryAlerts.Observe(current?last!.Battery:null,current && last!.Charging) is not null && last?.Battery is byte battery)
            Notify(string.Format(L.Text("Controller battery at {0}%","Accu van de controller op {0}%"),battery),L.Text("Charge the G7 Pro soon.","Laad de G7 Pro binnenkort op."));
        // A cause that persists for five seconds is announced once while the window is hidden,
        // and not again until the bridge has worked; retry cycles briefly clear the service's cause.
        string attention=view.Kind==TrayKind.Attention?lastProblem??last?.Attention??"":"";
        if(attention!=pendingAttention){pendingAttention=attention;attentionSince=Environment.TickCount64;}
        if(Ready)notifiedAttention="";
        else if(attention.Length!=0 && attention!=notifiedAttention && !IsVisible && Environment.TickCount64-attentionSince>=5000) {
            notifiedAttention=attention;
            Notify(L.Text("G7 InputBridge needs attention","G7 InputBridge heeft aandacht nodig"),Details.Text);
        }
    }
    private void Notify(string title,string text)
    {
        if(!previewMode && !closing)tray?.Notify(title,text.Length==0?title:text);
    }
    // Built each time the menu opens, so it always shows the current state.
    private IReadOnlyList<TrayMenuItem> TrayMenu()
    {
        bool autostartOn=false,autostartAvailable=false;
        try {autostartOn=Autostart.Enabled;autostartAvailable=Autostart.Available;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        var items=new List<TrayMenuItem> {
            new("G7 InputBridge",ShowWindow,Bitmap:menuBitmap),
            TrayMenuItem.Line,
            new(Phase.Text.Length==0?"G7 InputBridge":Phase.Text,Enabled:false),
        };
        if(serviceRunning && Current && last?.Battery is byte battery)
            items.Add(new(string.Format(last.Charging?L.Text("Battery: {0}% · charging","Accu: {0}% · opladen"):L.Text("Battery: {0}%","Accu: {0}%"),battery),Enabled:false));
        items.Add(TrayMenuItem.Line);
        if(serviceRunning)items.Add(new(Current && last!.Paused?L.Text("Resume the bridge","Bridge hervatten"):L.Text("Pause (use controller directly)","Pauzeren (controller direct gebruiken)"),
            ()=>_=TogglePause(),Enabled:Current && !busy));
        items.Add(new(serviceRunning?L.Text("Turn off the bridge","Bridge uitzetten"):L.Text("Turn on the bridge","Bridge aanzetten"),()=>_=Toggle(!serviceRunning),Enabled:!busy));
        items.Add(new(L.Text("Settings","Instellingen"),()=>{ShowWindow();ShowPage(settingsPage:true);}));
        items.Add(new(L.Text("Start with Windows","Starten met Windows"),()=>TrySetAutostart(!autostartOn,this),Enabled:autostartAvailable,Checked:autostartOn));
        items.Add(TrayMenuItem.Line);
        items.Add(new(L.Text("Exit G7 InputBridge","G7 InputBridge afsluiten"),Close));
        return items;
    }
    internal static void TrySetAutostart(bool enabled,Window owner)
    {
        try {Autostart.Set(enabled);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException) {
            System.Windows.MessageBox.Show(owner,L.Text("Start with Windows could not be changed: ","Starten met Windows kon niet worden gewijzigd: ")+ex.Message,"G7 InputBridge");
        }
    }

    private void UpdateReadback()
    {
        if(previewMode || closing || controller is null)return;
        controller.SetEnabled(IsVisible && serviceRunning && Current && last!.VirtualController && !busy);
        var observed=controller.Observation;Diagram.Frame=observed.Input;
        Readback.Text=observed.Input.Fresh?L.Text("Virtual Steam Controller · Windows input","Virtuele Steam Controller · Windows-invoer"):
            observed.Error is null?L.Text("Waiting for virtual controller input","Wachten op invoer van de virtuele controller"):
            L.Text("Virtual input unavailable — save diagnostics for details","Virtuele invoer niet beschikbaar — sla de diagnose op voor details");
        string buttons=observed.Input.Fresh && observed.Input.LastPressed!=PadButtons.None?observed.Input.LastPressed.ToString():"—";
        LastPress.Text=$"{L.Text("Last press","Laatste knop")}: {buttons}";
        BatteryText.Text=Current && last?.Battery is byte percent?(last.Charging?string.Format(L.Text("{0}% · charging","{0}% · opladen"),percent):$"{percent}%"):"—";
    }

    internal async Task<string> TestRumbleAsync()
    {
        if(!CanTestRumble)return L.Text("Wait for live input from the virtual controller.","Wacht op live invoer van de virtuele controller.");
        rumbleBusy=true;
        try {
            await controller!.TestRumbleAsync();
            return L.Text("Rumble test sent. The pulse has finished.","Triltest verzonden. De puls is afgelopen.");
        } catch(OperationCanceledException){return L.Text("Rumble test stopped.","Triltest gestopt.");}
        catch(Exception ex){return L.Text("Rumble test failed: ","Triltest mislukt: ")+ex.Message;}
        finally{rumbleBusy=false;}
    }

    private static bool SteamRunning()
    {
        var found=System.Diagnostics.Process.GetProcessesByName("steam");
        foreach(var p in found)p.Dispose();
        return found.Length!=0;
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
            lastProblem=L.Text("The bridge did not accept the command. Reinstall G7 InputBridge if this persists: ","De bridge accepteerde de opdracht niet. Installeer G7 InputBridge opnieuw als dit blijft gebeuren: ")+ex.Message;
            Attention(lastProblem);
        }
        RefreshStatus();
    }

    private void ShowWindow(){if(closing)return;autoHide=false;Show();WindowState=WindowState.Normal;Activate();Diagram.Focus();}
    private void ShowPage(bool settingsPage)
    {
        ControllerView.Visibility=settingsPage?Visibility.Collapsed:Visibility.Visible;
        SettingsView.Visibility=settingsPage?Visibility.Visible:Visibility.Collapsed;
        PageSwitchIcon.Text=settingsPage?"\uE7FC":"\uE713"; // game controller / gear
        PageSwitchLabel.Text=settingsPage?L.Text("Controller","Controller"):L.Text("Settings","Instellingen");
        if(settingsPage)SettingsView.Refresh();
    }

    // Startup check, at most once a day and only if the user keeps it enabled.
    private async Task CheckForUpdateAtStart()
    {
        var preferences=AppPreferences.Load();
        if(!preferences.CheckAtStart || DateTimeOffset.Now-preferences.LastCheck<TimeSpan.FromHours(20))return;
        try {
            using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var release=await Updater.LatestAsync(cancel.Token);
            preferences.LastCheck=DateTimeOffset.Now;preferences.Save();
            if(release is not null && UpdateCheck.IsNewer(Updater.Current,release.Version))ShowUpdate(release);
        } catch(Exception ex) when(ex is System.Net.Http.HttpRequestException or OperationCanceledException or JsonException) { /* offline: try next start */ }
    }
    internal void ShowUpdate(ReleaseInfo release)
    {
        AvailableUpdate=release;
        UpdateText.Text=string.Format(L.Text("G7 InputBridge {0} is available.","G7 InputBridge {0} is beschikbaar."),release.Version.ToString(3));
        UpdateBar.Visibility=Visibility.Visible;
    }
    // Language change: the new instance waits for this one to release its mutex.
    internal void RestartApp()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,"--restart"){UseShellExecute=false});
        Close();
    }
    // The installer refuses to run while this app holds its mutex, so start it and exit.
    internal void InstallAndExit(string installer)
    {
        Updater.StartInstaller(installer);
        Close();
    }

    internal void Export(Window owner)
    {
        var save=new Microsoft.Win32.SaveFileDialog{FileName=L.Text("G7InputBridge-diagnostics.json","G7InputBridge-diagnose.json"),Filter=L.Text("Diagnostics|*.json","Diagnose|*.json")};
        if(save.ShowDialog(owner)!=true)return;
        try {File.WriteAllText(save.FileName,JsonSerializer.Serialize(new{Service=last,VirtualController=controller?.Observation},new JsonSerializerOptions{WriteIndented=true}));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            System.Windows.MessageBox.Show(owner,L.Text("Diagnostics could not be saved: ","De diagnose kon niet worden opgeslagen: ")+ex.Message,"G7 InputBridge");
        }
    }

    private void OnSessionEnding(object? sender,SessionEndingCancelEventArgs e)
    {
        // Request the stop and let Windows continue; the service removes its hiding rule itself.
        try {if(GetState() is { } state && state!=ServiceControllerStatus.Stopped && state!=ServiceControllerStatus.StopPending){using var svc=new ServiceController(ServiceFiles.Name);svc.Stop(stopDependentServices:false);}}
        catch(Exception ex) when(ex is InvalidOperationException or Win32Exception) { }
        closing=closeConfirmed=true;tray?.Dispose();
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
        } catch(Exception ex){System.Windows.MessageBox.Show(this,L.Text("The service could not be stopped cleanly: ","De dienst kon niet netjes worden gestopt: ")+ex.Message,"G7 InputBridge");}
        try {if(controller is not null)await controller.StopAsync();} catch(Exception) { /* read-back monitor only */ }
        finally{
            tray?.Dispose();if(menuBitmap!=IntPtr.Zero)DeleteObject(menuBitmap);
            showWait?.Unregister(null);showSignal?.Dispose();
            closeConfirmed=true;Close();System.Windows.Application.Current.Shutdown();
        }
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    // --render-ui: sample frames for layout review, rendered without touching the controller or service.
    internal void RenderPreview(string path)
    {
        ShowStatus(L.Text("Ready to play","Klaar om te spelen"),L.Text("Extra buttons and gyro can be assigned in Steam Input.","Extra knoppen en gyro kun je in Steam Input toewijzen."),Tone.Good);
        Readback.Text=L.Text("Virtual Steam Controller · sample input","Virtuele Steam Controller · voorbeeldinvoer");
        Diagram.Frame=new(true,new(PadButtons.A|PadButtons.L4|PadButtons.R5|PadButtons.RB|PadButtons.R3,-16384,8192,12000,-14000,24000,8000),120,PadButtons.L4,new(1311,-819,410,0,16384,0));
        LastPress.Text=L.Text("Last press: L4","Laatste knop: L4");BatteryText.Text="75%";
        Power.Content=L.Text("Turn off","Uitzetten");Pause.IsEnabled=true;
        ShowUpdate(new(new(1,1,0),"v1.1.0","G7InputBridge-1.1.0-Setup-x64.exe",UpdateCheck.ReleasesPage,null,UpdateCheck.ReleasesPage,""));
        RenderElement(Page,Width-16,Height-40,path);
        ShowPage(settingsPage:true);
        RenderElement(Page,Width-16,Height-40,Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Path.GetFileNameWithoutExtension(path)+"-settings.png"));
    }
    internal static void RenderElement(FrameworkElement element,double width,double height,string path)
    {
        if(element is System.Windows.Controls.Control control)control.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty,"SolidBackgroundFillColorBaseBrush");
        else if(element is System.Windows.Controls.Border border)border.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,"SolidBackgroundFillColorBaseBrush");
        var size=new System.Windows.Size(width,height); // approximate client area
        element.Measure(size);element.Arrange(new Rect(size));element.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);bitmap.Render(element);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(path);encoder.Save(stream);
    }
}
