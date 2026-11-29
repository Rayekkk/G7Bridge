namespace G7Bridge.Core;

public enum TrayKind { Off, Waiting, Active, Attention, Paused }

public readonly record struct TrayView(TrayKind Kind,byte? Battery,bool Charging)
{
    public string Tooltip=>Kind switch {
        TrayKind.Off=>UiLanguage.Text("G7 InputBridge — off","G7 InputBridge — uit"),
        TrayKind.Attention=>UiLanguage.Text("G7 InputBridge — attention needed","G7 InputBridge — aandacht nodig"),
        TrayKind.Active=>UiLanguage.Text("G7 InputBridge — active","G7 InputBridge — actief")+BatteryText,
        TrayKind.Paused=>UiLanguage.Text("G7 InputBridge — paused","G7 InputBridge — gepauzeerd"),
        _=>UiLanguage.Text("G7 InputBridge — waiting for the controller","G7 InputBridge — wachten op de controller")
    };
    private string BatteryText=>Battery is byte level?" · "+(Charging?UiLanguage.Text("charging","opladen"):UiLanguage.Text("battery","accu"))+$" {level}%":"";
    public static TrayView From(bool running,bool current,bool ready,string attention,byte? battery,bool charging,bool paused=false)
    {
        if(!running)return new(TrayKind.Off,null,false);
        if(current && paused)return new(TrayKind.Paused,null,false);
        if(ready)return new(TrayKind.Active,battery,charging);
        return new(current && attention.Length!=0?TrayKind.Attention:TrayKind.Waiting,battery,charging);
    }
}
