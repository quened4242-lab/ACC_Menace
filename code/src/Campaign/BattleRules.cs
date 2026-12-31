using CampaignCustomization.Loadouts;
using Il2CppMenace.States;
using Il2CppMenace.Strategy;
using Il2CppMenace.Tactical;
using Il2CppMenace.Tactical.Skills;
using Jiangyu.Sdk;
using BehaviorId = Il2CppMenace.Tactical.AI.ID;
using GameCampaign = Jiangyu.Game.Strategy.Campaign;

namespace CampaignCustomization.Campaign;

/// <summary>
/// Binds combat overrides to the current tactical mission and releases them when combat ends.
/// 현재 전술 임무에 전투 규칙을 연결하고 전투가 끝나면 해제합니다.
/// </summary>
internal sealed class BattleRules
{
    internal const string KeyPrefix = CampaignRuleLaunch.SavePrefix + "combat.";
    // Resolve the most specific rule first. Old saves can identify a tactical side by number.
    // 가장 구체적인 규칙부터 찾습니다. 이전 저장 파일에는 전투 진영이 숫자로 기록될 수 있습니다.
    private sealed class StatRules
    {
        private readonly Dictionary<string, NumericEdit> factions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, NumericEdit> sides = new(StringComparer.Ordinal);
        private readonly Dictionary<int, NumericEdit> sideIds = new();
        private NumericEdit fallback;

        internal bool NeedsOwner => factions.Count != 0 || sides.Count != 0 || sideIds.Count != 0;

        internal void Add(string scope, NumericEdit edit)
        {
            if (scope == NumericRules.All)
                fallback = edit;
            else if (scope.StartsWith(NumericRules.FactionPrefix, StringComparison.Ordinal))
                factions.Add(scope[NumericRules.FactionPrefix.Length..], edit);
            else if (int.TryParse(scope, out int id))
                sideIds.Add(id, edit);
            else
                sides.Add(scope, edit);
        }

        internal NumericEdit Find(Entity entity)
        {
            if (entity == null) return fallback;
            if (factions.Count != 0)
            {
                int id = entity.GetFactionID();
                var template = id < 0 ? null : TacticalManager.Get()?.GetFaction(id)?.GetTemplate();
                if (template?.GetID() is string name && factions.TryGetValue(name, out var exact)) return exact;
            }

            if (sides.Count == 0 && sideIds.Count == 0) return fallback;
            var side = entity.GetFaction();
            if (sides.Count != 0 && sides.TryGetValue(side.ToString(), out var named)) return named;
            return sideIds.TryGetValue((int)side, out var numeric) ? numeric : fallback;
        }
    }

    private sealed class BattleSnapshot
    {
        private const int OwnerSweepInterval = 256;
        private readonly StatRules[] stats;
        private readonly Dictionary<BehaviorId, StatRules> behaviors = new();
        internal readonly int[] Percentages;
        internal readonly int[] Reported;
        internal readonly bool Scoped;
        internal bool HasBehaviors => behaviors.Count != 0;

        // Split save keys once per battle. Faction membership is still read from the live actor.
        // 저장 키는 전투마다 한 번 분리하며, 소속 진영은 전투 중인 개체에서 매번 읽습니다.
        internal BattleSnapshot(int[] percentages, Dictionary<string, NumericEdit> rules)
        {
            Percentages = percentages;
            Reported = new int[percentages.Length];
            var byName = new Dictionary<string, StatRules>(StringComparer.Ordinal);
            foreach (var (key, edit) in rules)
            {
                if (key.StartsWith(NumericRules.CampaignPrefix, StringComparison.Ordinal) ||
                    key.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) continue;

                int separator = key.LastIndexOf('.');
                if (separator < 1) continue;
                string scope = key[..separator];
                string stat = key[(separator + 1)..];
                if (stat.StartsWith("AI", StringComparison.Ordinal))
                {
                    string behavior = stat[2..];
                    if (Enum.TryParse<BehaviorId>(behavior, out var id) && id.ToString() == behavior)
                        Group(behaviors, id).Add(scope, edit);
                    continue;
                }
                Group(byName, stat).Add(scope, edit);
                if (scope != NumericRules.All) Scoped = true;
            }

            // Use the hook registration order for both modern rules and legacy percentages.
            // 현재 규칙과 기존 백분율 모두 패치 등록 순서로 색인합니다.
            stats = new StatRules[percentages.Length];
            for (int i = 0; i < stats.Length; i++)
                stats[i] = byName.GetValueOrDefault(CombatModifiers.All[i].Key);
        }

        private static StatRules Group<TKey>(Dictionary<TKey, StatRules> index, TKey key)
        {
            if (!index.TryGetValue(key, out var group))
            {
                group = new StatRules();
                index.Add(key, group);
            }
            return group;
        }

        internal NumericEdit FindBehavior(Entity actor, BehaviorId id) => behaviors.GetValueOrDefault(id)?.Find(actor);

        internal NumericEdit Find(object instance, int index)
        {
            var group = stats[index];
            if (group == null) return null;
            if (!group.NeedsOwner) return group.Find(null);
            Entity owner = instance is Skill skill ? skill.GetActor() : Owner(instance as EntityProperties);
            return group.Find(owner);
        }

        // Weak identity checks prevent native pointer reuse from inheriting another unit's owner.
        // 네이티브 포인터가 재사용되어도 다른 유닛의 소유 정보가 이어지지 않도록 약한 참조를 확인합니다.
        private readonly Dictionary<IntPtr, (Il2CppSystem.WeakReference Properties, Entity Owner)> owners = new();
        private int tags;

        internal void Tag(EntityProperties props, Entity owner)
        {
            if (props == null || owner == null) return;
            lock (owners)
            {
                if (owners.TryGetValue(props.Pointer, out var old) && old.Properties.IsAlive && old.Owner.Pointer == owner.Pointer) return;
                if (++tags % OwnerSweepInterval == 0)
                    foreach (var dead in owners.Where(kv => !kv.Value.Properties.IsAlive).Select(kv => kv.Key).ToArray())
                        owners.Remove(dead);
                owners[props.Pointer] = (new Il2CppSystem.WeakReference(props), owner);
            }
        }

        internal Entity Owner(EntityProperties props)
        {
            if (props == null) return null;
            lock (owners) return owners.TryGetValue(props.Pointer, out var value) && value.Properties.Target?.Pointer == props.Pointer ? value.Owner : null;
        }
    }

    private volatile BattleSnapshot active;

    private Mission pendingMission;
    private TacticalManager pendingManager;
    private bool initialized;

    internal void Clear()
    {
        active = null;
        pendingMission = null;
        pendingManager = null;
        initialized = false;
    }

    internal void Restore(StrategyState state, Dictionary<string, NumericEdit> rules)
    {
        if (pendingMission == null || pendingManager == null ||
            state.Operations?.GetCurrentOperation()?.GetCurrentMission()?.Pointer != pendingMission.Pointer) return;
        int[] values = new int[CombatModifiers.All.Length];
        bool changed = false;
        for (int i = 0; i < values.Length; i++)
        {
            var stat = CombatModifiers.All[i];
            int encoded = GameCampaign.ConversationVar(KeyPrefix + stat.Key);
            values[i] = CampaignRuleLaunch.IsEncoded(encoded) ? CampaignRuleLaunch.DecodeValue(encoded) : 100;
            changed |= values[i] != 100;
        }
        var snapshot = changed || rules.Keys.Any(k => !k.StartsWith(NumericRules.CampaignPrefix, StringComparison.Ordinal) &&
            !k.StartsWith(TemplateFields.Prefix, StringComparison.Ordinal)) ? new BattleSnapshot(values, rules) : null;
        var manager = pendingManager;
        pendingMission = null;
        pendingManager = null;
        active = snapshot;

        // If the save finished after tactical initialization, the normal owner callbacks
        // have already run. Reconnect existing property objects without changing stats.
        if (!initialized || snapshot?.Scoped != true) return;
        var factions = manager.GetFactions();
        if (factions != null)
            foreach (var faction in factions)
            {
                var actors = faction?.GetActors();
                if (actors == null) continue;
                foreach (var actor in actors)
                    if (actor != null) snapshot.Tag(actor.GetCurrentProperties(), actor);
            }
        var structures = manager.m_Structures;
        if (structures != null)
            foreach (var structure in structures)
                if (structure != null) snapshot.Tag(structure.GetCurrentProperties(), structure);
    }

    internal void Register(CampaignHooks patches, CampaignRules campaign)
    {
        const string managerType = "Il2CppMenace.Tactical.TacticalManager";
        patches.For("Battle").Prefix(managerType, "OnInit", 1, info =>
        {
            Clear();
            if (info.Args[0] is not Mission mission || info.Instance is not TacticalManager manager) return;
            pendingMission = mission;
            pendingManager = manager;
            campaign.RestoreCampaign(mission);
        });
        patches.For("BattleRefresh").Postfix(managerType, "OnInit", 1, info =>
        {
            if (pendingMission == null || info.Instance is not TacticalManager manager ||
                manager.Pointer != pendingManager?.Pointer) return;
            initialized = true;
            campaign.RestoreCampaign(pendingMission);
        });
        patches.For("Battle").Prefix("Il2CppMenace.States.TacticalState", "OnRemoved", 0,
            _ => Clear());
        RegisterOwners(patches.For("Owners"));
        RegisterBehaviors(patches.For("AI"));
        RegisterStats(patches);
    }

    private void RegisterOwners(CampaignHooks patches)
    {
        patches.Postfix("Il2CppMenace.Tactical.UnitActor", "GetCurrentProperties", 0, info =>
        {
            var snapshot = active;
            if (snapshot?.Scoped == true && info.Instance is Entity owner && info.Result is EntityProperties props)
                snapshot.Tag(props, owner);
        });
        // Both Create overloads have four arguments. Use the calls after property initialization.
        // Create의 두 오버로드 모두 인자가 네 개이므로 속성 초기화 뒤의 호출에 연결합니다.
        patches.Postfix("Il2CppMenace.Tactical.Actor", "SetFaction", 1, info =>
        {
            var snapshot = active;
            if (snapshot?.Scoped == true && info.Instance is Actor owner &&
                owner.TryCast<TransientActor>() is { } actor)
                snapshot.Tag(actor.GetCurrentProperties(), actor);
        });
        patches.Postfix("Il2CppMenace.Tactical.TacticalManager", "AddStructure", 1, info =>
        {
            var snapshot = active;
            if (snapshot?.Scoped == true && info.Args[0] is Structure structure)
                snapshot.Tag(structure.GetCurrentProperties(), structure);
        });
        foreach (var (method, count) in new[] { ("BuildPropertiesForUse", 4), ("BuildPropertiesForDefense", 4), ("BuildPropertiesForBeingHit", 3) })
            patches.Postfix("Il2CppMenace.Tactical.Skills.SkillContainer", method, count, info =>
            {
                var snapshot = active;
                if (snapshot?.Scoped == true && info.Instance is SkillContainer bag && info.Result is EntityProperties props)
                    snapshot.Tag(props, bag.GetOwner()?.TryCast<Entity>());
            });
        patches.Postfix("Il2CppMenace.Tactical.EntityProperties", "GetClone", 0, info =>
        {
            var snapshot = active;
            if (snapshot?.Scoped == true && info.Instance is EntityProperties source && info.Result is EntityProperties copy)
                snapshot.Tag(copy, snapshot.Owner(source));
        });
    }

    private void RegisterBehaviors(CampaignHooks patches)
    {
        // Agent may evaluate tiles twice. Only Evaluate(Actor) finalizes m_Score.
        // 에이전트는 타일을 두 번 평가할 수 있어 점수가 확정되는 Evaluate(Actor)만 패치합니다.
        patches.Postfix("Il2CppMenace.Tactical.AI.Behavior", "Evaluate", 1, info =>
        {
            var snapshot = active;
            if (snapshot?.HasBehaviors != true || info.Instance is not Il2CppMenace.Tactical.AI.Behavior behavior ||
                info.Args[0] is not Actor actor || behavior.m_Score <= 0) return;
            if (!behavior.m_IsUsedForDeploymentPhase && Il2CppMenace.Tactical.AI.Behavior.IsDeploymentPhase()) return;
            if (snapshot.FindBehavior(actor, behavior.GetID()) is NumericEdit edit)
                behavior.m_Score = edit.Integer(behavior.m_Score);
        });
    }

    private void RegisterStats(CampaignHooks patches)
    {
        for (int i = 0; i < CombatModifiers.All.Length; i++)
        {
            int index = i;
            var stat = CombatModifiers.All[i];
            string type = stat.Key == "SkillApCost" ? "Il2CppMenace.Tactical.Skills.Skill" : "Il2CppMenace.Tactical.EntityProperties";
            patches.For(stat.Key).Postfix(type, stat.Method, 0, info =>
            {
                var snapshot = active;
                if (snapshot == null) return;
                if (snapshot.Find(info.Instance, index) is NumericEdit edit)
                {
                    if (info.Result is int integer)
                        info.Result = edit.Stat(integer, stat.MinimumResult, stat.Key == "Vision" ? 1 : 0);
                    else if (info.Result is float value)
                        info.Result = edit.Stat(value);
                    return;
                }
                int percent = snapshot.Percentages[index];
                if (percent == 100) return;
                var original = info.Result;
                if (stat.Integer && original is int n && n > 0)
                    info.Result = CombatModifiers.Scale(n, percent, stat.MinimumResult);
                else if (!stat.Integer && original is float f && float.IsFinite(f) && f > 0)
                    info.Result = (float)Math.Min(float.MaxValue, (double)f * percent / 100);
                else
                    return;
                if (Interlocked.Exchange(ref snapshot.Reported[index], 1) == 0)
                    Log.Info($"Battle {stat.Key}: {original} × {percent}% = {info.Result}");
            });
        }
    }
}
