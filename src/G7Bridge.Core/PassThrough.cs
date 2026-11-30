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
    // Gyro calibration: rest (bias), three 360 degree turns (scale, tilt), apply or cancel a proposal, reset to the preset.
    public const int GyroRestCalibrate=202,GyroScaleCalibrate=203,GyroCalibrationApply=204,GyroCalibrationCancel=205,GyroCalibrationReset=206;
    public static bool IsCalibration(int command)=>command is >=GyroRestCalibrate and <=GyroCalibrationReset;
    // Gyro reconstruction lag (GyroReconstruction): GyroReconstructionBase + index into GyroReconstructionSteps.
    public const int GyroReconstructionBase=210;
    public static readonly int[] GyroReconstructionSteps=[0,2,4,6,8,12];
    public static int? GyroReconstructionMs(int command)=>command>=GyroReconstructionBase && command<GyroReconstructionBase+GyroReconstructionSteps.Length?GyroReconstructionSteps[command-GyroReconstructionBase]:null;
    public static int GyroReconstructionCommand(int ms)=>GyroReconstructionBase+Array.IndexOf(GyroReconstructionSteps,GyroReconstructionSteps.MinBy(v=>Math.Abs(v-ms)));
    public static int SnapReconstruction(int ms)=>GyroReconstructionSteps.MinBy(v=>Math.Abs(v-ms));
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
