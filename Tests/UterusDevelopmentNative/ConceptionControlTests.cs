// AI 辅助生成
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using RimWorld;
using rjw;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    // 固定外部查询为通过和正值，隔离年龄、器官和地图。通过真实 Harmony 包装器调用，
    // 证明即使外部计算放行，SSC 仍检查正确的身体，并且不会改写其他能力。
    private static bool ConceptionPositive(ref float __result) { __result = 1.5f; return false; }
    private static bool ConceptionEligible(ref bool __result) { __result = true; return false; }

    private static void ConceptionControlTests()
    {
        Check("uterus veto covers RJW final capacity and maternal admission without changing other bodies", () =>
        {
            var hooks = new Harmony("ssc.tests.conception.control");
            try
            {
                hooks.Patch(AccessTools.Method(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(ConceptionPositive)));
                hooks.Patch(AccessTools.Method(typeof(PregnancyHelper), nameof(PregnancyHelper.CanImpregnate)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(ConceptionEligible)));
                hooks.CreateClassProcessor(typeof(Harmony_UterusReproduction)).Patch();
                hooks.CreateClassProcessor(typeof(Harmony_UterusCanImpregnate)).Patch();
                var reproduction = new PawnCapacityDef { defName = "RJW_Fertility" };
                var mother = NewPawn();
                var other = NewPawn();
                float Capacity(Pawn pawn) => PawnCapacityUtility.CalculateCapacityLevel(pawn.health.hediffSet, reproduction);
                var record = Start(mother);
                Near(0, Capacity(mother));
                Near(1.5f, Capacity(other));
                Near(1.5f, PawnCapacityUtility.CalculateCapacityLevel(mother.health.hediffSet, new PawnCapacityDef { defName = "Moving" }));
                Require(!PregnancyHelper.CanImpregnate(other, mother));
                // 上面的前缀替代了 RJW 原方法。交换参数只验证额外否决检查第二个参数，
                // 实际 RJW 仍会读取双方的生殖能力，禁育者作为供方时也可能无法通过原始判断。
                Require(PregnancyHelper.CanImpregnate(mother, other));
                record.Severity = 1f;
                Near(0, Capacity(mother));
                Toggle(mother, true);
                Near(1.5f, Capacity(mother));
                Require(PregnancyHelper.CanImpregnate(other, mother));
                bool rejected = false;
                Harmony_UterusCanImpregnate.Postfix(mother, ref rejected);
                Require(!rejected);
                Toggle(mother, false);
                mother.health.hediffSet.hediffs.Remove(record);
                Near(1.5f, Capacity(mother));
            }
            finally { hooks.UnpatchAll(hooks.Id); }
        });
    }

    // 可选程序集只在显式选择时加载。宿主没有完整的世界、仪式和纹理，禁止其静态资源初始化。
    private static void ConceptionCompatibilityTests(string game, Harmony harmony)
    {
        string cyclePath = Environment.GetEnvironmentVariable("SSC_TEST_MENSTRUATION_PATH") ??
            Path.Combine(game, "Mods/RJW-玩法-月经周期（RJW Menstruation Cycle）/1.7/Assemblies/RJW_Menstruation.dll");
        string luxPath = Environment.GetEnvironmentVariable("SSC_TEST_LUXANDRA_PATH") ??
            Path.Combine(game, "Mods/luxandra-lust-main/Current/Assemblies/LuxandraLust.dll");
        var cycle = AssemblyLoadContext.Default.LoadFromAssemblyPath(cyclePath);
        var lux = AssemblyLoadContext.Default.LoadFromAssemblyPath(luxPath);
        string pulsePath = Environment.GetEnvironmentVariable("SSC_TEST_LUXANDRA_CYCLE_PATH") ??
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(luxPath), "../../Compatibility/Menstruation_Integrations/Assemblies/Menstruation_Integrations.dll"));
        var bridge = AssemblyLoadContext.Default.LoadFromAssemblyPath(pulsePath);
        Console.WriteLine($"Luxandra cycle bridge {bridge.ManifestModule.ModuleVersionId:N}");
        Console.WriteLine($"Menstruation {cycle.ManifestModule.ModuleVersionId:N}, Luxandra {lux.ManifestModule.ModuleVersionId:N}");
        var womb = cycle.GetType("RJW_Menstruation.HediffComp_Menstruation", true);
        harmony.Patch(womb.TypeInitializer, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));

        Check("cycle blocks fertilization and pulse implantation without overwriting the cycle cache", () =>
        {
            Require(SSCUterusConception.RegisterCycle(harmony));
            // 模拟脉冲已生效，实际运行 Luxandra 对同一方法的跳过原逻辑前缀。
            // 这也检验 SSC 先注册、脉冲后注册时 Harmony 重建方法仍保留我们的后置检查。
            var pulse = bridge.GetType("Luxandra_Menstruation_Integrations.PulseFertilityHelper", true);
            var hook = bridge.GetType("Luxandra_Menstruation_Integrations.Patch_InterspeciesImplantFactor", true);
            var factor = AccessTools.Method(womb, "InterspeciesImplantFactor");
            harmony.Patch(AccessTools.Method(pulse, "HasFertilityPulse"), prefix: new HarmonyMethod(typeof(Program), nameof(ConceptionEligible)));
            harmony.Patch(factor, prefix: new HarmonyMethod(hook, "Prefix"));
            var mother = NewPawn();
            var record = Start(mother, 1f);
            var comp = (HediffComp)RuntimeHelpers.GetUninitializedObject(womb);
            comp.parent = new HediffWithComps { pawn = mother };
            // 模拟脉冲已经写入的高概率和必定成功的内层 Fertilize，执行真实卵子循环与缓存读取。
            var field = AccessTools.Field(womb, "eggs");
            var eggs = (IList)Activator.CreateInstance(field.FieldType);
            var egg = RuntimeHelpers.GetUninitializedObject(field.FieldType.GenericTypeArguments[0]);
            eggs.Add(egg);
            field.SetValue(comp, eggs);
            AccessTools.Field(womb, "implantationChanceCache").SetValue(comp, 50f);
            harmony.Patch(AccessTools.Method(womb, "Fertilize"), prefix: new HarmonyMethod(typeof(Program), nameof(ForceFertilizer)));
            void CycleCheck() => AccessTools.Method(womb, "FertilizationCheck").Invoke(comp, null);
            bool Fertilized() => (bool)AccessTools.Field(egg.GetType(), "fertilized").GetValue(egg);
            float ImplantFactor() => (float)factor.Invoke(comp, new object[] { mother });
            CycleCheck();
            Require(!Fertilized());
            Near(0, ImplantFactor());
            record.SetFertilityEnabled(true);
            CycleCheck();
            Require(Fertilized());
            Near(1, ImplantFactor());
            record.SetFertilityEnabled(false);
            Near(0, ImplantFactor());
            Near(50, (float)AccessTools.Property(womb, "ImplantChance").GetValue(comp));
            Require(Fertilized() && eggs.Count == 1);
        });

        Check("Luxandra checks both candidate lists before selecting a replacement or exhausting targets", () =>
        {
            foreach (string incident in new[] { "DivineConception", "ForbiddenConception" })
            {
                Require(SSCUterusLuxandra.RegisterIncident(harmony, incident));
                Type worker = lux.GetType("LuxandraLust.IncidentWorker_" + incident, true);
                foreach (string method in new[] { "CanFireNowSub", "FindWomanTarget" })
                {
                    var codes = PatchProcessor.GetCurrentInstructions(AccessTools.Method(worker, method));
                    Equal(1, codes.Count(c => c.Calls(AccessTools.Method(typeof(SSCUterusLuxandra.Candidates), "Filter"))));
                }
            }
            var blocked = NewPawn();
            var open = NewPawn();
            var plain = NewPawn();
            Start(blocked);
            Start(open, 1f).SetFertilityEnabled(true);
            var filtered = SSCUterusLuxandra.Candidates.Filter(new() { blocked, open, plain });
            Require(filtered.SequenceEqual(new[] { open, plain }));
            Equal(0, SSCUterusLuxandra.Candidates.Filter(new() { blocked }).Count);
        });

        Check("Luxandra ritual uses its native denial reason and rechecks permission at completion", () =>
        {
            Require(SSCUterusLuxandra.RegisterRitual(harmony));
            var mother = NewPawn();
            var record = Start(mother, 1f);
            record.SetFertilityEnabled(true);
            Require(SSCUterusLuxandra.RitualOutcome.Prefix(mother));
            record.SetFertilityEnabled(false);
            bool accepted = true;
            AnyEnum reason = default;
            SSCUterusLuxandra.RitualTarget.Postfix(mother, ref reason, ref accepted);
            Require(!accepted && !reason.Equals(default(AnyEnum)));
            // 结算失败时仅屏蔽游戏消息界面，资格判断仍执行生产代码。
            var message = AccessTools.Method(typeof(Messages), nameof(Messages.Message),
                new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) });
            harmony.Patch(message, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            Require(!SSCUterusLuxandra.RitualOutcome.Prefix(mother));
        });
    }

    private static bool ForceFertilizer(ref Pawn __result) { __result = NewPawn(); return false; }
}
