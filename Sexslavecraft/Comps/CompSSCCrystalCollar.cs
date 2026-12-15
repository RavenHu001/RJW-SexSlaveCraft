using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>把 XML 中各自的被动倍率按实物设置切换为零。物品详情和角色结算共用这一次换算。</summary>
    public sealed class CompProperties_SSCCrystalCollar : CompProperties_SSCApparelStatFactors
    {
        public CompProperties_SSCCrystalCollar() => compClass = typeof(CompSSCCrystalCollar);

        // 两项由物品 Def 配置，分别表示最多可注入次数和每恢复一次所需的穿戴 ticks。
        // 所有同款物品共享配置，单件的余量与进度由 Comp 保存，品质和外壳材质不参与换算。
        public int pnaCapacity = 3;
        public int pnaRechargeTicks = 20000;

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (pnaCapacity <= 0 || pnaRechargeTicks <= 0)
                yield return "Crystal collar PNA capacity and recharge interval must both be positive.";
        }

        protected override float ResolveFactor(Apparel apparel, StatDef stat, float configured)
        {
            // 制作预览只有 ThingDef，沿用新项圈默认值。实物即使放在地上也显示其保存的设置。
            // 这里只决定装备乘数，产胶等其他来源仍由 StatWorker 合成。切勿修改共享的 StatModifier。
            var collar = apparel?.TryGetComp<CompSSCCrystalCollar>();
            bool pause = stat.defName switch
            {
                SSCNaturalDecayStats.HypnosisDefName => collar?.ActiveHypnosis == true,
                SSCNaturalDecayStats.CorruptionDefName => collar?.MaintainCorruption ?? CompSSCCrystalCollar.DefaultMaintenance,
                _ => false
            };
            return pause ? 0f : configured;
        }
    }

    /// <summary>每件项圈保存自己的控制设置和 PNA 储备。穿戴效果由装备属性和穿戴 Hediff 处理，无独立 Tick。</summary>
    public sealed partial class CompSSCCrystalCollar : ThingComp
    {
        internal const string Hypnosis = "SSC_Collar_Hypnosis";
        internal const string Maintenance = "SSC_Collar_Maintenance";
        internal const string Breakdown = "SSC_Collar_AllowBreakdown";
        internal const bool DefaultMaintenance = true;

        private bool activeHypnosis;
        private bool maintainCorruption = DefaultMaintenance;
        private bool allowBreakdown;
        internal bool ActiveHypnosis => activeHypnosis;
        internal bool MaintainCorruption => maintainCorruption;
        internal bool AllowBreakdown => allowBreakdown;

        // 同一个人摘下再戴回同一件项圈也要让旧指令失效。凭据仅在运行时有效，不进存档。
        internal object WearToken { get; private set; } = new object();
        public override void Notify_Unequipped(Pawn pawn) => WearToken = new object();

        /// <summary>穿戴和关闭许可共用同一撤销入口，只影响还未确认启动的请求。</summary>
        private void ApplyBreakdownRestriction(Pawn wearer)
        {
            // 角色可能已有一份等候苏醒的满值请求。即时撤销使同一 tick 的摘戴、切换也能生效。
            // 许可随项圈实物保存，待办归佩戴者。只处理此刻实际佩戴者，不能把待办带到下一人身上。
            if (!allowBreakdown)
                wearer?.TryGetComp<CompSexSlaveTraining>()?.CancelPendingSlaveBreakdown();
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            // 先运行的穿戴组件可能在健康通知中再次移走装备，不能继续处理旧的穿戴事件。
            if (parent is Apparel apparel && apparel.Wearer == pawn)
                ApplyBreakdownRestriction(pawn);
        }

        public override void PostExposeData()
        {
            // 控制选择随物品转移。原角色的催眠、恶堕、穿戴心情分别由其健康和需求系统维护。
            // 缺字段时的默认值须和字段初始化、开关注册及制作预览一致，尤其要保留显式关闭的维持开关。
            Scribe_Values.Look(ref activeHypnosis, "sscCollarActiveHypnosis");
            Scribe_Values.Look(ref maintainCorruption, "sscCollarMaintainCorruption", DefaultMaintenance);
            Scribe_Values.Look(ref allowBreakdown, "sscCollarAllowBreakdown");
            ExposePnaReserve();
        }

        internal bool Read(string id) => id switch
        {
            Hypnosis => activeHypnosis,
            Maintenance => maintainCorruption,
            Breakdown => allowBreakdown,
            _ => false
        };

        // 只供后端通过佩戴与权限检查后调用。属性按请求取值，主动剂量等到下一个共用结算点。
        // 开关变化不重挂穿戴 Hediff，避免重置心情或在一次结算中得到新的剂量来源。
        internal void Set(string id, bool enabled)
        {
            switch (id)
            {
                case Hypnosis: activeHypnosis = enabled; break;
                case Maintenance: maintainCorruption = enabled; break;
                case Breakdown:
                    if (allowBreakdown == enabled) break;
                    allowBreakdown = enabled;
                    // 重新允许或摘下只恢复后续准入，不能制造一次新的满值跨越。
                    ApplyBreakdownRestriction((parent as Apparel)?.Wearer);
                    break;
            }
        }

        /// <summary>按颈部同槽互斥规则定位当前项圈。装备栏和反向佩戴引用都要指向这次穿戴。</summary>
        internal static CompSSCCrystalCollar WornBy(Pawn pawn)
        {
            if (pawn?.apparel == null) return null;
            foreach (Apparel item in pawn.apparel.WornApparel)
                if (item.TryGetComp<CompSSCCrystalCollar>() is { } collar && item.Wearer == pawn)
                    return collar;
            return null;
        }

        // 原版从 Pawn 的服装栏收集穿戴指令，囚犯和失控角色也能进入这里。
        // 两个指令都禁止多选合并，避免单次操作作用于多个佩戴者或消耗多件装备的储备。
        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            Pawn pawn = (parent as Apparel)?.Wearer;
            if (!SSCCrystalCollarToggleBackend.CanControl(pawn) || WornBy(pawn) != this) yield break;

            // 在生成指令时绑定本次佩戴和人格，点击时不能用当前装备重建旧指令的授权。
            var context = SSCAbilityToggleUtility.GetView(pawn, Hypnosis).Context;
            yield return new Command_Action
            {
                defaultLabel = "SSC_Collar_Control".Translate(),
                defaultDesc = "SSC_Collar_ControlTip".Translate(pawn.LabelShort),
                icon = parent.def.uiIcon,
                defaultIconColor = parent.DrawColor,
                groupable = false,
                action = () => Dialog_SSCCrystalCollar.Open(pawn, context)
            };
            yield return InjectionCommand(pawn, context);
        }
    }
}
