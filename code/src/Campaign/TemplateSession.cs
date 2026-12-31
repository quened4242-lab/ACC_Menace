using System.Reflection;
using CampaignCustomization.Loadouts;
using Il2CppMenace.Tools;
using Jiangyu.Sdk;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Owns temporary changes to shared game templates for a single campaign.
/// 캠페인 하나에 적용할 공유 게임 템플릿의 임시 변경을 관리합니다.
/// </summary>
internal sealed class TemplateSession
{
    internal const string Creating = "creating";

    // Restore only our own last write, preserving a later edit by another mod.
    // 다른 모드가 나중에 변경한 값은 남겨 두고 마지막으로 직접 쓴 값만 복원합니다.
    private sealed class Binding(object template, PropertyInfo field, object before, object after)
    {
        private bool suspended;

        internal void Apply() => field.SetValue(template, after);

        // Keep the original calculation across a visit to the new-game menu.
        // A later change by another mod ends our ownership of that field.
        internal bool SetSuspended(bool value)
        {
            if (suspended == value) return true;
            if (!Equals(field.GetValue(template), value ? after : before)) return false;
            field.SetValue(template, value ? before : after);
            suspended = value;
            return true;
        }

        internal void Restore()
        {
            if (!suspended && Equals(field.GetValue(template), after)) field.SetValue(template, before);
        }
    }

    private readonly List<Binding> applied = new();
    private string owner;
    // Resolve and validate both ends of each vector before the first write to a shared asset.
    // 공유 자산을 변경하기 전에 벡터의 양 끝값을 함께 계산해 범위를 확인합니다.
    private static List<Binding> Resolve(Dictionary<string, NumericEdit> rules)
    {
        var list = new List<Binding>();
        var seen = new HashSet<(IntPtr, string)>();
        var distances = new Dictionary<IntPtr, (int Min, int Max, string Id)>();
        var countdowns = new Dictionary<IntPtr, (int Min, int Max, string Id)>();
        var ranges = new Dictionary<(IntPtr, string), (object Target, PropertyInfo Field, UnityEngine.Vector2Int Before, UnityEngine.Vector2Int After, string Key)>();
        foreach (var (key, edit) in rules)
        {
            if (!key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) continue;
            var parts = TemplateFields.Parse(key);
            string type = parts[1], id = parts[2], fieldName = parts[3];
            object target = TemplateAccess.For(type).Resolve(id);
            if (target is not UnityEngine.ScriptableObject asset || asset == null ||
                (target is DataTemplate t && (t.m_IsGarbage || t.GetID() != id)))
                throw SettingError.For(key, SettingError.Unavailable);
            if (!seen.Add((asset.Pointer, fieldName))) throw new InvalidDataException("Duplicate template field: " + key);
            var field = TemplateAccess.Property(target, fieldName, TemplateFields.Catalog[type][fieldName]);
            if (field == null)
                throw SettingError.For(key, SettingError.Unavailable);
            var before = field.GetValue(target);
            if (before is UnityEngine.Vector2Int range)
            {
                var keyRange = (asset.Pointer, field.Name);
                if (!ranges.TryGetValue(keyRange, out var pair)) pair = (target, field, range, range, key);
                var next = pair.After;
                bool lower = fieldName.EndsWith(".x");
                double n = edit.Apply(lower ? range.x : range.y);
                if (edit.Mode == NumericMode.Percent) n = System.Math.Round(n, MidpointRounding.AwayFromZero);
                int limit = type == "OperationDurationTemplate" && fieldName.Contains("EnemyActivities.") ? int.MaxValue - 1 : int.MaxValue;
                if (n != System.Math.Truncate(n)) throw SettingError.For(key, SettingError.WholeNumber);
                if (n < 0) throw SettingError.For(key, SettingError.Result(n, 0));
                if (!(n <= limit)) throw SettingError.For(key, SettingError.OutOfRange(0, limit));
                if (lower)
                    next.x = (int)n;
                else
                    next.y = (int)n;
                ranges[keyRange] = (target, field, range, next, key);
                continue;
            }
            object after = before switch {
                bool => (object)(edit.Value == 1),
                int n => TemplateFields.ResolveInteger(key, edit, n),
                float f => TemplateFields.ResolveSingle(key, edit, f),
                _ => throw new InvalidDataException(key)
            };
            if (type is ("WeaponTemplate" or "SkillTemplate") && fieldName is ("MinRange" or "MaxRange"))
            {
                if (!distances.TryGetValue(asset.Pointer, out var distance))
                {
                    int Read(string name) => TemplateAccess.ReadValue(target, name, "System.Int32") is int n
                        ? n : throw new InvalidDataException($"{type}|{id}|{name} unavailable");
                    distance = (Read("MinRange"), Read("MaxRange"), $"{type}|{id}");
                }
                if (fieldName == "MinRange") distance.Min = (int)after;
                else distance.Max = (int)after;
                distances[asset.Pointer] = distance;
            }
            if (target is Il2CppMenace.Strategy.EnemyActivityTemplate activity &&
                fieldName is "MinCountdown" or "MaxCountdown")
            {
                if (!countdowns.TryGetValue(asset.Pointer, out var pair))
                    pair = (activity.MinCountdown, activity.MaxCountdown, id);
                if (fieldName == "MinCountdown")
                    pair.Min = (int)after;
                else
                    pair.Max = (int)after;
                countdowns[asset.Pointer] = pair;
            }
            list.Add(new Binding(target, field, before, after));
        }
        foreach (var pair in distances.Values)
            if (pair.Min > pair.Max)
                throw new InvalidDataException($"{pair.Id} · MinRange {pair.Min} > MaxRange {pair.Max} · 최소 사거리를 낮추세요 / Reduce MinRange");
        foreach (var pair in countdowns.Values)
            if (pair.Min > pair.Max)
                throw new InvalidDataException($"{pair.Id}: 최소 카운트다운 > 최대 카운트다운 / Minimum countdown exceeds maximum ({pair.Min} > {pair.Max})");
        foreach (var pair in ranges.Values)
        {
            if (pair.After.x > pair.After.y) throw SettingError.For(pair.Key, SettingError.MinimumExceeds(pair.After.x, pair.After.y));
            list.Add(new Binding(pair.Target, pair.Field, pair.Before, pair.After));
        }
        return list;
    }

    internal static void Preflight(Dictionary<string, NumericEdit> rules) => Resolve(rules);

    // A changed template can invalidate one record after a game or content update.
    // Validate all fields of that record together, without discarding unrelated records.
    private static List<Binding> ResolveSaved(Dictionary<string, NumericEdit> rules)
    {
        try { return Resolve(rules); }
        catch (Exception error) { Log.Warn("Checking saved template records separately: " + error.Message); }

        var accepted = new Dictionary<string, NumericEdit>();
        foreach (var record in rules.Where(p => p.Key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal))
                     .GroupBy(p => p.Key[..p.Key.LastIndexOf('|')]))
        {
            try
            {
                var fields = new Dictionary<string, NumericEdit>(record);
                Resolve(fields);
                foreach (var entry in fields) accepted.Add(entry.Key, entry.Value);
            }
            catch (Exception error)
            {
                LaunchNotice.Report($"템플릿 제외 / Skipped template {record.Key} · {error.Message}", error);
            }
        }
        // Keep cross-record identity and range checks even after filtering a broken record.
        return Resolve(accepted);
    }

    internal void Use(string campaign, Dictionary<string, NumericEdit> rules)
    {
        if (owner == campaign && owner != null) return;
        Clear();
        if (rules == null || !rules.Keys.Any(k => k.StartsWith(TemplateFields.Prefix))) return;
        owner = campaign;
        try
        {
            var bindings = campaign == Creating ? Resolve(rules) : ResolveSaved(rules);
            foreach (var binding in bindings)
            {
                applied.Add(binding);
                binding.Apply();
            }
            Log.Info($"Applied {applied.Count} campaign template fields.");
        }
        catch (Exception error)
        {
            Log.Error("Campaign template settings: " + error);
            Clear();
            throw;
        }
    }

    internal void BindCreated(string guid)
    {
        if (owner == Creating) owner = guid;
    }

    internal void SetMenuOpen(string guid, bool open)
    {
        if (owner == null || owner == Creating || owner != guid) return;
        for (int i = applied.Count - 1; i >= 0; i--)
        {
            try
            {
                if (!applied[i].SetSuspended(open)) applied.RemoveAt(i);
            }
            catch (Exception error)
            {
                LaunchNotice.Report("메뉴 전환 중 템플릿 복원 실패 / Template switch failed", error);
            }
        }
    }

    internal void Clear()
    {
        for (int i = applied.Count - 1; i >= 0; i--)
        {
            try
            {
                applied[i].Restore();
                applied.RemoveAt(i);
            }
            catch (Exception error)
            {
                Log.Error("Template restoration: " + error.Message);
            }
        }
        if (applied.Count > 0) throw new InvalidOperationException("Campaign template restoration incomplete");
        owner = null;
    }
}
