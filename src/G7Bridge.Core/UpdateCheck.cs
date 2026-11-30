using System.Text.Json;

namespace G7Bridge.Core;

public sealed record ReleaseInfo(Version Version,string Tag,string InstallerName,Uri InstallerUrl,Uri? ChecksumsUrl,Uri Page,string Notes);

// Pure parts of the GitHub release updater: no network, so they are unit tested.
public static class UpdateCheck
{
    public const string Repository="Rayekkk/G7InputBridge";
    // Every URL of an accepted release must point into this repository's releases.
    private static string ReleasePrefix=>$"https://github.com/{Repository}/releases/";
    public static Uri LatestReleaseApi=>new($"https://api.github.com/repos/{Repository}/releases/latest");
    public static Uri ReleasesPage=>new($"https://github.com/{Repository}/releases");
    private const string InstallerPrefix="G7InputBridge-",InstallerSuffix="-Setup-x64.exe";

    // "v1.2.3" / "1.2.3" / "1.2.3-rc.1" -> 1.2.3 (pre-release suffixes are not offered as updates).
    public static Version? ParseTag(string? tag)
    {
        if(string.IsNullOrWhiteSpace(tag))return null;
        var text=tag.Trim().TrimStart('v','V');
        if(text.Contains('-') || text.Contains('+'))return null;
        return Version.TryParse(text,out var version) && version.Major>=0?Normalize(version):null;
    }
    public static Version Normalize(Version v)=>new(v.Major,v.Minor,Math.Max(v.Build,0));
    public static bool IsNewer(Version current,Version available)=>Normalize(available)>Normalize(current);

    // GitHub "latest release" JSON -> the release with its x64 installer, or null when unusable.
    public static ReleaseInfo? Parse(string json)
    {
        using var document=JsonDocument.Parse(json);
        var root=document.RootElement;
        if(root.ValueKind!=JsonValueKind.Object)return null;
        if(Bool(root,"draft") || Bool(root,"prerelease"))return null;
        var tag=Text(root,"tag_name");
        if(ParseTag(tag) is not { } version)return null;
        if(!Uri.TryCreate(Text(root,"html_url"),UriKind.Absolute,out var page) || !FromRepository(page))return null;
        // The installer must carry the tag's version, e.g. v1.0.0 -> G7InputBridge-1.0.0-Setup-x64.exe.
        string expected=InstallerPrefix+version.ToString(3)+InstallerSuffix;
        string? name=null;Uri? installer=null,sums=null;
        if(root.TryGetProperty("assets",out var assets) && assets.ValueKind==JsonValueKind.Array)
            foreach(var asset in assets.EnumerateArray()) {
                var assetName=Text(asset,"name");
                if(!Uri.TryCreate(Text(asset,"browser_download_url"),UriKind.Absolute,out var url) || !FromRepository(url))continue;
                if(assetName.Equals("SHA256SUMS.txt",StringComparison.OrdinalIgnoreCase))sums=url;
                else if(assetName.Equals(expected,StringComparison.OrdinalIgnoreCase)) {name=assetName;installer=url;}
            }
        return name is null || installer is null?null:new(version,tag,name,installer,sums,page,Text(root,"body"));
    }

    // "<sha256>  <file name>" lines as written by Build-Installer.ps1.
    public static string? ExpectedHash(string sums,string fileName)
    {
        foreach(var raw in sums.Split('\n')) {
            var line=raw.Trim();
            int space=line.IndexOf(' ');
            if(space!=64)continue;
            var name=line[space..].Trim().TrimStart('*');
            if(name.Equals(fileName,StringComparison.OrdinalIgnoreCase) && line[..64].All(Uri.IsHexDigit))return line[..64].ToLowerInvariant();
        }
        return null;
    }

    private static bool FromRepository(Uri url)=>url.Scheme==Uri.UriSchemeHttps && url.AbsoluteUri.StartsWith(ReleasePrefix,StringComparison.OrdinalIgnoreCase);
    private static string Text(JsonElement e,string name)=>e.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    private static bool Bool(JsonElement e,string name)=>e.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.True;
}
