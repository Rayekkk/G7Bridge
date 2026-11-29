using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace G7Bridge.Windows;

internal sealed record TrayMenuItem(string Text,Action? Click=null,bool Enabled=true,bool Checked=false,bool Separator=false,IntPtr Bitmap=default)
{
    internal static TrayMenuItem Line=>new("",Separator:true);
}

// Notification-area icon on the Win32 shell API, with the system popup menu.
// Windows 11 draws that menu rounded and, after SetPreferredAppMode, in dark mode
// when the system uses it (as Electron apps such as Discord do).
internal sealed class TrayIcon : IDisposable
{
    private const int CallbackMessage=0x8000+1; // WM_APP+1
    private const int NIM_ADD=0,NIM_MODIFY=1,NIM_DELETE=2,NIM_SETVERSION=4,NOTIFYICON_VERSION_4=4;
    private const int NIF_MESSAGE=0x1,NIF_ICON=0x2,NIF_TIP=0x4,NIF_INFO=0x10,NIF_SHOWTIP=0x80;
    private const int NIIF_WARNING=0x2;
    private const int WM_CONTEXTMENU=0x7B,NIN_SELECT=0x400,NIN_KEYSELECT=0x401;
    private readonly HwndSource window;
    private readonly int taskbarCreated=RegisterWindowMessage("TaskbarCreated");
    private IntPtr icon;
    private string tip="";
    private bool added,disposed;
    internal Func<IReadOnlyList<TrayMenuItem>>? MenuItems {get;set;}
    internal event Action? Activated;

    internal TrayIcon()
    {
        AllowDarkMenus();
        // A hidden top-level popup (not message-only), so the menu can take the foreground.
        window=new HwndSource(new HwndSourceParameters("G7InputBridgeTray"){Width=0,Height=0,WindowStyle=unchecked((int)0x80000000)});
        window.AddHook(Hook);
    }

    // Takes ownership of the HICON.
    internal void Update(IntPtr newIcon,string tooltip)
    {
        if(disposed){DestroyIcon(newIcon);return;}
        var old=icon;icon=newIcon;tip=tooltip.Length>127?tooltip[..127]:tooltip;
        var data=Data(NIF_MESSAGE|NIF_ICON|NIF_TIP|NIF_SHOWTIP);
        if(!added){added=Shell_NotifyIcon(NIM_ADD,ref data);if(added){data.uTimeoutOrVersion=NOTIFYICON_VERSION_4;Shell_NotifyIcon(NIM_SETVERSION,ref data);}}
        else Shell_NotifyIcon(NIM_MODIFY,ref data);
        if(old!=IntPtr.Zero)DestroyIcon(old);
    }

    internal void Notify(string title,string text)
    {
        if(!added || disposed)return;
        var data=Data(NIF_INFO);
        data.szInfoTitle=title.Length>63?title[..63]:title;data.szInfo=text.Length>255?text[..255]:text;data.dwInfoFlags=NIIF_WARNING;
        Shell_NotifyIcon(NIM_MODIFY,ref data);
    }

    private NOTIFYICONDATAW Data(int flags)=>new(){cbSize=Marshal.SizeOf<NOTIFYICONDATAW>(),hWnd=window.Handle,uID=1,uFlags=flags,uCallbackMessage=CallbackMessage,hIcon=icon,szTip=tip};

    private IntPtr Hook(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        if(message==taskbarCreated && added){added=false;Update(CopyIcon(icon),tip);} // Explorer restarted
        else if(message==CallbackMessage) {
            int evt=(int)(lParam.ToInt64()&0xFFFF);
            if(evt is NIN_SELECT or NIN_KEYSELECT)Activated?.Invoke();
            else if(evt==WM_CONTEXTMENU)ShowMenu((short)(wParam.ToInt64()&0xFFFF),(short)((wParam.ToInt64()>>16)&0xFFFF));
            handled=true;
        }
        return IntPtr.Zero;
    }

    private void ShowMenu(int x,int y)
    {
        var items=MenuItems?.Invoke();
        if(items is null || items.Count==0)return;
        IntPtr menu=CreatePopupMenu();
        try {
            for(int i=0;i<items.Count;i++) {
                var item=items[i];
                if(item.Separator){AppendMenu(menu,0x800,IntPtr.Zero,null);continue;} // MF_SEPARATOR
                uint flags=(item.Enabled?0u:0x3u)|(item.Checked?0x8u:0u); // MF_GRAYED|MF_DISABLED, MF_CHECKED
                AppendMenu(menu,flags,(IntPtr)(i+1),item.Text);
                if(item.Bitmap!=IntPtr.Zero) {
                    var info=new MENUITEMINFOW{cbSize=Marshal.SizeOf<MENUITEMINFOW>(),fMask=0x80,hbmpItem=item.Bitmap}; // MIIM_BITMAP
                    SetMenuItemInfo(menu,(uint)i,true,ref info);
                }
            }
            SetForegroundWindow(window.Handle); // so the menu closes when clicking elsewhere
            int chosen=TrackPopupMenuEx(menu,0x0100|0x0002|0x0080,x,y,window.Handle,IntPtr.Zero); // TPM_RETURNCMD|TPM_RIGHTBUTTON|TPM_NONOTIFY
            PostMessage(window.Handle,0,IntPtr.Zero,IntPtr.Zero);
            if(chosen>0 && chosen<=items.Count)items[chosen-1].Click?.Invoke();
        } finally {DestroyMenu(menu);}
    }

    public void Dispose()
    {
        if(disposed)return;disposed=true;
        if(added){var data=Data(0);Shell_NotifyIcon(NIM_DELETE,ref data);added=false;}
        if(icon!=IntPtr.Zero){DestroyIcon(icon);icon=IntPtr.Zero;}
        window.RemoveHook(Hook);window.Dispose();
    }

    // uxtheme ordinals 135/136 (SetPreferredAppMode, FlushMenuThemes), Windows 10 1903+:
    // AllowDark makes popup menus follow the system light/dark mode.
    private delegate int PreferredAppMode(int mode);
    private delegate void FlushMenuThemes();
    private static void AllowDarkMenus()
    {
        IntPtr uxtheme=LoadLibraryEx("uxtheme.dll",IntPtr.Zero,0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
        if(uxtheme==IntPtr.Zero)return;
        IntPtr setMode=GetProcAddress(uxtheme,(IntPtr)135),flush=GetProcAddress(uxtheme,(IntPtr)136);
        if(setMode!=IntPtr.Zero)Marshal.GetDelegateForFunctionPointer<PreferredAppMode>(setMode)(1);
        if(flush!=IntPtr.Zero)Marshal.GetDelegateForFunctionPointer<FlushMenuThemes>(flush)();
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public int cbSize;public IntPtr hWnd;public int uID;public int uFlags;public int uCallbackMessage;public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string szTip;
        public int dwState,dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string szInfoTitle;
        public int dwInfoFlags;public Guid guidItem;public IntPtr hBalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct MENUITEMINFOW
    {
        public int cbSize;public uint fMask,fType,fState,wID;public IntPtr hSubMenu,hbmpChecked,hbmpUnchecked,dwItemData,dwTypeData;public uint cch;public IntPtr hbmpItem;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int message,ref NOTIFYICONDATAW data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="AppendMenuW")] private static extern bool AppendMenu(IntPtr menu,uint flags,IntPtr id,string? text);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SetMenuItemInfoW")] private static extern bool SetMenuItemInfo(IntPtr menu,uint item,bool byPosition,ref MENUITEMINFOW info);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr hwnd,IntPtr parameters);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern IntPtr CopyIcon(IntPtr icon);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,EntryPoint="LoadLibraryExW")] private static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
    [DllImport("kernel32.dll")] private static extern IntPtr GetProcAddress(IntPtr module,IntPtr ordinal);
}
