using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using G7Bridge.Core;
using L = G7Bridge.Core.UiLanguage;

namespace G7Bridge.Windows;

// General options, updates, diagnostics and About. The service state comes from the
// main window, which owns the service connection.
public partial class SettingsWindow : Window
{
    private static readonly int[] VibrationLevels=[0,25,50,75,100];
    private readonly MainWindow main;
    private readonly bool preview;
    private bool syncing,busy;
    private ReleaseInfo? release;

    internal SettingsWindow(MainWindow main,bool preview=false)
    {
        InitializeComponent();
        this.main=main;this.preview=preview;
        Title=TitleText.Text=L.Text("Settings","Instellingen");
        GeneralHeading.Text=L.Text("General","Algemeen");
        AutostartBox.Content=L.Text("Start with Windows","Starten met Windows");
        AutostartNote.Text=L.Text("Starts G7 InputBridge in the tray when you sign in; the bridge connects as soon as you turn on the controller.","Start G7 InputBridge in het systeemvak bij het aanmelden; de bridge verbindt zodra je de controller aanzet.");
        VibrationLabel.Text=L.Text("Vibration strength","Trilsterkte");
        foreach(int level in VibrationLevels)Vibration.Items.Add(level==0?L.Text("Off","Uit"):$"{level}%");
        Rumble.Content=L.Text("Test rumble (0.4 s)","Triltest (0,4 s)");
        RumbleResult.Text=L.Text("The test briefly vibrates both main motors.","De test laat beide hoofdmotoren kort trillen.");
        UpdatesHeading.Text=L.Text("Updates","Updates");
        VersionText.Text=string.Format(L.Text("Installed version: {0}","Geïnstalleerde versie: {0}"),Updater.Current.ToString(3));
        CheckAtStart.Content=L.Text("Check for updates when the app starts (once a day)","Bij het starten op updates controleren (eenmaal per dag)");
        CheckNow.Content=L.Text("Check now","Nu controleren");
        Install.Content=L.Text("Download and install","Downloaden en installeren");
        UpdateNote.Text=L.Text("Updates come from the GitHub releases of Rayekkk/G7Bridge. The installer is checked against the published SHA-256 before it starts.","Updates komen uit de GitHub-releases van Rayekkk/G7Bridge. De installer wordt vóór het starten gecontroleerd met de gepubliceerde SHA-256.");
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
        release=main.AvailableUpdate;
        var preferences=UpdatePreferences.Load();CheckAtStart.IsChecked=preferences.CheckAtStart;
        if(preview){
            AutostartBox.IsChecked=true;Vibration.SelectedIndex=3;Vibration.IsEnabled=Rumble.IsEnabled=true;
            ShowRelease(new(new(1,1,0),"v1.1.0","G7InputBridge-1.1.0-Setup-x64.exe",UpdateCheck.ReleasesPage,null,UpdateCheck.ReleasesPage,""));
            return;
        }
        SyncAutostart();Refresh();
        if(release is not null)ShowRelease(release);
        AutostartBox.Click+=(_,_)=>{MainWindow.TrySetAutostart(AutostartBox.IsChecked==true,this);SyncAutostart();};
        Vibration.SelectionChanged+=async(_,_)=>{
            if(syncing || Vibration.SelectedIndex<0)return;
            await main.SetVibrationAsync(VibrationLevels[Vibration.SelectedIndex]);
        };
        Rumble.Click+=async(_,_)=>{Rumble.IsEnabled=false;RumbleResult.Text=L.Text("Testing both main motors…","Beide hoofdmotoren testen…");RumbleResult.Text=await main.TestRumbleAsync();Refresh();};
        CheckAtStart.Click+=(_,_)=>{var p=UpdatePreferences.Load();p.CheckAtStart=CheckAtStart.IsChecked==true;p.Save();};
        CheckNow.Click+=async(_,_)=>await CheckAsync();
        Install.Click+=async(_,_)=>await InstallAsync();
        Save.Click+=(_,_)=>main.Export(this);
        OpenLogs.Click+=(_,_)=>Open(ServiceFiles.DirectoryPath);
    }

    // Called by the main window on every status refresh.
    internal void Refresh()
    {
        if(preview)return;
        Vibration.IsEnabled=main.RumblePercent is not null;
        Rumble.IsEnabled=main.CanTestRumble;
        if(main.RumblePercent is int percent && !Vibration.IsDropDownOpen) {
            int index=Array.IndexOf(VibrationLevels,VibrationLevels.MinBy(level=>Math.Abs(level-percent)));
            if(Vibration.SelectedIndex!=index){syncing=true;Vibration.SelectedIndex=index;syncing=false;}
        }
    }
    private void SyncAutostart()
    {
        try {AutostartBox.IsChecked=Autostart.Enabled;AutostartBox.IsEnabled=Autostart.Available;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {AutostartBox.IsEnabled=false;}
        if(!AutostartBox.IsEnabled)AutostartNote.Text=L.Text("Start with Windows is only available for the installed app.","Starten met Windows kan alleen voor de geïnstalleerde app.");
    }

    private async Task CheckAsync()
    {
        if(busy)return;
        busy=true;CheckNow.IsEnabled=false;UpdateStatus.Text=L.Text("Checking GitHub…","GitHub controleren…");
        try {
            using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var latest=await Updater.LatestAsync(cancel.Token);
            var p=UpdatePreferences.Load();p.LastCheck=DateTimeOffset.Now;p.Save();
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
        if(busy || release is null)return;
        var answer=System.Windows.MessageBox.Show(this,string.Format(L.Text("Download and install version {0}? G7 InputBridge closes and the controller is released while the installer runs.","Versie {0} downloaden en installeren? G7 InputBridge sluit en de controller wordt vrijgegeven tijdens de installatie."),release.Version.ToString(3)),"G7 InputBridge",MessageBoxButton.OKCancel,MessageBoxImage.Question);
        if(answer!=MessageBoxResult.OK)return;
        busy=true;Install.IsEnabled=CheckNow.IsEnabled=false;
        try {
            var progress=new Progress<double>(f=>UpdateStatus.Text=string.Format(L.Text("Downloading… {0:0}%","Downloaden… {0:0}%"),f*100));
            using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(10));
            string installer=await Updater.DownloadAsync(release,progress,cancel.Token);
            UpdateStatus.Text=L.Text("Starting the installer…","Installer starten…");
            main.InstallAndExit(installer);
        } catch(Exception ex) when(ex is System.Net.Http.HttpRequestException or OperationCanceledException or IOException or InvalidDataException or Win32Exception) {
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
