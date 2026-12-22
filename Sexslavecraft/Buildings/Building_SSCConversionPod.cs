using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 单人转化舱。Building_Enterable 负责保存待入舱者和容器，并通过
    /// IsContentsSuspended 暂停容器内的人员。读档直接沿用这两份数据，无需重新派工。
    /// </summary>
    /// <remarks>
    /// 空舱时两者均空。等待期间只登记 selectedPawn，入舱成功后由 innerContainer 持有人员。
    /// 单纯休眠始终保留基类 startTick = -1，避免 Working 把等待或休眠时间算作改造工时。
    /// 只有付款后才建立疗程。正常释放、手动中止和拆毁的统一结算见 Conversion 部分。
    /// </remarks>
    public sealed partial class Building_SSCConversionPod : Building_Enterable, IThingHolderEvents<Thing>
    {
        private Pawn Occupant => innerContainer.Count == 0 ? null : innerContainer[0] as Pawn;

        // 只区分本次运行中的入舱经历。读档直接还原容器，初始版本 0 同样有效。
        // 窗口、命令和取图都不跨读档保存，已付款的疗程仍由原计划绑定与结算。
        internal long OccupancyVersion { get; private set; }

        void IThingHolderEvents<Thing>.Notify_ItemAdded(Thing item) => OccupancyChanged(item);
        void IThingHolderEvents<Thing>.Notify_ItemRemoved(Thing item) => OccupancyChanged(item);

        private void OccupancyChanged(Thing item)
        {
            if (item is not Pawn pawn) return;
            // 原版在实际交接后通知。先失效旧请求，再刷新肖像，避免回调复用旧草稿。
            // 弹出受阻、指派和断电均不改变容器。取图中的资源由取图方恢复共享相机后释放。
            OccupancyVersion++;
            if (imagePawn != null) ClearOccupantImage();
            SSCConversionPodSleepUtility.NotifyContainmentChanged(pawn);
        }

        // 仅用于待机操作资格。运行中和等待弹出的人同样处于休眠，统一由 IsSleeping 查询。
        internal bool IsResting(Pawn pawn) => Spawned && Faction == Faction.OfPlayer && !Working && plan == null && !releasing &&
            pawn != null && ReferenceEquals(Occupant, pawn) && !pawn.Dead && !pawn.Destroyed;

        // 休眠是容器状态，配置疗程还要求上一次后遗症已经消失。把这项限制放在开窗和草稿检查，
        // 保证恢复中的人员仍能由原版任务送进来，也能在没有电力或 PNA 的情况下直接弹出。
        internal bool CanConfigureConversion(Pawn pawn) =>
            IsResting(pawn) && HediffComp_SSCConversionRecovery.Find(pawn) == null;

        internal float PnaCapacity => this.GetComp<CompRefuelable>().Props.fuelCapacity;
        internal float AvailablePna => this.GetComp<CompRefuelable>().Fuel;

        public override Vector3 PawnDrawOffset => Vector3.zero;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            power = GetComp<CompPowerTrader>();
            UpdateLoad();
        }

        protected override void Tick()
        {
            base.Tick();
            // 等待搬运可能跨越多天。目标死亡或被销毁后释放指派，让空舱可重新选人。
            // 搬运途中目标也会离开地图生成列表，不能用 !Spawned 清理，更不能清空搬运者的容器。
            if (selectedPawn != null && (selectedPawn.Destroyed || selectedPawn.Dead))
                selectedPawn = null;
            TickConversion();
        }

        // 与原版入舱名单保持相同的殖民地关系限制。SSC 主人仍列在菜单中，由 Admission 给出禁用原因。
        private static bool IsCandidate(Pawn pawn) =>
            pawn != null && !pawn.Dead && !pawn.Destroyed && pawn.RaceProps.Humanlike &&
            (pawn.IsColonist || pawn.IsSlaveOfColony || pawn.IsPrisonerOfColony) && !pawn.IsQuestLodger();

        /// <summary>
        /// 菜单和入舱任务共用的休眠准入条件。选人时尚无指派，故把指派匹配留给 CanAcceptPawn。
        /// 无电、无 PNA 均允许休眠。催眠资格、物资和项目条件留到提交改造方案时检查。
        /// </summary>
        private AcceptanceReport Admission(Pawn pawn)
        {
            if (!Spawned || Faction != Faction.OfPlayer || plan != null || releasing ||
                innerContainer.Count != 0 || !IsCandidate(pawn))
                return false;
            // 原版 CarryToBuilding 抱起目标后，目标的 Map 会变成 null。只认可同图搬运者
            // 当前实际抱着的角色，避免从其他建筑、运输容器或另一张地图直接取人。
            if (pawn.Spawned)
            {
                if (pawn.Map != Map) return false;
            }
            else if (pawn.ParentHolder is not Pawn_CarryTracker carrier ||
                     carrier.CarriedThing != pawn || carrier.pawn.Map != Map) return false;
            if (SSCIdentityUtility.IsMaster(pawn)) return "SSC_Pod_Master".Translate();
            return true;
        }

        public override AcceptanceReport CanAcceptPawn(Pawn pawn)
        {
            // EnterBuilding 和 CarryToBuilding 的失败条件都会反复调用此处。
            // 保持查询无副作用，取消或换人后让旧任务自行失败，不能由查询重新建立指派。
            if (pawn == null || pawn != selectedPawn) return false;
            return Admission(pawn);
        }

        // 右键菜单在指派前打开，不能用要求已有指派的 CanAcceptPawn 筛选。
        // 囚犯及倒地者继续由「装入人员」安排搬运，右键只给本人下达步行入舱命令。
        private AcceptanceReport DirectEntry(Pawn pawn)
        {
            if (!Spawned || Faction != Faction.OfPlayer || pawn == null || !pawn.IsColonistPlayerControlled ||
                pawn.Downed || pawn.IsPrisonerOfColony || pawn.Map != Map)
                return false;
            if (innerContainer.Count != 0 || plan != null || releasing)
                return "Occupied".Translate();
            if (selectedPawn != null && selectedPawn != pawn)
                return "WaitingForPawn".Translate(selectedPawn.Named("PAWN"));

            AcceptanceReport report = Admission(pawn);
            if (!report.Accepted) return report;
            if (!pawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
                return "NoPath".Translate();
            return true;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
                yield return option;

            AcceptanceReport report = DirectEntry(selPawn);
            if (!report.Accepted)
            {
                if (!report.Reason.NullOrEmpty())
                    yield return new FloatMenuOption(
                        "CannotEnterBuilding".Translate(this) + ": " + report.Reason.CapitalizeFirst(), null);
                yield break;
            }

            // 沿用培育舱的预留提示与点击目标复核。菜单停留期间若取消或换人，
            // 旧选项不能恢复指派；身份、行动能力和交互格可达性也按点击时的情况复查。
            Pawn pending = selectedPawn;
            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption("EnterBuilding".Translate(this), () =>
                {
                    if (selectedPawn != pending || !DirectEntry(selPawn)) return;
                    SelectPawn(selPawn);
                }), selPawn, this);
        }

        public override void TryAcceptPawn(Pawn pawn)
        {
            // 到达后还有原版等待动作。最终交接时再核对指派、身份和容量，检查通过前保留原持有者。
            if (!CanAcceptPawn(pawn) || !innerContainer.CanAcceptAnyOf(pawn)) return;
            Map map = Map;
            IntVec3 previousCell = pawn.Spawned ? pawn.Position : InteractionCell;
            bool reselect = pawn.DeSpawnOrDeselect();
            // 自行进入者已从地图移除，搬运目标仍归搬运者持有。TryAddOrTransfer 兼顾这两条路径。
            // 失败时只放回已经失去持有者的人员，避免在搬运者仍持有目标时又生成一份。
            if (innerContainer.TryAddOrTransfer(pawn))
                selectedPawn = null;
            else if (!pawn.Spawned && pawn.holdingOwner == null && !pawn.Destroyed)
                GenSpawn.Spawn(pawn, previousCell, map);
            if (reselect) Find.Selector.Select(pawn, playSound: false, forceDesignatorDeselect: false);
        }

        private void ShowCandidates()
        {
            if (!Spawned || selectedPawn != null || innerContainer.Count != 0) return;
            var options = new List<FloatMenuOption>();
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.Where(IsCandidate)
                         .OrderBy(p => p.IsPrisonerOfColony).ThenBy(p => p.LabelShort))
            {
                AcceptanceReport report = Admission(pawn);
                if (report.Accepted)
                    options.Add(new FloatMenuOption(pawn.LabelShortCap, () => SelectPawn(pawn), pawn, Color.white));
                else if (!report.Reason.NullOrEmpty())
                    options.Add(new FloatMenuOption(pawn.LabelShortCap + " (" + report.Reason + ")", null, pawn, Color.white));
            }
            if (options.Count == 0) options.Add(new FloatMenuOption("SSC_Pod_NoCandidates".Translate(), null));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        protected override void SelectPawn(Pawn pawn)
        {
            // 菜单打开后舱位、角色位置或身份都可能变化。新指派只接受仍在地图上的候选人。
            if (pawn == null || !pawn.Spawned || !Admission(pawn)) return;
            // 原版自行入舱任务可能被征召等操作打断。允许本人重发命令，不能顶替其他人。
            if (selectedPawn != null && selectedPawn != pawn) return;
            // 仅在下令时检查同图同类舱体，防止两座舱同时等待同一人。
            foreach (Thing other in Map.listerThings.ThingsOfDef(def))
            {
                if (other != this && other is Building_SSCConversionPod pod && pod.SelectedPawn == pawn)
                {
                    Messages.Message("SSC_Pod_AlreadyAssigned".Translate(pawn.LabelShortCap), pod,
                        MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
            }
            // 基类为可行动的非囚犯下达自行进入命令。清醒囚犯及倒地者只登记，
            // 由搬运工作在有合适人手时领取，避免同时派出两个入舱任务。
            base.SelectPawn(pawn);
        }

        private void CancelLoading(Pawn pawn)
        {
            if (selectedPawn != pawn) return;
            selectedPawn = null;
            // 只打断前往本舱的命令。搬运任务自行通过 CanAcceptPawn 失效并放下目标。
            if (pawn.CurJobDef == JobDefOf.EnterBuilding && pawn.CurJob.targetA.Thing == this)
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private void Eject(Pawn pawn)
        {
            if (!IsResting(pawn)) return;
            // 直接让容器从正面交互格开始寻找落点。若先 Remove 再放置，失败时会失去持有关系。
            // TryDrop 失败时人员仍在舱内休眠，玩家腾出空间后可以重试。
            if (!innerContainer.TryDrop(pawn, InteractionCell, Map, ThingPlaceMode.Near, out _))
                Messages.Message("SSC_Pod_Blocked".Translate(), this, MessageTypeDefOf.RejectInput, historical: false);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            // 基类提供舱内角色选择和组件命令（含 PNA 库存与自动补料开关）。
            // 以下命令捕获生成按钮时对应的人员，执行时复核，防止旧按钮作用于后来入舱的人。
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (!Spawned || Faction != Faction.OfPlayer || releasing) yield break;
            if (Occupant is Pawn occupant)
            {
                if (plan != null)
                {
                    foreach (var command in ConversionCommands(plan, occupant)) yield return command;
                    yield break;
                }
                long version = OccupancyVersion;
                if (IsResting(occupant))
                {
                    var start = new Command_Action
                    {
                        defaultLabel = "SSC_Pod_Start".Translate(),
                        defaultDesc = "SSC_Pod_OpenDesc".Translate(occupant.LabelShortCap),
                        icon = def.uiIcon,
                        // 多选建筑时每座舱有不同的受术者，不能合并执行。
                        groupable = false,
                        action = () =>
                        {
                            if (version == OccupancyVersion && Map == Find.CurrentMap && CanConfigureConversion(occupant))
                                Find.WindowStack.Add(new Dialog_SSCConversionPod(this, occupant));
                        }
                    };
                    // 休眠不会消耗剩余恢复时间。只禁用转化，保留选人和弹出命令。
                    if (HediffComp_SSCConversionRecovery.Find(occupant) is { } recovery)
                        start.Disable("SSC_Pod_Recovering".Translate(RecoveryTime(recovery.ticksToDisappear)));
                    yield return start;
                }
                yield return new Command_Action
                {
                    defaultLabel = "SSC_Pod_Eject".Translate(),
                    defaultDesc = "SSC_Pod_EjectDesc".Translate(occupant.LabelShortCap),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject"),
                    groupable = false,
                    action = () => { if (version == OccupancyVersion) Eject(occupant); }
                };
            }
            else if (selectedPawn is Pawn pending)
            {
                yield return new Command_Action
                {
                    defaultLabel = "CommandCancelLoad".Translate(),
                    defaultDesc = "CommandCancelLoadDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = () => CancelLoading(pending)
                };
            }
            else
            {
                yield return new Command_Action
                {
                    defaultLabel = "InsertPerson".Translate() + "...",
                    defaultDesc = "SSC_Pod_LoadDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Gizmos/InsertPawn"),
                    action = ShowCandidates
                };
            }
        }

        public override string GetInspectString()
        {
            string info = base.GetInspectString();
            Pawn pawn = Occupant ?? selectedPawn;
            if (pawn == null) return info;
            if (plan != null)
                return (info.NullOrEmpty() ? "" : info + "\n") + ConversionStatus(pawn);
            string key = innerContainer.Count > 0 ? "SSC_Pod_Asleep" : "SSC_Pod_Waiting";
            return (info.NullOrEmpty() ? "" : info + "\n") + key.Translate(pawn.LabelShortCap);
        }
    }
}
