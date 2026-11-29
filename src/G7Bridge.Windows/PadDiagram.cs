using System.Globalization;
using System.Windows;
using System.Windows.Media;
using G7Bridge.Core;
// WinForms (tray icon) brings System.Drawing into scope; this file draws with WPF types.
using Point=System.Windows.Point;
using Size=System.Windows.Size;
using Brush=System.Windows.Media.Brush;
using Brushes=System.Windows.Media.Brushes;
using Pen=System.Windows.Media.Pen;
using FontFamily=System.Windows.Media.FontFamily;

namespace G7Bridge.Windows;

// Read-only drawing of the virtual controller's live input. Colors come from the
// Fluent theme resources, so light/dark and accent changes repaint automatically.
public sealed class PadDiagram : FrameworkElement
{
    private const double DesignWidth=700,DesignHeight=455;
    private static readonly Point[] Outline=[new(168,86),new(120,103),new(89,186),new(83,277),new(109,316),new(142,317),new(184,270),new(242,283),
        new(458,283),new(516,270),new(558,317),new(591,316),new(617,277),new(611,186),new(580,103),new(532,86)];
    private static readonly Geometry BodyGeometry=ClosedCurve(Outline,0.32);
    private VirtualInputSnapshot frame;

    internal VirtualInputSnapshot Frame {get=>frame;set{if(frame==value)return;frame=value;InvalidateVisual();}}
    internal (string Extras,string Gyro) Labels {get;set;}=("Independent extra buttons","Gyro · angular speed (°/s)");

    private static DependencyProperty BrushProperty(string name)=>
        DependencyProperty.Register(name,typeof(Brush),typeof(PadDiagram),new FrameworkPropertyMetadata(Brushes.Gray,FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty InkProperty=BrushProperty(nameof(Ink));
    public static readonly DependencyProperty MutedProperty=BrushProperty(nameof(Muted));
    public static readonly DependencyProperty AccentProperty=BrushProperty(nameof(Accent));
    public static readonly DependencyProperty OnAccentProperty=BrushProperty(nameof(OnAccent));
    public static readonly DependencyProperty KeyFillProperty=BrushProperty(nameof(KeyFill));
    public static readonly DependencyProperty KeyStrokeProperty=BrushProperty(nameof(KeyStroke));
    public static readonly DependencyProperty BodyFillProperty=BrushProperty(nameof(BodyFill));
    public static readonly DependencyProperty BodyStrokeProperty=BrushProperty(nameof(BodyStroke));
    public static readonly DependencyProperty TrackProperty=BrushProperty(nameof(Track));
    public Brush Ink=>(Brush)GetValue(InkProperty);
    public Brush Muted=>(Brush)GetValue(MutedProperty);
    public Brush Accent=>(Brush)GetValue(AccentProperty);
    public Brush OnAccent=>(Brush)GetValue(OnAccentProperty);
    public Brush KeyFill=>(Brush)GetValue(KeyFillProperty);
    public Brush KeyStroke=>(Brush)GetValue(KeyStrokeProperty);
    public Brush BodyFill=>(Brush)GetValue(BodyFillProperty);
    public Brush BodyStroke=>(Brush)GetValue(BodyStrokeProperty);
    public Brush Track=>(Brush)GetValue(TrackProperty);

    public PadDiagram()
    {
        SetResourceReference(InkProperty,"TextFillColorPrimaryBrush");
        SetResourceReference(MutedProperty,"TextFillColorSecondaryBrush");
        SetResourceReference(AccentProperty,"AccentFillColorDefaultBrush");
        SetResourceReference(OnAccentProperty,"TextOnAccentFillColorPrimaryBrush");
        SetResourceReference(KeyFillProperty,"ControlFillColorDefaultBrush");
        SetResourceReference(KeyStrokeProperty,"ControlStrongStrokeColorDefaultBrush");
        SetResourceReference(BodyFillProperty,"SubtleFillColorSecondaryBrush");
        SetResourceReference(BodyStrokeProperty,"ControlStrokeColorDefaultBrush");
        SetResourceReference(TrackProperty,"ControlStrongStrokeColorDefaultBrush");
        System.Windows.Automation.AutomationProperties.SetName(this,UiLanguage.Text("Virtual controller input","Invoer van de virtuele controller"));
    }

    protected override Size MeasureOverride(Size available)=>new(Math.Min(available.Width,DesignWidth),Math.Min(available.Height,DesignHeight));

    protected override void OnRender(DrawingContext g)
    {
        double scale=Math.Min(ActualWidth/DesignWidth,ActualHeight/DesignHeight);
        if(scale<=0)return;
        g.PushTransform(new TranslateTransform((ActualWidth-DesignWidth*scale)/2,(ActualHeight-DesignHeight*scale)/2));
        g.PushTransform(new ScaleTransform(scale,scale));
        g.DrawGeometry(BodyFill,new Pen(BodyStroke,2),BodyGeometry);

        var pad=frame.Fresh?frame.Pad:default;
        bool On(PadButtons b)=>pad.Buttons.HasFlag(b);
        Trigger(g,new(137,12,112,32),"LT",pad.LT);
        Trigger(g,new(451,12,112,32),"RT",pad.RT);
        Key(g,new(126,56,134,34),"LB",On(PadButtons.LB),14,true);
        Key(g,new(440,56,134,34),"RB",On(PadButtons.RB),14,true);
        Stick(g,new(188,157),pad.LX,pad.LY,"LS / L3",On(PadButtons.L3));
        Stick(g,new(441,244),pad.RX,pad.RY,"RS / R3",On(PadButtons.R3));

        const double dX=253,dY=236;
        Key(g,new(dX-13,dY-40,26,26),"↑",On(PadButtons.Up),16,true);
        Key(g,new(dX-13,dY+14,26,26),"↓",On(PadButtons.Down),16,true);
        Key(g,new(dX-40,dY-13,26,26),"←",On(PadButtons.Left),16,true);
        Key(g,new(dX+14,dY-13,26,26),"→",On(PadButtons.Right),16,true);

        Key(g,new(512,177,36,36),"A",On(PadButtons.A),18,true,round:true);
        Key(g,new(548,141,36,36),"B",On(PadButtons.B),18,true,round:true);
        Key(g,new(476,141,36,36),"X",On(PadButtons.X),18,true,round:true);
        Key(g,new(512,105,36,36),"Y",On(PadButtons.Y),18,true,round:true);
        Key(g,new(320,110,60,30),"Guide",On(PadButtons.Guide),12,false);
        Key(g,new(296,168,46,30),"View",On(PadButtons.View),12,false);
        Key(g,new(358,168,46,30),"Menu",On(PadButtons.Menu),12,false);
        Key(g,new(320,216,60,30),"Share",On(PadButtons.Share),12,false);

        Text(g,Labels.Extras,new(140,326,420,22),12,false,Muted);
        Key(g,new(176,352,76,32),"L4",On(PadButtons.L4),14,true);
        Key(g,new(265,352,76,32),"L5",On(PadButtons.L5),14,true);
        Key(g,new(359,352,76,32),"R5",On(PadButtons.R5),14,true);
        Key(g,new(448,352,76,32),"R4",On(PadButtons.R4),14,true);

        var motion=frame.Fresh?frame.Motion:default;
        Text(g,Labels.Gyro,new(140,394,420,20),12,false,Muted);
        Gyro(g,new(34,417,190,30),"X",motion.GX);
        Gyro(g,new(255,417,190,30),"Y",motion.GY);
        Gyro(g,new(476,417,190,30),"Z",motion.GZ);
        g.Pop();g.Pop();
    }

    private void Key(DrawingContext g,Rect box,string title,bool down,double size,bool bold,bool round=false)
    {
        double radius=round?box.Height/2:6;
        g.DrawRoundedRectangle(down?Accent:KeyFill,new Pen(down?Accent:KeyStroke,1),box,radius,radius);
        Text(g,title,box,size,bold,down?OnAccent:Ink);
    }
    private void Trigger(DrawingContext g,Rect box,string name,ushort raw)
    {
        double amount=VirtualPadState.Trigger(raw);
        g.DrawRoundedRectangle(KeyFill,new Pen(KeyStroke,1),box,6,6);
        if(amount>0) {
            var fill=Accent.Clone();fill.Opacity=0.35;
            g.DrawRoundedRectangle(fill,null,new Rect(box.X+3,box.Y+3,(box.Width-6)*amount,box.Height-6),4,4);
        }
        Text(g,name,new(box.X+4,box.Y,34,box.Height),14,true,Ink);
        Text(g,$"{Math.Round(amount*100):0}%",new(box.X+43,box.Y,box.Width-47,box.Height),12,false,Ink);
    }
    private void Stick(DrawingContext g,Point center,short x,short y,string name,bool click)
    {
        var ring=click?Accent.Clone():KeyFill;if(click)ring.Opacity=0.25;
        g.DrawEllipse(ring,new Pen(click?Accent:KeyStroke,click?2.5:1.2),center,40,40);
        var cross=new Pen(BodyStroke,1);
        g.DrawLine(cross,new(center.X-32,center.Y),new(center.X+32,center.Y));
        g.DrawLine(cross,new(center.X,center.Y-32),new(center.X,center.Y+32));
        var point=new Point(center.X+VirtualPadState.Axis(x)*27,center.Y-VirtualPadState.Axis(y)*27);
        g.DrawLine(new Pen(Accent,2),center,point);
        g.DrawEllipse(Accent,null,point,8,8);
        Text(g,name,new(center.X-45,center.Y+42,90,20),12,false,Muted);
    }
    private void Gyro(DrawingContext g,Rect box,string axis,short raw)
    {
        double speed=raw/16.384;
        Text(g,$"{axis}   {speed.ToString("+0.0;-0.0;0.0",CultureInfo.CurrentCulture)}",new(box.X,box.Y,box.Width,18),12,false,Ink);
        double mid=box.X+box.Width/2,amount=Math.Clamp(speed/180,-1,1)*(box.Width/2-5);
        var track=Track.Clone();track.Opacity=0.35;
        g.DrawRoundedRectangle(track,null,new Rect(box.X+4,box.Y+23,box.Width-8,5),2.5,2.5);
        g.DrawRoundedRectangle(Accent,null,new Rect(Math.Min(mid,mid+amount),box.Y+22,Math.Max(1,Math.Abs(amount)),7),3,3);
        g.DrawLine(new Pen(Muted,1),new(mid,box.Y+20),new(mid,box.Y+31));
    }
    private void Text(DrawingContext g,string text,Rect box,double size,bool bold,Brush brush)
    {
        var typeface=new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
        var formatted=new FormattedText(text,CultureInfo.CurrentUICulture,System.Windows.FlowDirection.LeftToRight,typeface,size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {MaxTextWidth=Math.Max(1,box.Width),MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Center};
        g.DrawText(formatted,new(box.X,box.Y+(box.Height-formatted.Height)/2));
    }
    // Same closed cardinal spline as the earlier GDI+ drawing (AddClosedCurve with this tension).
    private static Geometry ClosedCurve(Point[] p,double tension)
    {
        var figure=new PathFigure{StartPoint=p[0],IsClosed=true,IsFilled=true};
        int n=p.Length;
        for(int i=0;i<n;i++) {
            Point p0=p[(i-1+n)%n],p1=p[i],p2=p[(i+1)%n],p3=p[(i+2)%n];
            var c1=p1+(p2-p0)*(tension/3);var c2=p2-(p3-p1)*(tension/3);
            figure.Segments.Add(new BezierSegment(c1,c2,p2,true));
        }
        var geometry=new PathGeometry([figure]);geometry.Freeze();return geometry;
    }
}
