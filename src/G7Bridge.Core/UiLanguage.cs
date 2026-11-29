using System.Globalization;

namespace G7Bridge.Core;

// English by default; Dutch and Polish follow the Windows display language. Call sites
// pass English and Dutch; Polish comes from PolishText, keyed by the English text.
public static class UiLanguage
{
    public static string Select(CultureInfo? displayCulture) =>
        displayCulture?.TwoLetterISOLanguageName.ToLowerInvariant() switch { "nl" => "nl", "pl" => "pl", _ => "en" };

    public static string Text(string english, string dutch) => Select(CultureInfo.CurrentUICulture) switch {
        "nl" => dutch,
        // A string without a translation stays English rather than showing Dutch.
        "pl" => PolishText.Strings.TryGetValue(english, out var polish) ? polish : english,
        _ => english
    };

    public static void Initialize(CultureInfo? displayCulture) =>
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(Select(displayCulture));
}
