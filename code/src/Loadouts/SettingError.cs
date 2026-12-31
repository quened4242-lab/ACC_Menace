namespace CampaignCustomization.Loadouts;

/// <summary>
/// Creates input errors that carry the setting key. Logs keep the key and the editor replaces it with the displayed name.
/// 설정 키를 담은 입력 오류를 만듭니다. 로그에는 키가 남고 편집기는 화면에 쓰는 이름으로 바꿔 표시합니다.
/// </summary>
internal static class SettingError
{
    // InvalidDataException is sealed and callers filter on it, so the key travels in Data.
    // InvalidDataException은 상속할 수 없고 호출하는 쪽에서 이 형식을 구분하므로 키를 Data에 담습니다.
    private const string KeyEntry = "CampaignCustomization.Setting", ProblemEntry = "CampaignCustomization.Problem";

    internal static InvalidDataException For(string key, string problem)
    {
        var error = new InvalidDataException(key + problem);
        error.Data[KeyEntry] = key;
        error.Data[ProblemEntry] = problem;
        return error;
    }

    internal static string Describe(Exception error, Func<string, string> title) =>
        error.Data[KeyEntry] is string key && error.Data[ProblemEntry] is string problem ? title(key) + problem : null;

    internal static string WholeNumber => GameTerms.Text(" · 정수를 입력하세요.", " · Enter a whole number.");
    internal static string OnOff => GameTerms.Text(" · 0(끄기) 또는 1(켜기)을 입력하세요.", " · Enter 0 (off) or 1 (on).");
    internal static string RarityRange => GameTerms.Text(" · 희귀도 범위를 확인하세요. 최소가 최대보다 클 수 없습니다.",
        " · Check the rarity range. The minimum must not exceed the maximum.");
    internal static string Unavailable => GameTerms.Text(" · 현재 게임 버전에서 사용할 수 없습니다. 이 설정을 해제하세요.",
        " · Unavailable in this game version. Remove this setting.");

    internal static string AtLeast(double minimum) =>
        GameTerms.Format($" · {minimum} 이상의 값을 입력하세요.", $" · Enter {minimum} or more.");
    internal static string Result(double result, double minimum) =>
        GameTerms.Format($" · 계산 결과가 {result}입니다. {minimum} 이상이 되도록 입력하세요.", $" · The result is {result}. Adjust it to {minimum} or more.");
    internal static string OutOfRange(double minimum, double maximum) =>
        GameTerms.Format($" · 허용 범위를 벗어났습니다. ({minimum} ~ {maximum})", $" · Out of range ({minimum} to {maximum}).");
    internal static string MinimumExceeds(double minimum, double maximum) =>
        GameTerms.Format($" · 최소가 최대보다 큽니다. ({minimum} > {maximum})", $" · The minimum exceeds the maximum ({minimum} > {maximum}).");
}
