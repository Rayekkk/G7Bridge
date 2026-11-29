using G7Bridge.Core;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace G7Bridge.Windows;

internal static class SettingsStore
{
    public static string DirectoryPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"G7InputBridge");
    private static readonly JsonSerializerOptions json=new() { WriteIndented=true,Converters={new JsonStringEnumConverter()} };
    public static BridgeSettings Clone(BridgeSettings settings)=>JsonSerializer.Deserialize<BridgeSettings>(JsonSerializer.Serialize(settings,json),json)!;
}
