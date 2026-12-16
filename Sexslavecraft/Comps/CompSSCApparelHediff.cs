using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class CompProperties_SSCApparelHediff : CompProperties
    {
        public HediffDef hediff;
        // 仅约束这件装备附加的状态，装备自身的属性偏移继续由原版处理。
        public bool immuneForMaster;

        public CompProperties_SSCApparelHediff() => compClass = typeof(CompSSCApparelHediff);

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
                yield return error;

            if (!parentDef.IsApparel)
                yield return "SSC apparel Hediffs require an apparel definition.";
            if (hediff == null || hediff.hediffClass != typeof(Hediff_SSCApparelEffect) ||
                hediff.comps?.Any(comp => comp is HediffCompProperties_RemoveIfApparelDropped) != true ||
                hediff.stages?.Count != 1)
                yield return "SSC apparel Hediffs require a single-stage Hediff_SSCApparelEffect with RemoveIfApparelDropped.";
            if (hediff?.duplicationAllowed == true)
                yield return "SSC apparel Hediffs must disable pawn duplication.";
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            // 物品页预览穿戴后 Hediff 提供的倍率，与角色结算共用 statFactors。
            var stage = hediff?.stages?.FirstOrDefault();
            // 放在地上的实物仍沿用其保存的选择。只有制作预览使用新项圈默认设置。
            if (stage is HediffStage_SSCCrystalCollar template)
                stage = template.ForCollar((req.Thing as Apparel)?.TryGetComp<CompSSCCrystalCollar>());
            var factors = stage?.statFactors;
            if (factors == null)
                yield break;

            foreach (StatModifier modifier in factors)
            {
                if (modifier.stat == null || modifier.value == 1f)
                    continue;

                yield return new StatDrawEntry(StatCategoryDefOf.EquippedStatOffsets, modifier.stat.LabelCap,
                    CompProperties_SSCApparelStatFactors.FormatFactor(modifier.value),
                    $"{hediff.LabelCap}\n{modifier.stat.description}", modifier.stat.displayPriorityInCategory);
            }
        }
    }

    public sealed class CompSSCApparelHediff : ThingComp
    {
        private HediffDef Effect => ((CompProperties_SSCApparelHediff)props).hediff;

        private bool ImmuneForMaster => ((CompProperties_SSCApparelHediff)props).immuneForMaster;

        public override void Notify_Equipped(Pawn pawn) => RefreshEffect(pawn);

        /// <summary>身份写入、人格交接结束或读档恢复后，仅协调声明了主人免疫的穿戴状态。</summary>
        /// <remarks>这里仅检查 SSC 主人身份。共用催眠的受药资格还会排除空壳和人格交接期，
        /// 用它判断穿戴会连带撤掉仍应保留的装备效果，并中断项圈回充。</remarks>
        internal static void RefreshEligibility(Pawn pawn)
        {
            var worn = pawn?.apparel?.WornApparel;
            if (worn == null || worn.Count == 0 || Scribe.mode != LoadSaveMode.Inactive) return;
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                // 健康回调可能同步移走多件装备。下标只用于遍历，来源由实物和佩戴者共同确认。
                if (i >= worn.Count) continue;
                var source = worn[i].TryGetComp<CompSSCApparelHediff>();
                if (source?.ImmuneForMaster == true) source.RefreshEffect(pawn);
            }
        }

        public override void Notify_Unequipped(Pawn pawn)
        {
            // 脱下通知发生在容器移除之后，用 Hediff 记录的装备实例来定位来源。
            var effect = FindEffect(pawn);
            if (effect != null)
                pawn.health.RemoveHediff(effect);
        }

        private void RefreshEffect(Pawn pawn)
        {
            if (pawn?.health == null || parent is not Apparel apparel || apparel.Wearer != pawn || Effect == null)
                return;
            var current = FindEffect(pawn);
            if (ImmuneForMaster && SSCIdentityUtility.IsMaster(pawn))
            {
                // 只撤掉这件实物派生的状态。没有发生脱衣，物品上的开关、储量和剩余时间均保留。
                if (current != null) pawn.health.RemoveHediff(current);
                return;
            }
            if (current != null) return;

            var effect = HediffMaker.MakeHediff(Effect, pawn);
            var link = effect.TryGetComp<HediffComp_RemoveIfApparelDropped>();
            // MakeHediff 会调用组件与外部补丁。返回时可能已转交、获得免疫或由嵌套事件补挂。
            if (link == null || apparel.Wearer != pawn || (ImmuneForMaster && SSCIdentityUtility.IsMaster(pawn)) ||
                FindEffect(pawn) != null)
                return;

            // 健康回调可能同步脱下装备，提交前先绑定实际来源以便脱下回调能清理。
            link.wornApparel = apparel;
            pawn.health.AddHediff(effect);
        }

        private Hediff FindEffect(Pawn pawn) => pawn?.health?.hediffSet?.hediffs.FirstOrDefault(effect =>
            effect.def == Effect && ReferenceEquals(effect.TryGetComp<HediffComp_RemoveIfApparelDropped>()?.wornApparel, parent));
    }

    public sealed class Hediff_SSCApparelEffect : HediffWithComps
    {
        // 原版按 Def 和部位合并 Hediff，每件装备的来源引用需要各自保留。
        public override bool TryMergeWith(Hediff other) => false;

        // 未绑定时不能使用默认预览值，否则读档恢复引用前就会提前停止恶堕衰减。
        private static readonly HediffStage NeutralStage = new HediffStage();

        // 只切换 CurStage 返回的属性，保留原版 CurStageIndex 和严重度。
        // 四种组合因此共用同一个心情阶段，切换开关也不会重置穿戴状态的健康回调。
        public override HediffStage CurStage
        {
            get
            {
                var stage = base.CurStage;
                if (stage is not HediffStage_SSCCrystalCollar template) return stage;
                var collar = this.TryGetComp<HediffComp_SSCCrystalFacility>()?.WornCollar();
                return collar == null ? NeutralStage : template.ForCollar(collar);
            }
        }

        // 原版实例信息页默认只读 Def 上的静态阶段。动态项圈与健康悬停共用实例条目，项链走原路径。
        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req) =>
            base.CurStage is HediffStage_SSCCrystalCollar
                ? HediffStatsUtility.SpecialDisplayStats(CurStage, this)
                : base.SpecialDisplayStats(req);

        // 原版组件负责检查装备引用，先处理角色没有服装追踪器的情形。
        public override bool ShouldRemove => pawn?.apparel == null || base.ShouldRemove;
    }
}
