// AI 辅助生成
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // plan 是是否已付款的唯一依据。暂停、余料为零以及出舱受阻时均保留它。
        // power 和 requestedOutput 由 SpawnSetup 从建筑组件及本次疗程恢复，不另存第二份功耗。
        private SSCConversionPlan plan;
        private CompPowerTrader power;
        private float requestedOutput;
        // 放人会同步触发容器移除、角色生成及健康通知。整个过程禁止旧命令重入。
        private bool releasing;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref plan, "conversionPlan");
            // 等待和休眠仍由原版保存。Working 只表示存在已付款的疗程，绝不用 startTick 推进工时。
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (plan == null) startTick = -1;
                else if (startTick < 0) startTick = 0;
            }
        }

        // 待机负载为零，直接调用 CanPowerNow 会按零瓦核算。仅在开窗和提交时读取整网，
        // 按原版电网的每 tick 能量单位，把本舱已计入的功耗替换为 XML 额定值。
        internal bool HasConversionPower
        {
            get
            {
                power ??= GetComp<CompPowerTrader>();
                // 耀斑期间原版只关停有负载的设备，待机零瓦的 PowerOn 可能仍为真。
                if (!Spawned || Map.gameConditionManager?.ElectricityDisabled(Map) == true ||
                    power is not { PowerOn: true, PowerNet: { } net } || !net.HasActivePowerSource) return false;
                float spare = net.CurrentEnergyGainRate() + net.CurrentStoredEnergy() - power.EnergyOutputPerTick;
                return spare + 1E-07f >= power.Props.PowerConsumption * CompPower.WattsToWattDaysPerTick;
            }
        }

        // 运行中不重复计算全网余量，通断交给原版电网。耀斑发生后原版会分批关停负载，
        // 期间 PowerOn 可能仍为真，计时与界面都应立即暂停。EMP 时实际输出也会变成零。
        internal bool RunningPowered => power is { PowerOn: true, PowerNet.hasPowerSource: true, PowerOutput: < 0f }
            && Map.gameConditionManager?.ElectricityDisabled(Map) != true;

        private void UpdateLoad()
        {
            // 断电不能把负载切回待机，否则电网重新分配时会错误地按零瓦接通本舱。
            power ??= GetComp<CompPowerTrader>();
            requestedOutput = plan?.Running == true ? -power.Props.PowerConsumption : -power.Props.idlePowerDraw;
            power.PowerOutput = requestedOutput;
        }

        /// <summary>唯一付款入口。锁定计划后才扣料，余料归零触发的组件信号不能再次提交同一份草稿。</summary>
        internal string TryStartConversion(Pawn pawn, SSCConversionDraft draft)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || draft == null || !draft.Matches(this, pawn))
                return "SSC_Pod_Changed";
            if (!HasConversionPower) return "SSC_Pod_NoPower";
            var fuel = GetComp<CompRefuelable>();
            var quote = draft.Quote;
            if (quote.PnaCost > PnaCapacity) return "SSC_Pod_OverCapacity";
            if (!(fuel.Fuel >= quote.PnaCost)) return "SSC_Pod_NotEnough";
            if (!draft.IsCurrent) return "SSC_Pod_Changed";

            // ConsumeFuel 在库存归零时同步广播 RanOutOfFuel。此时原草稿必须已经失效，
            // 回调返回后也不再改写 plan，以免覆盖期间发生的身份撤销或拆毁。
            plan = new SSCConversionPlan(pawn, quote);
            startTick = Find.TickManager.TicksGame;
            UpdateLoad();
            UpdateRunningGlow(RunningPowered, starting: true);
            fuel.ConsumeFuel(quote.PnaCost);
            return null;
        }

        // 身份写入、空壳进入和人格替换开始时，从原持有者直接定位本舱。
        // 当场永久撤销资格，等事件栈结束后再放人，避免在改写人格的过程中触发 SpawnSetup。
        internal static void RevokeFor(Pawn pawn)
        {
            if (Scribe.mode == LoadSaveMode.Inactive && pawn?.ParentHolder is Building_SSCConversionPod pod &&
                pod.plan?.Subject == pawn)
            {
                pod.plan.Revoke();
                pod.UpdateLoad();
            }
        }

        private void TickConversion()
        {
            // 原版接线和读档后可能延迟调用 SetUpPowerVars，将待机设为额定或断电设为零。
            // 比较原始负载，不用受 EMP 临时影响的读数，也不在每 tick 扫描电网或重算报价。
            if (power != null && power.powerOutputInt != requestedOutput) power.PowerOutput = requestedOutput;
            if (plan == null || releasing || !Spawned) return;

            Pawn pawn = Occupant;
            if (pawn == null || pawn != plan.Subject || pawn.Destroyed || pawn.Dead)
            {
                // 原受术者已被外部系统移走。不能弹出或处理后来进入同一容器的角色。
                ClearPlan();
                return;
            }
            // 仅在读档后的首次使用建立运行期凭据。之后一直核对原凭据，绝不重新授权。
            if (plan.Phase != SSCConversionPhase.Revoked &&
                (plan.Quote == null ? !plan.Bind(pawn) : !plan.Quote.Subject.IsOwner(pawn)))
                RevokeFor(pawn);

            AdvanceAndRelease();
        }

        // 正常计时和开发者完工共享同一出口。只缩短等待，不模拟额外的地图 tick，
        // 不重新收取 PNA，也不绕过弹出成功后才执行的项目复核与催眠结算。
        private void AdvanceAndRelease(bool finishNow = false)
        {
            if (plan.Running)
            {
                // 断电当刻停止工时和出泡。泛光与已有气泡一起渐灭，均复用这次供电判定。
                bool powered = RunningPowered;
                UpdateRunningGlow(powered);
                if (!plan.Advance(powered, finishNow)) return;
                UpdateLoad();
            }
            // 撤销可能发生在存档前最后一个事件里。读档后照常尝试首次放人，
            // 只有实际发生过落点失败才等待手动重试。人格替换期间不触发新的生成事件。
            if (!plan.WaitingForSpace) ReleasePlan(plan);
        }

        private void ClearPlan()
        {
            plan = null;
            startTick = -1;
            UpdateLoad();
        }

        internal bool HoldsPlan(SSCConversionPlan expected, Pawn pawn) =>
            !releasing && Spawned && Faction == Faction.OfPlayer && expected != null &&
            plan == expected && expected.Subject == pawn && Occupant == pawn;

        // 完成、确认中止和落点受阻后的重试共用同一个出口。失败保留原决定，既不再计时也不每 tick 重试。
        private void ReleasePlan(SSCConversionPlan expected)
        {
            if (releasing || !Spawned || plan != expected || expected.Running || Occupant != expected.Subject) return;
            Pawn pawn = expected.Subject;
            if (SSCPersonalityRuntimeUtility.IsMutating(pawn)) return;
            if (!expected.Bind(pawn)) expected.Revoke();
            releasing = true;
            try
            {
                if (!innerContainer.TryDrop(pawn, InteractionCell, Map, ThingPlaceMode.Near, out _))
                {
                    expected.MarkBlocked();
                    Messages.Message("SSC_Pod_Blocked".Translate(), this, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                // 只有放置成功才消费本次计划。先从建筑解绑，再交给计划自身的单次结算保护，
                // 防止写满恶堕触发其它系统时从原建筑取回同一份计划。
                ClearPlan();
                expected.Settle(pawn);
            }
            finally { releasing = false; }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            // 飞船转移或替换时容器可能完整保留，地图上的人物图仍需随建筑卸载。
            ClearOccupantImage();
            // 原版 WillReplace 自行保留内容。飞船整体转移时同样保留原容器和进度，
            // 仅在基类尝试掉落内容的调用期间隔离原容器，底层建筑仍接收原始移除模式。
            if (BeingTransportedOnGravship && mode != DestroyMode.WillReplace && innerContainer.Count > 0)
            {
                var held = innerContainer;
                innerContainer = new ThingOwner<Thing>(this);
                try { base.DeSpawn(mode); }
                finally { innerContainer = held; }
                return;
            }
            if (mode == DestroyMode.WillReplace || releasing || !Spawned)
            {
                base.DeSpawn(mode);
                return;
            }

            // Building_Enterable.DeSpawn 会自行 TryDropAll。先保留原对象，再检查实际落地结果，
            // 不依赖此时已失效的 Map，也不对同一人再走一遍正常弹出。
            var exiting = plan;
            // 只有移除建筑本身打断运行时才报告事故。已完工或已确认中止的疗程可能仍在等落点，
            // 此时拆舱只是放人，不能把之前的决定改成事故。断电暂停仍属于运行中。
            // Abort 会把运行态改成 Aborted，必须在调用它之前取原因。null 表示本次移除没有打断疗程。
            DestroyMode? interruptedBy = exiting?.Running == true ? mode : null;
            Pawn pawn = Occupant;
            Map map = Map;
            IntVec3 cell = Position;
            releasing = true;
            try
            {
                if (exiting != null)
                {
                    if (!exiting.Bind(pawn)) exiting.Revoke();
                    exiting.Abort();
                    ClearPlan();
                }
                base.DeSpawn(mode);
                // 舱体移除后再用腾出的原格兜底，避免四周完全堵住时人员随建筑消失。
                if (pawn != null && Occupant == pawn && !pawn.Spawned &&
                    !innerContainer.TryDrop(pawn, cell, map, ThingPlaceMode.Direct, out _))
                    Log.Error($"[SSC] Failed to release {pawn} from a removed conversion pod at {cell}.");
                if (pawn != null && pawn.Map == map) exiting?.Settle(pawn, interruptedBy);
            }
            finally { releasing = false; }
        }

        internal void ConfirmAbort(SSCConversionPlan expected)
        {
            // 读档后的首次操作可能早于建筑 Tick，先 Bind 恢复原报价，再按已用工时预估后效。
            // 原版确认框暂停游戏，取消不改变进度。确认时仍核对原计划，防止同一人出舱再入舱。
            if (!HoldsPlan(expected, expected.Subject) || !expected.Running || !expected.Bind(expected.Subject)) return;
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "SSC_Pod_AbortConfirm".Translate(expected.Subject.LabelShortCap, expected.Quote.PnaCost,
                    RecoveryText(expected.RecoveryTicks)), () =>
                {
                    if (!HoldsPlan(expected, expected.Subject) || !expected.Running || Map != Find.CurrentMap ||
                        !expected.Bind(expected.Subject)) return;
                    expected.Abort();
                    UpdateLoad();
                    ReleasePlan(expected);
                }));
        }

        // 预估按小时显示，保留到百分之一小时并向上取整，避免在边界显示“重度 · 24 小时”。
        // 短于一小时的恢复沿用原版时间单位，非零的极短时长至少显示一秒。
        private static string RecoveryTime(int ticks)
        {
            if (ticks < GenDate.TicksPerHour) return System.Math.Max(ticks, 60).ToStringTicksToPeriod();
            double hours = System.Math.Ceiling(ticks * 100d / GenDate.TicksPerHour) / 100d;
            return "SSC_Pod_Hours".Translate(hours.ToString("0.##"));
        }

        internal static string RecoveryText(int ticks) => ticks <= 0 ? "SSC_Pod_None".Translate().ToString()
            : ("SSC_Pod_" + SSCConversionUtility.GetAftereffect(ticks)).Translate() + " · " + RecoveryTime(ticks);

        private static bool DebugCommandsEnabled =>
            Prefs.DevMode && SSCMod.settings?.enableDebugGizmos == true && Scribe.mode == LoadSaveMode.Inactive;

        internal void DebugFinishConversion(SSCConversionPlan expected, Pawn pawn)
        {
            // 点击时重新核对原计划。旧按钮不能完成同一角色后来启动的新疗程。
            if (!DebugCommandsEnabled || !HoldsPlan(expected, pawn) || Map != Find.CurrentMap ||
                !expected.Running || !expected.Bind(pawn)) return;
            AdvanceAndRelease(finishNow: true);
        }

        private IEnumerable<Gizmo> ConversionCommands(SSCConversionPlan expected, Pawn pawn)
        {
            if (expected.Running)
            {
                yield return new Command_Action
                {
                    defaultLabel = "SSC_Pod_View".Translate(),
                    defaultDesc = "SSC_Pod_ViewDesc".Translate(pawn.LabelShortCap),
                    icon = def.uiIcon,
                    groupable = false,
                    action = () =>
                    {
                        if (HoldsPlan(expected, pawn) && expected.Running && Map == Find.CurrentMap && expected.Bind(pawn))
                            Find.WindowStack.Add(new Dialog_SSCConversionPod(this, pawn, expected));
                    }
                };
            }
            // 捕获生成命令时的用途。不能让旧的中止按钮在疗程完成后变成“重试弹出”。
            bool abort = expected.Running;
            yield return new Command_Action
            {
                defaultLabel = (abort ? "SSC_Pod_Abort" : "SSC_Pod_Retry").Translate(),
                defaultDesc = (abort ? "SSC_Pod_AbortDesc" : "SSC_Pod_RetryDesc").Translate(pawn.LabelShortCap),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject"),
                groupable = false,
                action = () =>
                {
                    if (!HoldsPlan(expected, pawn) || Map != Find.CurrentMap) return;
                    if (!abort) ReleasePlan(expected);
                    else if (expected.Bind(pawn)) ConfirmAbort(expected);
                }
            };
            if (expected.Running && DebugCommandsEnabled)
            {
                yield return new Command_Action
                {
                    defaultLabel = "SSC_DEV_CompleteConversion".Translate(),
                    defaultDesc = "SSC_DEV_CompleteConversion_Desc".Translate(),
                    groupable = false,
                    action = () => DebugFinishConversion(expected, pawn)
                };
            }
        }

        // 原版百分比显示会四舍五入。只在显示文字时限制末段的舍入，
        // 保证尚有剩余工时的疗程不会显示 100%，进度条和后续后遗症计算仍保留原精度。
        internal static string ProgressText(SSCConversionPlan current)
        {
            float shown = current.Running ? Mathf.Min(.99f, current.Progress) : current.Progress;
            return "SSC_Pod_Progress".Translate(shown.ToStringPercent(), current.RemainingTicks.ToStringTicksToPeriod());
        }

        private string ConversionStatus(Pawn pawn)
        {
            if (!plan.Running) return "SSC_Pod_Pending".Translate(pawn.LabelShortCap);
            string state = (RunningPowered ? "SSC_Pod_Running" : "SSC_Pod_Paused").Translate();
            return state + "  " + pawn.LabelShortCap + "\n" + ProgressText(plan);
        }
    }
}
