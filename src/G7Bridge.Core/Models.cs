namespace G7Bridge.Core;

[Flags]
public enum PadButtons : uint
{
    None = 0, A = 1, B = 2, X = 4, Y = 8, Share = 0x10,
    // Triton's VIEW wire bit is SDL Start; its MENU bit is SDL Back.
    R3 = 0x20, Menu = 0x40, R4 = 0x80, R5 = 0x100, RB = 0x200,
    Down = 0x400, Right = 0x800, Left = 0x1000, Up = 0x2000,
    View = 0x4000, L3 = 0x8000, Guide = 0x10000,
    L4 = 0x20000, L5 = 0x40000, LB = 0x80000
}

public readonly record struct PadState(short LX, short LY, short RX, short RY,
    ushort LT, ushort RT, PadButtons Buttons, bool HighResolution);

public sealed record Telemetry(short GX, short GY, short GZ, short AX, short AY,
    short AZ, byte? Battery, bool Charging, PadState LowResolutionPad, byte[] Report);

public readonly record struct MotionState(short GX, short GY, short GZ,
    short AX, short AY, short AZ);

public sealed record BitBinding(int Offset, byte Mask, bool ActiveHigh)
{
    public override string ToString() => $"byte {Offset}, bit 0x{Mask:X2}, {(ActiveHigh ? "aan" : "uit")}";
}

public sealed class BridgeSettings
{
    public Dictionary<PadButtons, BitBinding> Bindings { get; set; } = [];
    // Measured: a 360 degree turn integrates to about 5120 count*s, i.e. 14.2 counts per deg/s, which
    // is the ST LSM6DS ±2000 dps sensitivity of 70 mdps per count. The often quoted 16 undercounts 11%.
    public double GyroCountsPerDps { get; set; } = 1000.0 / 70;
    // Measured on five flat 360 degree turns: the rotation shows 14% on Z while gravity has none,
    // a fixed 8.1 degree tilt of the gyro about X (atan(724/5068)) against the accelerometer.
    public double GyroAlignXDegrees { get; set; } = 8.1;
    // Lag (ms) after the one-period ramp that turns 62.5 Hz samples into a continuous rate
    // (GyroReconstruction). 0 = linear interpolation only. The only source of this default.
    public double GyroReconstructionMilliseconds { get; set; } = 4;
    public double AccelCountsPerG { get; set; } = 8192.0;
    public double[] GyroBias { get; set; } = [0, 0, 0];
    // The G7 reports X pitch, Y yaw, Z roll (DS4/SDL order; Y holds gravity when flat). Triton wants
    // X pitch, Z yaw and Y = -roll (SDL_hidapi_steam_triton.c), so a flat turn reaches Steam as yaw.
    public int[] AxisOrder { get; set; } = [0, 2, 1];
    public int[] AxisSign { get; set; } = [1, -1, 1];
}
