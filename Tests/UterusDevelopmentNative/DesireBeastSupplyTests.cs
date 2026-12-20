// AI 辅助生成
using HarmonyLib;
using RimWorld;
using rjw;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    // 宿主不初始化 RJW 全部种族与年龄表。只替代部位定位和年龄／体型倍率，
    // 分类、器官组件读取、数量换算、SSC 结算与原生需求均使用真实程序集。
    private static bool BeastPartBoundary(Pawn __0, ref BodyPartRecord __result)
    {
        __result = __0.RaceProps.body.corePart;
        return false;
    }

    private static bool BeastFluidBoundary(HediffComp_SexPart __instance, ref float __result)
    {
        __result = ((HediffDef_SexPart)__instance.parent.def).fluidMultiplier;
        return false;
    }

    private static Hediff_NaturalSexPart SupplyOrgan(Pawn pawn, GenitalFamily family, float multiplier)
    {
        var organ = new Hediff_NaturalSexPart
        {
            pawn = pawn, Part = pawn.RaceProps.body.corePart, loadID = ++nextId,
            def = new HediffDef_SexPart
            {
                defName = "SupplyOrgan" + nextId, genitalFamily = family, genitalTags = new(),
                produceFluidOnOrgasm = true, fluid = new SexFluidDef(), fluidMultiplier = multiplier
            }
        };
        AccessTools.Field(typeof(HediffWithComps), "comps").SetValue(organ,
            new List<HediffComp> { new HediffComp_SexPart { parent = organ } });
        pawn.health.hediffSet.hediffs.Add(organ);
        return organ;
    }

    // 直接安装本机 RJW 发起驱动并调用真实 Start 后缀对应的守卫。跳过地图寻路和互动选择，
    // 不预置 SSC 的 Started、已认领状态或供给资格，保留原有 Job、方向和倒计时检查。
    private static T SupplyScene<T>(Pawn actor, Pawn partner) where T : JobDriver_SexBaseInitiator, new()
    {
        var job = new Job { def = new JobDef { defName = "SupplyJob" + ++nextId, driverClass = typeof(T) },
            targetA = partner, loadID = ++nextId };
        var driver = new T { pawn = actor, job = job, Sexprops = new SexProps(actor, partner), ticks_left = 0 };
        actor.jobs.curJob = job;
        actor.jobs.curDriver = driver;
        MarkStarted(driver);
        return driver;
    }

    // 仅隔离 RJW ProcessSex 内的心情、日志等外部效果。原方法前后仍执行生产补丁，
    // 回调可在两者之间更换器官或改造记录，验证当前身体和捕获剂量的边界。
    private static void FinishSupply(JobDriver_SexBaseInitiator scene, Action during = null, bool ran = true)
    {
        var props = scene.Sexprops;
        SSCTrainerInitiatedSexProgressHook.Prefix(props, out var state);
        try
        {
            during?.Invoke();
            SSCTrainerInitiatedSexProgressHook.Postfix(props, ran, state);
        }
        finally { SSCTrainerInitiatedSexProgressHook.Finalizer(state); }
    }

    private static void DesireBeastSupplyTests(Harmony patches, Func<Intelligence, Pawn> member, Func<Pawn> caster)
    {
        Pawn animal() => member(Intelligence.Animal);
        var beast = DesireBeastDefOf.SSC_Hediff_DesireBeast;
        var location = AccessTools.Method(typeof(Genital_Helper), nameof(Genital_Helper.get_genitalsBPR));
        var fluid = AccessTools.Method(typeof(HediffComp_SexPart), nameof(HediffComp_SexPart.GetFluidMultiplier));
        var locate = new HarmonyMethod(typeof(Program), nameof(BeastPartBoundary));
        var amount = new HarmonyMethod(typeof(Program), nameof(BeastFluidBoundary));
        Pawn Source(float multiplier = 1f, GenitalFamily family = GenitalFamily.Penis)
        {
            var p = animal();
            p.health.AddHediff(beast);
            SupplyOrgan(p, family, multiplier);
            return p;
        }

        try
        {
            patches.Patch(location, prefix: locate);
            patches.Patch(fluid, prefix: amount);
            Check("欲兽供给：Mating 反向供给与双向产量快照，嵌套及完成重放不补领", () =>
            {
                var a = Source();
                var b = Source(2f, GenitalFamily.MaleOvipositor);
                var extra = SupplyOrgan(b, GenitalFamily.Vagina, 1f);
                var scene = SupplyScene<JobDriver_Mating>(a, b);
                scene.Sexprops.isRevese = true;
                FinishSupply(scene, () =>
                {
                    ((HediffDef_SexPart)extra.def).fluidMultiplier = 5f;
                    FinishSupply(scene);
                    Near(0, SSCPnaExposureUtility.GetLoad(a));
                });
                FinishSupply(scene);
                Near(.24f, SSCPnaExposureUtility.GetLoad(a));
                Near(.08f, SSCPnaExposureUtility.GetLoad(b));
                Require(SSCPnaExposureUtility.GetRootedRecord(a) != null);
            });
            Check("欲兽供给：原版转发、计时未结束和跳过原方法不发放，独立场次分别认领", () =>
            {
                var a = Source(0f);
                var b = animal();
                var scene = SupplyScene<JobDriver_Breeding>(b, a);
                scene.Sexprops.isCoreLovin = true;
                FinishSupply(scene);
                scene.Sexprops.isCoreLovin = false;
                scene.ticks_left = 1;
                FinishSupply(scene);
                scene.ticks_left = 0;
                FinishSupply(scene, ran: false);
                Near(0, SSCPnaExposureUtility.GetLoad(b));
                FinishSupply(scene);
                FinishSupply(SupplyScene<JobDriver_Breeding>(b, a));
                Near(.06f, SSCPnaExposureUtility.GetLoad(b));
            });
            Check("欲兽供给：无合格器官不保底，野化保留偏好资格，移除器官或换标记取消旧场", () =>
            {
                var a = Source(3f, GenitalFamily.Vagina);
                var b = animal();
                Require(!SSCPnaSourceUtility.CanSupplyTo(a, b));
                FinishSupply(SupplyScene<JobDriver_Mating>(a, b));
                var part = SupplyOrgan(a, GenitalFamily.MaleOvipositor, 1f);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(a, null);
                Require(SSCPnaSourceUtility.CanSupplyTo(a, b) && !SSCPnaSourceUtility.IsPnaProducer(a));
                FinishSupply(SupplyScene<JobDriver_Mating>(a, b), () => a.health.hediffSet.hediffs.Remove(part));
                Require(!SSCPnaSourceUtility.CanSupplyTo(a, b));
                a.health.hediffSet.hediffs.Add(part);
                FinishSupply(SupplyScene<JobDriver_Mating>(a, b), () =>
                {
                    a.health.RemoveHediff(DesireBeastControlUtility.FindOn(a));
                    a.health.AddHediff(beast);
                });
                Near(0, SSCPnaExposureUtility.GetLoad(b));
            });
            Check("欲兽供给：同一部位保留其他合格器官时按原量发放，全部失去后阻止后续写入", () =>
            {
                var a = Source();
                var b = animal();
                var first = a.health.hediffSet.hediffs.OfType<Hediff_NaturalSexPart>().Single();
                var second = SupplyOrgan(a, GenitalFamily.MaleOvipositor, 2f);
                // 原方法期间首个器官被移除。剩余器官仍能供给，当前场次不按剩余产量重算。
                FinishSupply(SupplyScene<JobDriver_Mating>(a, b), () => a.health.hediffSet.hediffs.Remove(first));
                Near(.24f, SSCPnaExposureUtility.GetLoad(b));
                var supply = DesireBeastPnaSupplyUtility.Capture(a);
                Require(supply.Current(a));
                Near(.16f, supply.Dose);
                // 体液输入触发的健康通知也可能改变来源。用同一份快照再检查，不能复用上次的肯定结果。
                a.health.hediffSet.hediffs.Remove(second);
                Require(!supply.Current(a));
                Require(!SSCPnaSexSupplyUtility.ApplyFromBeast(a, b, supply, () => true).Accepted);
                Near(.24f, SSCPnaExposureUtility.GetLoad(b));
            });
            Check("欲兽供给：双重来源只发一次，需求按 XML 独立补充，满负荷继续强化已有依赖", () =>
            {
                var a = Source(5f);
                a.health.hediffSet.hediffs.Add(new Hediff { pawn = a,
                    def = new HediffDef { defName = SSCPnaSourceUtility.ProducerDefName } });
                Require(SSCPnaSourceUtility.IsPnaProducer(a) && DesireBeastPnaSupplyUtility.FindSource(a) != null,
                    "Both production paths must be available before testing precedence.");
                var b = animal();
                var addiction = b.health.AddHediff(SSCDefOf.SSC_PnaAddiction);
                addiction.Severity = .2f;
                var need = SSCPnaExposureUtility.GetNeed(b);
                need.CurLevel = .1f;
                var config = beast.GetModExtension<DesireBeastGrowth>();
                float saved = config.pnaNeedRefillFactor;
                try
                {
                    FinishSupply(SupplyScene<JobDriver_Breeding>(a, b));
                    Near(.4f, SSCPnaExposureUtility.GetLoad(b));
                    Near(.5f, need.CurLevel);
                    Near(.21f, addiction.Severity);
                    SSCPnaExposureUtility.GetBodyRecord(b).Severity = 1.9f;
                    config.pnaNeedRefillFactor = .5f;
                    FinishSupply(SupplyScene<JobDriver_Breeding>(a, b));
                    Near(1f, SSCPnaExposureUtility.GetLoad(b));
                    Near(.7f, need.CurLevel);
                    Near(.42f, addiction.Severity);
                    FinishSupply(SupplyScene<JobDriver_Breeding>(a, b));
                    Near(.9f, need.CurLevel);
                    Near(.63f, addiction.Severity);
                    // 关闭按量补充不关闭满负荷输入，也不应退回普通生产者的固定需求补充。
                    config.pnaNeedRefillFactor = 0f;
                    FinishSupply(SupplyScene<JobDriver_Breeding>(a, b));
                    Near(.9f, need.CurLevel);
                    Near(.84f, addiction.Severity);
                }
                finally { config.pnaNeedRefillFactor = saved; }
            });
            Check("欲兽供给：其他合格对象可接收，失去器官后新场次仍允许独立产出能力", () =>
            {
                var a = Source();
                var b = member(Intelligence.Humanlike);
                FinishSupply(SupplyScene<JobDriver_BestialityForFemale>(b, a));
                Near(.08f, SSCPnaExposureUtility.GetLoad(b));
                a.health.hediffSet.hediffs.RemoveAll(h => h is Hediff_NaturalSexPart);
                a.health.hediffSet.hediffs.Add(new Hediff { pawn = a,
                    def = new HediffDef { defName = SSCPnaSourceUtility.ProducerDefName } });
                Require(SSCPnaSourceUtility.IsPnaProducer(a) && DesireBeastPnaSupplyUtility.FindSource(a) == null,
                    "Only the independent producer should remain eligible.");
                FinishSupply(SupplyScene<JobDriver_BestialityForMale>(b, a));
                Near(.10f, SSCPnaExposureUtility.GetLoad(b));
            });
            Check("欲兽供给：普通对象首次满值初始化需求，主人免疫", () =>
            {
                var a = Source(15f);
                var b = animal();
                FinishSupply(SupplyScene<JobDriver_Mating>(a, b));
                Near(1f, SSCPnaExposureUtility.GetLoad(b));
                Near(1f, SSCPnaExposureUtility.GetNeed(b).CurLevel);
                var master = caster();
                FinishSupply(SupplyScene<JobDriver_Breeding>(a, master));
                Near(0f, SSCPnaExposureUtility.GetLoad(master));
            });
        }
        finally
        {
            patches.Unpatch(location, locate.method);
            patches.Unpatch(fluid, amount.method);
        }
    }
}
