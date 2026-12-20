// AI 辅助生成
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using System.Xml;
using Verse;
using static SexSlaveCraft.DesireBeastControlUtility;

internal static partial class Program
{
    private static void LoseShapeContact(Hediff_DesireBeast __instance)
    {
        // 模拟外部健康补丁在 PostAdd 内主动刷新药效。仅延后本模块的刷新无法挡住这种重入。
        SSCPnaExposureUtility.RefreshBodyState(__instance.pawn);
        skillContactAllowed = false;
    }

    // 异常只在对应施放的补丁作用域内注入。使用专属类型，避免把真正的宿主错误当作预期故障。
    private sealed class ShapeCallbackException : Exception { }
    private static void ThrowShapeCallback() => throw new ShapeCallbackException();

    // 让外部补丁在原实例提交前换入正式改造。第二次 PostAdd 识别到独立的活化资格即返回。
    private static void ReplacePendingBeast(Hediff_DesireBeast __instance)
    {
        var animal = __instance.pawn;
        if (SSCPnaExposureUtility.IsRooted(animal)) return;
        animal.health.RemoveHediff(__instance);
        animal.health.AddHediff(__instance.def);
        throw new ShapeCallbackException();
    }

    /// <summary>
    /// 解析 SSC 的两种负荷、成瘾和化学需求。先注册 Core 的两个父节点，保留原版
    /// onlyIfCausedByHediff 约束，再由交叉引用把真实 Hediff_Addiction 和 Need_Chemical 关联。
    /// </summary>
    private static void LoadBeastPnaDefs(string repo, Func<string, StatDef> stat)
    {
        errors.Clear();
        var core = new XmlDocument();
        core.Load(Path.Combine(Path.GetDirectoryName(typeof(Pawn).Assembly.Location), "Data/Core/Defs/Drugs/DrugBases.xml"));
        XmlNode Node(string file, string type, string name)
        {
            var doc = new XmlDocument();
            doc.Load(Path.Combine(repo, "1.7/Defs", file));
            return doc.SelectSingleNode($"/Defs/{type}[defName='{name}']");
        }

        stat("SexSatisfaction");
        stat("SSC_OrgasmFrequency");
        stat("Vulnerability");
        var need = Node("NeedDefs/NeedDefs.xml", "NeedDef", SSCPnaExposureUtility.NeedDefName);
        var addiction = Node("HediffDefs/HediffOfAddiction.xml", "HediffDef", SSCPnaExposureUtility.AddictionDefName);
        XmlInheritance.Clear();
        try
        {
            XmlInheritance.TryRegister(core.SelectSingleNode("/Defs/NeedDef[@Name='DrugAddictionNeedBase']"), null);
            XmlInheritance.TryRegister(core.SelectSingleNode("/Defs/HediffDef[@Name='AddictionBase']"), null);
            XmlInheritance.TryRegister(need, null);
            XmlInheritance.TryRegister(addiction, null);
            XmlInheritance.Resolve();
            SSCDefOf.SSC_PnaNeed = DirectXmlToObject.ObjectFromXml<NeedDef>(need, false);
            DefDatabase<NeedDef>.Add(SSCDefOf.SSC_PnaNeed);
            // 完整宿主的市价测试已注册同名简化定义。原版会给后注册的重复 Def 改名，
            // 使按 defName 识别的免瘾规则失效。这里直接给生产入口绑定真实 XML 实例；
            // 参与存读的两种负荷仍需登记，成瘾仅在同一次运行中添加和移除。
            SSCDefOf.SSC_PnaAddiction = DirectXmlToObject.ObjectFromXml<HediffDef>(addiction, false);
        }
        finally { XmlInheritance.Clear(); }

        HediffDef LoadDef(string name)
        {
            var node = Node("HediffDefs/HediffOfBuff.xml", "HediffDef", name);
            var def = DirectXmlToObject.ObjectFromXml<HediffDef>(node, false);
            DefDatabase<HediffDef>.Add(def);
            return def;
        }
        SSCDefOf.SSC_PnaLoad = LoadDef(SSCPnaExposureUtility.LoadDefName);
        SSCDefOf.SSC_PnaRootedLoad = LoadDef(SSCPnaExposureUtility.RootedLoadDefName);
        DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
        Require(errors.Count == 0, string.Join('\n', errors));
        Require(SSCDefOf.SSC_PnaNeed.onlyIfCausedByHediff && SSCDefOf.SSC_PnaAddiction.chemicalNeed == SSCDefOf.SSC_PnaNeed);
    }

    // 沿用控制与能力专项的地图、施放驱动和原版存读档夹具。调用方统一卸载本组 Harmony 补丁。
    private static void DesireBeastPnaTests(string repo, Harmony patches, Func<string, StatDef> stat,
        Func<Intelligence, Pawn> member, Func<Pawn> caster, Func<Pawn, Pawn, Ability_ShapeDesireBeast> prepare)
    {
        var beast = DesireBeastDefOf.SSC_Hediff_DesireBeast;
        var previous = (SSCDefOf.SSC_PnaLoad, SSCDefOf.SSC_PnaRootedLoad, SSCDefOf.SSC_PnaAddiction, SSCDefOf.SSC_PnaNeed);
        try
        {
            LoadBeastPnaDefs(repo, stat);
            foreach (var patch in new[] { typeof(SSCPnaHealthAdditionPatch), typeof(SSCPnaChainRemovalPatch),
                         typeof(SSCPnaRootedDrugPatch) })
                patches.CreateClassProcessor(patch).Patch();

            Pawn Animal() => member(Intelligence.Animal);
            DesireBeastSupplyTests(patches, member, caster);

            // 故障必须继续传出，不能靠吞异常使测试通过。退出后立即撤销注入，
            // 让复施、重试、读档都在正常环境中执行。
            void FailDuring(Ability_ShapeDesireBeast ability, Pawn animal, System.Reflection.MethodInfo method,
                string fault = nameof(ThrowShapeCallback))
            {
                var hook = new HarmonyMethod(typeof(Program), fault);
                skillContactAllowed = true;
                patches.Patch(method, postfix: hook);
                try
                {
                    try { ability.Activate(animal, default); }
                    catch (ShapeCallbackException) { return; }
                    throw new Exception("Expected injected shape callback failure.");
                }
                finally { patches.Unpatch(method, hook.method); }
            }

            var postAdd = AccessTools.Method(typeof(Hediff_DesireBeast), nameof(Hediff_DesireBeast.PostAdd));
            var refreshNeeds = AccessTools.Method(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.AddOrRemoveNeedsAsAppropriate));
            Check("欲兽 PNA：提交前抛异常只撤销本次记录和控制器，读档不赠送改造，允许重新施放", () =>
            {
                var animal = Animal();
                var owner = caster();
                var ability = prepare(owner, animal);
                FailDuring(ability, animal, postAdd);
                Require(FindOn(animal) == null && animal.drafter == null && !ability.OnCooldown &&
                    ability.Owner.RemainingShapeTicks == 0);
                Require(FindOn(Load(Save(animal), Animal())) == null);
                Require(prepare(owner, animal).Activate(animal, default) && SSCPnaExposureUtility.IsRooted(animal));
            });

            Check("欲兽 PNA：外部替换后抛异常保留替代实例及其控制器", () =>
            {
                var animal = Animal();
                var ability = prepare(caster(), animal);
                FailDuring(ability, animal, postAdd, nameof(ReplacePendingBeast));
                Require(SSCPnaExposureUtility.IsRooted(animal) && animal.drafter != null &&
                    !ability.OnCooldown && ability.Owner.RemainingShapeTicks == 0);
            });

            Check("欲兽 PNA：提交后需求刷新异常保留两份冷却并在健康更新时原量恢复活化", () =>
            {
                var animal = Animal();
                var load = HediffMaker.MakeHediff(SSCDefOf.SSC_PnaLoad, animal);
                load.Severity = 1.4f;
                animal.health.AddHediff(load);
                var ability = prepare(caster(), animal);
                FailDuring(ability, animal, refreshNeeds);
                var mark = FindOn(animal);
                Require(mark != null && SSCPnaExposureUtility.IsRooted(animal));
                Require(ability.Owner.RemainingShapeTicks == ability.def.cooldownTicksRange.min &&
                    ability.CooldownTicksRemaining == ability.Owner.RemainingShapeTicks);
                // 只推进改造记录一个有效 tick，不能依赖负荷组件的 150 tick 结算。
                mark.TickInterval(1);
                Require(SSCPnaExposureUtility.GetRootedRecord(animal) == load);
                Near(.7f, SSCPnaExposureUtility.GetLoad(animal));
            });

            Check("欲兽 PNA：持续异常只补做一次，保留改造且不向原版健康更新抛出异常", () =>
            {
                var animal = Animal();
                var ability = prepare(caster(), animal);
                FailDuring(ability, animal, refreshNeeds);
                var mark = FindOn(animal);
                var hook = new HarmonyMethod(typeof(Program), nameof(ThrowShapeCallback));
                patches.Patch(refreshNeeds, postfix: hook);
                try
                {
                    mark.TickInterval(1);
                    mark.TickInterval(1);
                    Require(FindOn(animal) == mark && ability.OnCooldown);
                    // 恰好消耗一次预期异常日志。任何额外错误仍交给宿主判失败。
                    Require(errors.Count == 1 && errors[0].Contains(nameof(ShapeCallbackException)), string.Join('\n', errors));
                    errors.RemoveAt(0);
                }
                finally { patches.Unpatch(refreshNeeds, hook.method); }
            });

            Check("塑造欲兽：施放撤销不扣冷却、不清成瘾，复施成功原位转为 PNA 活化", () =>
            {
                var target = Animal();
                var owner = caster();
                // XML 初值 0.01 正好是清除阈值。先在来件写入真实剂量，再交给健康补丁协调。
                var load = HediffMaker.MakeHediff(SSCDefOf.SSC_PnaLoad, target);
                load.Severity = 1.2f;
                target.health.AddHediff(load);
                var addiction = target.health.AddHediff(SSCDefOf.SSC_PnaAddiction);
                var need = SSCPnaExposureUtility.GetNeed(target);
                Require(addiction is Hediff_Addiction && need != null);
                need.CurLevel = 0f; // 已处于戒断时，失败施放也不能通过重建需求重置进度。
                var comp = load.TryGetComp<HediffComp_SSCPnaLoad>();
                float adjustment = 0;
                comp.CompPostTickInterval(ref adjustment, 73);
                Require(SSCPnaExposureUtility.GetAddiction(target) == addiction && comp.PendingTicks == 73);
                var method = AccessTools.Method(typeof(Hediff_DesireBeast), nameof(Hediff_DesireBeast.PostAdd));
                patches.Patch(method, postfix: new HarmonyMethod(typeof(Program), nameof(LoseShapeContact)));
                try
                {
                    var ability = prepare(owner, target);
                    skillContactAllowed = true;
                    Require(!ability.Activate(target, default) && !skillContactAllowed);
                    Require(!ability.OnCooldown && FindOn(target) == null && target.drafter == null);
                    Require(SSCPnaExposureUtility.GetAddiction(target) == addiction &&
                        SSCPnaExposureUtility.GetRecord(target) == load && comp.PendingTicks == 73);
                    Require(SSCPnaExposureUtility.GetNeed(target) == need && need.CurLevel == 0f);
                    skillContactAllowed = true;
                    Require(!ability.Activate(target, default), "A rejected warmup cannot be replayed.");
                }
                finally { patches.Unpatch(method, HarmonyPatchType.Postfix, patches.Id); }
                Require(prepare(owner, target).Activate(target, default));
                Require(SSCPnaExposureUtility.GetAddiction(target) == null && SSCPnaExposureUtility.GetNeed(target) == null &&
                    SSCPnaExposureUtility.GetRootedRecord(target) == load && comp.PendingTicks == 73);
                Near(.6f, SSCPnaExposureUtility.GetLoad(target));
                target.health.RemoveHediff(FindOn(target));
                Require(SSCPnaExposureUtility.GetRecord(target) == load && comp.PendingTicks == 73 &&
                    SSCPnaExposureUtility.GetAddiction(target) == null);
                Near(.6f, SSCPnaExposureUtility.GetLoad(target));
            });

            Check("欲兽 PNA：首档不赠药，外部添加与满值武器输入走活化，野化保留，移除后恢复普通规则", () =>
            {
                var animal = Animal();
                var mark = animal.health.AddHediff(beast);
                Require(SSCPnaExposureUtility.IsRooted(animal) && SSCPnaExposureUtility.GetBodyRecord(animal) == null);
                var load = HediffMaker.MakeHediff(SSCDefOf.SSC_PnaLoad, animal);
                load.Severity = .4f;
                animal.health.AddHediff(load);
                Require(SSCPnaExposureUtility.GetRootedRecord(animal) == load);
                animal.health.AddHediff(SSCDefOf.SSC_PnaAddiction);
                Require(SSCPnaExposureUtility.GetAddiction(animal) == null);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(animal, null);
                var result = SSCPnaExposureUtility.ApplyExposure(animal, 1f, SSCPnaExposureSource.Weapon);
                Require(result.Accepted && result.IsFull && result.Rooted && !result.AddictionCreated);
                Require(SSCPnaExposureUtility.GetAddiction(animal) == null && load.CurStageIndex == 4);
                animal.health.RemoveHediff(mark);
                Require(!SSCPnaExposureUtility.IsRooted(animal) && SSCPnaExposureUtility.GetRecord(animal) == load &&
                    SSCPnaExposureUtility.GetAddiction(animal) == null);
                var ordinary = SSCPnaExposureUtility.ApplyExposure(animal, .1f, SSCPnaExposureSource.Debug);
                Require(ordinary.Accepted && !ordinary.Rooted && ordinary.AddictionCreated);
                Require(SSCPnaExposureUtility.GetNeed(animal) != null);
            });

            Check("欲兽 PNA：太空武器实际命中免创伤、投药并修复，另一条有效链可独立维持活化", () =>
            {
                // PnaSpacerNative 的身体资格由测试替身提供。这里走生产 DLL 的完整 Apply，
                // 保留真实部位和健康通知，仅离图跳过地图粒子，并预置意识快照固定剂量。
                var animal = Animal();
                var mark = animal.health.AddHediff(beast);
                AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(animal, (sbyte)-1);
                var part = animal.RaceProps.body.corePart;
                var wound = new Hediff_Injury { def = new HediffDef { defName = "BeastWound" }, pawn = animal,
                    Part = part, Severity = 3f };
                var snapshot = new HediffDef { defName = "Hediff_PNA_Consciousness_Record" };
                var list = animal.health.hediffSet.hediffs;
                list.Add(wound);
                list.Add(new Hediff { def = snapshot, pawn = animal, Severity = 2.5f });
                var damage = new DamageDef { defName = "BeastSpacer", workerClass = typeof(DamageWorker_SSCPnaSpacer),
                    modExtensions = new() { new SSCPnaSpacerExtension { baseLoad = .2f, recordHediff = snapshot } } };
                var hit = new DamageInfo(damage, 5f);
                hit.SetHitPart(part);
                var result = new DamageWorker_SSCPnaSpacer().Apply(hit, animal);
                Require(!result.wounded && list.OfType<Hediff_Injury>().Single() == wound);
                Near(2f, wound.Severity);
                var load = SSCPnaExposureUtility.GetRootedRecord(animal);
                Near(.08f, SSCPnaExposureUtility.GetLoad(animal));
                // 移除欲兽化只撤销这一来源。真实链仍有效时不能退回普通负荷。
                var chain = new Hediff_ChainOfSexSlave { def = new HediffDef { defName = "BeastChain" },
                    pawn = animal, target = member(Intelligence.Humanlike) };
                list.Add(chain);
                animal.health.RemoveHediff(mark);
                Require(SSCPnaExposureUtility.GetRootedRecord(animal) == load);
                chain.target = null;
                SSCPnaExposureUtility.RefreshBodyState(animal);
                Require(SSCPnaExposureUtility.GetRecord(animal) == load);
            });

            Check("欲兽 PNA：短鞭工作端仅在改造生效且双方非敌对时允许配合", () =>
            {
                // 只装配原版工作端所需的最小对象，不绕过实际武器、装备归属或身体适应判定。
                var attacker = member(Intelligence.Humanlike);
                var animal = Animal();
                // 交给本版 GenHostility.HostileTo 读取实际种类和阵营，覆盖同阵营仍强制敌对的情况。
                attacker.kindDef = new PawnKindDef { race = attacker.def };
                animal.kindDef = new PawnKindDef { race = animal.def };
                var tool = new Tool { power = 3f, capacities = new() { new ToolCapacityDef { defName = "SSC_ToolCapacity_PnaWhip" } } };
                var weapon = new ThingWithComps { def = new ThingDef { defName = "SSC_Weapon_PnaShortWhip",
                    category = ThingCategory.Item, equipmentType = EquipmentType.Primary, tools = new() { tool } } };
                var comp = new CompEquippable { parent = weapon };
                AccessTools.Field(typeof(ThingWithComps), "comps").SetValue(weapon, new List<ThingComp> { comp });
                var damage = new DamageDef { defName = "SSC_Damage_PnaWhipCut", workerClass = typeof(DamageWorker_SSCPnaCoated),
                    modExtensions = new() { new SSCPnaCoatingExtension { baseLoad = .2f, recordHediff = new HediffDef() } } };
                var verb = new Verb_MeleeAttackSSCPnaWhip { caster = attacker, tool = tool,
                    verbTracker = new VerbTracker(comp), verbProps = new VerbProperties { meleeDamageDef = damage } };
                attacker.equipment = new Pawn_EquipmentTracker(attacker);
                var held = attacker.equipment.GetDirectlyHeldThings();
                AccessTools.Field(held.GetType(), "innerList").SetValue(held, new List<ThingWithComps> { weapon });
                Require(!SSCPnaWhipCooperationUtility.Allows(verb, animal));
                var mark = animal.health.AddHediff(beast);
                Require(SSCPnaWhipCooperationUtility.Allows(verb, animal));
                animal.kindDef.hostileToAll = true;
                Require(!SSCPnaWhipCooperationUtility.Allows(verb, animal));
                animal.kindDef.hostileToAll = false;
                animal.health.RemoveHediff(mark);
                Require(!SSCPnaWhipCooperationUtility.Allows(verb, animal));
            });

            Check("欲兽 PNA：旧档普通负荷恢复为活化，重复初始化不补药，延续未结算的自然消退", () =>
            {
                var animal = Animal();
                animal.health.AddHediff(beast).Severity = 1f;
                // 模拟第三批存档，直接放入普通记录，绕过新版的外部添加拦截。
                var old = HediffMaker.MakeHediff(SSCDefOf.SSC_PnaLoad, animal);
                old.Severity = 1.96f;
                animal.health.hediffSet.hediffs.Add(old);
                float adjustment = 0f;
                old.TryGetComp<HediffComp_SSCPnaLoad>().CompPostTickInterval(ref adjustment, 110);
                var restored = Load(Save(animal), Animal());
                var saved = SSCPnaExposureUtility.GetRecord(restored);
                Require(saved != null);
                SSCPnaGameComponent.NormalizePawn(restored);
                SSCPnaGameComponent.NormalizePawn(restored);
                Require(SSCPnaExposureUtility.GetRootedRecord(restored) == saved);
                Near(.98f, SSCPnaExposureUtility.GetLoad(restored));
                var comp = saved.TryGetComp<HediffComp_SSCPnaLoad>();
                Require(comp.PendingTicks == 110);
                comp.CompPostTickInterval(ref adjustment, SSCPnaMath.UpdateInterval - 110);
                Require(comp.PendingTicks == 0 && saved.Severity < 1.96f);
                Near(.36f, saved.CurStage.painFactor * FindOn(restored).CurStage.painFactor);
            });
        }
        finally
        {
            (SSCDefOf.SSC_PnaLoad, SSCDefOf.SSC_PnaRootedLoad, SSCDefOf.SSC_PnaAddiction, SSCDefOf.SSC_PnaNeed) = previous;
        }
    }
}
