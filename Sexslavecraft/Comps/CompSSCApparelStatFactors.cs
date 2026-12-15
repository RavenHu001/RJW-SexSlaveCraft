using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>定义服装在穿戴时提供的角色属性乘数，供结算和物品详情共用。</summary>
    public class CompProperties_SSCApparelStatFactors : CompProperties
    {
        public List<StatModifier> equippedStatFactors;

        public CompProperties_SSCApparelStatFactors() => compClass = typeof(CompSSCApparelStatFactors);

        // 同一个 Def 可对应设置不同的两件装备。仅对 XML 已声明的属性求实例值，
        // 无实物的制作预览传 null，派生类应使用新装备的默认设置。
        protected virtual float ResolveFactor(Apparel apparel, StatDef stat, float configured) => configured;

        internal float FactorFor(StatDef stat, Apparel apparel)
        {
            if (equippedStatFactors != null)
                foreach (var modifier in equippedStatFactors)
                    if (modifier.stat == stat) return ResolveValidFactor(apparel, modifier);
            return 1f;
        }

        // Def 校验只能检查 XML 的常量。派生类返回的运行时倍率也需过滤，
        // 防止单件装备的非法值使整条属性变成 NaN 或产生负衰减。零是合法的暂停倍率。
        private float ResolveValidFactor(Apparel apparel, StatModifier modifier)
        {
            if (modifier.stat == null || !IsValidFactor(modifier.value)) return 1f;
            float factor = ResolveFactor(apparel, modifier.stat, modifier.value);
            return IsValidFactor(factor) ? factor : 1f;
        }

        internal static string FormatFactor(float factor) => $"×{factor:0.00######}";

        private static bool IsValidFactor(float factor) => float.IsFinite(factor) && factor >= 0f;

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
                yield return error;

            if (!parentDef.IsApparel)
                yield return "SSC apparel stat factors require an apparel definition.";

            if (equippedStatFactors == null)
                yield break;

            var seen = new HashSet<StatDef>();
            foreach (StatModifier modifier in equippedStatFactors)
            {
                if (modifier.stat?.parts?.Any(part => part is StatPart_SSCApparelStatFactors) != true)
                    yield return $"SSC apparel stat factor {modifier.stat?.defName} needs StatPart_SSCApparelStatFactors.";
                else if (!seen.Add(modifier.stat))
                    yield return $"Duplicate SSC apparel stat factor: {modifier.stat.defName}.";

                if (!IsValidFactor(modifier.value))
                    yield return $"SSC apparel stat factor {modifier.stat?.defName} must be finite and nonnegative.";
            }
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            if (equippedStatFactors == null)
                yield break;

            foreach (StatModifier modifier in equippedStatFactors)
            {
                float factor = ResolveValidFactor(req.Thing as Apparel, modifier);
                if (factor == 1f) continue;

                // 装备详情展示此件装备的乘数，角色属性自身的格式和隐藏阈值留给角色信息页。
                yield return new StatDrawEntry(StatCategoryDefOf.EquippedStatOffsets, modifier.stat.LabelCap,
                    FormatFactor(factor), modifier.stat.description, modifier.stat.displayPriorityInCategory);
            }
        }
    }

    // 供 ThingDef 挂载。配置由 Def 共享，组件实例无需计时或存档。
    public sealed class CompSSCApparelStatFactors : ThingComp { }

    public sealed class StatPart_SSCApparelStatFactors : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            // 原版结算装备的加法偏移时也会调用 StatPart，只在角色请求上应用穿戴乘数。
            if (!(req.Thing is Pawn pawn) || pawn.apparel == null)
                return;

            foreach (Apparel apparel in pawn.apparel.WornApparel)
                val *= FactorFor(apparel);
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (!(req.Thing is Pawn pawn) || pawn.apparel == null)
                return null;

            var lines = new List<string>();
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                float factor = FactorFor(apparel);
                if (factor != 1f)
                    lines.Add($"{apparel.LabelCap} {CompProperties_SSCApparelStatFactors.FormatFactor(factor)}");
            }
            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }

        private float FactorFor(Apparel apparel) =>
            apparel.def.GetCompProperties<CompProperties_SSCApparelStatFactors>()?.FactorFor(parentStat, apparel) ?? 1f;
    }
}
