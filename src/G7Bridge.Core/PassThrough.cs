namespace G7Bridge.Core;

// Fires once when all buttons of a combination stay held for the hold time; it must be
// released before it can fire again, so a long hold never toggles back and forth.
public sealed class HoldCombo(PadButtons buttons,long holdMilliseconds)
{
    private long since=-1;
    private bool fired;
    public bool Observe(PadButtons pressed,long now)
    {
        if((pressed&buttons)!=buttons){since=-1;fired=false;return false;}
        if(since<0)since=now;
        if(fired || now-since<holdMilliseconds)return false;
        fired=true;return true;
    }
}

public static class ServiceCommands
{
    // Windows service user-defined control codes (128-255) sent by the tray app.
    public const int Pause=128,Resume=129,RumbleBase=140; // RumbleBase+0..10 = 0..100 %
    // Diagnostics: arm or disarm GyroTurnMeter, which logs each turn's raw gyro integral.
    public const int GyroMeterOn=200,GyroMeterOff=201;
    // Gyro smoothing (GyroLag time constant): GyroSmoothingBase + index into GyroSmoothingSteps.
    public const int GyroSmoothingBase=210;
    public static readonly int[] GyroSmoothingSteps=[0,4,8,12,16,20,24,32,40,48];
    public static int? GyroSmoothingMs(int command)=>command>=GyroSmoothingBase && command<GyroSmoothingBase+GyroSmoothingSteps.Length?GyroSmoothingSteps[command-GyroSmoothingBase]:null;
    public static int GyroSmoothingCommand(int ms)=>GyroSmoothingBase+Array.IndexOf(GyroSmoothingSteps,GyroSmoothingSteps.MinBy(v=>Math.Abs(v-ms)));
    public static int? RumblePercent(int command)=>command is >=RumbleBase and <=RumbleBase+10?(command-RumbleBase)*10:null;
    public static int RumbleCommand(int percent)=>RumbleBase+Math.Clamp((percent+5)/10,0,10);
    // Both motors are packed as left (low 16 bits) and right (high 16 bits) strength.
    public static uint ScaleRumble(uint motors,int percent)
    {
        percent=Math.Clamp(percent,0,100);
        uint left=(motors&0xFFFF)*(uint)percent/100,right=(motors>>16)*(uint)percent/100;
        return left|(right<<16);
    }
}
