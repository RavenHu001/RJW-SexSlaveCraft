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

        // DataAtDegree 在等级消失时会回退到第一档。必须先精确匹配，重复定义也不任选其一。
        private static bool Eligible(TraitDef def, int degree)
        {
            if (def?.degreeDatas == null || StatDefOf.PawnBeauty == null) return false;
            TraitDegreeData found = null;
            foreach (var data in def.degreeDatas)
            {
                if (data == null) return false;
                if (data.degree != degree) continue;
                if (found != null) return false;
                found = data;
            }
            return found?.statOffsets?.Any(s => s?.stat == StatDefOf.PawnBeauty &&
                float.IsFinite(s.value) && s.value != 0f) == true;
        }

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

        internal static SSCBeautyTraitStatus Preview(Pawn pawn, SSCBeautyTraitKey target,
            out SSCBeautyTraitChange change, out Trait blocker)
        {
            change = null;
            blocker = null;
            var status = Availability(pawn);
            if (status != SSCBeautyTraitStatus.Ready) return status;
            var def = target.DefName.NullOrEmpty() ? null : DefDatabase<TraitDef>.GetNamedSilentFail(target.DefName);
            if (!PersonalityTraitUtility.IsPersonalityTraitDef(def) || !Eligible(def, target.Degree))
                return SSCBeautyTraitStatus.InvalidTarget;
            if (SuppressedByGene(pawn, def, target.Degree)) return SSCBeautyTraitStatus.Suppressed;

            // 冲突的旧特质可能完全不涉及魅力。原版 ConflictsWith 同时检查双方声明及共享排斥标签。
            var originals = new List<Trait>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in pawn.story.traits.allTraits)
            {
                if (t?.def == null) return SSCBeautyTraitStatus.InvalidSubject;
                if (t.def != def && !def.ConflictsWith(t.def)) continue;
                blocker = t;
                if (Protected(t)) return SSCBeautyTraitStatus.Protected;
                if (!seen.Add(t.def.defName)) return SSCBeautyTraitStatus.Duplicate;
                if (t.def.defName.NullOrEmpty() || t.def.degreeDatas?.Count(d => d?.degree == t.Degree) != 1)
                    return SSCBeautyTraitStatus.InvalidTarget;
                originals.Add(t);
            }
            blocker = originals.Find(t => t.def == def && t.Degree == target.Degree);
            if (blocker != null) return SSCBeautyTraitStatus.AlreadyOwned;
            originals.Sort((a, b) => string.CompareOrdinal(a.def.defName, b.def.defName));
            change = new SSCBeautyTraitChange(pawn, def, target, originals);
            return SSCBeautyTraitStatus.Ready;
        }

        // 每次原版增删都可能触发回调。只接受已确认清单中尚未执行的原实例，绝不扩大删除范围。
        private static bool RemainingMatches(SSCBeautyTraitChange change, int removed)
        {
            if (!change.Current || Preview(change.Pawn, change.Target, out var now, out _) != SSCBeautyTraitStatus.Ready ||
                now.Definition != change.Definition || now.Originals.Count != change.Originals.Count - removed) return false;
            for (int i = 0; i < now.Originals.Count; i++)
                if (!ReferenceEquals(now.Originals[i], change.Originals[i + removed]) ||
                    now.Removed[i] != change.Removed[i + removed]) return false;
            return change.Current;
        }

        internal static SSCBeautyTraitStatus Apply(SSCBeautyTraitChange change)
        {
            if (change == null || !change.Current || !applying.Add(change.Pawn)) return SSCBeautyTraitStatus.Changed;
            try
            {
                if (!RemainingMatches(change, 0)) return SSCBeautyTraitStatus.Changed;
                return Replace(change);
            }
            catch (Exception e)
            {
                // 恢复本身也经过原版通知。遇到再次失败的外部补丁，不反复重试或继续删改。
                Log.Error($"[SSC] Cannot verify trait replacement for {change.Pawn}: {e}");
                return SSCBeautyTraitStatus.Partial;
            }
            finally { applying.Remove(change.Pawn); }
        }

        private static SSCBeautyTraitStatus Replace(SSCBeautyTraitChange change)
        {
            var traits = change.Traits;
            var added = new Trait(change.Definition, change.Target.Degree);
            var abilities = change.Pawn.abilities;
            // RemoveTrait(..., true) 会解除旧特质的抑制。失败恢复时只能重新抑制原条目，
            // 不能把回调新插入的冲突也当作可恢复的旧关系。
            var suppressed = traits.allTraits.Where(t => t.suppressedByTrait &&
                change.Originals.Any(old => old.def.CanSuppress(t))).ToHashSet();
            // 原版移除特质时会无条件移除它授予的能力。撤销新增项也走这条路径，
            // 因此两侧都要记录原实例，即使本次没有需要替换的旧特质。
            var affected = new List<Ability>();
            if (abilities != null)
                foreach (var trait in change.Originals.Append(added))
                    if (trait.CurrentData.abilities != null)
                        foreach (var def in trait.CurrentData.abilities)
                            if (abilities.GetAbility(def) is { } ability && !affected.Contains(ability)) affected.Add(ability);

            int attempted = 0;
            bool applied = false;
            try
            {
                bool valid = true;
                while (valid && attempted < change.Originals.Count)
                {
                    traits.RemoveTrait(change.Originals[attempted++], true);
                    valid = RemainingMatches(change, attempted);
                }
                if (valid)
                {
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
            if (!applied) RestoreRemoved(change, attempted, added, suppressed);
            RestoreSharedAbilities(change, abilities, affected);
            if (!change.Current) return SSCBeautyTraitStatus.Changed;
            if (applied) return SSCBeautyTraitStatus.Applied;
            return change.Originals.Take(attempted).All(t => traits.allTraits.Contains(t) && !Protected(t)) &&
                !traits.allTraits.Contains(added) && suppressed.All(t => !traits.allTraits.Contains(t) || t.suppressedByTrait)
                ? SSCBeautyTraitStatus.Changed : SSCBeautyTraitStatus.Partial;
        }

        // 外部回调可能拒绝赋予或插入新冲突。只补回本次已移除且仍可兼容的原对象，绝不覆盖整份人格。
        private static void RestoreRemoved(SSCBeautyTraitChange change, int attempted, Trait added, HashSet<Trait> suppressed)
        {
            var traits = change.Traits;
            if (traits.allTraits.Contains(added) && added.def == change.Definition && !Protected(added))
                traits.RemoveTrait(added, true);
            for (int i = attempted - 1; i >= 0 && change.Current; i--)
            {
                var old = change.Originals[i];
                if (Protected(old) || new SSCBeautyTraitKey(old) != change.Removed[i] ||
                    SuppressedByGene(change.Pawn, old.def, old.Degree)) continue;
                var conflicts = traits.allTraits.Where(old.def.CanSuppress).ToList();
                if (conflicts.Any(t => !suppressed.Contains(t) || !t.def.canBeSuppressed)) continue;
                traits.GainTrait(old, conflicts.Count > 0);
            }
        }

        private static void RestoreSharedAbilities(SSCBeautyTraitChange change, Pawn_AbilityTracker tracker,
            List<Ability> affected)
        {
            if (affected.Count == 0 || !change.Current || change.Pawn.abilities != tracker) return;
            bool changed = false;
            foreach (var ability in affected)
            {
                var def = ability.def;
                if (!change.Traits.allTraits.Any(t => t.CurrentData.abilities?.Contains(def) == true) &&
                    change.Pawn.genes?.GenesListForReading.Any(g => g.Active && g.def.abilities?.Contains(def) == true) != true)
                    continue;
                // 原版 GainAbility 会新建实例。复用原有永久能力后，按原版入口刷新临时能力缓存。
                int index = tracker.abilities.FindIndex(a => a.def == def);
                if (index < 0) tracker.abilities.Add(ability);
                else tracker.abilities[index] = ability;
                changed = true;
            }
            if (changed) tracker.Notify_TemporaryAbilitiesChanged();
        }
    }
}
