using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using G7Bridge.Core;
using Microsoft.Win32;

namespace G7Bridge.Windows;

internal static class ServiceSetup
{
    internal static string InstallDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "G7 InputBridge");
    private static string Executable => Path.Combine(InstallDirectory, "G7InputBridge.exe");
    private static string ExpectedCommand => $"\"{Executable}\" --service";

    // Inno owns files and shortcuts. Local users get query, start, stop, pause and control-code rights,
    // including when another administrator supplies the installation credentials.
    internal static Task<int> ConfigureMachine() => Install("S-1-5-32-545", copyPackage:false, createShortcut:false);

    internal static async Task<int> Install(string ownerSid, bool copyPackage=true, bool createShortcut=true)
    {
        RequireAdmin();
        var owner = new SecurityIdentifier(ownerSid);
        bool existed = OwnServiceExists();
        Prepare();
        string source = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        Directory.CreateDirectory(InstallDirectory);
        Directory.CreateDirectory(ServiceFiles.DirectoryPath);
        SecureDirectory(InstallDirectory, new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        SecureDirectory(ServiceFiles.DirectoryPath, owner);
        if (copyPackage && !string.Equals(source, InstallDirectory, StringComparison.OrdinalIgnoreCase))
        {
            string manifest = Path.Combine(source, "package-files.json");
            var files = JsonSerializer.Deserialize<string[]>(File.ReadAllText(manifest)) ?? throw new IOException("The package file manifest is missing.");
            foreach (string relative in files)
            {
                string from = Path.GetFullPath(Path.Combine(source, relative));
                string to = Path.GetFullPath(Path.Combine(InstallDirectory, relative));
                if (!from.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    !to.StartsWith(InstallDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Invalid package path.");
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                for (int attempt=0;;attempt++)
                {
                    try { File.Copy(from, to, true); break; }
                    catch (IOException) when (attempt<20) { await Task.Delay(100); }
                }
            }
            File.Copy(manifest, Path.Combine(InstallDirectory, "package-files.json"), true);
        }

        bool restartRequired = false;
        var hide = new Nefarius.Drivers.HidHide.HidHideControlService();
        if (!hide.IsInstalled)
        {
            string driver = Path.Combine(InstallDirectory, "drivers", "HidHide_1.5.230_x64.exe");
            using (var file = File.OpenRead(driver))
                if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) != "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6")
                    throw new IOException("HidHide does not match the pinned signed release.");
            using var setup = Process.Start(new ProcessStartInfo(driver) { Arguments="/exenoui /qn /norestart", UseShellExecute=false, CreateNoWindow=true })
                ?? throw new IOException("Could not start the HidHide installer.");
            await setup.WaitForExitAsync();
            if (setup.ExitCode is not 0 and not 3010) throw new IOException("HidHide installer exit code: " + setup.ExitCode);
            restartRequired = setup.ExitCode == 3010;
        }
        // The app's side-by-side GameInputRedist.dll needs the GameInput redistributable service.
        // Install it only when the PC has none: upgrading a running one makes Microsoft's MSI wait
        // for GameInputRedistService to stop, which can hang until Windows restarts.
        if (InstalledGameInput() is null)
        {
            string msi = Path.Combine(InstallDirectory, "drivers", "GameInputRedist-4.1.315.msi");
            using (var file = File.OpenRead(msi))
                if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) != "56DEF8990942132E8C966D47241FD81CA5E20A7A5FAEC46993595F0ED85B39DD")
                    throw new IOException("GameInput does not match the pinned signed release.");
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe")) { UseShellExecute=false, CreateNoWindow=true };
            foreach (string argument in new[] { "/i", msi, "/qn", "/norestart" }) start.ArgumentList.Add(argument);
            using var redist = Process.Start(start) ?? throw new IOException("Could not start the GameInput installer.");
            // Never let setup hang without an answer: after 5 minutes report it instead.
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
                try { await redist.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { throw new IOException("The Microsoft GameInput installer did not finish within 5 minutes. Restart Windows, then run this setup again."); }
            if (redist.ExitCode is not 0 and not 3010) throw new IOException("GameInput installer exit code: " + redist.ExitCode);
            restartRequired |= redist.ExitCode == 3010;
        }
        // The signed USB/IP backend, never HIDMaestro's UMDF/certificate installer.
        HIDMaestro.HMContext.InstallUsbipBackend();
        restartRequired |= !new Nefarius.Drivers.HidHide.HidHideControlService().IsOperational;

        var config = new ServiceConfiguration();
        if (File.Exists(ServiceFiles.ConfigurationPath))
            try { config = JsonSerializer.Deserialize<ServiceConfiguration>(File.ReadAllText(ServiceFiles.ConfigurationPath)) ?? new ServiceConfiguration(); }
            catch (JsonException ex) {
                // A damaged file (power loss mid-write) must not block a repair install; only calibration and preferences are lost.
                File.Move(ServiceFiles.ConfigurationPath, ServiceFiles.ConfigurationPath + ".damaged", true);
                ServiceFiles.Log("Damaged service.json moved to service.json.damaged; defaults restored: " + ex.Message);
            }
        config.OwnerSid = owner.Value;
        config.InputOnly = false;
        ServiceFiles.SaveConfiguration(config);
        if (!existed)
            await Sc("create", ServiceFiles.Name, "binPath=", ExpectedCommand, "start=", "demand", "obj=", "LocalSystem", "DisplayName=", "G7 InputBridge Controller Service");
        // Other local users may query the state (no "not installed" + reinstall); only the owner starts/stops.
        string users = owner.IsWellKnown(WellKnownSidType.BuiltinUsersSid) ? "" : "(A;;CCLCSWLORC;;;BU)";
        await Sc("sdset", ServiceFiles.Name, $"D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;CCLCSWRPWPCR;;;{owner.Value}){users}");
        await Sc("description", ServiceFiles.Name, "GameSir G7 Pro to virtual Steam Controller. Start and stop through G7 InputBridge.");
        // Restart after an unexpected exit (see ControllerService.OnStart); each start recovers leftover hiding rules.
        await Sc("failure", ServiceFiles.Name, "reset=", "86400", "actions=", "restart/5000/restart/30000/restart/60000");
        if (createShortcut) CreateShortcut();
        return restartRequired ? 3010 : 0;
    }

    internal static void Prepare()
    {
        RequireAdmin();
        if (OwnServiceExists())
        {
            using var svc = new ServiceController(ServiceFiles.Name);
            if (svc.Status != ServiceControllerStatus.Stopped)
            {
                if (svc.Status != ServiceControllerStatus.StopPending) svc.Stop(stopDependentServices:false);
                svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(25));
            }
        }
        PhysicalHideLease.Recover(Executable);
    }

    internal static async Task Uninstall()
    {
        RequireAdmin();
        bool existed = OwnServiceExists();
        Prepare();
        if (existed) await Sc("delete", ServiceFiles.Name);
        // Shared drivers and user diagnostics stay; Inno removes its own installed files.
        if (File.Exists(ServiceFiles.StatusPath)) File.Delete(ServiceFiles.StatusPath);
    }

    // The "Microsoft GameInput" redistributable as Windows lists it in Installed apps (newest entry).
    private static Version? InstalledGameInput()
    {
        using var uninstall = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
        if (uninstall is null) return null;
        Version? best = null;
        foreach (string name in uninstall.GetSubKeyNames())
        {
            using var entry = uninstall.OpenSubKey(name);
            if (entry?.GetValue("DisplayName") as string != "Microsoft GameInput") continue;
            if (Version.TryParse(entry.GetValue("DisplayVersion") as string, out var version) && (best is null || version > best)) best = version;
        }
        return best is null ? null : new Version(best.Major, best.Minor, Math.Max(best.Build, 0));
    }

    private static bool OwnServiceExists()
    {
        var image = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + ServiceFiles.Name, "ImagePath", null) as string;
        if (image is null) return false;
        if (!InstallationPolicy.OwnsService(image, Executable))
            throw new IOException("Another service uses the G7 InputBridge service name. It will not be modified.");
        return true;
    }

    private static void RequireAdmin()
    {
        if (!Program.IsAdmin) throw new UnauthorizedAccessException("Administrator rights are required for setup.");
    }

    private static void CreateShortcut()
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new IOException("Windows shortcuts are unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "G7 InputBridge.lnk"));
        try
        {
            link.TargetPath=Executable; link.WorkingDirectory=InstallDirectory;
            link.Description="GameSir G7 Pro to Steam Controller"; link.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    private static void SecureDirectory(string directory, SecurityIdentifier reader)
    {
        var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false);
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var sid in new[] { new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null) })
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(reader, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(directory).SetAccessControl(acl);
    }

    private static async Task Sc(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe"))
        { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start Windows Service Control.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode!=0) throw new IOException("Windows Service Control: " + await output + await error);
    }
}
