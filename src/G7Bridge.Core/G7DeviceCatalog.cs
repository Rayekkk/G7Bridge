namespace G7Bridge.Core;

public static class G7DeviceCatalog
{
    public const ushort Vendor=0x3537;
    public const ushort XInputProduct=0x100A;
    // 106B was observed after the documented handshake on Anthony's original
    // dongle, on the same physical port; no guess based on adjacent product IDs.
    public static bool IsSessionIdentity(ushort vendor,ushort product)
        =>vendor==Vendor && product is 0x106B or 0x1004 or 0x1003; // 1004: GIP dock receiver; 1003: the same controller on its USB cable
    public static bool IsSupported(ushort vendor,ushort product)
        =>vendor==Vendor && (product==XInputProduct || IsSessionIdentity(vendor,product));
}
