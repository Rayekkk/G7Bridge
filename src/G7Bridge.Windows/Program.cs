using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using G7Bridge.Core;

namespace G7Bridge.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        UiLanguage.Initialize(CultureInfo.CurrentUICulture);
        if (args is ["--service"])
        {
            UiLanguage.Initialize(CultureInfo.InvariantCulture);
            System.ServiceProcess.ServiceBase.Run(new ControllerService());
            return 0;
        }
        if (args is ["--prepare-setup"] or ["--configure-service"] or ["--uninstall-service"] || args is ["--install-service", _])
        {
            try
            {
                if (args is ["--install-service", var ownerSid]) return ServiceSetup.Install(ownerSid).GetAwaiter().GetResult();
                if (args[0]=="--configure-service") return ServiceSetup.ConfigureMachine().GetAwaiter().GetResult();
                if (args[0]=="--uninstall-service") ServiceSetup.Uninstall().GetAwaiter().GetResult();
                else ServiceSetup.Prepare();
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    string path=IsAdmin?ServiceFiles.DirectoryPath:SettingsStore.DirectoryPath;
                    Directory.CreateDirectory(path);
                    File.WriteAllText(Path.Combine(path,"setup-error.txt"),ex.ToString());
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return 1;
            }
        }
        // The language chosen in Settings wins over the Windows display language.
        if (AppPreferences.Load().Language is ("en" or "pl" or "nl") and var chosen)
            UiLanguage.Initialize(CultureInfo.GetCultureInfo(chosen));
        // Only the non-interactive layout helper accepts a language override.
        bool trayOnly=args is [AutostartEntry.TrayArgument];
        // --restart: started by the app itself (language change); waits for the old instance.
        bool restart=args is ["--restart"];
        if (args is ["--render-ui", _, var language] && language is "en" or "nl" or "pl")
            UiLanguage.Initialize(CultureInfo.GetCultureInfo(language));
        else if (args.Length!=0 && !trayOnly && !restart && args is not ["--render-ui", _]) return 2;

        ApplicationConfiguration.Initialize();
        // The tray menu follows the Windows light/dark setting like the WPF window.
        System.Windows.Forms.Application.SetColorMode(SystemColorMode.System);
        var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown,ThemeMode=System.Windows.ThemeMode.System};
        if (args.Length>=2 && args[0]=="--render-ui")
        {
            // Optional G7BRIDGE_THEME=Light|Dark renders one theme regardless of the Windows setting.
            if(Environment.GetEnvironmentVariable("G7BRIDGE_THEME") is "Light" or "Dark")
                app.ThemeMode=new System.Windows.ThemeMode(Environment.GetEnvironmentVariable("G7BRIDGE_THEME")!);
            var preview=new MainWindow(startAutomatically:false);
            preview.RenderPreview(args[1]);
            TrayIcons.RenderSheet(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!,Path.GetFileNameWithoutExtension(args[1])+"-tray.png"));
            return 0;
        }
        using var mutex=new Mutex(false,"Local\\G7InputBridge");
        bool owner;
        try { owner=mutex.WaitOne(restart?TimeSpan.FromSeconds(30):TimeSpan.Zero); }
        catch (AbandonedMutexException) { owner=true; } // the previous instance ended without releasing it
        if (!owner)
        {
            // A sign-in start never brings an already running window forward.
            if (trayOnly) return 0;
            try { using var show=EventWaitHandle.OpenExisting(MainWindow.ShowSignal); show.Set(); return 0; }
            catch (WaitHandleCannotBeOpenedException)
            {
                MessageBox.Show(UiLanguage.Text("G7 InputBridge is already in the system tray.","G7 InputBridge staat al in het systeemvak."),"G7 InputBridge");
                return 1;
            }
        }
        _=new MainWindow(trayOnly:trayOnly);
        app.Run();
        return 0;
    }

    internal static bool IsAdmin=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    internal static bool DeveloperModeEnabled
    {
        get
        {
            try { return Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense",null) is int value && value==1; }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
    internal static Process? StartElevated(string arguments,ProcessWindowStyle windowStyle=ProcessWindowStyle.Hidden)=>Process.Start(new ProcessStartInfo
    { FileName=Environment.ProcessPath!,Arguments=arguments,UseShellExecute=true,Verb="runas",WindowStyle=windowStyle });
}
