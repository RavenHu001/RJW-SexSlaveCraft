// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 等级 0 可能是模组定义的真实条目。未选择用可空键表示，不能按显示名称或列表位置认领。
    internal readonly record struct SSCBeautyTraitKey(string DefName, int Degree)
    {
        internal SSCBeautyTraitKey(Trait trait) : this(trait.def.defName, trait.Degree) { }
    }

    internal enum SSCBeautyTraitStatus
    {
        Ready, InvalidSubject, Recovering, InvalidTarget, AlreadyOwned, Protected, Suppressed,
        Duplicate, Changed, Applied, Partial
    }

    /// <summary>
    /// 单次预览的运行时凭据。只有目标键和待移除键用于对比方案，角色和特质引用不跨存档。
    /// 不保存相容特质。它们的增减不影响已确认方案，也不能因恢复失败而覆盖它们。
    /// </summary>
    internal sealed class SSCBeautyTraitChange
    {
        internal readonly Pawn Pawn;
        internal readonly TraitSet Traits;
        internal readonly TraitDef Definition;
        internal readonly SSCBeautyTraitKey Target;
        internal readonly IReadOnlyList<SSCBeautyTraitKey> Removed;
        internal readonly IReadOnlyList<Trait> Originals;
        private readonly object personality;
        private readonly Pawn_HealthTracker health;

        internal SSCBeautyTraitChange(Pawn pawn, TraitDef def, SSCBeautyTraitKey target, List<Trait> originals)
        {
            Pawn = pawn;
            Traits = pawn.story.traits;
            personality = SSCPersonalityRuntimeUtility.Capture(pawn);
            health = pawn.health;
            Definition = def;
            Target = target;
            Originals = originals.AsReadOnly();
            Removed = Array.AsReadOnly(originals.Select(t => new SSCBeautyTraitKey(t)).ToArray());
        }

        // 存档阶段不能调用 Preview。只核对原对象是否还在，防止同名替换通过读档获得授权。
        internal bool OriginalsPresent => Traits.allTraits != null && Originals.Select((t, i) =>
            Traits.allTraits.Contains(t) && t.def != null && new SSCBeautyTraitKey(t) == Removed[i]).All(v => v);

        internal bool SameObjects(SSCBeautyTraitChange other) => other != null && Current && other.Current &&
            Pawn == other.Pawn && Definition == other.Definition && Originals.SequenceEqual(other.Originals);

        internal bool Current => Scribe.mode == LoadSaveMode.Inactive && !Pawn.Destroyed && !Pawn.Dead &&
            ReferenceEquals(health, Pawn.health) && ReferenceEquals(Traits, Pawn.story?.traits) &&
            SSCPersonalityRuntimeUtility.IsCurrent(Pawn, personality) && !SSCPersonalityRuntimeUtility.IsMutating(Pawn);
    }

    /// <summary>只负责普通人格特质。研究、身份、舱位及付款均由疗程入口检查。</summary>
    internal static class SSCBeautyTraitUtility
    {
        // 原版特质通知可以同步进入其他模组。只在本次写入期间占用角色，不能重入第二次替换。
        private static readonly HashSet<Pawn> applying = new();

        internal static IEnumerable<SSCBeautyTraitKey> Candidates()
        {
            foreach (var def in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (!PersonalityTraitUtility.IsPersonalityTraitDef(def) || def.defName.NullOrEmpty() ||
                    def.degreeDatas == null) continue;
                foreach (var data in def.degreeDatas)
                    if (data != null && Eligible(def, data.degree))
                        yield return new SSCBeautyTraitKey(def.defName, data.degree);
            }
        }

        // 原版找不到等级时会回退到首档。现有记录须精确且唯一，新增候选还须排除含空档的定义。
        internal static TraitDegreeData ExactDegree(TraitDef def, int degree, bool rejectNullEntries = false)
        {
            if (def?.degreeDatas == null) return null;
            TraitDegreeData found = null;
            foreach (var data in def.degreeDatas)
            {
                if (data == null && rejectNullEntries) return null;
                if (data?.degree != degree) continue;
                if (found != null) return null;
                found = data;
            }
            return found;
        }

        private static bool Eligible(TraitDef def, int degree) => StatDefOf.PawnBeauty != null &&
            ExactDegree(def, degree, rejectNullEntries: true)?.statOffsets?.Any(s =>
                s?.stat == StatDefOf.PawnBeauty && float.IsFinite(s.value) && s.value != 0f) == true;

        private static bool Protected(Trait t) => !PersonalityTraitUtility.IsPersonalityTraitDef(t.def) ||
            t.sourceGene != null || t.suppressedByTrait || t.suppressedByGene != null || t.Suppressed;

        private static bool SuppressedByGene(Pawn pawn, TraitDef def, int degree) =>
            pawn.genes?.GenesListForReading.Any(g => g.Active &&
                g.def.suppressedTraits?.Any(s => s.def == def && s.degree == degree) == true) == true;

        // 预览时角色可能还在容器内。不能沿用要求 Spawned 且只能将 Beauty 提高一档的医美入口。
        internal static SSCBeautyTraitStatus Availability(Pawn pawn)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !SSCCosmeticUtility.IsLiving(pawn) ||
                pawn.story?.traits?.allTraits == null || pawn.health?.hediffSet == null ||
                !pawn.RaceProps.Humanlike || !pawn.RaceProps.IsFlesh || pawn.DevelopmentalStage != DevelopmentalStage.Adult ||
                SSCPersonalityRuntimeUtility.IsMutating(pawn)) return SSCBeautyTraitStatus.InvalidSubject;
            if (SSCDefOf.SSC_Hediff_NanoCosmeticReaction is { } reaction && pawn.health.hediffSet.HasHediff(reaction))
                return SSCBeautyTraitStatus.Recovering;

            return SSCBeautyTraitStatus.Ready;
        }

        private static SSCBeautyTraitStatus CheckTarget(Pawn pawn, SSCBeautyTraitKey target, out TraitDef def)
        {
            def = null;
            var status = Availability(pawn);
            if (status != SSCBeautyTraitStatus.Ready) return status;
            def = target.DefName.NullOrEmpty() ? null : DefDatabase<TraitDef>.GetNamedSilentFail(target.DefName);
            if (!PersonalityTraitUtility.IsPersonalityTraitDef(def) || !Eligible(def, target.Degree))
                return SSCBeautyTraitStatus.InvalidTarget;
            return SuppressedByGene(pawn, def, target.Degree) ? SSCBeautyTraitStatus.Suppressed : SSCBeautyTraitStatus.Ready;
        }

        // 冲突的旧特质可能完全不涉及魅力。原版 ConflictsWith 同时检查双方声明及共享排斥标签。
        private static SSCBeautyTraitStatus CheckConflicts(Pawn pawn, TraitDef def, int degree,
            Dictionary<string, Trait> conflicts, out Trait blocker)
        {
            conflicts.Clear();
            blocker = null;
            foreach (var t in pawn.story.traits.allTraits)
            {
                if (t?.def == null) return SSCBeautyTraitStatus.InvalidSubject;
                if (t.def != def && !def.ConflictsWith(t.def)) continue;
                blocker = t;
                if (Protected(t)) return SSCBeautyTraitStatus.Protected;
                if (t.def.defName.NullOrEmpty()) return SSCBeautyTraitStatus.InvalidTarget;
                if (!conflicts.TryAdd(t.def.defName, t)) return SSCBeautyTraitStatus.Duplicate;
                if (ExactDegree(t.def, t.Degree) == null) return SSCBeautyTraitStatus.InvalidTarget;
            }
            if (conflicts.TryGetValue(def.defName, out blocker) && blocker.def == def && blocker.Degree == degree)
                return SSCBeautyTraitStatus.AlreadyOwned;
            blocker = null;
            return SSCBeautyTraitStatus.Ready;
        }

        internal static SSCBeautyTraitStatus Preview(Pawn pawn, SSCBeautyTraitKey target,
            out SSCBeautyTraitChange change, out Trait blocker)
        {
            change = null;
            blocker = null;
            var status = CheckTarget(pawn, target, out var def);
            if (status != SSCBeautyTraitStatus.Ready) return status;
            var conflicts = new Dictionary<string, Trait>(StringComparer.Ordinal);
            status = CheckConflicts(pawn, def, target.Degree, conflicts, out blocker);
            if (status != SSCBeautyTraitStatus.Ready) return status;
            var originals = conflicts.Values.ToList();
            originals.Sort((a, b) => string.CompareOrdinal(a.def.defName, b.def.defName));
            change = new SSCBeautyTraitChange(pawn, def, target, originals);
            return SSCBeautyTraitStatus.Ready;
        }

        // 每次原版增删仍须重查。复用本次执行的字典，不重新排序、捕获人格或创建一份新的授权。
        private static bool RemainingMatches(SSCBeautyTraitChange change, int removed, Dictionary<string, Trait> conflicts)
        {
            if (!change.Current || CheckTarget(change.Pawn, change.Target, out var def) != SSCBeautyTraitStatus.Ready ||
                def != change.Definition) return false;
            if (CheckConflicts(change.Pawn, def, change.Target.Degree, conflicts, out _) != SSCBeautyTraitStatus.Ready ||
                conflicts.Count != change.Originals.Count - removed) return false;
            for (int i = removed; i < change.Originals.Count; i++)
            {
                var key = change.Removed[i];
                if (!conflicts.TryGetValue(key.DefName, out var t) || !ReferenceEquals(t, change.Originals[i]) ||
                    t.Degree != key.Degree) return false;
            }
            return change.Current;
        }

        internal static SSCBeautyTraitStatus Apply(SSCBeautyTraitChange change)
        {
            if (change == null || !change.Current || !applying.Add(change.Pawn)) return SSCBeautyTraitStatus.Changed;
            try
            {
                var conflicts = new Dictionary<string, Trait>(change.Originals.Count, StringComparer.Ordinal);
                if (!RemainingMatches(change, 0, conflicts)) return SSCBeautyTraitStatus.Changed;
                return Replace(change, conflicts);
            }
            catch (Exception e)
            {
                // 恢复本身也经过原版通知。遇到再次失败的外部补丁，不反复重试或继续删改。
                Log.Error($"[SSC] Cannot verify trait replacement for {change.Pawn}: {e}");
                return SSCBeautyTraitStatus.Partial;
            }
            finally { applying.Remove(change.Pawn); }
        }

        private static SSCBeautyTraitStatus Replace(SSCBeautyTraitChange change, Dictionary<string, Trait> conflicts)
        {
            var traits = change.Traits;
            var added = new Trait(change.Definition, change.Target.Degree);
            var abilities = change.Pawn.abilities;
            // RemoveTrait(..., true) 会解除旧特质的抑制。失败恢复时只能重新抑制原条目，
            // 不能把回调新插入的冲突也当作可恢复的旧关系。
            var suppressed = traits.allTraits.Where(t => t.suppressedByTrait &&
                change.Originals.Any(old => old.def.CanSuppress(t))).ToHashSet();
            // 原版按定义去重，RemoveTrait 却会无条件删能力。旧来源优先登记，避免把旧特质
            // 独有的能力误认成新增前已独立持有的能力。只记录永久能力，不触碰临时能力。
            var affected = new Dictionary<AbilityDef, (Ability Original, bool TargetOnly)>();
            void RememberAbilities(Trait trait)
            {
                if (abilities == null || trait.CurrentData.abilities == null) return;
                foreach (var def in trait.CurrentData.abilities)
                    if (abilities.GetAbility(def) is { } ability)
                        affected.TryAdd(def, (ability, trait == added));
            }
            foreach (var old in change.Originals) RememberAbilities(old);

            int attempted = 0;
            bool applied = false;
            try
            {
                bool valid = true;
                while (valid && attempted < change.Originals.Count)
                {
                    var old = change.Originals[attempted];
                    if (!CanChangeAbilities(change, abilities, old))
                    {
                        valid = false;
                        break;
                    }
                    attempted++;
                    traits.RemoveTrait(old, true);
                    valid = RemainingMatches(change, attempted, conflicts);
                }
                if (valid && CanChangeAbilities(change, abilities, added))
                {
                    // 旧项移除的回调可能改变能力。以真正赋予前的状态为准，外部回调也可能自行撤销。
                    RememberAbilities(added);
                    traits.GainTrait(added);
                    applied = change.Current && traits.allTraits.Contains(added) &&
                        added.def == change.Definition && added.Degree == change.Target.Degree && !Protected(added) &&
                        !SuppressedByGene(change.Pawn, added.def, added.Degree) &&
                        traits.allTraits.All(t => t == added || !added.def.CanSuppress(t));
                }
            }
            catch (Exception e)
            {
                Log.Error($"[SSC] Trait replacement interrupted for {change.Pawn}: {e}");
            }

            if (!change.Current) return SSCBeautyTraitStatus.Changed;
            try
            {
                if (!applied)
                {
                    if (CanUndoAddition(change, added) && CanChangeAbilities(change, abilities, added))
                        UndoAddition(traits, added);
                    RestoreRemoved(change, attempted, suppressed, abilities);
                }
            }
            finally
            {
                // 原版移除能力早于通知。即便后续补丁抛错，也要在原载体上核对已受影响的能力。
                RestoreSharedAbilities(change, abilities, affected, applied);
            }
            if (!change.Current) return SSCBeautyTraitStatus.Changed;
            if (applied) return SSCBeautyTraitStatus.Applied;
            return change.Originals.Take(attempted).All(t => traits.allTraits.Contains(t) && !Protected(t)) &&
                !traits.allTraits.Contains(added) && suppressed.All(t => !traits.allTraits.Contains(t) || t.suppressedByTrait)
                ? SSCBeautyTraitStatus.Changed : SSCBeautyTraitStatus.Partial;
        }

        // 原版增删特质会直接操作 pawn 当前的能力载体。回调换掉载体后，单靠事后拒绝恢复
        // 已经太晚。每次写入前都要检查，仍允许处理不授予能力的普通特质。
        private static bool CanChangeAbilities(SSCBeautyTraitChange change, Pawn_AbilityTracker original, Trait trait) =>
            change.Pawn.abilities == original || trait.CurrentData.abilities.NullOrEmpty();

        // 只能撤销亲自创建且仍归原角色的同一对象。被基因接管、改档或换成同名实例时不追删。
        private static bool CanUndoAddition(SSCBeautyTraitChange change, Trait added) =>
            change.Current && change.Traits.allTraits.Contains(added) && added.pawn == change.Pawn &&
            added.def == change.Definition && added.Degree == change.Target.Degree &&
            PersonalityTraitUtility.IsPersonalityTraitDef(added.def) && added.sourceGene == null &&
            added.suppressedByGene == null && !SuppressedByGene(change.Pawn, added.def, added.Degree);

        private static void UndoAddition(TraitSet traits, Trait added)
        {
            // 1.7 RemoveTrait 先用 HasTrait 检查未受抑制的实例。只临时解除本次新增项的特质抑制，
            // 仍由原版执行移除和通知。若补丁拒绝移除，恢复该标志，避免意外激活。
            bool suppressed = added.suppressedByTrait;
            added.suppressedByTrait = false;
            try { traits.RemoveTrait(added, true); }
            finally
            {
                if (suppressed && traits.allTraits.Contains(added)) added.suppressedByTrait = true;
            }
        }

        // 外部回调可能拒绝赋予或插入新冲突。只补回本次已移除且仍可兼容的原对象，绝不覆盖整份人格。
        private static void RestoreRemoved(SSCBeautyTraitChange change, int attempted, HashSet<Trait> suppressed,
            Pawn_AbilityTracker abilities)
        {
            var traits = change.Traits;
            for (int i = attempted - 1; i >= 0 && change.Current; i--)
            {
                var old = change.Originals[i];
                if (Protected(old) || new SSCBeautyTraitKey(old) != change.Removed[i] ||
                    SuppressedByGene(change.Pawn, old.def, old.Degree) || !CanChangeAbilities(change, abilities, old)) continue;
                var conflicts = traits.allTraits.Where(old.def.CanSuppress).ToList();
                if (conflicts.Any(t => !suppressed.Contains(t) || !t.def.canBeSuppressed)) continue;
                traits.GainTrait(old, conflicts.Count > 0);
            }
        }

        private static void RestoreSharedAbilities(SSCBeautyTraitChange change, Pawn_AbilityTracker tracker,
            Dictionary<AbilityDef, (Ability Original, bool TargetOnly)> affected, bool applied)
        {
            if (affected.Count == 0 || !change.Current || change.Pawn.abilities != tracker) return;
            bool changed = false;
            foreach (var (def, saved) in affected)
            {
                // 撤销新增项时，原先独立习得的同名能力可能没有任何特质或基因来源。
                bool keepOriginal = !applied && saved.TargetOnly;
                if (!keepOriginal && !change.Traits.allTraits.Any(t => t.CurrentData.abilities?.Contains(def) == true) &&
                    change.Pawn.genes?.GenesListForReading.Any(g => g.Active && g.def.abilities?.Contains(def) == true) != true)
                    continue;
                // 原版 GainAbility 会新建实例。复用原有永久能力后，按原版入口刷新临时能力缓存。
                int index = tracker.abilities.FindIndex(a => a.def == def);
                var ability = saved.Original;
                if (index >= 0 && tracker.abilities[index] == ability) continue;
                if (index < 0) tracker.abilities.Add(ability);
                else tracker.abilities[index] = ability;
                changed = true;
            }
            if (changed) tracker.Notify_TemporaryAbilitiesChanged();
        }
    }
}
