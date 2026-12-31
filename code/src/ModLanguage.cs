using CampaignCustomization.Loadouts;
using Il2CppMenace.Tools;

namespace CampaignCustomization;

/// <summary>
/// Holds the editor language and translates the mod's own text. Game terms come from GameTerms.
/// 편집기 언어를 보관하고 모드가 추가한 문구를 번역합니다. 게임 용어는 GameTerms에서 가져옵니다.
/// </summary>
internal static class ModLanguage
{
    internal const string Korean = "ko", English = "en";

    // Korean and English live in the code. Every other language reads Data/locale-<code>.json, keyed by the English text.
    // 한국어와 영어 문구는 코드에 있습니다. 나머지 언어는 영어 문구를 키로 쓰는 Data/locale-<code>.json에서 읽습니다.
    internal static readonly (string Code, string Name, LocaLanguage Game)[] Supported =
    {
        (Korean, "한국어", LocaLanguage.Korean),
        (English, "English", LocaLanguage.English),
        ("de", "Deutsch", LocaLanguage.German),
        ("fr", "Français", LocaLanguage.French),
        ("es_ES", "Español", LocaLanguage.SpanishSpain),
        ("pt_BR", "Português (Brasil)", LocaLanguage.PortugueseBrazil),
        ("pl", "Polski", LocaLanguage.Polish),
        ("ru", "Русский", LocaLanguage.Russian),
        ("uk", "Українська", LocaLanguage.Ukrainian),
        ("tr", "Türkçe", LocaLanguage.Turkish),
        ("ja", "日本語", LocaLanguage.Japanese),
        ("zh_Hans", "简体中文", LocaLanguage.ChineseSimplified),
        ("zh_Hant", "繁體中文", LocaLanguage.ChineseTraditional)
    };

    private static string current = Korean;
    private static Dictionary<string, string> table;

    internal static string Current
    {
        get => current;
        set
        {
            if (current == value) return;
            current = value;
            table = null;
        }
    }

    internal static LocaLanguage Game => Supported[Index(current)].Game;

    internal static int Index(string code) => Array.FindIndex(Supported, language => language.Code == code);

    internal static string FromGame(LocaLanguage? game)
    {
        foreach (var language in Supported)
            if (language.Game == game) return language.Code;
        return English;
    }

    // Text missing from a language file stays in English.
    // 언어 파일에 없는 문구는 영어로 표시합니다.
    internal static string Translate(string english)
    {
        if (current is Korean or English || string.IsNullOrEmpty(english)) return english;
        table ??= Load(current);
        return table.GetValueOrDefault(english) ?? english;
    }

    private static Dictionary<string, string> Load(string code)
    {
        try
        {
            return ConfigJson.ReadResource<Dictionary<string, string>>("locale-" + code + ".json");
        }
        catch (Exception error)
        {
            Jiangyu.Sdk.Log.Warn("Interface translation unavailable: " + code + " · " + error.Message);
            return new Dictionary<string, string>();
        }
    }
}
