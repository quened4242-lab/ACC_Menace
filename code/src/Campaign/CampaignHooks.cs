using System.Reflection;
using CampaignCustomization.Loadouts;
using Il2CppMenace.States;
using Jiangyu.Sdk;

namespace CampaignCustomization.Campaign;

// The SDK returns void. Check the proxy before registration and isolate synchronous failures.
internal sealed class CampaignHooks(IModPatches patches)
{
    private readonly Dictionary<string, string> failures = new();
    private string feature;

    internal CampaignHooks For(string key)
    {
        feature = key;
        return this;
    }

    internal void Prefix(string type, string method, int count, Action<PatchInfo> callback) =>
        Register(type, method, count, callback, true);

    internal void Postfix(string type, string method, int count, Action<PatchInfo> callback) =>
        Register(type, method, count, callback, false);

    private void Register(string type, string method, int count, Action<PatchInfo> callback, bool prefix)
    {
        string group = feature;
        if (group != null && failures.ContainsKey(group)) return;
        try
        {
            var proxy = typeof(StrategyState).Assembly.GetType(type, true);
            var target = proxy.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .Single(m => m.Name == method && m.GetParameters().Length == count);
            var args = target.GetParameters();
            if ((method == "__ctor_b__36_8" && args[0].ParameterType != typeof(bool)) ||
                (method == "_ShowPickIronManSaveGameDialog_b__46_0" && args[0].ParameterType != typeof(string)) ||
                (method == "ExecNewGame" && args[0].ParameterType != typeof(string)) ||
                (method == "CreateGlobalDifficultyObject" && target.ReturnType != typeof(Il2CppMenace.Strategy.GlobalDifficulty)) ||
                (method == "MoveNext" && target.ReturnType != typeof(bool)) ||
                ((method is "ConvertRewardRarityToPickWeight" or "ConvertItemRarityToPickWeight") && args[0].ParameterType != typeof(float)) ||
                (method == "CreateNewGame" && args[1].ParameterType != typeof(Il2CppMenace.Strategy.GlobalDifficulty)))
                throw new MissingMethodException(type, method);
            void Invoke(PatchInfo info)
            {
                if (group == null || !failures.ContainsKey(group)) callback(info);
            }
            if (prefix) patches.Prefix(type, method, count, Invoke);
            else patches.Postfix(type, method, count, Invoke);
        }
        catch (Exception error)
        {
            string reason = $"{type}.{method}/{count}: {error.Message}";
            if (group == null) throw new InvalidOperationException(reason, error);
            failures[group] = reason;
            Log.Warn($"Unavailable {group}: {reason}");
        }
    }

    internal bool Available(string featureName) => !failures.ContainsKey(featureName);

    internal string Summary => string.Join("\n", failures.Select(p => $"{p.Key}: {p.Value}"));

    internal string Missing(string key)
    {
        string group;
        if (key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) group = "Templates";
        else if (key.StartsWith(NumericRules.CampaignPrefix, StringComparison.Ordinal))
        {
            group = key[NumericRules.CampaignPrefix.Length..];
            group = NumericRules.Target(NumericRules.Campaign, group)?.Hook ?? group;
            if (key.StartsWith(NumericRules.RestockPrefix, StringComparison.Ordinal)) group = RuleId.RestockPrice;
            if (key.StartsWith(NumericRules.BlueprintPrefix, StringComparison.Ordinal)) group = "Blueprints";
        }
        else
        {
            if (failures.ContainsKey("Battle")) return "Battle";
            int split = key.LastIndexOf('.');
            group = key[(split + 1)..];
            if (group.StartsWith("AI", StringComparison.Ordinal)) group = "AI";
            else if (split > 0 && key[..split] != NumericRules.All && failures.ContainsKey("Owners")) return "Owners";
        }
        return failures.ContainsKey(group) ? group : null;
    }

    internal void Require(StartConfig config, bool ironman = false)
    {
        void Check(string group, string setting)
        {
            if (group != null && failures.TryGetValue(group, out string reason))
                throw SettingError.For(setting, SettingError.Unavailable + $" ({group} · {reason})");
        }
        if (ironman) Check("Ironman", "Ironman");
        if (config.Rules.AuthorityReductionPerLeader.HasValue) Check("HireReduction", "HireReduction");
        if (config.Leaders.FixedTeam || config.Leaders.SelectionCount != 0 || config.Leaders.Mode != LeaderMode.Vanilla)
        {
            Check("LeaderDialog", "Leaders");
            Check("StartingGrants", "Leaders");
        }
        if (config.Equipment.Enabled) Check("StartingGrants", "Equipment");
        if (config.Leaders.ExpandHiringPool) Check("StartingGrants", "ExpandHiringPool");
        if (config.Leaders.PayStartingCosts) Check("StartingGrants", "PayStartingCosts");
        foreach (string key in config.Difficulty.Adjustments.Keys) Check(Missing(key), key);
    }
}
