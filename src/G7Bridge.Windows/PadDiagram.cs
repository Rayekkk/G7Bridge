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
    private const double DesignWidth=700,DesignHeight=468;
    // Controller silhouette from the app icon's G7 Pro drawing (assets/icon/controller.svg,
    // 760 x 544), scaled into the design space; the controls below sit at the same spots.
    private const double S=0.66,OX=99.2,OY=65.6;
    private static Point At(double x,double y)=>new(x*S+OX,y*S+OY);
    private static Geometry Shape(string data,bool mirror=false)
    {
        var geometry=Geometry.Parse(data).Clone();
        geometry.Transform=new MatrixTransform(mirror?-S:S,0,0,S,mirror?760*S+OX:OX,OY);
        geometry.Freeze();return geometry;
    }
    private const string BumperBack="M228 30C226 22 218 17 206 17C178 17 150 26 130 44L128 60L228 44Z";
    private const string Bumper="M246 48C244 34 236 27 222 27C184 27 142 42 112 68C102 76 98 88 100 100L140 100L246 60Z";
    private static readonly Geometry[] Bumpers=[Shape(BumperBack),Shape(BumperBack,true),Shape(Bumper),Shape(Bumper,true)];
    private static readonly Geometry Grips=Shape("M380 40L262 40C205 40 150 54 118 80C100 94 90 108 82 128C56 196 26 276 20 356C14 440 36 506 84 522C130 536 176 520 196 478C214 440 240 404 290 400L470 400C520 404 546 440 564 478C584 520 630 536 676 522C724 506 746 440 740 356C734 276 704 196 678 128C670 108 660 94 642 80C610 54 555 40 498 40Z");
    private static readonly Geometry Face=Shape("M380 40L262 40C205 40 150 54 118 80C108 88 100 100 98 116C94 150 100 190 118 236C150 310 196 368 236 394C242 398 250 400 262 400L498 400C510 400 518 398 524 394C564 368 610 310 642 236C660 190 666 150 662 116C660 100 652 88 642 80C610 54 555 40 498 40Z");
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
        var bumper=Track.Clone();bumper.Opacity=0.28;
        foreach(var shape in Bumpers)g.DrawGeometry(bumper,null,shape);
        var grip=Track.Clone();grip.Opacity=0.16;
        g.DrawGeometry(grip,new Pen(BodyStroke,1.5),Grips);
        g.DrawGeometry(BodyFill,new Pen(BodyStroke,1.5),Face);

        var pad=frame.Fresh?frame.Pad:default;
        bool On(PadButtons b)=>pad.Buttons.HasFlag(b);
        Trigger(g,new(150,14,112,30),"LT",pad.LT);
        Trigger(g,new(438,14,112,30),"RT",pad.RT);
        Key(g,new(140,52,124,28),"LB",On(PadButtons.LB),14,true);
        Key(g,new(436,52,124,28),"RB",On(PadButtons.RB),14,true);
        Stick(g,At(192,180),pad.LX,pad.LY,"LS / L3",On(PadButtons.L3));
        Stick(g,At(474,288),pad.RX,pad.RY,"RS / R3",On(PadButtons.R3));

        // Round D-pad disc with four direction keys.
        var dpad=At(282,296);
        g.DrawEllipse(KeyFill,new Pen(KeyStroke,1),dpad,40,40);
        Key(g,new(dpad.X-11,dpad.Y-35,22,22),"↑",On(PadButtons.Up),14,true);
        Key(g,new(dpad.X-11,dpad.Y+13,22,22),"↓",On(PadButtons.Down),14,true);
        Key(g,new(dpad.X-35,dpad.Y-11,22,22),"←",On(PadButtons.Left),14,true);
        Key(g,new(dpad.X+13,dpad.Y-11,22,22),"→",On(PadButtons.Right),14,true);

        Round(g,At(568,226),"A",On(PadButtons.A));
        Round(g,At(616,178),"B",On(PadButtons.B));
        Round(g,At(520,178),"X",On(PadButtons.X));
        Round(g,At(568,130),"Y",On(PadButtons.Y));
        var guide=At(380,136);Key(g,new(guide.X-22,guide.Y-13,44,26),"Guide",On(PadButtons.Guide),11,false,round:true);
        var view=At(294,116);Key(g,new(view.X-21,view.Y-11,42,22),"View",On(PadButtons.View),11,false,round:true);
        var menu=At(466,116);Key(g,new(menu.X-21,menu.Y-11,42,22),"Menu",On(PadButtons.Menu),11,false,round:true);
        var share=At(380,194);Key(g,new(share.X-24,share.Y-11,48,22),"Share",On(PadButtons.Share),11,false,round:true);

        Text(g,Labels.Extras,new(140,334,420,20),12,false,Muted);
        Key(g,new(214,356,62,28),"L4",On(PadButtons.L4),14,true);
        Key(g,new(282,356,62,28),"L5",On(PadButtons.L5),14,true);
        Key(g,new(356,356,62,28),"R5",On(PadButtons.R5),14,true);
        Key(g,new(424,356,62,28),"R4",On(PadButtons.R4),14,true);

        var motion=frame.Fresh?frame.Motion:default;
        Text(g,Labels.Gyro,new(140,410,420,20),12,false,Muted);
        Gyro(g,new(34,432,190,30),"X",motion.GX);
        Gyro(g,new(255,432,190,30),"Y",motion.GY);
        Gyro(g,new(476,432,190,30),"Z",motion.GZ);
        g.Pop();g.Pop();
    }

    private void Key(DrawingContext g,Rect box,string title,bool down,double size,bool bold,bool round=false)
    {
        double radius=round?box.Height/2:6;
        g.DrawRoundedRectangle(down?Accent:KeyFill,new Pen(down?Accent:KeyStroke,1),box,radius,radius);
        Text(g,title,box,size,bold,down?OnAccent:Ink);
    }
    private void Round(DrawingContext g,Point center,string title,bool down)=>Key(g,new(center.X-16,center.Y-16,32,32),title,down,16,true,round:true);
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
        g.DrawEllipse(ring,new Pen(click?Accent:KeyStroke,click?2.5:1.2),center,32,32);
        var cross=new Pen(BodyStroke,1);
        g.DrawLine(cross,new(center.X-25,center.Y),new(center.X+25,center.Y));
        g.DrawLine(cross,new(center.X,center.Y-25),new(center.X,center.Y+25));
        var point=new Point(center.X+VirtualPadState.Axis(x)*21,center.Y-VirtualPadState.Axis(y)*21);
        g.DrawLine(new Pen(Accent,2),center,point);
        g.DrawEllipse(Accent,null,point,7,7);
        Text(g,name,new(center.X-45,center.Y+34,90,18),11,false,Muted);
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
}
