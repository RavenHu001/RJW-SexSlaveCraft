using System;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class CompSSCCrystalCollar
    {
        // 储备归项圈实物。pnaElapsed 记录本恢复周期内累计的有效穿戴 ticks，
        // 始终小于一个周期。卸下会移除穿戴 Hediff，转交和读档都不补算离身时间。
        private int pnaCharges;
        private int pnaElapsed;
        // 仅保护当前调用栈。健康通知可以同步触发其他操作，不能在本次扣次前再次使用同一件项圈。
        private bool injecting;
        private CompProperties_SSCCrystalCollar Settings => (CompProperties_SSCCrystalCollar)props;
        internal int PnaCharges => pnaCharges;
        /// <summary>距下一次恢复的穿戴时间。满储备返回零，界面查询不推进计时。</summary>
        internal int PnaTicksLeft => pnaCharges >= Settings.pnaCapacity ? 0 : Settings.pnaRechargeTicks - pnaElapsed;

        public override void Initialize(CompProperties properties)
        {
            base.Initialize(properties);
            // 初始化发生在创建物品和读档构造时。穿戴通知只负责绑定效果，反复摘戴不能重新充满。
            pnaCharges = Settings.pnaCapacity;
        }

        private void ExposePnaReserve()
        {
            // 用容量作为省略字段的默认值，确保完全耗尽时的 0 会显式写入存档。
            Scribe_Values.Look(ref pnaCharges, "sscCollarPnaCharges", Settings.pnaCapacity);
            Scribe_Values.Look(ref pnaElapsed, "sscCollarPnaElapsed");
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            // XML 容量或周期调小后，只保留合法的储备和进度，不在读档过程中发放次数。
            pnaCharges = Math.Clamp(pnaCharges, 0, Math.Max(0, Settings.pnaCapacity));
            pnaElapsed = pnaCharges >= Settings.pnaCapacity ? 0 :
                Math.Clamp(pnaElapsed, 0, Math.Max(0, Settings.pnaRechargeTicks - 1));
        }

        /// <summary>只由对应穿戴 Hediff 传入原版健康步长。与催眠开关、受药资格和玩家控制权相互独立。</summary>
        internal void AdvancePnaReserve(int delta)
        {
            int capacity = Settings.pnaCapacity;
            int period = Settings.pnaRechargeTicks;
            if (delta <= 0 || pnaCharges >= capacity || period <= 0) return;

            // 通常只累加一次。先扩为 long，允许合并更新一次跨过多个周期而不溢出。
            long elapsed = (long)pnaElapsed + delta;
            if (elapsed < period)
            {
                pnaElapsed = (int)elapsed;
                return;
            }
            // 到达上限即丢弃多出的时间，不能提前积攒下一次使用后的恢复进度。
            pnaCharges += (int)Math.Min(capacity - pnaCharges, elapsed / period);
            pnaElapsed = pnaCharges == capacity ? 0 : (int)(elapsed % period);
        }

        // 绘制和提交共用只读检查。界面只读取已结算的身体负荷，不能为了刷新按钮提前清算自然下降。
        private string InjectionFailure(Pawn pawn)
        {
            if (!SSCPnaExposureUtility.IsValidTarget(pawn)) return "SSC_Collar_InvalidTarget";
            if (SSCIdentityUtility.IsMaster(pawn)) return "SSC_Collar_Immune";
            if (pnaCharges <= 0) return "SSC_Collar_Empty";
            if (SSCPnaExposureUtility.GetLoad(pawn) >= 1f) return "SSC_Collar_FullLoad";
            return null;
        }

        /// <summary>对指令生成时的佩戴者提交一次注入。仅在共用入口确认实际增加并补满负荷后扣次。</summary>
        internal bool TryInjectPna(Pawn pawn, SSCAbilityToggleContext context)
        {
            // 两个 Gizmo 生成时捕获同一凭据。先绑定本实例，再由框架核对当前佩戴、人格及训练组件。
            // Hypnosis 仅用于查询同一装备的 owner，主动催眠是否开启不影响注入。
            // 健康通知可能中途换装或更换人格，继续条件只检查归属，不能因刚写满负荷就拒绝自己。
            bool Current() => ReferenceEquals(context?.Owner, WearToken) &&
                SSCCrystalCollarToggleBackend.CanControl(pawn) &&
                SSCAbilityToggleUtility.IsCurrent(pawn, Hypnosis, context);
            if (injecting || !Current() || InjectionFailure(pawn) != null) return false;

            injecting = true;
            try
            {
                // 共用入口会先清算待处理的自然下降。直接提交 1 个完整负荷，由入口钳制上限，
                // 避免按界面上的旧缺口计算剂量导致无法补满。Accepted 本身不保证有效增量。
                var result = SSCPnaExposureUtility.ApplyExposure(pawn, 1f, SSCPnaExposureSource.CrystalCollar, Current);
                if (!result.Accepted || !result.IsFull || result.AddedLoad <= 0f) return false;
                // 连续注入只改变可用次数，保留先前已经累计的 pnaElapsed。
                pnaCharges--;
                return true;
            }
            finally { injecting = false; }
        }

        private sealed class InjectCommand : Command_Action
        {
            public string CountLabel;
            public override string TopRightLabel => CountLabel;
        }

        private Command_Action InjectionCommand(Pawn pawn, SSCAbilityToggleContext context)
        {
            // 浓缩品仅提供图标。使用时无需搜寻地图库存，也不要求囚犯或失控角色执行任务。
            var drug = DefDatabase<ThingDef>.GetNamedSilentFail("Purple_Aphrodisiac_Nanofluid_Plus");
            string count = $"{pnaCharges}/{Settings.pnaCapacity}";
            string tip = "SSC_Collar_InjectTip".Translate(pawn.LabelShort, count);
            // 主人没有驱动回充的穿戴 Hediff。保留剩余进度，但不要将它显示成正在推进的倒计时。
            if (PnaTicksLeft > 0 && !SSCIdentityUtility.IsMaster(pawn))
                tip += "\n" + "SSC_Collar_NextCharge".Translate(PnaTicksLeft.ToStringTicksToPeriod());

            var command = new InjectCommand
            {
                CountLabel = count,
                defaultLabel = "SSC_Collar_Inject".Translate(),
                defaultDesc = tip,
                icon = drug?.uiIcon ?? parent.def.uiIcon,
                groupable = false,
                action = () => TryInjectPna(pawn, context)
            };
            if (InjectionFailure(pawn) is string reason) command.Disable(reason.Translate());
            return command;
        }
    }
}
