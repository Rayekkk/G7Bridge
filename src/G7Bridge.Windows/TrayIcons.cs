using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using G7Bridge.Core;

namespace G7Bridge.Windows;

// Tray and menu images drawn with WPF: the app icon with a status dot. Off and paused
// dim the icon; low battery turns the dot red.
internal static class TrayIcons
{
    private static readonly BitmapImage AppIcon=Load();
    private static BitmapImage Load()
    {
        var image=new BitmapImage(new Uri("pack://application:,,,/AppIcon.png"));
        image.Freeze();return image;
    }
    private static readonly Color Active=Color.FromRgb(46,177,96),Waiting=Color.FromRgb(150,155,163),
        Attention=Color.FromRgb(240,150,40),Low=Color.FromRgb(224,72,72),Paused=Color.FromRgb(96,150,240);

    internal static int SmallIconSize=>Math.Max(16,GetSystemMetricsForDpi(49,GetDpiForSystem())); // SM_CXSMICON

    // Returns an HICON the caller owns (TrayIcon destroys it).
    internal static IntPtr CreateHandle(TrayView view)
    {
        int size=SmallIconSize;
        byte[] png=Png(Draw(view,size));
        return CreateIconFromResourceEx(png,png.Length,true,0x00030000,size,size,0);
    }

    internal static BitmapSource Draw(TrayView view,int size)
    {
        var visual=new DrawingVisual();
        using(var g=visual.RenderOpen()) {
            bool dim=view.Kind is TrayKind.Off or TrayKind.Paused;
            if(dim)g.PushOpacity(0.55);
            g.DrawImage(AppIcon,new Rect(0,0,size,size));
            if(dim)g.Pop();
            Color? dot=view.Kind switch {
                TrayKind.Active=>view.Battery is <=20 && !view.Charging?Low:Active,
                TrayKind.Attention=>Attention,TrayKind.Paused=>Paused,TrayKind.Waiting=>Waiting,_=>null
            };
            if(dot is { } color) {
                double r=Math.Max(3,size*0.2),cx=size-r-0.5,cy=size-r-0.5;
                // A dark ring keeps the dot readable on light and dark taskbars.
                g.DrawEllipse(new SolidColorBrush(color),new Pen(new SolidColorBrush(Color.FromArgb(230,20,20,24)),Math.Max(1,size/16.0)),new Point(cx,cy),r,r);
            }
        }
        var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }

    // 32-bit premultiplied DIB for a menu item image; kept for the app's lifetime.
    internal static IntPtr CreateMenuBitmap()
    {
        int size=SmallIconSize;
        var visual=new DrawingVisual();
        using(var g=visual.RenderOpen())g.DrawImage(AppIcon,new Rect(0,0,size,size));
        var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
        var header=new BITMAPINFOHEADER{biSize=Marshal.SizeOf<BITMAPINFOHEADER>(),biWidth=size,biHeight=-size,biPlanes=1,biBitCount=32};
        IntPtr dib=CreateDIBSection(IntPtr.Zero,ref header,0,out IntPtr bits,IntPtr.Zero,0);
        if(dib!=IntPtr.Zero)bitmap.CopyPixels(new Int32Rect(0,0,size,size),bits,size*size*4,size*4);
        return dib;
    }

    private static byte[] Png(BitmapSource image)
    {
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();
    }

    // Layout check only: every state at 16 and 32 px on a dark and a light taskbar.
    internal static void RenderSheet(string path)
    {
        TrayView[] views=[new(TrayKind.Off,null,false),new(TrayKind.Waiting,null,false),new(TrayKind.Active,64,false),
            new(TrayKind.Active,15,false),new(TrayKind.Paused,null,false),new(TrayKind.Attention,null,false)];
        const int cell=44,band=64;
        var visual=new DrawingVisual();
        using(var g=visual.RenderOpen()) {
            Color[] backgrounds=[Color.FromRgb(32,32,32),Color.FromRgb(243,243,243)];
            for(int b=0;b<backgrounds.Length;b++) {
                g.DrawRectangle(new SolidColorBrush(backgrounds[b]),null,new Rect(0,b*band,views.Length*cell+8,band));
                for(int i=0;i<views.Length;i++) {
                    g.DrawImage(Draw(views[i],16),new Rect(4+i*cell,b*band+4,16,16));
                    g.DrawImage(Draw(views[i],32),new Rect(4+i*cell,b*band+26,32,32));
                }
            }
        }
        var sheet=new RenderTargetBitmap(views.Length*cell+8,band*2,96,96,PixelFormats.Pbgra32);sheet.Render(visual);
        File.WriteAllBytes(path,Png(sheet));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize,biWidth,biHeight;public short biPlanes,biBitCount;public int biCompression,biSizeImage,biXPelsPerMeter,biYPelsPerMeter,biClrUsed,biClrImportant;
    }
    [DllImport("user32.dll")] private static extern IntPtr CreateIconFromResourceEx(byte[] data,int size,bool icon,int version,int cx,int cy,uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index,uint dpi);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc,ref BITMAPINFOHEADER header,uint usage,out IntPtr bits,IntPtr section,uint offset);
}
