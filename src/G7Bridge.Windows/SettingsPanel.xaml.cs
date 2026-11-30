using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using G7Bridge.Core;
using L = G7Bridge.Core.UiLanguage;

namespace G7Bridge.Windows;

// Settings page of the main window: controller, window and start-up, updates,
// diagnostics and About. The service state comes from the main window.
public partial class SettingsPanel : System.Windows.Controls.UserControl
{
    private static readonly int[] VibrationLevels=[0,25,50,75,100];
    private static readonly string[] Languages=["","pl","en","nl"];
    private MainWindow? main;
    private bool preview,syncing,busy;
    private ReleaseInfo? release;

    public SettingsPanel()
    {
        InitializeComponent();
        ControllerHeading.Text=L.Text("Controller","Controller");
        VibrationLabel.Text=L.Text("Vibration strength","Trilsterkte");
        foreach(int level in VibrationLevels)Vibration.Items.Add(level==0?L.Text("Off","Uit"):$"{level}%");
        SmoothingLabel.Text=L.Text("Gyro smoothing","Gyro-afvlakking");
        int preset=(int)new BridgeSettings().GyroReconstructionMilliseconds,last=ServiceCommands.GyroReconstructionSteps[^1];
        foreach(int ms in ServiceCommands.GyroReconstructionSteps)Smoothing.Items.Add(string.Format(
            ms==0?L.Text("{0} ms (fastest)","{0} ms (snelst)"):ms==preset?L.Text("{0} ms (default)","{0} ms (standaard)"):ms==last?L.Text("{0} ms (smoothest)","{0} ms (vloeiendst)"):"{0} ms",ms));
        SmoothingNote.Text=L.Text("The G7 Pro reports gyro 62.5 times a second, over the 2.4 GHz receiver and the USB cable alike. The bridge turns each sample into steady motion over one sample period (16 ms), plus this extra smoothing. More is steadier but reacts later.","De G7 Pro meldt de gyro 62,5 keer per seconde, via de 2,4GHz-ontvanger en via de USB-kabel. De bridge maakt van elke meting een vloeiende beweging over één meetperiode (16 ms), plus deze extra afvlakking. Meer is rustiger maar reageert later.");
        CalibrationHeading.Text=L.Text("Gyro calibration","Gyrokalibratie");
        CalibrateRest.Content=L.Text("Calibrate at rest","Kalibreren in rust");
        CalibrateTurns.Content=L.Text("Measure scale (3 turns)","Schaal meten (3 draaien)");
        CalibrationApply.Content=L.Text("Apply","Toepassen");
        CalibrationCancel.Content=L.Text("Cancel","Annuleren");
        CalibrationReset.Content=L.Text("Reset to defaults","Standaardwaarden");
        CalibrationNote.Text=L.Text("The defaults were measured on a G7 Pro and suit most controllers. At rest: lay the controller flat on a table and do not touch it for 2 seconds. Scale: lay it flat against a straight edge, turn it exactly 360 degrees on the table three times, holding it still for a second after each turn. Afterwards run Steam's gyro calibration with the controller flat (Steam > Settings > Controller > Calibration).","De standaardwaarden zijn gemeten op een G7 Pro en passen bij de meeste controllers. In rust: leg de controller plat op tafel en raak hem 2 seconden niet aan. Schaal: leg hem plat tegen een rechte rand, draai hem drie keer precies 360 graden op tafel en houd hem na elke draai een seconde stil. Voer daarna de gyrokalibratie van Steam uit met de controller plat (Steam > Instellingen > Controller > Kalibratie).");
        Rumble.Content=L.Text("Test rumble (0.4 s)","Triltest (0,4 s)");
        RumbleResult.Text=L.Text("The test briefly vibrates both main motors.","De test laat beide hoofdmotoren kort trillen.");
        PadHeading.Text=L.Text("Stored in the controller","Opgeslagen in de controller");
        RateLabel.Text=L.Text("Polling rate","Pollingfrequentie");
        RateBox.Items.Add("250 Hz");RateBox.Items.Add("500 Hz");
        // Shown when Nexus set it, never chosen here (see PadProtocol.IsAllowed).
        RateBox.Items.Add(new ComboBoxItem{Content="1000 Hz",IsEnabled=false});
        PadVibrationLabel.Text=L.Text("Motor strength","Motorsterkte");
        foreach(int level in PadProtocol.Levels)PadVibrationBox.Items.Add(level==0?L.Text("Off","Uit"):$"{level}%");
        SleepLabel.Text=L.Text("Sleep after","Slaapstand na");
        foreach(int minutes in PadProtocol.SleepChoices)SleepBox.Items.Add($"{minutes} min");
        DockLightLabel.Text=L.Text("Dock light","Dockverlichting");
        foreach(int level in PadProtocol.Levels)DockLightBox.Items.Add(level==0?L.Text("Off","Uit"):$"{level}%");
        DockAutoBox.Content=L.Text("Wake the controller when lifted from the dock","Controller wekken bij optillen uit het dock");
        PadRefresh.Content=L.Text("Read again","Opnieuw lezen");
        PadNote.Text=L.Text("These settings are saved in the controller, so they also apply without the bridge. Polling rate and motor strength belong to the active profile on the controller. Every change is read back to confirm it. 1000 Hz can only be set in Nexus: it changes how the receiver appears in Windows, and the bridge's gyro data stays at about 62 Hz either way.","Deze instellingen worden in de controller opgeslagen en gelden dus ook zonder de bridge. Pollingfrequentie en motorsterkte horen bij het actieve profiel op de controller. Elke wijziging wordt teruggelezen ter controle. 1000 Hz kan alleen in Nexus: het verandert hoe de ontvanger zich in Windows meldt, en de gyrogegevens van de bridge blijven hoe dan ook rond 62 Hz.");
        WindowHeading.Text=L.Text("Window and start-up","Venster en opstarten");
        LanguageLabel.Text=L.Text("Language","Taal");
        LanguageBox.Items.Add(L.Text("Windows language","Windows-taal"));
        // Language names stay in their own language, so they read right in any interface.
        LanguageBox.Items.Add("Polski");LanguageBox.Items.Add("English");LanguageBox.Items.Add("Nederlands");
        RestartNote.Text=L.Text("The new language is used after the app restarts. Restarting briefly stops the bridge.","De nieuwe taal wordt gebruikt nadat de app opnieuw is gestart. Herstarten stopt de bridge kort.");
        RestartButton.Content=L.Text("Restart now","Nu herstarten");
        AutostartBox.Content=L.Text("Start with Windows","Starten met Windows");
        AutostartNote.Text=L.Text("Starts G7 InputBridge in the tray when you sign in; the bridge connects as soon as you turn on the controller.","Start G7 InputBridge in het systeemvak bij het aanmelden; de bridge verbindt zodra je de controller aanzet.");
        HideWhenReady.Content=L.Text("Hide the window when the controller is ready","Venster verbergen zodra de controller klaar is");
        MinimizeToTray.Content=L.Text("Minimize to the tray instead of the taskbar","Minimaliseren naar het systeemvak in plaats van de taakbalk");
        WindowNote.Text=L.Text("The bridge keeps working while the window is hidden; open it again from the tray icon.","De bridge blijft werken als het venster verborgen is; open het weer via het systeemvakpictogram.");
        UpdatesHeading.Text=L.Text("Updates","Updates");
        VersionText.Text=string.Format(L.Text("Installed version: {0}","Geïnstalleerde versie: {0}"),Updater.Current.ToString(3));
        CheckAtStart.Content=L.Text("Check for updates when the app starts (once a day)","Bij het starten op updates controleren (eenmaal per dag)");
        CheckNow.Content=L.Text("Check now","Nu controleren");
        Install.Content=L.Text("Download and install","Downloaden en installeren");
        UpdateNote.Text=string.Format(L.Text("Updates come from the GitHub releases of {0}. The installer is checked against the published SHA-256 before it starts.","Updates komen uit de GitHub-releases van {0}. De installer wordt vóór het starten gecontroleerd met de gepubliceerde SHA-256."),UpdateCheck.Repository);
        DiagnosticsHeading.Text=L.Text("Diagnostics","Diagnose");
        Save.Content=L.Text("Save diagnostics","Diagnose opslaan");
        OpenLogs.Content=L.Text("Open log folder","Logmap openen");
        DiagnosticsNote.Text=L.Text("Diagnostics contain device identifiers and recent service messages; review them before sharing.","De diagnose bevat apparaat-ID's en recente dienstberichten; bekijk die voordat je ze deelt.");
        AboutHeading.Text=L.Text("About","Over");
        About.Inlines.Add(new Run($"G7 InputBridge {Updater.Current.ToString(3)} · Rayekkk · "));
        var link=new Hyperlink(new Run("GitHub")){NavigateUri=new Uri("https://github.com/"+UpdateCheck.Repository)};
        link.RequestNavigate+=(_,e)=>{Open(e.Uri.AbsoluteUri);e.Handled=true;};
        About.Inlines.Add(link);
        About.Inlines.Add(new Run(" · "+L.Text("based on G7 Bridge by link007113 (MIT)","gebaseerd op G7 Bridge van link007113 (MIT)")));
    }

    private Window Owner=>Window.GetWindow(this);

    internal void Attach(MainWindow owner,bool previewOnly)
    {
        main=owner;preview=previewOnly;
        var preferences=AppPreferences.Load();
        CheckAtStart.IsChecked=preferences.CheckAtStart;HideWhenReady.IsChecked=preferences.HideWhenReady;MinimizeToTray.IsChecked=preferences.MinimizeToTray;
        LanguageBox.SelectedIndex=Math.Max(0,Array.IndexOf(Languages,preferences.Language));
        if(preview){
            AutostartBox.IsChecked=true;Vibration.SelectedIndex=3;Vibration.IsEnabled=Rumble.IsEnabled=true;
            Smoothing.SelectedIndex=Array.IndexOf(ServiceCommands.GyroReconstructionSteps,(int)new BridgeSettings().GyroReconstructionMilliseconds);Smoothing.IsEnabled=true;
            RefreshCalibration(new GyroCalibrationStatus{Step=CalibrationStep.Turning,Turns=1,CountsPerDps=new BridgeSettings().GyroCountsPerDps,AlignXDegrees=new BridgeSettings().GyroAlignXDegrees});
            RefreshPad(new PadInfo{Access=PadAccess.Ready,Firmware="2.4.4",Profile=1,ReportRate=1,VibrationLeft=75,VibrationRight=75,DockLight=50,DockAuto=1,SleepMinutes=10});
            ShowRelease(new(new(1,1,0),"v1.1.0","G7InputBridge-1.1.0-Setup-x64.exe",UpdateCheck.ReleasesPage,null,UpdateCheck.ReleasesPage,""));
            return;
        }
        SyncAutostart();Refresh();
        AutostartBox.Click+=(_,_)=>{MainWindow.TrySetAutostart(AutostartBox.IsChecked==true,Owner);SyncAutostart();};
        Vibration.SelectionChanged+=async(_,_)=>{
            if(syncing || Vibration.SelectedIndex<0)return;
            await main.SetVibrationAsync(VibrationLevels[Vibration.SelectedIndex]);
        };
        Smoothing.SelectionChanged+=async(_,_)=>{
            if(syncing || Smoothing.SelectedIndex<0)return;
            await main.SetGyroReconstructionAsync(ServiceCommands.GyroReconstructionSteps[Smoothing.SelectedIndex]);
        };
        Rumble.Click+=async(_,_)=>{Rumble.IsEnabled=false;RumbleResult.Text=L.Text("Testing both main motors…","Beide hoofdmotoren testen…");RumbleResult.Text=await main.TestRumbleAsync();Refresh();};
        CheckAtStart.Click+=(_,_)=>Update(p=>p.CheckAtStart=CheckAtStart.IsChecked==true);
        HideWhenReady.Click+=(_,_)=>Update(p=>p.HideWhenReady=HideWhenReady.IsChecked==true);
        MinimizeToTray.Click+=(_,_)=>Update(p=>p.MinimizeToTray=MinimizeToTray.IsChecked==true);
        string started=preferences.Language;
        LanguageBox.SelectionChanged+=(_,_)=>{
            if(LanguageBox.SelectedIndex<0)return;
            string chosen=Languages[LanguageBox.SelectedIndex];
            Update(p=>p.Language=chosen);
            RestartRow.Visibility=chosen==started?Visibility.Collapsed:Visibility.Visible;
        };
        RestartButton.Click+=(_,_)=>main.RestartApp();
        CalibrateRest.Click+=async(_,_)=>await main.SendCalibrationAsync(ServiceCommands.GyroRestCalibrate);
        CalibrateTurns.Click+=async(_,_)=>await main.SendCalibrationAsync(ServiceCommands.GyroScaleCalibrate);
        CalibrationApply.Click+=async(_,_)=>await main.SendCalibrationAsync(ServiceCommands.GyroCalibrationApply);
        CalibrationCancel.Click+=async(_,_)=>await main.SendCalibrationAsync(ServiceCommands.GyroCalibrationCancel);
        CalibrationReset.Click+=async(_,_)=>await main.SendCalibrationAsync(ServiceCommands.GyroCalibrationReset);
        void Choice(ComboBox box,PadSetting setting,int[] values)=>box.SelectionChanged+=async(_,_)=>{
            if(syncing || box.SelectedIndex<0 || box.SelectedIndex>=values.Length)return;
            await main.SendPadCommandAsync(PadCommands.Code(setting,values[box.SelectedIndex]));
        };
        Choice(RateBox,PadSetting.ReportRate,[0,1]);Choice(PadVibrationBox,PadSetting.Vibration,PadProtocol.Levels);
        Choice(SleepBox,PadSetting.Sleep,PadProtocol.SleepChoices);Choice(DockLightBox,PadSetting.DockLight,PadProtocol.Levels);
        DockAutoBox.Click+=async(_,_)=>await main.SendPadCommandAsync(PadCommands.Code(PadSetting.DockAuto,DockAutoBox.IsChecked==true?1:0));
        PadRefresh.Click+=async(_,_)=>await main.SendPadCommandAsync(PadCommands.Refresh);
        CheckNow.Click+=async(_,_)=>await CheckAsync();
        Install.Click+=async(_,_)=>await InstallAsync();
        Save.Click+=(_,_)=>main.Export(Owner);
        OpenLogs.Click+=(_,_)=>Open(ServiceFiles.DirectoryPath);
    }
    private static void Update(Action<AppPreferences> change){var p=AppPreferences.Load();change(p);p.Save();}

    // Called by the main window on every status refresh.
    internal void Refresh()
    {
        if(preview || main is null)return;
        Vibration.IsEnabled=main.RumblePercent is not null;
        Smoothing.IsEnabled=main.GyroReconstructionMs is not null;
        if(main.GyroReconstructionMs is int smoothing && !Smoothing.IsDropDownOpen) {
            int index=Array.IndexOf(ServiceCommands.GyroReconstructionSteps,smoothing);
            if(Smoothing.SelectedIndex!=index){syncing=true;Smoothing.SelectedIndex=index;syncing=false;}
        }
        Rumble.IsEnabled=main.CanTestRumble;
        if(main.RumblePercent is int percent && !Vibration.IsDropDownOpen) {
            int index=Array.IndexOf(VibrationLevels,VibrationLevels.MinBy(level=>Math.Abs(level-percent)));
            if(Vibration.SelectedIndex!=index){syncing=true;Vibration.SelectedIndex=index;syncing=false;}
        }
        if(main.AvailableUpdate is { } latest && release is null)ShowRelease(latest);
        RefreshPad(main.Pad);
        RefreshCalibration(main.GyroCalibration);
    }
    private void RefreshCalibration(GyroCalibrationStatus? c)
    {
        bool running=c?.Step is CalibrationStep.Resting or CalibrationStep.Turning;
        CalibrateRest.IsEnabled=CalibrateTurns.IsEnabled=CalibrationReset.IsEnabled=c is not null && !running;
        CalibrationCancel.Visibility=c?.Step is CalibrationStep.Resting or CalibrationStep.Turning or CalibrationStep.Proposed?Visibility.Visible:Visibility.Collapsed;
        CalibrationApply.Visibility=c is {Step:CalibrationStep.Proposed,Issue:CalibrationIssue.None}?Visibility.Visible:Visibility.Collapsed;
        if(c is null){CalibrationValues.Text=L.Text("Available while the bridge is active and the controller is on.","Beschikbaar als de bridge actief is en de controller aanstaat.");CalibrationStatus.Text="";return;}
        double drift=c.Bias.Max(Math.Abs)/c.CountsPerDps;
        CalibrationValues.Text=string.Format(L.Text("Scale {0:0.000} per deg/s · gyro tilt {1:0.0}° · drift {2:0.00}°/s","Schaal {0:0.000} per °/s · gyrokanteling {1:0.0}° · drift {2:0.00}°/s"),c.CountsPerDps,c.AlignXDegrees,drift)+
            (c.Preset?" · "+L.Text("defaults","standaard"):"");
        CalibrationStatus.Text=(c.Step,c.Issue) switch {
            (CalibrationStep.Resting,_)=>L.Text("Keep the controller flat on the table and untouched…","Houd de controller plat op tafel en raak hem niet aan…"),
            (CalibrationStep.Turning,CalibrationIssue.NotFlat)=>L.Text("That turn was not flat on the table, so the count starts again: turn 1 of 3.","Die draai was niet plat op tafel, dus de telling begint opnieuw: draai 1 van 3."),
            (CalibrationStep.Turning,_)=>string.Format(L.Text("Turn {0} of 3: turn the controller flat on the table by exactly 360 degrees, then hold it still for a second.","Draai {0} van 3: draai de controller plat op tafel precies 360 graden en houd hem daarna een seconde stil."),c.Turns+1),
            (CalibrationStep.Proposed,_)=>string.Format(L.Text("Measured: scale {0:0.000} (default {1:0.000}), gyro tilt {2:0.0}° (default {3:0.0}°). Apply to use it.","Gemeten: schaal {0:0.000} (standaard {1:0.000}), gyrokanteling {2:0.0}° (standaard {3:0.0}°). Pas toe om het te gebruiken."),
                c.ProposedCountsPerDps,new BridgeSettings().GyroCountsPerDps,c.ProposedAlignXDegrees,new BridgeSettings().GyroAlignXDegrees),
            (CalibrationStep.Done,_)=>L.Text("Saved. Now run Steam's gyro calibration with the controller flat on the table.","Opgeslagen. Voer nu de gyrokalibratie van Steam uit met de controller plat op tafel."),
            (CalibrationStep.Failed,CalibrationIssue.Timeout)=>L.Text("The controller moved or was not flat. Nothing was changed; try again with it lying on a table.","De controller bewoog of lag niet plat. Er is niets gewijzigd; probeer opnieuw met de controller op tafel."),
            (CalibrationStep.Failed,CalibrationIssue.BiasTooLarge)=>L.Text("The drift is far larger than normal. Nothing was changed; turn the controller off and on, then try again.","De drift is veel groter dan normaal. Er is niets gewijzigd; zet de controller uit en weer aan en probeer opnieuw."),
            (CalibrationStep.Failed,CalibrationIssue.NotSaved)=>L.Text("The calibration works now but could not be saved, so it is lost when the bridge restarts. Save diagnostics for details.","De kalibratie werkt nu, maar kon niet worden opgeslagen en gaat verloren als de bridge herstart. Sla de diagnose op voor details."),
            (CalibrationStep.Failed,CalibrationIssue.Inconsistent)=>L.Text("The three turns did not agree. Nothing was changed; try again, turning exactly 360 degrees against a straight edge.","De drie draaien kwamen niet overeen. Er is niets gewijzigd; probeer opnieuw en draai precies 360 graden langs een rechte rand."),
            (CalibrationStep.Failed,_)=>L.Text("The result is outside the range expected for this controller. Nothing was changed.","Het resultaat valt buiten het bereik voor deze controller. Er is niets gewijzigd."),
            _=>""
        };
    }
    private void RefreshPad(PadInfo? info)
    {
        bool working=info?.Access is PadAccess.Reading or PadAccess.Saving;
        bool known=info is not null && info.Profile!=0;
        PadRows.IsEnabled=DockAutoBox.IsEnabled=known && !working;
        PadRefresh.IsEnabled=info is not null && !working;
        PadStatus.Text=info switch {
            null=>L.Text("Available while the bridge is active and the controller is on.","Beschikbaar als de bridge actief is en de controller aanstaat."),
            {Access:PadAccess.None or PadAccess.Reading}=>L.Text("Reading the controller settings…","Controllerinstellingen lezen…"),
            {Access:PadAccess.Saving}=>L.Text("Saving in the controller…","Opslaan in de controller…"),
            {Access:PadAccess.Failed}=>L.Text("The controller did not answer or did not keep the value. Nothing else was changed; see the log for details.","De controller antwoordde niet of hield de waarde niet vast. Er is verder niets gewijzigd; zie het logboek voor details."),
            _=>string.Format(L.Text("Firmware {0} · profile {1}","Firmware {0} · profiel {1}"),info.Firmware.Length==0?"?":info.Firmware,info.Profile)
        };
        if(info is {ButtonsChecked:true} && !working) {
            var fast=main!.FastButtons;
            PadStatus.Text+="\n"+(fast==ButtonRace.Standard?L.Text("Faster buttons: all standard buttons come straight from Windows.","Snellere knoppen: alle standaardknoppen komen rechtstreeks van Windows."):
                fast==0?L.Text("Faster buttons: off, because the controller profile remaps them.","Snellere knoppen: uit, omdat het controllerprofiel ze omzet."):
                string.Format(L.Text("Faster buttons: on, except {0} (remapped on the controller).","Snellere knoppen: aan, behalve {0} (omgezet op de controller)."),ButtonRace.Standard&~fast));
        }
        if(info is null || working)return;
        syncing=true;
        Select(RateBox,info.ReportRate is >=0 and <=2?info.ReportRate:-1);
        Select(PadVibrationBox,info.VibrationLeft==info.VibrationRight?Array.IndexOf(PadProtocol.Levels,info.VibrationLeft):-1);
        Select(SleepBox,Array.IndexOf(PadProtocol.SleepChoices,info.SleepMinutes));
        Select(DockLightBox,Array.IndexOf(PadProtocol.Levels,info.DockLight));
        DockAutoBox.IsChecked=info.DockAuto==1;
        syncing=false;
    }
    private static void Select(ComboBox box,int index){if(!box.IsDropDownOpen && box.SelectedIndex!=index)box.SelectedIndex=index;}
    private void SyncAutostart()
    {
        try {AutostartBox.IsChecked=Autostart.Enabled;AutostartBox.IsEnabled=Autostart.Available;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {AutostartBox.IsEnabled=false;}
        if(!AutostartBox.IsEnabled)AutostartNote.Text=L.Text("Start with Windows is only available for the installed app.","Starten met Windows kan alleen voor de geïnstalleerde app.");
    }

    private async Task CheckAsync()
    {
        if(busy || main is null)return;
        busy=true;CheckNow.IsEnabled=false;UpdateStatus.Text=L.Text("Checking GitHub…","GitHub controleren…");
        try {
            using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var latest=await Updater.LatestAsync(cancel.Token);
            Update(p=>p.LastCheck=DateTimeOffset.Now);
            if(latest is null){UpdateStatus.Text=L.Text("No published release was found.","Geen gepubliceerde release gevonden.");Install.Visibility=Visibility.Collapsed;}
            else if(UpdateCheck.IsNewer(Updater.Current,latest.Version)){ShowRelease(latest);main.ShowUpdate(latest);}
            else {UpdateStatus.Text=L.Text("You have the latest version.","Je hebt de nieuwste versie.");Install.Visibility=Visibility.Collapsed;}
        } catch(Exception ex) when(ex is System.Net.Http.HttpRequestException or OperationCanceledException or JsonException) {
            UpdateStatus.Text=L.Text("GitHub could not be reached: ","GitHub is niet bereikbaar: ")+ex.Message;
        } finally {busy=false;CheckNow.IsEnabled=true;}
    }
    private void ShowRelease(ReleaseInfo latest)
    {
        release=latest;
        UpdateStatus.Text=string.Format(L.Text("Version {0} is available.","Versie {0} is beschikbaar."),latest.Version.ToString(3));
        Install.Visibility=Visibility.Visible;
    }
    private async Task InstallAsync()
    {
        if(busy || release is null || main is null)return;
        var answer=System.Windows.MessageBox.Show(Owner,string.Format(L.Text("Download and install version {0}? G7 InputBridge closes and the controller is released while the installer runs.","Versie {0} downloaden en installeren? G7 InputBridge sluit en de controller wordt vrijgegeven tijdens de installatie."),release.Version.ToString(3)),"G7 InputBridge",MessageBoxButton.OKCancel,MessageBoxImage.Question);
        if(answer!=MessageBoxResult.OK)return;
        busy=true;Install.IsEnabled=CheckNow.IsEnabled=false;
        try {
            var progress=new Progress<double>(f=>UpdateStatus.Text=string.Format(L.Text("Downloading… {0:0}%","Downloaden… {0:0}%"),f*100));
            using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(10));
            string installer=await Updater.DownloadAsync(release,progress,cancel.Token);
            UpdateStatus.Text=L.Text("Starting the installer…","Installer starten…");
            main.InstallAndExit(installer);
        } catch(Exception ex) when(ex is System.Net.Http.HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception) {
            UpdateStatus.Text=L.Text("The update failed: ","De update is mislukt: ")+ex.Message;
            Install.IsEnabled=CheckNow.IsEnabled=true;
        } finally {busy=false;}
    }
    private static void Open(string target)
    {
        try {Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
        catch(Exception ex) when(ex is Win32Exception or InvalidOperationException) { }
    }
}
