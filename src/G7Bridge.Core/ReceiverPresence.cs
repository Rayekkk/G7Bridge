namespace G7Bridge.Core;

// A GameSir receiver is a USB root. A connected controller adds synthesized
// XInput/GIP children (IG_); interface children (MI_) exist without a controller.
public static class ReceiverPresence
{
    // 1003 is the controller itself on its USB cable (same serial as its 1004 dock, same GIP channel).
    private static readonly string[] SessionRoots=[@"USB\VID_3537&PID_106B\",@"USB\VID_3537&PID_1004\",@"USB\VID_3537&PID_1003\"];
    private static readonly string[] Roots=[@"USB\VID_3537&PID_100A\",..SessionRoots];
    public static bool IsReceiverRoot(string instanceId)=>Roots.Any(root=>instanceId.StartsWith(root,StringComparison.OrdinalIgnoreCase));
    // The paired hiding rule lists the 106B session identity's children; it does not cover 100A.
    public static bool IsSessionRoot(string instanceId)=>SessionRoots.Any(root=>instanceId.StartsWith(root,StringComparison.OrdinalIgnoreCase));
    // Several GameSir roots (a dock next to the cabled controller): keep the ones with a controller,
    // unless none has one. A 100A dock can keep a stale &IG_ child, so with several connected the single
    // session root (the cabled controller's real GIP session) wins; anything else stays ambiguous.
    public static T[] Choose<T>(T[] receivers,Func<T,bool> hasController,Func<T,bool>? isSession=null)
    {
        if(receivers.Length<2)return receivers;
        var connected=receivers.Where(hasController).ToArray();
        if(connected.Length==0)return receivers.Take(1).ToArray();
        T[] sessions=isSession is null?[]:connected.Where(isSession).ToArray();
        return connected.Length>1 && sessions.Length==1?sessions:connected;
    }
    public static bool HasController(IEnumerable<string> presentDescendants)=>presentDescendants.Any(id=>id.Contains("&IG_",StringComparison.OrdinalIgnoreCase));
}
