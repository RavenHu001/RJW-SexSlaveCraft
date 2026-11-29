// AI 辅助生成：复用实际 RJW Orgasm、需求和 Scribe 宿主；任务与位置由夹具提供。
using System.Xml.Linq;
using HarmonyLib;
using RimWorld;
using rjw;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    private static readonly HashSet<Pawn> sceneFixturePawns = new();
    private static Pawn giftSource, giftTarget;

    private static void PartnerCorruptionTests(string repo, Harmony harmony)
    {
        // 戒律资格与生成由 CultureNative 解析实际 XML；这里沿实际 Ideo 缓存和 RJW 事件验证消费者。
        var defs = new List<PreceptDef>();
        var issue = new IssueDef { defName = "SSC_Issue_PartnerCorruption" };
        foreach (var node in XDocument.Load(Path.Combine(repo, "1.7/Defs/PreceptDefs/SSC_Precepts_PartnerCorruption.xml")).Root.Elements("PreceptDef"))
        {
            var def = new PreceptDef { defName = (string)node.Element("defName"), issue = issue };
            DefDatabase<PreceptDef>.Add(def); defs.Add(def);
        }
        var ideology = AccessTools.Field(typeof(ModsConfig), "ideologyActive");
        object originalIdeology = ideology.GetValue(null);
        var spawned = AccessTools.PropertyGetter(typeof(Thing), "Spawned");
        var setup = AccessTools.Method(typeof(JobDriver_Sex), "SetupOrgasmTicks");
        var giftEligibility = AccessTools.Method(typeof(SSCDesireInfestationUtility), nameof(SSCDesireInfestationUtility.CanAffect));
        const string ownerlessName = "SSC_Hediff_OwnerlessSlave";
        bool ownsOwnerlessDef = DefDatabase<HediffDef>.GetNamedSilentFail(ownerlessName) == null;
        var ownerlessDef = ImprintBoundaryDef(ownerlessName, typeof(Hediff_SSCOwnerlessSlave));
        harmony.Patch(spawned, prefix: new HarmonyMethod(typeof(Program), nameof(PartnerFixtureSpawned)));
        harmony.Patch(setup, prefix: new HarmonyMethod(typeof(Program), nameof(PartnerFixtureReset)));
        harmony.Patch(giftEligibility, prefix: new HarmonyMethod(typeof(Program), nameof(GiftEligibilityBoundary)));
        ideology.SetValue(null, true);
        try
        {
            Check("transmission uses a formal ownerless source and only the recipient's genuine orgasm", () =>
            {
                var hub = PartnerPawn(); var source = PartnerPawn(); var target = PartnerPawn(Gender.Female);
                var need = GelUseNeed(target); var receive = PartnerReceiver(hub, source);
                var first = PartnerInitiator(source, receive); var observed = PartnerInitiator(target, receive);
                PartnerPrecept(target, "Unrestricted");
                AttachToggleTraining(source).pawnIdentity = PawnIdentity.Slave;
                PartnerPrecept(source, "FemaleOnly"); GelFire(observed);
                var record = new Hediff_SSCOwnerlessSlave { def = ownerlessDef, pawn = source, Severity = .2f };
                source.health.hediffSet.hediffs.Add(record);
                PartnerPrecept(source, "Off"); GelFire(observed);
                PartnerPrecept(source, "MaleOnly"); GelFire(observed);
                PartnerPrecept(source, "FemaleOnly"); GelFire(first);
                observed.sex_ticks = 100; observed.Orgasm();
                gelOrgasmCallback = () => source.health.hediffSet.hediffs[source.health.hediffSet.hediffs.IndexOf(record)] =
                    new Hediff_SSCOwnerlessSlave { def = ownerlessDef, pawn = source, Severity = record.Severity };
                GelFire(observed); observed.Cleanup(JobCondition.Incompletable); Near(0, need.CurLevel);
                observed = PartnerInitiator(target, receive); GelFire(observed); GelFire(observed);
                Near(0, need.CurLevel);
                observed.Cleanup(JobCondition.InterruptForced); Near(.01f, need.CurLevel);
            });
            Check("transmission rejects SSC and a source changed during the captured orgasm", () =>
            {
                var target = PartnerPawn(Gender.Male); var source = PartnerPawn(); var stale = PartnerPawn();
                var need = GelUseNeed(target); var receive = PartnerReceiver(target, source);
                PartnerChain(source); PartnerPrecept(source, "MaleOnly");
                PartnerInitiator(source, receive, new JobDriver_RitualTraining());
                GelFire(receive); receive.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
                receive = PartnerReceiver(target, source);
                receive.parteners.Add(stale); PartnerChain(stale); PartnerPrecept(stale, "Unrestricted");
                PartnerInitiator(source, receive);
                gelOrgasmCallback = () => PartnerInitiator(source, receive);
                GelFire(receive); receive.Cleanup(JobCondition.InterruptForced); Near(0, need.CurLevel);
                receive = PartnerReceiver(target, source); PartnerInitiator(source, receive);
                GelFire(receive); receive.Cleanup(JobCondition.Succeeded); Near(.005f, need.CurLevel);
            });
            Check("hypnosis, transmission and slave orgasm stack with independent caps and a single need write", () =>
            {
                var target = PartnerPawn(); var hub = PartnerPawn(); var other = PartnerPawn();
                var receive = PartnerReceiver(hub, target); var observed = PartnerInitiator(target, receive);
                PartnerInitiator(other, receive);
                PartnerChain(hub); PartnerPrecept(hub, "Unrestricted");
                PartnerChain(other); PartnerPrecept(other, "Unrestricted");
                PartnerChain(target);
                var need = GelUseNeed(target); GelMiddleDose(target);
                for (int i = 0; i < 8; i++) GelFire(observed);
                Near(0, need.CurLevel);
                gelAfterCorruptionWrite = () =>
                {
                    Near(.09f, need.CurLevel);
                    observed.Cleanup(JobCondition.Succeeded);
                };
                observed.Cleanup(JobCondition.Succeeded); Near(.09f, need.CurLevel);
                Require(gelAfterCorruptionWrite == null);

                var next = PartnerInitiator(target, receive);
                GelFire(next); next.Cleanup(JobCondition.Succeeded);
                Near(.108f, need.CurLevel);
            });
            Check("transmission and hypnosis pending gains survive save and reset on the next behavior", () =>
            {
                var target = PartnerPawn(); var source = PartnerPawn();
                var receive = PartnerReceiver(source, target);
                JobDriver_Sex observed = PartnerInitiator(target, receive);
                PartnerChain(source); PartnerPrecept(source, "Unrestricted");
                var need = GelUseNeed(target); GelMiddleDose(target);
                for (int i = 0; i < 4; i++) GelFire(observed);
                observed = GelLoad(GelSave(observed), target, source);
                GelFire(observed); GelFire(observed); Near(0, need.CurLevel);
                observed.Cleanup(JobCondition.Succeeded); Near(.075f, need.CurLevel);
                observed = PartnerInitiator(target, receive); GelFire(observed);
                observed.Cleanup(JobCondition.InterruptForced); Near(.09f, need.CurLevel);
            });
            Check("transmission respects disabled Ideology and master immunity without consuming a future scene", () =>
            {
                var target = PartnerPawn(); var source = PartnerPawn();
                var receive = PartnerReceiver(target, source);
                PartnerChain(source); PartnerPrecept(source, "Unrestricted"); PartnerInitiator(source, receive);
                var need = GelUseNeed(target); var comp = AttachToggleTraining(target);
                comp.pawnIdentity = PawnIdentity.Master; GelFire(receive);
                receive.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
                comp.pawnIdentity = PawnIdentity.Unset;
                receive = PartnerReceiver(target, source); PartnerInitiator(source, receive);
                ideology.SetValue(null, false);
                GelFire(receive); receive.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
                ideology.SetValue(null, true);
                receive = PartnerReceiver(target, source); PartnerInitiator(source, receive);
                need.SetCorruption(.999f); GelFire(receive);
                receive.Cleanup(JobCondition.Succeeded); Near(1f, need.CurLevel);
            });
            Check("slave orgasm follows the doer in ordinary paired and solo behavior", () =>
            {
                var slave = PartnerPawn(); var partner = PartnerPawn();
                PartnerChain(slave);
                var need = GelUseNeed(slave); var recipient = GelUseNeed(partner);
                var side = PartnerReceiver(partner, slave); var act = PartnerInitiator(slave, side);
                GelFire(act); act.Cleanup(JobCondition.Succeeded); Near(.003f, need.CurLevel); Near(0, recipient.CurLevel);
                var solo = GelUseDriver(slave); GelFire(solo); solo.Cleanup(JobCondition.InterruptForced);
                Near(.006f, need.CurLevel);
            });
            Check("blessing counts only the recipient's genuine orgasms, caps at five and settles on interruption", () =>
            {
                var source = PartnerPawn(); var target = PartnerPawn();
                var need = GelUseNeed(target);
                giftSource = source; giftTarget = target;
                var receive = PartnerReceiver(target, source); var actor = PartnerInitiator(source, receive);
                GelFire(receive);
                actor.Cleanup(JobCondition.InterruptForced); receive.Cleanup(JobCondition.Incompletable); Near(0, need.CurLevel);

                receive = PartnerReceiver(target, source); actor = PartnerInitiator(source, receive);
                Require(SSCRestrictionJobGuard.TryMarkStarted(actor, true));
                GelFire(actor);
                receive.Cleanup(JobCondition.InterruptForced); Near(0, need.CurLevel);

                receive = PartnerReceiver(target, source); actor = PartnerInitiator(source, receive);
                Require(SSCRestrictionJobGuard.TryMarkStarted(actor, true));
                actor = (JobDriver_SexBaseInitiator)GelLoad(GelSave(actor), source, target);
                GelFire(receive); GelFire(receive); Near(0, need.CurLevel);
                // RJW 先移除伴侣再 Cleanup。清理前的迟到高潮不能拿新恩赐，原两笔仍应发放。
                receive.parteners.Clear(); GelFire(receive);
                receive.Cleanup(JobCondition.InterruptForced); Near(.02f, need.CurLevel);

                receive = PartnerReceiver(target, source); actor = PartnerInitiator(source, receive);
                Require(SSCRestrictionJobGuard.TryMarkStarted(actor, true));
                for (int i = 0; i < 7; i++) GelFire(receive);
                Near(.02f, need.CurLevel);
                receive.Cleanup(JobCondition.InterruptForced); Near(.07f, need.CurLevel);
                actor.Cleanup(JobCondition.Succeeded); Near(.07f, need.CurLevel);
            });
            Check("vanilla Lovin completion without an RJW orgasm does not add blessing corruption", () =>
            {
                var source = PartnerPawn(); var target = PartnerPawn();
                var need = GelUseNeed(target);
                giftSource = source; giftTarget = target;
                var actor = LovinSide(source, target);
                JobDriver_Lovin receive = null;
                Hidden(typeof(SSCRestrictionLovinGuard), null, "InitializePair", actor, (Action)(() =>
                {
                    receive = LovinSide(target, source);
                    Require(SSCRestrictionLovinGuard.Check(receive, false));
                }));
                Require(receive != null);
                Near(0, need.CurLevel);
                actor.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
                receive.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
            });
        }
        finally
        {
            ideology.SetValue(null, originalIdeology);
            giftSource = giftTarget = null;
            var remove = AccessTools.Method(typeof(DefDatabase<PreceptDef>), "Remove");
            foreach (var def in defs) remove.Invoke(null, new object[] { def });
            // All 后续读取生产 XML。仅撤销本组登记的最小定义。
            if (ownsOwnerlessDef) AccessTools.Method(typeof(DefDatabase<HediffDef>), "Remove").Invoke(null, new object[] { ownerlessDef });
            sceneFixturePawns.Clear(); gelOrgasmCallback = null;
            harmony.Unpatch(spawned, AccessTools.Method(typeof(Program), nameof(PartnerFixtureSpawned)));
            harmony.Unpatch(setup, AccessTools.Method(typeof(Program), nameof(PartnerFixtureReset)));
            harmony.Unpatch(giftEligibility, AccessTools.Method(typeof(Program), nameof(GiftEligibilityBoundary)));
        }
    }

    // 只设置场景外部输入，不替换生产的当前任务、疾患、戒律和配对判断。
    private static Pawn PartnerPawn(Gender gender = Gender.None)
    {
        var pawn = GelConsumer(); pawn.gender = gender; sceneFixturePawns.Add(pawn); return pawn;
    }

    private static void PartnerPrecept(Pawn pawn, string option)
    {
        pawn.ideo ??= new Pawn_IdeoTracker(pawn);
        var ideo = new Ideo();
        if (option != null) ideo.AddPrecept(PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.GetNamed("SSC_Precept_PartnerCorruption_" + option)));
        AccessTools.Field(typeof(Pawn_IdeoTracker), "ideo").SetValue(pawn.ideo, ideo);
    }

    private static void PartnerChain(Pawn pawn) => pawn.health.hediffSet.hediffs.Add(new Hediff_ChainOfSexSlave
        { pawn = pawn, def = SSCDefOf.ChainOfSexSlave, Severity = .2f });

    private static T PartnerJob<T>(T driver, Pawn pawn, Pawn partner) where T : JobDriver_Sex
    {
        pawn.jobs ??= new Pawn_JobTracker(pawn); driver.pawn = pawn;
        driver.job = new Job { def = gelJob, loadID = ++nextId, targetA = partner };
        driver.orgasmstick = 1; driver.sex_ticks = 100;
        pawn.jobs.curDriver = driver; pawn.jobs.curJob = driver.job; return driver;
    }

    private static JobDriver_SexBaseReciever PartnerReceiver(Pawn pawn, Pawn initialPartner)
    {
        var driver = PartnerJob(new JobDriver_SexBaseReciever(), pawn, initialPartner);
        driver.Sexprops = new SexProps(pawn, initialPartner) { usedCondom = true, isReceiver = true };
        return driver;
    }

    private static JobDriver_SexBaseInitiator PartnerInitiator(Pawn pawn, JobDriver_SexBaseReciever receiver, JobDriver_SexBaseInitiator driver = null)
    {
        var result = PartnerJob(driver ?? new JobDriver_SexQuick(), pawn, receiver.pawn);
        result.Sexprops = new SexProps(pawn, receiver.pawn) { usedCondom = true };
        if (!receiver.parteners.Contains(pawn)) receiver.parteners.Add(pawn);
        return result;
    }

    private static bool PartnerFixtureSpawned(Thing __instance, ref bool __result)
    {
        if (__instance is not Pawn pawn || !sceneFixturePawns.Contains(pawn)) return true;
        __result = true; return false;
    }

    private static bool PartnerFixtureReset(JobDriver_Sex __instance)
    {
        if (!sceneFixturePawns.Contains(__instance.pawn)) return true;
        __instance.sex_ticks = 100; return false;
    }

    private static bool GiftEligibilityBoundary(Pawn source, Pawn target, ref bool __result)
    {
        if (source != giftSource && source != giftTarget) return true;
        __result = source == giftSource && target == giftTarget;
        return false;
    }

    private static JobDriver_Lovin LovinSide(Pawn pawn, Pawn peer)
    {
        pawn.jobs ??= new Pawn_JobTracker(pawn);
        var driver = new JobDriver_Lovin { pawn = pawn, job = new Job { def = gelJob, loadID = ++nextId, targetA = peer } };
        pawn.jobs.curJob = driver.job;
        pawn.jobs.curDriver = driver;
        return driver;
    }

    private static void SetPartnerTick(int now) => AccessTools.Field(typeof(TickManager), "ticksGameInt").SetValue(Find.TickManager, now);
}
