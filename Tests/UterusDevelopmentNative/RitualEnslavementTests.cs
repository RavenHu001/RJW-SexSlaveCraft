// AI 辅助生成。使用原版转奴、Lord 离场通知和完整 SSC 结算验证同场升阶。
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

internal static partial class Program
{
    private static int ritualExperienceCalls;

    private static bool ObserveRitualExperience(Pawn pawn)
    {
        Require(pawn.lord != null && pawn.lord.ownedPawns.Count == 2);
        ritualExperienceCalls++;
        return false;
    }

    private static bool RitualHistoryBoundary(ref HistoryEventsManager __result)
    {
        __result = Bare<HistoryEventsManager>();
        return false;
    }

    private static void RitualEnslavementAfterGrowth()
    {
        var hook = new Harmony("ssc.tests.ritual-successful-enslavement");
        var previousManager = breakdownMap.lordManager;
        void SkipMethod(Type type, string name) => hook.Patch(AccessTools.Method(type, name),
            prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        try
        {
            // 隔离图形、地图维护、历史事件和旁支奖励。转奴掷骰固定成功，保留实际身份变更和角色移除。
            hook.Patch(AccessTools.Method(typeof(MaterialPool), "MatFrom", new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(SoundStarter)).Where(m => m.Name == "PlayOneShot"))
                hook.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            hook.CreateClassProcessor(typeof(Harmony_BindingRitualPawnLost)).Patch();
            hook.Patch(AccessTools.Method(typeof(Rand), nameof(Rand.Chance), new[] { typeof(float) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(AllowBreakdownEnslavementRoll)));
            hook.Patch(AccessTools.PropertyGetter(typeof(Find), nameof(Find.HistoryEventsManager)),
                prefix: new HarmonyMethod(typeof(Program), nameof(RitualHistoryBoundary)));
            SkipMethod(typeof(HistoryEventsManager), "RecordEvent");
            SkipMethod(typeof(RitualRoleAssignments), "CanEverSpectate");
            SkipMethod(typeof(Pawn), "Notify_DisabledWorkTypesChanged");
            SkipMethod(typeof(PawnComponentsUtility), "AddAndRemoveDynamicComponents");
            SkipMethod(typeof(ReachabilityUtility), "ClearCacheFor");
            SkipMethod(typeof(MapPawns), "UpdateRegistryForPawn");
            SkipMethod(typeof(AddictionUtility), "CheckDrugAddictionTeachOpportunity");
            hook.Patch(AccessTools.Method(typeof(SSCMasterProgressionUtility), nameof(SSCMasterProgressionUtility.TryAddExperience)),
                prefix: new HarmonyMethod(typeof(Program), nameof(ObserveRitualExperience)));
            SkipMethod(typeof(SSCBondRelationUtility), "TryCreateAfterRitual");

            SSCMod.settings.enableRitualEnslavement = true;
            var (host, _) = BreakdownPawn(PawnIdentity.Master);
            var (target, need) = BreakdownPawn(PawnIdentity.Slave);
            target.guest = new Pawn_GuestTracker(target) { will = 0f };
            target.apparel ??= new Pawn_ApparelTracker(target);
            Require(SSCBondUtility.Bind(host, target));
            var chain = SSCBondUtility.GetChain(target);
            chain.Severity = .8f;
            need.RestoreCorruption(1f, 1f);
            Require(!target.IsSlave && target.IsColonist);

            // 使用真实角色表和 Lord 归属。六个阶段只提交完成事实，跳过地图上的双人任务。
            var ritual = new Precept_Ritual { def = new PreceptDef { label = "ritual" },
                behavior = new RitualBehaviorWorker(new RitualBehaviorDef { defName = "SSC_BindingRitualBehavior" }) };
            var roles = Bare<RitualRoleAssignments>();
            AccessTools.Field(typeof(RitualRoleAssignments), "ritual").SetValue(roles, ritual);
            AccessTools.Field(typeof(RitualRoleAssignments), "assignedRoles").SetValue(roles,
                new Dictionary<string, List<Pawn>> { ["master"] = new() { host }, ["slave"] = new() { target } });
            AccessTools.Field(typeof(RitualRoleAssignments), "spectators").SetValue(roles, new List<Pawn>());
            AccessTools.Field(typeof(RitualRoleAssignments), "allPawns").SetValue(roles, new List<Pawn> { host, target });
            var job = Bare<LordJob_Ritual>();
            AccessTools.Field(typeof(LordJob_Ritual), "ritual").SetValue(job, ritual);
            AccessTools.Field(typeof(LordJob_Ritual), "assignments").SetValue(job, roles);
            var manager = breakdownMap.lordManager = Bare<LordManager>();
            manager.map = breakdownMap;
            var lord = job.lord = new Lord { lordManager = manager };
            AccessTools.Field(typeof(LordManager), "lords").SetValue(manager, new List<Lord> { lord });
            AccessTools.Field(typeof(Lord), "curJob").SetValue(lord, job);
            AccessTools.Field(typeof(Lord), "graph").SetValue(lord, new StateGraph());
            AccessTools.Field(typeof(Lord), "curLordToil").SetValue(lord, Bare<LordToil_DefendPoint>());
            host.lord = target.lord = lord;
            lord.ownedPawns.Add(host);
            lord.ownedPawns.Add(target);
            for (int i = 0; i < BindingRitualStateUtility.PhaseCount; i++)
            {
                Require(BindingRitualStateUtility.TryBeginPhase(host, target, lord));
                Require(BindingRitualStateUtility.TryCompletePhase(host, target, lord));
            }

            var worker = new RitualOutcomeEffectWorker_SSCBinding(new RitualOutcomeEffectDef
            {
                startingQuality = .75f, comps = new(),
                outcomeChances = new() { new RitualOutcomePossibility { chance = 1f, description = "result", label = "result" } }
            });
            ritualExperienceCalls = 0;
            breakdownLetters.Clear();
            worker.Apply(1f, new(), job);
            Require(target.IsSlave && target.lord == null && job.PawnWithRole("slave") == null);
            worker.Apply(1f, new(), job);
            Equal(1f, need.CurLevel);
            Equal(.9f, chain.Severity);
            Equal(4, SSCIdentityUtility.GetSexSlaveStage(target));
            Equal(1, ritualExperienceCalls);
            Equal(1, breakdownLetters.Count);
        }
        finally
        {
            breakdownMap.lordManager = previousManager;
            hook.UnpatchAll(hook.Id);
        }
    }
}
