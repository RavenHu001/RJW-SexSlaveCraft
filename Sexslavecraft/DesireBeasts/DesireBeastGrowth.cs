// AI 辅助生成
using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 全物种共用的 XML 参数。曲线末点限定参与计算的体型，不修改 Pawn 或物种定义。
    /// 计时和鼠标预览都走 GrowthSize 与 Days，便于调参后保持一致。
    /// </summary>
    public sealed class DesireBeastGrowth : DefModExtension
    {
        public SimpleCurve sizeCurve;
        public float baseDays, exponent, minDays, maxDays;
        // 全阶段共用，独立于体型曲线。旧的 Def 补丁未指定此字段时仍按原剂量补充。
        public float pnaNeedRefillFactor = 1f;

        // 一个扩展属于一个 HediffDef。在实际附着时才读取完成交叉引用的 XML，
        // 取所有档的并集，确保降档或移除时连仅在旧档出现的属性也能失效。
        [Unsaved(false)] private StatDef[] cachedStats;

        internal void ClearStageStats(HediffDef def, Pawn pawn)
        {
            if (def.stages == null) return;
            cachedStats ??= CollectCacheableStats(def);
            foreach (var stat in cachedStats) stat.Worker.ClearCacheForThing(pawn);
        }

        // 同一项常在四档反复出现，也可能同时有加值和倍率。每次通知只清理该动物一次。
        // Core 的三甲与攻防倍率不缓存，体型变化时由 CurStage 直接给出实时值。
        private static StatDef[] CollectCacheableStats(HediffDef def)
        {
            var unique = new HashSet<StatDef>();
            foreach (var stage in def.stages)
            {
                Collect(stage?.statOffsets);
                Collect(stage?.statFactors);
            }
            var result = new StatDef[unique.Count];
            unique.CopyTo(result);
            return result;

            void Collect(List<StatModifier> modifiers)
            {
                if (modifiers == null) return;
                foreach (var mod in modifiers)
                    if (mod.stat?.cacheable == true) unique.Add(mod.stat);
            }
        }

        internal static bool Positive(float value) => float.IsFinite(value) && value > 0f;

        // 幼兽按成年基础体型保底，长大超过基础值时采用实际体型。
        // 非正值和 NaN 回退为 1，正无穷由末点上限截断，保证极端模组动物也能完成成长。
        internal float GrowthSize(float current, float adult)
        {
            float limit = sizeCurve[sizeCurve.PointsCount - 1].x;
            static float Valid(float value) => value > 0f ? value : 1f;
            return Math.Min(limit, Math.Max(Valid(current), Valid(adult)));
        }

        internal double Days(float size) => Math.Clamp(baseDays * Math.Pow(size, exponent), minDays, maxDays);

        internal double Estimate(Pawn target) => Days(GrowthSize(target.BodySize, target.RaceProps.baseBodySize));

        /// <summary>拒绝非有限计时和不递增的曲线，防止零耗时、无穷增量或错误的体型上限。</summary>
        public override IEnumerable<string> ConfigErrors()
        {
            if (!float.IsFinite(pnaNeedRefillFactor) || pnaNeedRefillFactor < 0f)
                yield return "pnaNeedRefillFactor must be finite and non-negative.";
            if (!Positive(baseDays) || !Positive(exponent) || !Positive(minDays) || !Positive(maxDays) || minDays > maxDays)
                yield return "DesireBeastGrowth requires positive finite baseDays, exponent and minDays <= maxDays.";
            if (sizeCurve == null || sizeCurve.PointsCount < 2)
            {
                yield return "sizeCurve needs at least two points.";
                yield break;
            }
            float previous = 0f;
            foreach (var point in sizeCurve)
            {
                if (!Positive(point.x) || point.x <= previous || !Positive(point.y))
                    yield return "sizeCurve requires positive finite values and strictly increasing sizes.";
                previous = point.x;
            }
        }
    }

    // DefOf 解析完成后核对跨 Def 约束。错误配置禁止施放，不让无效天数污染存档。
    [StaticConstructorOnStartup]
    internal static class DesireBeastSettings
    {
        internal static readonly bool Valid;

        static DesireBeastSettings()
        {
            string error = Error(DesireBeastDefOf.SSC_Hediff_DesireBeast, DesireBeastDefOf.SSC_ShapeDesireBeast,
                SSCDefOf.SSC_Hediff_MasterProgression);
            Valid = error == null;
            if (!Valid) Log.Error("[SSC] " + error);
        }

        // 与当前已合并的主人定义比较，第三阶段的实际经验由主人 Def 决定，不在这里重复写死。
        internal static string Error(HediffDef beast, AbilityDef skill, HediffDef master)
        {
            if (beast?.stages?.Count != 5 || beast.maxSeverity != 1f ||
                beast.stages[0]?.minSeverity != 0f || beast.stages[4]?.minSeverity != 1f)
                return "SSC_Hediff_DesireBeast.stages requires five stages from 0 to maxSeverity 1.";
            for (int i = 1; i < beast.stages.Count; i++)
                if (beast.stages[i] == null || !(beast.stages[i].minSeverity > beast.stages[i - 1].minSeverity))
                    return $"SSC_Hediff_DesireBeast.stages[{i}].minSeverity must increase.";
            if (!(beast.initialSeverity > 0 && beast.initialSeverity < beast.stages[1].minSeverity))
                return "SSC_Hediff_DesireBeast.initialSeverity must be positive and in stage one.";
            var growth = beast.GetModExtension<DesireBeastGrowth>();
            if (growth == null) return "Missing SSC_Hediff_DesireBeast.DesireBeastGrowth.";
            foreach (string error in growth.ConfigErrors()) return "SSC_Hediff_DesireBeast: " + error;
            float maximum = 0f;
            foreach (var point in growth.sizeCurve) maximum = Math.Max(maximum, point.y);
            for (int i = 0; i < beast.stages.Count; i++)
            {
                if (beast.stages[i] is not HediffStage_DesireBeast stage)
                    return $"SSC_Hediff_DesireBeast.stages[{i}] must use HediffStage_DesireBeast.";
                string field = stage.Error(maximum);
                if (field != null) return $"SSC_Hediff_DesireBeast.stages[{i}].{field} is invalid at size factor {maximum}.";
            }
            if (skill?.verbProperties == null || !DesireBeastGrowth.Positive(skill.verbProperties.warmupTime) ||
                skill.cooldownTicksRange.min <= 0 || skill.cooldownTicksRange.min != skill.cooldownTicksRange.max)
                return "SSC_ShapeDesireBeast requires positive warmupTime and a fixed positive cooldownTicksRange.";
            int unlockStage = skill.GetModExtension<DesireBeastUnlock>()?.masterStage ?? 0;
            if (unlockStage <= 0 || master?.stages == null || unlockStage > master.stages.Count)
                return "SSC_ShapeDesireBeast.masterStage must identify an SSC_Hediff_MasterProgression stage.";
            return null;
        }
    }

    /// <summary>XML 使用从一开始的阶段序号，读取时与原版从零开始的 CurStageIndex 对齐。</summary>
    public sealed class DesireBeastUnlock : DefModExtension
    {
        public int masterStage;
    }

    public sealed partial class Hediff_DesireBeast
    {
        // 原版保存 float 严重度。只另存舍入差，读档不重算历史进度，换体型只改变后续速率。
        private double remainder;
        private float lastSize;
        private double perTick;
        private DesireBeastGrowth growth;

        // 补偿 float 在 0.01 等整千分位附近的表示误差。紧邻 1 的前一个 float 也在补偿范围内，
        // 故未满时将显示值限制到 999‰。只读一次实际进度，不改写成长余量和原版跨档判定。
        public override string SeverityLabel
        {
            get
            {
                float value = Severity;
                if (value >= 1f) return "100%";
                double tenths = Math.Min(999d, Math.Floor(value * 1000d + 0.0001d));
                return tenths / 10d + "%";
            }
        }

        // 消费外部重复添加，不让原版叠加严重度。
        public override bool TryMergeWith(Hediff other) => other?.def == def;

        // 开发模式按实际 XML 门槛逐档推进。手工设置精确进度时丢弃此前积累的浮点尾差，
        // 仍走原版 Severity setter，以便与自然跨档触发同一套健康通知和缓存刷新。
        internal bool DebugAdvanceStage()
        {
            int next = CurStageIndex + 1;
            if (!DesireBeastSettings.Valid || next >= def.stages.Count) return false;
            remainder = 0d;
            Severity = def.stages[next].minSeverity;
            return true;
        }

        /// <summary>
        /// 只消费健康系统传入的 delta，不按绝对时钟追补。商队和地图交接共用同一份余量，
        /// 阵营不影响身体进度。离开正常模拟、冷冻或满值时无需重新求体型。
        /// </summary>
        private void Grow(int delta)
        {
            if (Severity >= 1f || delta <= 0 || pawn.Dead || pawn.Suspended ||
                (!pawn.SpawnedOrAnyParentSpawned && !pawn.IsCaravanMember()) || !DesireBeastSettings.Valid) return;
            growth ??= def.GetModExtension<DesireBeastGrowth>();
            Advance(delta, growth.GrowthSize(pawn.BodySize, pawn.RaceProps.baseBodySize));
        }

        /// <summary>用当前体型折算本段时间。速率只在首次调用、读档或体型实际变化时重算。</summary>
        internal void Advance(int delta, float size)
        {
            if (Severity >= 1f || delta <= 0) return;
            if (lastSize != size)
            {
                growth ??= def.GetModExtension<DesireBeastGrowth>();
                perTick = (1d - def.initialSeverity) / (GenDate.TicksPerDay * growth.Days(size));
                lastSize = size;
            }
            // 累积区间是初值到 1 的差值。用 double 保留上次写回 float 严重度时丢失的部分，
            // 避免长期短间隔更新造成提前或延后满级。跨阶段通知仍由原版 Severity 属性负责。
            double next = Severity + remainder + delta * perTick;
            float rounded = next >= 1d - 1e-10 ? 1f : (float)next;
            remainder = rounded >= 1f ? 0d : next - rounded;
            Severity = rounded;
        }
    }
}
