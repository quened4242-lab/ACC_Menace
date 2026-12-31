namespace CampaignCustomization.Loadouts;

public sealed class StartDefaults
{
    public int AuthorityMaximum, AuthorityChangePerLeader, LeaderCount, PersonnelCapacity, Personnel, Authority;
}

public sealed class StartForecast
{
    public int? Leaders, PersonnelCapacity;
    public long? AuthorityMaximum;
    public readonly List<string> Errors = new();

    public void RequireValid()
    {
        if (Errors.Count > 0) throw new InvalidDataException(string.Join("\n", Errors));
    }
}

/// <summary>
/// Forecasts roster and authority limits without mutating the draft or the game.
/// 초안이나 게임을 변경하지 않고 명단과 지휘력 한도를 예측합니다.
/// </summary>
public static class StartLimits
{
    internal const int PersonnelLimit = 60902;
    internal const int ItemLimit = 60902;
    internal const int VehicleLimit = 60902;

    internal static void CheckPersonnel(int count)
    {
        if (count > PersonnelLimit)
            throw new InvalidDataException(GameTerms.Range(GameTerms.Personnel, count, 0, PersonnelLimit));
    }

    internal static void CheckInventory(long items, long vehicles)
    {
        if (items > ItemLimit || vehicles > VehicleLimit)
            throw new InvalidDataException(
                $"{GameTerms.Equipment} {items:N0} ({GameTerms.Vehicle} {vehicles:N0}) · " +
                GameTerms.Text("상한", "Limit") + $" {ItemLimit:N0} ({GameTerms.Vehicle} {VehicleLimit:N0})");
    }

    public static StartForecast Evaluate(StartConfig c, StartDefaults defaults = null, int? nativeAuthorityChange = null)
    {
        var forecast = new StartForecast();
        forecast.Leaders = c.Leaders.Mode switch
        {
            LeaderMode.All => Catalog.Metadata.Leaders.Length,
            LeaderMode.Selected => c.Leaders.Selected.Count,
            _ when c.Leaders.SelectionCount != 0 => c.Leaders.SelectionCount,
            _ => defaults?.LeaderCount
        };
        int? maximum = c.Rules.AuthorityBaseMaximum ?? defaults?.AuthorityMaximum;
        // The editor stores a positive reduction while the game uses a signed change.
        // 편집기는 감소량을 양수로 저장하고 게임은 부호가 있는 증감량을 사용합니다.
        int? delta = c.Rules.AuthorityReductionPerLeader is int reduction
            ? -reduction
            : defaults?.AuthorityChangePerLeader ?? nativeAuthorityChange;
        if (maximum.HasValue && delta.HasValue && forecast.Leaders.HasValue)
        {
            long cap = (long)maximum.Value + (long)forecast.Leaders.Value * delta.Value;
            // The existing per-leader override patch clamps its return to the native int range.
            // 고용당 감소량을 변경한 경우 게임 패치와 같은 정수 범위로 상한을 제한합니다.
            forecast.AuthorityMaximum = c.Rules.AuthorityReductionPerLeader.HasValue ? Math.Clamp(cap, CampaignLimits.MinimumAuthority, int.MaxValue) : cap;
        }

        forecast.PersonnelCapacity = c.Rules.PersonnelCapacity ?? defaults?.PersonnelCapacity;
        if (c.Resources.TryGetValue("Authority", out var authority) && authority.Mode != ValueMode.Keep)
        {
            long? target = Target(authority, defaults?.Authority);
            if (!c.Leaders.PayStartingCosts && target.HasValue && forecast.AuthorityMaximum.HasValue && target > forecast.AuthorityMaximum)
                forecast.Errors.Add(GameTerms.Format($"{GameTerms.InitialAuthority} {target} > 고용 후 예상 최대 {GameTerms.Authority} {forecast.AuthorityMaximum} ({forecast.Leaders}명). {GameTerms.InitialAuthority}, {GameTerms.BaseAuthority} 또는 고용당 감소량을 조정하세요.", $"{GameTerms.InitialAuthority} {target} exceeds the post-hiring cap of {forecast.AuthorityMaximum} ({forecast.Leaders} leaders). Adjust {GameTerms.InitialAuthority}, {GameTerms.BaseAuthority} or the reduction per hire."));
            if (target is > int.MaxValue or < CampaignLimits.MinimumAuthority)
                forecast.Errors.Add(GameTerms.Range(GameTerms.InitialAuthority, target.Value, CampaignLimits.MinimumAuthority, int.MaxValue));
        }
        long? personnel = Target(c.Personnel, defaults?.Personnel);
        if ((c.Personnel.Mode != ValueMode.Keep || c.Rules.PersonnelCapacity.HasValue) && personnel.HasValue && forecast.PersonnelCapacity.HasValue && personnel > forecast.PersonnelCapacity)
            forecast.Errors.Add(GameTerms.PersonnelExceeded(personnel.Value, forecast.PersonnelCapacity.Value));
        if (personnel is > int.MaxValue or < 0)
            forecast.Errors.Add(GameTerms.Range(GameTerms.Personnel, personnel.Value, 0, int.MaxValue));
        if ((c.Leaders.Mode != LeaderMode.Vanilla || c.Leaders.SelectionCount != 0) && forecast.Leaders is < 1)
            forecast.Errors.Add(GameTerms.Format($"{GameTerms.Leader}을 최소 1명 선택하세요.", $"Select at least one {GameTerms.Leader}."));
        return forecast;
    }

    private static long? Target(ResourceOption option, int? original) => option.Mode switch {
        ValueMode.Set => option.Value,
        ValueMode.Add => original.HasValue ? (long)original.Value + option.Value : null,

        _ => original
    };
}
