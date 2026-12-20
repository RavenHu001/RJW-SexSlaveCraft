// AI 辅助生成
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using rjw;
using rjw.Modules.Attraction;
using rjw.Modules.Interactions;
using rjw.RMB;
using SexSlaveCraft;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using System.Xml.Linq;
using MenuState = SexSlaveCraft.DesireBeastMating.MenuState;

internal static partial class Program
{
    private static void PrepareMatureAnimal(Pawn pawn)
    {
        pawn.kindDef = new PawnKindDef { race = pawn.def };
        pawn.RaceProps.lifeStageAges = new() { new LifeStageAge
            { def = new LifeStageDef { reproductive = true } } };
        pawn.ageTracker = new Pawn_AgeTracker(pawn);
        AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex").SetValue(pawn.ageTracker, 0);
        var comp = new CompRJW { parent = pawn };
        // 每只动物独立持有种族配置，避免修改共享 Def。零阈值走 RJW 的普通动物分支。
        AccessTools.Field(typeof(CompRJW), "pawnData").SetValue(comp,
            new PawnData(pawn) { raceSupportDef = new RaceGroupDef() });
        AccessTools.Field(typeof(ThingWithComps), "comps").SetValue(pawn, new List<ThingComp> { comp });
    }

    // 不加载整套种族、地图或图形。保留真正的 RJW 选项生成、HaveSex、创建 Job、分类和缓存，
    // 仅隔离部位评分、原版预约提示与执行寻路的边界，以便观察实际传入的定义及派单结果。
    private static int beastResolves;

    // 上一版用高于门槛的固定分数掩盖了实机灰菜单。这里监测人际评分调用并返回零，
    // 确保手动菜单不依赖该值。RJW 姿势解析的测试边界独立，不影响实际派单和驱动。
    private static int beastAttractionChecks;
    private static bool BeastInterest(ref float __result)
    {
        beastAttractionChecks++;
        __result = 0f;
        return false;
    }
    // 保留实际 Start 和 SelectSextype，只把依赖完整种族与偏好库的加权选择换成可观察的结果。
    // 刻意返回不同于手选的定义，防止把 SSC 恢复缓存误测成 RJW 自动选取。
    private static int beastChoices;
    private static InteractionDef beastFallback;
    private static bool ChooseBeastPose(SexProps __0, ref bool __result)
    {
        beastChoices++;
        __0.interaction = new SexInteraction(beastFallback);
        __result = true;
        return false;
    }

    private static bool rejectBeastOrder;
    private static Job queuedBeastOrder;
    private static bool queueBeastOrder;
    private static bool noBeastPoses;
    private static Action beastOnOrder;
    private static readonly List<string> beastMessages = new();
    private static bool BeastMessage(string __0)
    {
        beastMessages.Add(__0);
        return false;
    }

    private static bool ResolveBeastPose(SexProps __0, ref SexInteractionResolved __result)
    {
        beastResolves++;
        __result = noBeastPoses ? null : new SexInteractionResolved { Initiator = __0.initiator, Recipient = __0.recipient,
            Interaction = __0.interaction, InitiatorParts = new(), RecipientParts = new(), Penetrations = new() };
        return false;
    }

    private static bool BeastDecorate(FloatMenuOption __0, ref FloatMenuOption __result)
    {
        __result = __0;
        return false;
    }

    // 无图形宿主没有可寻路地图。校验实际调用参数，并用指定目标模拟不可达。
    private static Pawn unreachableBeast;
    // 宿主没有完整的意识能力计算环境。只替代 CanBeAwake，保留原版 Awake 对当前
    // 驱动 asleep 字段的读取，以便区分健康上无法清醒与正常睡眠。
    private static PawnCapacitiesHandler unableToWake;
    private static bool BeastWakeCapacity(PawnCapacitiesHandler __instance, ref bool __result)
    {
        __result = __instance != unableToWake;
        return false;
    }

    private static int beastReachChecks;
    // 模拟第三方给予的控制资格。只替换本例受令者的两个查询，围栏状态仍取自
    // 原版 TraverseParms.For 和 SSC 的 FenceBlocked 补丁，不在替身里判断指令作用域。
    private static Pawn externalBeast;
    private static bool externalManipulation;
    private static bool ExternalOrder(Pawn __instance, ref bool __result)
    {
        if (__instance != externalBeast) return true;
        __result = true;
        return false;
    }

    private static bool ExternalManipulation(PawnCapacitiesHandler __instance, PawnCapacityDef __0, ref bool __result)
    {
        if (externalBeast == null || __instance != externalBeast.health.capacities ||
            __0 != PawnCapacityDefOf.Manipulation) return true;
        __result = externalManipulation;
        return false;
    }

    private static bool BeastReach(Pawn __0, LocalTargetInfo __1, PathEndMode __2, Danger __3, ref bool __result)
    {
        Require(__2 == PathEndMode.ClosestTouch && __3 == Danger.Deadly);
        beastReachChecks++;
        __result = __1.Thing != unreachableBeast && (__0 != externalBeast || !TraverseParms.For(__0).fenceBlocked);
        return false;
    }

    private static bool BeastForbidden(ref bool __result) { __result = true; return false; }

    private static bool BeastSaveType(string typeName, ref Type __result)
    {
        if (typeName != typeof(JobDriver_Mating).FullName) return RjwScribeTypeBoundary(typeName, ref __result);
        __result = typeof(JobDriver_Mating);
        return false;
    }

    // 保留真实的 Pawn_JobTracker 加载顺序，尤其是驱动先读字段、再接回 pawn/job。
    // 只登记地图中已有的外部实体，任务、驱动、选择都必须从 XML 新建，不能沿用弱表或缓存。
    private static JobDriver_Mating ReloadBeastOrder(Pawn actor, Pawn target, Hediff_DesireBeast mark,
        Action<XDocument> edit = null)
    {
        var path = Path.Combine(saveDirectory, "beast-order-" + ++nextId + ".xml");
        Scribe.saver.InitSaving(path, "BeastOrder");
        Scribe_Deep.Look(ref actor.jobs, "jobs", actor);
        Scribe.saver.FinalizeSaving();
        if (edit != null) Edit(path, edit);
        actor.GetRJWPawnData().SexProps = null;
        actor.jobs = null;
        Scribe.loader.InitLoading(path);
        var directory = (LoadedObjectDirectory)AccessTools.Field(typeof(CrossRefHandler), "loadedObjectDirectory")
            .GetValue(Scribe.loader.crossRefs);
        directory.RegisterLoaded(actor);
        directory.RegisterLoaded(target);
        directory.RegisterLoaded(mark);
        Scribe_Deep.Look(ref actor.jobs, "jobs", actor);
        Scribe.loader.FinalizeLoading();
        return (JobDriver_Mating)actor.jobs.curDriver;
    }

    private static bool AcceptBeastOrder(Pawn ___pawn, Job job, ref bool __result)
    {
        beastOnOrder?.Invoke();
        __result = !rejectBeastOrder;
        if (__result && queueBeastOrder)
        {
            queuedBeastOrder = job;
            ___pawn.jobs.jobQueue.EnqueueLast(job);
        }
        else if (__result)
        {
            ___pawn.jobs.curJob = job;
            ___pawn.jobs.curDriver = job.MakeDriver(___pawn);
        }
        return false;
    }

    private static void DesireBeastPoseTests(string repo, Harmony patches,
        Func<(Pawn pawn, Hediff_DesireBeast mark)> marked, Func<Pawn> animal)
    {
        InteractionDef Pose(params SexInteractionTag[] tags) => new()
        {
            defName = "TestBeastPose" + ++nextId,
            modExtensions = new() { new SexInteractionExtension
                { rjwSextype = "Vaginal", RMBLabel = "test", tags = tags.ToList() } }
        };

        Require(xxx.animalMate?.driverClass == typeof(JobDriver_Mating));

        var normal = Pose(SexInteractionTag.Bestiality);
        var reverse = Pose(SexInteractionTag.Bestiality, SexInteractionTag.Reverse);
        var forced = Pose(SexInteractionTag.Bestiality, SexInteractionTag.Rape);
        var animalOnly = Pose(SexInteractionTag.Animal);
        var defs = SexUtility.SexInteractions;
        var original = defs.ToArray();
        var wear = RJWPreferenceSettings.sex_wear;
        var settings = (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled, RJWSettings.DevMode,
            RJWSettings.bestiality_enabled);
        var language = LanguageDatabase.activeLanguage;
        var previousKeys = language.keyedReplacements;
        var hooks = new List<(System.Reflection.MethodInfo method, HarmonyMethod hook)>();
        void Prefix(Type type, string method, string prefix, Type[] parameters = null, int priority = Priority.Last)
        {
            var target = AccessTools.Method(type, method, parameters);
            var hook = new HarmonyMethod(typeof(Program), prefix) { priority = priority };
            patches.Patch(target, prefix: hook);
            hooks.Add((target, hook));
        }

        (Pawn actor, Pawn target, Hediff_DesireBeast mark) Pair()
        {
            var (actor, mark) = marked();
            var target = animal();
            PrepareMatureAnimal(actor);
            PrepareMatureAnimal(target);
            return (actor, target, mark);
        }

        (Pawn actor, Pawn target, Hediff_DesireBeast mark) HumanPair()
        {
            var (actor, target, mark) = Pair();
            target.RaceProps.intelligence = Intelligence.Humanlike;
            target.Name = new NameSingle("Adult");
            target.relations = new Pawn_RelationsTracker(target);
            target.apparel = new Pawn_ApparelTracker(target);
            target.ageTracker.CurLifeStage.defName = "TestAdult";
            target.ageTracker.CurLifeStage.developmentalStage = DevelopmentalStage.Adult;
            target.GetRJWPawnData().RaceSupportDef.adultAge = 18;
            var ticks = AccessTools.Field(typeof(Pawn_AgeTracker), "ageBiologicalTicksInt");
            ticks.SetValue(target.ageTracker, 22L * GenDate.TicksPerYear);
            ticks.SetValue(actor.ageTracker, 3L * GenDate.TicksPerYear);
            return (actor, target, mark);
        }

        try
        {
            // 外层选项走真实翻译器。仅临时加载本功能的键，外部空菜单消息用可辨识的模板
            // 验证传入了对应方向的标签，不要求测试环境安装特定版本的 RJW 汉化包。
            language.keyedReplacements = new(previousKeys);
            foreach (var node in XDocument.Load(Path.Combine(repo, "1.7/Languages/ChineseSimplified/Keyed/SSC_DesireBeast.xml")).Root.Elements())
                language.keyedReplacements[node.Name.LocalName] = new() { key = node.Name.LocalName, value = node.Value };
            const string emptyKey = "RJW_RMB_NoValidInteractions";
            language.keyedReplacements[emptyKey] = new() { key = emptyKey, value = "empty {0}" };
            defs.Clear();
            defs.AddRange(new[] { normal, reverse, forced, animalOnly });
            RJWSettings.RMB_enabled = RJWSettings.animal_on_animal_enabled = true;
            RJWSettings.DevMode = false;
            RJWPreferenceSettings.sex_wear = RJWPreferenceSettings.Clothing.Clothed;
            beastFallback = animalOnly;
            Prefix(typeof(SexInteractionHelper), nameof(SexInteractionHelper.ChooseInteraction), nameof(ChooseBeastPose));
            Prefix(typeof(SexInteraction), nameof(SexInteraction.AddToPlayLog), nameof(Skip));
            // 接收驱动在场时 Start 还会结算冥想专注。宿主未加载相关 Def，只隔离这项无关副作用。
            Prefix(typeof(JobDriver_SexBaseInitiator), nameof(JobDriver_SexBaseInitiator.NymphSucc), nameof(Skip));
            Prefix(typeof(SexInteractionHelper), nameof(SexInteractionHelper.ResolveInteraction), nameof(ResolveBeastPose));
            Prefix(typeof(FloatMenuUtility), nameof(FloatMenuUtility.DecoratePrioritizedTask), nameof(BeastDecorate));
            // 全量宿主已有跳过图形消息的前缀。先捕获这个重载的参数，再阻止实际绘制。
            Prefix(typeof(Messages), nameof(Messages.Message), nameof(BeastMessage),
                new[] { typeof(string), typeof(MessageTypeDef), typeof(bool) }, Priority.First);
            Prefix(typeof(ReachabilityUtility), nameof(ReachabilityUtility.CanReach), nameof(BeastReach),
                new[] { typeof(Pawn), typeof(LocalTargetInfo), typeof(PathEndMode), typeof(Danger),
                    typeof(bool), typeof(bool), typeof(TraverseMode) });
            // 模拟被占用且禁止的目标，防止入口再次把执行期的限制提前套到右键预览。
            Prefix(typeof(ReservationUtility), nameof(ReservationUtility.CanReserveAndReach), nameof(Skip));
            Prefix(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden), nameof(BeastForbidden), new[] { typeof(Thing), typeof(Pawn) });
            Prefix(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob), nameof(Skip));
            Prefix(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob), nameof(AcceptBeastOrder));
            // 只隔离地图寻路等 Toil 生成和外部程序集定位，保留 RJW 的原生 ExposeData
            // 与 SSC 生产后缀，避免手工回填字段掩盖 Scribe 模式和跨引用顺序错误。
            Prefix(typeof(JobDriver), "SetupToils", nameof(Skip));
            Prefix(typeof(GenTypes), nameof(GenTypes.GetTypeInAnyAssembly), nameof(BeastSaveType));
            patches.CreateClassProcessor(typeof(SSCRestrictionSceneSaveHook)).Patch();
            // 让取消命令经过生产 Cleanup 补丁，避免手工清空缓存掩盖漏接生命周期的问题。
            patches.CreateClassProcessor(typeof(SSCRestrictionJobCleanupHook)).Patch();
            patches.CreateClassProcessor(typeof(DesireBeastQueuedMatingCleanup)).Patch();
            DefDatabase<InteractionDef>.Add(reverse);
            DefDatabase<InteractionDef>.Add(animalOnly);

            // 用可辨识的模板确认直接取 RJW 的两条入口翻译，避免绑定某个外部汉化包。
            foreach (string key in new[] { "RJW_RMB_Sex", "RJW_RMB_Sex_Reverse" })
                language.keyedReplacements[key] = new() { key = key, value = key + " {0}" };
            // 完整宿主的技能测试已安装恒真的 SkillAwake。专项优先返回本例的能力状态，
            // 结束后由 hooks 只卸载本组前缀，保留其他测试的环境。
            Prefix(typeof(PawnCapacitiesHandler), "get_CanBeAwake", nameof(BeastWakeCapacity), priority: Priority.First);
            Prefix(typeof(AttractionUtility), nameof(AttractionUtility.Evaluate), nameof(BeastInterest),
                new[] { typeof(Pawn), typeof(Pawn), typeof(AttractionPurpose) });
            RJWSettings.bestiality_enabled = true;

            Check("欲兽人形菜单：独立设置、年龄和阵营，不阻塞原有动物入口", () =>
            {
                var (actor, target, _) = HumanPair();
                var s = new DesireBeastOrders.Selection(actor);
                Require(target.relations.OpinionOf(actor) == 0);
                RJWSettings.animal_on_animal_enabled = false;
                try
                {
                    var entries = DesireBeastMatingMenu.Options(s, target).ToList();
                    Require(entries.Count == 2 && entries.All(x => x.action != null) &&
                        entries[0].Label.StartsWith("RJW_RMB_Sex ") && entries[1].Label.StartsWith("RJW_RMB_Sex_Reverse "));
                    RJWSettings.bestiality_enabled = false;
                    Require(DesireBeastMating.Query(s, target) == (MenuState.Disabled, "SSC_DesireBeast_HumanSettings"));
                }
                finally { RJWSettings.animal_on_animal_enabled = RJWSettings.bestiality_enabled = true; }
                var ticks = AccessTools.Field(typeof(Pawn_AgeTracker), "ageBiologicalTicksInt");
                ticks.SetValue(target.ageTracker, 18L * GenDate.TicksPerYear - 1);
                Require(!DesireBeastMatingMenu.Options(s, target).Any());
                ticks.SetValue(target.ageTracker, 18L * GenDate.TicksPerYear);
                Require(DesireBeastMating.CanPair(s, target));
                var visitors = new Faction { def = new FactionDef { defName = "HumanVisitors" } };
                var relation = new FactionRelation { other = actor.Faction, kind = FactionRelationKind.Neutral };
                AccessTools.Field(typeof(Faction), "relations").SetValue(visitors, new List<FactionRelation> { relation });
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(target, visitors);
                Require(DesireBeastMating.Query(s, target).State == MenuState.Available);
                // 原版可能把未参战的我方放牧动物视作无威胁对象，阵营敌意仍须单独生效。
                relation.kind = FactionRelationKind.Hostile;
                Require(target.Faction.HostileTo(actor.Faction) && !DesireBeastMating.CanPair(s, target));
                relation.kind = FactionRelationKind.Neutral;
                target.kindDef.hostileToAll = true;
                Require(target.HostileTo(actor) && !DesireBeastMating.CanPair(s, target));
            });

            Check("欲兽人形菜单：只解析混合普通互动，正逆方向都给欲兽派发原生任务", () =>
            {
                var count = defs.Count;
                defs.Add(Pose(SexInteractionTag.Consensual));
                defs.Add(Pose(SexInteractionTag.Bestiality, SexInteractionTag.Necrophilia));
                try
                {
                    foreach (bool reversed in new[] { false, true })
                    {
                        var (actor, target, mark) = HumanPair();
                        beastResolves = beastChoices = 0;
                        var option = DesireBeastMatingMenu.NativeOptions(new(actor), target, reversed).Single();
                        Require(beastResolves == 1 && actor.CurJob == null);
                        option.action();
                        var driver = (JobDriver_Mating)actor.jobs.curDriver;
                        var props = actor.GetRMBSexPropsCache();
                        Require(driver?.Partner == target && driver.job.def == xxx.animalMate && mark.Orders.Contains(driver.job));
                        Require(target.CurJob == null && props?.dictionaryKey == (reversed ? reverse : normal) && !props.isRape);
                        Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                        // 抵达后接收端已切换成 RJW 的 GettinLoved，此时不能把当前配对误判成被别人占用。
                        target.jobs.curJob = new Job(xxx.gettin_loved, actor);
                        var receiver = (JobDriver_SexBaseRecieverLoved)target.CurJob.MakeDriver(target);
                        target.jobs.curDriver = receiver;
                        receiver.parteners.Add(actor);
                        Require(receiver.Partner == actor && !target.HostileTo(actor));
                        Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(driver));
                        driver.Start();
                        Require(driver.Sexprops == props && props.isRevese == reversed && beastResolves == 1 && beastChoices == 0);
                        Require(receiver.Sexprops?.dictionaryKey == props.dictionaryKey);
                    }
                }
                finally { defs.RemoveRange(count, defs.Count - count); }
            });

            Check("欲兽人形菜单：拒单或途中取消后，下一次自主配种只使用实际目标", () =>
            {
                foreach (bool refuse in new[] { false, true })
                {
                    var (actor, human, mark) = HumanPair();
                    rejectBeastOrder = refuse;
                    try { DesireBeastMatingMenu.NativeOptions(new(actor), human, false).Single().action(); }
                    finally { rejectBeastOrder = false; }
                    if (!refuse)
                    {
                        var trip = (JobDriver_Mating)actor.jobs.curDriver;
                        Require(actor.GetRMBSexPropsCache()?.partner == human);
                        trip.ended = true;
                        trip.Cleanup(JobCondition.InterruptForced);
                        actor.jobs.curDriver = null;
                        actor.jobs.curJob = null;
                    }
                    Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);

                    // 不先运行周期维护。下一项工作可能在结束旧工作时同步选出，必须让
                    // RJW 真正执行 Start 和自动选择，不能只看 SSC 能否识别双方。
                    var later = animal();
                    PrepareMatureAnimal(later);
                    actor.jobs.curJob = new Job(xxx.animalMate, later);
                    var next = (JobDriver_Mating)actor.CurJob.MakeDriver(actor);
                    actor.jobs.curDriver = next;
                    beastChoices = 0;
                    Require(!mark.Orders.Contains(next.job) &&
                        Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(next) &&
                        Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(next));
                    next.Start();
                    Require(beastChoices == 1 && next.Sexprops?.partner == later && next.Sexprops.dictionaryKey == animalOnly);
                }
            });

            Check("欲兽人形菜单：改派时旧任务清理不动新选择，已开始的任务不清外部缓存", () =>
            {
                var (actor, first, _) = HumanPair();
                var second = HumanPair().target;
                DesireBeastMatingMenu.NativeOptions(new(actor), first, false).Single().action();
                var old = (JobDriver_Mating)actor.jobs.curDriver;
                // HaveSex 先写新缓存才中断旧任务。宿主隔离了 EndCurrentJob，在原版接单
                // 前还原此顺序，此时尚未登记第二条指令，单凭当前任务编号会误删新选择。
                beastOnOrder = () =>
                {
                    Require(actor.GetRMBSexPropsCache()?.partner == second);
                    old.ended = true;
                    old.Cleanup(JobCondition.InterruptForced);
                };
                try { DesireBeastMatingMenu.NativeOptions(new(actor), second, true).Single().action(); }
                finally { beastOnOrder = null; }
                var current = (JobDriver_Mating)actor.jobs.curDriver;
                var selected = actor.GetRMBSexPropsCache();
                Require(selected?.dictionaryKey == reverse && current.Partner == second);
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(current));
                current.Start();
                Require(current.Sexprops == selected && actor.GetRMBSexPropsCache() == null);
                var external = new SexProps(actor, second) { interaction = new SexInteraction(reverse) };
                actor.GetRJWPawnData().SexProps = external;
                current.ended = true;
                current.Cleanup(JobCondition.InterruptForced);
                Require(actor.GetRMBSexPropsCache() == external);
            });

            Check("欲兽人形菜单：排队撤单立即释放选择，正常出队和旧任务迟到清理不误删", () =>
            {
                var (actor, target, mark) = HumanPair();
                var option = DesireBeastMatingMenu.NativeOptions(new(actor), target, false).Single();
                var queue = actor.jobs.jobQueue;
                queueBeastOrder = true;
                try
                {
                    option.action();
                    Require(queue.Count == 1 && actor.GetRMBSexPropsCache()?.partner == target);
                    queue.Clear(actor, canReturnToPool: true);
                    Require(actor.GetRMBSexPropsCache() == null);

                    // 同一菜单回调可再次执行，此时目标、姿势和解析结果都相同，仍以各自
                    // 的原生任务编号区分。旧排队任务被删不能破坏随后正常出队的选择。
                    option.action();
                    var old = queuedBeastOrder;
                    option.action();
                    var latest = actor.GetRMBSexPropsCache();
                    Require(latest?.partner == target && old != queuedBeastOrder);
                    queue.RemoveAll(actor, job => job == old);
                    Require(queue.Count == 1 && queue.Dequeue().job == queuedBeastOrder &&
                        actor.GetRMBSexPropsCache() == latest);
                    actor.jobs.curJob = queuedBeastOrder;
                    mark.Orders.Maintain(actor);
                    Require(actor.GetRMBSexPropsCache() == latest);
                    mark.Invalidate();
                    Require(actor.GetRMBSexPropsCache() == null);
                }
                finally { queueBeastOrder = false; queuedBeastOrder = null; }
            });

            Check("欲兽人形菜单：普通任务与零吸引力不阻止展开、派单和抵达前的许可复查", () =>
            {
                // 对应实机的 Quickie 以及 RJW 能复用的普通接收任务。SSC 在菜单期间不能
                // 中断目标工作，或因目标已有搭档在出发后再次拦截同一条命令。
                foreach (var current in new[] { xxx.quick_sex, xxx.gettin_loved })
                {
                    var (actor, target, _) = HumanPair();
                    var s = new DesireBeastOrders.Selection(actor);
                    var previous = target.jobs.curJob = new Job(current, HumanPair().target);
                    target.jobs.curDriver = previous.MakeDriver(target);
                    beastAttractionChecks = beastResolves = 0;
                    var entries = DesireBeastMatingMenu.Options(s, target).ToList();
                    Require(entries.Count == 2 && entries.All(x => !x.Disabled) && beastResolves == 0);
                    // 不加载图形窗口，借助无匹配的结果走实际 Open 路径。
                    noBeastPoses = true;
                    try { entries[0].action(); }
                    finally { noBeastPoses = false; }
                    Require(beastResolves == 1 && actor.CurJob == null);
                    DesireBeastMatingMenu.NativeOptions(s, target, false).Single().action();
                    var driver = (JobDriver_Mating)actor.jobs.curDriver;
                    Require(driver?.Partner == target && actor.GetRMBSexPropsCache()?.dictionaryKey == normal);
                    Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                    Require(target.CurJob == previous && beastAttractionChecks == 0);
                }
            });

            Check("欲兽人形菜单：非敌对精神状态不排除目标，敌意和受令欲兽失控仍使旧菜单失效", () =>
            {
                // 仅模拟状态切换，避开完整游戏的信件、Lord 通知和 AI 排程。InMentalState、
                // ForceHostileTo、原选择复查和派单后的步骤守卫仍走正式实现。
                var state = AccessTools.Field(typeof(MentalStateHandler), "curStateInt");
                var (actor, target, _) = HumanPair();
                var s = new DesireBeastOrders.Selection(actor);
                var option = DesireBeastMatingMenu.NativeOptions(s, target, true).Single();
                var wandering = new MentalState_WanderSad { pawn = target, def = new MentalStateDef() };
                state.SetValue(target.mindState.mentalStateHandler, wandering);
                Require(target.InMentalState && !target.HostileTo(actor));
                var entries = DesireBeastMatingMenu.Options(s, target).ToList();
                Require(entries.Count == 2 && entries.All(entry => !entry.Disabled));
                option.action();
                var driver = (JobDriver_Mating)actor.jobs.curDriver;
                Require(driver?.Partner == target && actor.GetRMBSexPropsCache()?.dictionaryKey == reverse);

                // 另一次在正常状态下接单，途中才出现精神状态。不能只放宽菜单却在抵达时拒绝，
                // 也不能通过替目标结束精神状态来让测试通过。
                var trip = HumanPair();
                DesireBeastMatingMenu.NativeOptions(new(trip.actor), trip.target, false).Single().action();
                var onRoute = (JobDriver_Mating)trip.actor.jobs.curDriver;
                var later = new MentalState_WanderSad { pawn = trip.target, def = new MentalStateDef() };
                state.SetValue(trip.target.mindState.mentalStateHandler, later);
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(onRoute));
                Require(trip.target.MentalState == later && target.MentalState == wandering);

                // 狂暴会由原版 ForceHostileTo 产生个体敌意。再将同一目标恢复正常，
                // 单独验证欲兽自身失控会撤销选择，不能借已经展开的姿势选项下令。
                var stale = HumanPair();
                var selection = new DesireBeastOrders.Selection(stale.actor);
                var submit = DesireBeastMatingMenu.NativeOptions(selection, stale.target, false).Single();
                state.SetValue(stale.target.mindState.mentalStateHandler,
                    new MentalState_Berserk { pawn = stale.target, def = new MentalStateDef() });
                Require(stale.target.HostileTo(stale.actor) && !DesireBeastMatingMenu.Options(selection, stale.target).Any());
                submit.action();
                Require(stale.actor.CurJob == null && stale.actor.GetRMBSexPropsCache() == null);
                state.SetValue(stale.target.mindState.mentalStateHandler, null);
                Require(DesireBeastMating.Query(selection, stale.target).State == MenuState.Available);
                state.SetValue(stale.actor.mindState.mentalStateHandler,
                    new MentalState_WanderSad { pawn = stale.actor, def = new MentalStateDef() });
                Require(!selection.Valid && !DesireBeastMatingMenu.Options(selection, stale.target).Any());
                submit.action();
                Require(stale.actor.CurJob == null && stale.actor.GetRMBSexPropsCache() == null);
            });

            Check("欲兽人形菜单：目标睡眠时可派单，途中入睡可继续，SSC 不替目标唤醒或换工作", () =>
            {
                // 原版 Awake 同时读取工作与驱动。分别模拟右键时已经睡着、选择姿势
                // 前入睡和接单后入睡。这里只运行至开场守卫，实际唤醒属于 RJW 的 Toil。
                foreach (var sleepAt in new[] { "preview", "submit", "approach" })
                {
                    var (actor, target, _) = HumanPair();
                    var s = new DesireBeastOrders.Selection(actor);
                    var rest = target.jobs.curJob = new Job(new JobDef { driverClass = typeof(JobDriver_LayDown) });
                    var sleeper = target.jobs.curDriver = rest.MakeDriver(target);
                    sleeper.asleep = sleepAt == "preview";
                    Require(target.Awake() == !sleeper.asleep);
                    var entries = DesireBeastMatingMenu.Options(s, target).ToList();
                    Require(entries.Count == 2 && entries.All(entry => !entry.Disabled));
                    var option = DesireBeastMatingMenu.NativeOptions(s, target, true).Single();
                    if (sleepAt == "submit") sleeper.asleep = true;
                    option.action();
                    var driver = actor.jobs.curDriver as JobDriver_Mating;
                    Require(driver?.Partner == target && actor.GetRMBSexPropsCache()?.dictionaryKey == reverse);
                    if (sleepAt == "approach") sleeper.asleep = true;
                    Require(!target.Awake() && Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                    Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(driver));
                    Require(target.CurJob == rest && target.jobs.curDriver == sleeper && sleeper.asleep);
                }
            });

            Check("欲兽人形菜单：目标状态或普通互动许可失效时旧选项不写入 RJW 缓存", () =>
            {
                var (actor, target, _) = HumanPair();
                var s = new DesireBeastOrders.Selection(actor);
                var option = DesireBeastMatingMenu.NativeOptions(s, target, true).Single();
                unableToWake = target.health.capacities;
                try
                {
                    Require(DesireBeastMating.Query(s, target) == (MenuState.Disabled, "SSC_DesireBeast_HumanUnavailable"));
                    option.action();
                    Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
                }
                finally { unableToWake = null; }
                target.jobs.curJob = new Job(xxx.quick_sex, actor);
                target.jobs.curDriver = new JobDriver_SexBaseRecieverRaped();
                option.action();
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
                target.jobs.curJob = null;
                target.jobs.curDriver = null;
                Require(DesireBeastMating.Query(s, target).State == MenuState.Available);

                // 临时绑定但没有个人许可配置，真实策略应拒绝。将许可变化放到子菜单打开后，
                // 确认放宽目标范围没有让旧选项绕过最终校验。
                var settingsBefore = SSCMod.settings;
                var chainBefore = SSCDefOf.ChainOfSexSlave;
                try
                {
                    SSCMod.settings = new SSCSettings { enableSexSlaveProtectionRules = true };
                    SSCDefOf.ChainOfSexSlave ??= new HediffDef { defName = "Hediff_ChainOfSexSlave" };
                    target.health.hediffSet.hediffs.Add(new Hediff_ChainOfSexSlave
                        { def = SSCDefOf.ChainOfSexSlave, pawn = target, target = HumanPair().target, comps = new() });
                    const string denied = "SSC_Restrictions_CommandRejected";
                    language.keyedReplacements[denied] = new() { key = denied, value = denied };
                    Require(DesireBeastMating.Query(s, target) == (MenuState.Disabled, denied));
                    option.action();
                    Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
                }
                finally
                {
                    SSCDefOf.ChainOfSexSlave = chainBefore;
                    SSCMod.settings = settingsBefore;
                }
            });

            Check("欲兽人形菜单：途中读档丢失选择时在接收任务前拒绝，不拦截自主任务", () =>
            {
                var (actor, target, mark) = HumanPair();
                DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single().action();
                var restored = ReloadBeastOrder(actor, target, mark);
                Require(actor.GetRMBSexPropsCache() == null && mark.Orders.Contains(restored.job));
                Require(!Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(restored));
                Require(target.CurJob == null && restored.Sexprops == null);
                mark.Orders.Clear();
                Require(SSCRestrictionJobContext.TryCreate(restored, out var request) &&
                    !DesireBeastMating.InvalidHumanOrder(restored, request));
            });

            Check("欲兽配种：双入口共享路径预检，失效时隐藏或仅显示一个禁用原因", () =>
            {
                var (actor, target, _) = Pair();
                target.Name = new NameSingle("Ibex");
                var s = new DesireBeastOrders.Selection(actor);
                beastMessages.Clear();
                beastResolves = beastReachChecks = 0;
                var entries = DesireBeastMatingMenu.Options(s, target).ToList();
                Require(entries.Count == 2 && entries.All(x => x.action != null) &&
                    entries[0].Label != entries[1].Label && beastReachChecks == 1 && beastResolves == 0);

                // 打开右键后才关闭 RJW，原按钮必须重新判定。双方向合并成一条禁用提示，
                // 无权显示的目标则连提示也不显示，两种情况都不应继续寻路或枚举姿势。
                RJWSettings.RMB_enabled = false;
                try
                {
                    var disabled = DesireBeastMatingMenu.Options(s, target).Single();
                    Require(disabled.Disabled && disabled.action == null);
                    entries[0].action();
                    Require(beastMessages.Count == 1 && disabled.Label.Contains(beastMessages[0]));
                    target.drafter = new Pawn_DraftController(target);
                    target.drafter.Drafted = true;
                    Require(!DesireBeastMatingMenu.Options(s, target).Any());
                    entries[1].action();
                    Require(beastMessages.Count == 1 && beastReachChecks == 1 && beastResolves == 0);
                }
                finally { RJWSettings.RMB_enabled = true; }
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
            });

            Check("欲兽配种：外部可控围栏动物从预览到提交均可跨栏，关闭菜单后恢复", () =>
            {
                Prefix(typeof(Pawn), "get_CanTakeOrder", nameof(ExternalOrder));
                Prefix(typeof(PawnCapacitiesHandler), nameof(PawnCapacitiesHandler.CapableOf), nameof(ExternalManipulation));
                // 有操作能力时 SSC 让出整个外层菜单。缺少操作能力时仅为救援和俘虏
                // 补上下文，配种按钮展开时也已脱离外层。两条路径都要实际经过菜单补丁。
                foreach (bool capable in new[] { false, true })
                {
                    var (actor, target, mark) = Pair();
                    target.Name = new NameSingle("Ibex");
                    externalBeast = actor;
                    externalManipulation = capable;
                    try
                    {
                        Require(actor.CanTakeOrder && actor.FenceBlocked);
                        var context = Bare<FloatMenuContext>();
                        context.map = actor.Map;
                        context.allSelectedPawns = new List<Pawn> { actor };
                        var provider = new FloatMenuOptionProvider_SSCDesireBeast();
                        List<FloatMenuOption> entries;
                        DesireBeastOrders.Prefix(context.allSelectedPawns, out var old);
                        try
                        {
                            Require(provider.SelectedPawnValid(actor, context));
                            entries = provider.GetOptionsFor(target, context).ToList();
                            DesireBeastOrders.Postfix(entries, context);
                        }
                        finally { DesireBeastOrders.Finalizer(old); }
                        Require(entries.Count == 2 && actor.FenceBlocked);
                        // 让 RJW 返回空列表，验证实际抵达姿势解析而无需创建图形窗口。
                        beastResolves = 0;
                        noBeastPoses = true;
                        entries[0].action();
                        Require(beastResolves > 0 && actor.FenceBlocked);
                        noBeastPoses = false;
                        var option = DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single();
                        option.action();
                        Require(actor.CurJob?.def == xxx.animalMate && mark.Orders.Contains(actor.CurJob));
                        Require(!DesireBeastOrders.CheckingCommand);
                    }
                    finally { externalBeast = null; noBeastPoses = false; }
                }
            });

            Check("欲兽配种：展开时分别解析正逆方向，空列表提示不派单", () =>
            {
                var (actor, target, _) = Pair();
                target.Name = new NameSingle("Muffalo");
                var entries = DesireBeastMatingMenu.Options(new(actor), target).ToList();
                // 让 RJW 真正枚举候选并全部解析失败，无图形宿主无需创建窗口。
                // 测试定义有两个正向、一个逆向，次数同时验证方向和没有重复枚举。
                beastMessages.Clear();
                beastResolves = 0;
                noBeastPoses = true;
                try
                {
                    entries[0].action();
                    Require(beastResolves == 2 && beastMessages.Single() == "empty " + entries[0].Label);
                    entries[1].action();
                    Require(beastResolves == 3 && beastMessages.Count == 2 && beastMessages[1] == "empty " + entries[1].Label);
                }
                finally { noBeastPoses = false; }
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
            });

            Check("欲兽配种：原生派单异常只触发一次，恢复嵌套前的指挥名单", () =>
            {
                var (actor, target, mark) = Pair();
                var (other, outerMark) = marked();
                var option = DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single();
                var failure = new InvalidOperationException("simulated order failure");
                int calls = 0;
                beastOnOrder = () =>
                {
                    calls++;
                    Require(DesireBeastOrders.InCommand(mark) && !DesireBeastOrders.InCommand(outerMark));
                    throw failure;
                };
                try
                {
                    using var outer = new DesireBeastOrders.Scope(new DesireBeastOrders.Group(new(other)));
                    bool propagated = false;
                    try { option.action(); }
                    catch (InvalidOperationException ex) when (ex == failure) { propagated = true; }
                    Require(propagated && calls == 1 && DesireBeastOrders.InCommand(outerMark) &&
                        !DesireBeastOrders.InCommand(mark) && !mark.Orders.HasOrders);
                }
                finally { beastOnOrder = null; }
                Require(!DesireBeastOrders.CheckingCommand);
            });

            Check("欲兽配种：双方遵从 RJW 种族年龄和生长判定，缺少组件时安全拒绝", () =>
            {
                var (actor, target, _) = Pair();
                // 普通生命阶段允许繁殖时，种族专属阈值仍可否决。直接设置年龄以免触发图形更新。
                target.GetRJWPawnData().RaceSupportDef.teenAge = 2;
                var ticks = AccessTools.Field(typeof(Pawn_AgeTracker), "ageBiologicalTicksInt");
                ticks.SetValue(target.ageTracker, 2L * GenDate.TicksPerYear - 1);
                Require(!xxx.can_do_loving(target) && !DesireBeastMating.ReadyForManualMating(actor, target));
                ticks.SetValue(target.ageTracker, 2L * GenDate.TicksPerYear);
                Require(xxx.can_do_loving(target) && DesireBeastMating.ReadyForManualMating(actor, target));

                // 另一方没有繁殖阶段时，由真实的 RJW 判断其是否已完全长成。
                actor.ageTracker.CurLifeStage.reproductive = false;
                var growth = AccessTools.Field(typeof(Pawn_AgeTracker), "growth");
                growth.SetValue(actor.ageTracker, .99f);
                Require(!xxx.can_do_loving(actor) && !DesireBeastMating.ReadyForManualMating(actor, target));
                growth.SetValue(actor.ageTracker, 1f);
                Require(xxx.can_do_loving(actor) && DesireBeastMating.ReadyForManualMating(actor, target));
                // 1.7 的 GetComp 对非空引用会直接读取首项。用无组件的独立个体，保留原版的 null 列表。
                var unsupported = animal();
                unsupported.ageTracker = new Pawn_AgeTracker(unsupported);
                Require(unsupported.GetRJWPawnData() == null &&
                    !DesireBeastMating.ReadyForManualMating(actor, unsupported));
            });

            Check("欲兽配种：可达时允许互动中改派，受令者失去控制或目标不可达仍拒绝", () =>
            {
                var (actor, target, _) = Pair();
                var previous = new Job(xxx.animalMate, target);
                actor.jobs.curJob = previous;
                actor.jobs.curDriver = previous.MakeDriver(actor);
                target.jobs.curDriver = new JobDriver_SexBaseRecieverLoved();
                var selection = new DesireBeastOrders.Selection(actor);
                Require(DesireBeastMating.Query(selection, target).State == MenuState.Available);
                unreachableBeast = target;
                try { Require(DesireBeastMating.Query(selection, target) == (MenuState.Disabled, "SSC_DesireBeast_MateReach")); }
                finally { unreachableBeast = null; }

                // 经真正的 RJW 选项派发替换命令。接单后如何处理目标的旧任务留给游戏驱动。
                DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single().action();
                Require(actor.CurJob != previous && actor.CurJob?.def == xxx.animalMate &&
                    actor.GetRMBSexPropsCache()?.dictionaryKey == reverse);
                actor.jobs.curDriver = new JobDriver_SexBaseRecieverLoved();
                Require(DesireBeastMating.ReadyForManualMating(actor, target));
                actor.jobs.curDriver = new JobDriver_SexBaseRecieverRaped();
                Require(DesireBeastMating.Query(selection, target) == (MenuState.Disabled, "SSC_DesireBeast_MateReady"));
                Require(DesireBeastMating.ReadyForManualMating(target, actor));
            });

            Check("欲兽配种：目标征召或实际离图时旧菜单失效，转为敌对时仍可交给 RJW", () =>
            {
                var (actor, target, _) = Pair();
                var selection = new DesireBeastOrders.Selection(actor);
                target.drafter = new Pawn_DraftController(target);
                var option = DesireBeastMatingMenu.NativeOptions(selection, target, true).Single();
                // 点击前才征召时，旧选项和新菜单都不能派单，也不能污染 RJW 的姿势缓存。
                target.drafter.Drafted = true;
                Require(target.Drafted && !DesireBeastMatingMenu.Options(selection, target).Any());
                option.action();
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null && target.Drafted);

                target.drafter.Drafted = false;
                var stale = DesireBeastMatingMenu.NativeOptions(selection, target, true).Single();
                var mapIndex = AccessTools.Field(typeof(Thing), "mapIndexOrState");
                mapIndex.SetValue(target, (sbyte)-1);
                stale.action();
                Require(!target.Spawned && actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
                mapIndex.SetValue(target, (sbyte)0);

                // 同阵营个体的敌意与阵营关系是两个独立条件，验证最终回调也不再拒绝前者。
                var accepted = DesireBeastMatingMenu.NativeOptions(selection, target, true).Single();
                target.kindDef.hostileToAll = true;
                Require(target.HostileTo(actor) && DesireBeastMating.CanPair(selection, target));
                accepted.action();
                Require(actor.CurJob?.def == xxx.animalMate && actor.GetRMBSexPropsCache()?.dictionaryKey == reverse);
            });

            Check("欲兽配种：组队、牵引和撤离不拦截目标，受令者倒地仍撤权", () =>
            {
                var (actor, target, _) = Pair();
                var selection = new DesireBeastOrders.Selection(actor);
                // 仅跳过 Lord 静态初始化依赖的材质加载，保留真实的组队和撤离状态。
                var material = AccessTools.Method(typeof(MaterialPool), "MatFrom", new[] { typeof(string) });
                var skipMaterial = new HarmonyMethod(typeof(Program), nameof(Skip));
                patches.Patch(material, prefix: skipMaterial);
                // Bare 不保证触发静态构造，须在解除材质隔离之前显式完成初始化。
                try { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Lord).TypeHandle); }
                finally { patches.Unpatch(material, skipMaterial.method); }
                var lord = Bare<Lord>();
                AccessTools.Field(typeof(Pawn), "lord").SetValue(target, lord);
                var current = AccessTools.Field(typeof(Lord), "curJob");
                // 与组建商队不同，独立撤离的 Lord 默认仍允许征召。先打开菜单，再
                // 令受令者撤离，旧选择和新下令都应失效。相同状态放在目标身上则仍可选。
                var slot = AccessTools.Field(typeof(Pawn), "lord");
                current.SetValue(lord, Bare<LordJob_ExitMapBest>());
                Require(PawnUtility.IsExitingMap(target) &&
                    DesireBeastMating.Query(selection, target).State == MenuState.Available);
                slot.SetValue(target, null);
                slot.SetValue(actor, lord);
                Require(PawnUtility.IsExitingMap(actor) && !actor.IsFormingCaravan());
                Require(!DesireBeastControlUtility.Available(actor) && !selection.Valid &&
                    !DesireBeastOrders.Selection.TryCapture(actor, out _));
                slot.SetValue(actor, null);
                slot.SetValue(target, lord);
                current.SetValue(lord, Bare<LordJob_FormAndSendCaravan>());
                target.roping = Bare<Pawn_RopeTracker>();
                Require(target.IsFormingCaravan() && target.roping.IsRoped &&
                    DesireBeastMating.Query(selection, target).State == MenuState.Available);
                var option = DesireBeastMatingMenu.NativeOptions(selection, target, true).Single();
                current.SetValue(lord, Bare<LordJob_TradeWithColony>());
                AccessTools.Field(typeof(Lord), "curLordToil").SetValue(lord, Bare<LordToil_ExitMapAndEscortCarriers>());
                target.jobs.curJob = new Job(xxx.animalMate, actor) { exitMapOnArrival = true };
                var health = AccessTools.Field(typeof(Pawn_HealthTracker), "healthState");
                health.SetValue(target.health, PawnHealthState.Down);
                // 宿主只验证交接。实际抵达后是否替换目标的离图任务由 RJW 决定。
                option.action();
                Require(actor.CurJob?.def == xxx.animalMate && target.Downed && target.roping.IsRoped &&
                    target.CurJob.exitMapOnArrival);
                health.SetValue(actor.health, PawnHealthState.Down);
                Require(!selection.Valid && !DesireBeastMating.CanPair(selection, target));
            });

            Check("欲兽配种：RJW 原生子菜单按方向和目标类型筛选，打开和旧菜单失效均不派单", () =>
            {
                var (actor, target, mark) = Pair();
                var sel = new DesireBeastOrders.Selection(actor);
                beastResolves = 0;
                var forward = DesireBeastMatingMenu.NativeOptions(sel, target, false);
                var backward = DesireBeastMatingMenu.NativeOptions(sel, target, true);
                Require(forward.Count == 2 && backward.Count == 1 && beastResolves == 3);
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null);
                mark.Invalidate();
                backward[0].action();
                Require(actor.CurJob == null && actor.GetRMBSexPropsCache() == null && !DesireBeastOrders.CheckingCommand);
            });

            Check("欲兽配种：RJW 派发逆向非强制任务，SSC 不重算，不覆盖原生分类和缓存", () =>
            {
                var (actor, target, mark) = Pair();
                var option = DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single();
                beastResolves = 0;
                option.action();
                var driver = actor.jobs.curDriver as JobDriver_Mating;
                var props = actor.GetRMBSexPropsCache();
                Require(driver != null && driver.job.def == xxx.animalMate && driver.job.source == null &&
                    driver.job.interaction == null && driver.Partner == target && mark.Orders.Contains(driver.job));
                Require(props?.dictionaryKey == reverse && !props.isRape && !props.isRapist && !props.canBeGuilty);
                Require(SSCRestrictionJobContext.TryCreate(driver, out var request) && request.Kind == SSCInteractionKind.Consensual);
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(driver));
                Require(driver.Sexprops == null && beastResolves == 0);
                beastChoices = 0;
                driver.Start();
                Require(driver.Sexprops == props && props.isRevese && actor.GetRMBSexPropsCache() == null && beastChoices == 0);
                Require(SSCRestrictionJobContext.TryCreate(driver, out request) && request.Kind == SSCInteractionKind.Consensual);
                // 已经开始后即使另一条命令写入相反的分类，也只能读取驱动本身。
                actor.GetRJWPawnData().SexProps = new SexProps(actor, target)
                    { interaction = new SexInteraction(forced), isRape = true };
                Require(SSCRestrictionJobContext.TryCreate(driver, out request) && request.Kind == SSCInteractionKind.Consensual);
            });

            Check("欲兽配种：途中读档由原生 Start 自动选取，已开始的场次由 RJW 自己保存", () =>
            {
                var (actor, target, mark) = Pair();
                DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single().action();
                Require(actor.GetRMBSexPropsCache()?.dictionaryKey == reverse);
                beastChoices = beastResolves = 0;
                var first = ReloadBeastOrder(actor, target, mark,
                    doc => Require(!doc.Descendants("sscDesireBeastPendingMating").Any()));
                var driver = ReloadBeastOrder(actor, target, mark);
                Require(driver != first && driver.job != first.job && driver.job.source == null && driver.Partner == target);
                Require(actor.GetRMBSexPropsCache() == null && driver.Sexprops == null);
                Require(SSCRestrictionJobContext.TryCreate(driver, out var request) && request.DirectionKnown &&
                    request.Kind == SSCInteractionKind.Forced);
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(driver));
                Require(beastResolves == 0 && beastChoices == 0 && driver.Sexprops == null);
                driver.Start();
                Require(beastChoices == 1 && driver.Sexprops?.dictionaryKey == animalOnly && driver.Sexprops.isRape);
                var started = ReloadBeastOrder(actor, target, mark);
                Require(started.Sexprops?.dictionaryKey == animalOnly && actor.GetRMBSexPropsCache() == null &&
                    beastChoices == 1 && beastResolves == 0);
            });

            Check("欲兽配种：已开始的逆向互动读档后与直接使用 RJW 选项一致", () =>
            {
                // 只比较两个入口使用同一版本 RJW 的结果，不把当前版本未保存的方向字段
                // 固化为预期值。若上游以后恢复该字段，SSC 也应直接沿用其新行为。
                bool ReloadReverse(bool viaSsc)
                {
                    var (actor, target, mark) = Pair();
                    var option = viaSsc
                        ? DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single()
                        : RMB_Menu.GenerateNonSoloSexRoleOptions(actor, target, xxx.animalMate, false, true).Single();
                    option.action();
                    var driver = (JobDriver_Mating)actor.jobs.curDriver;
                    driver.Start();
                    Require(driver.Sexprops.isRevese && driver.Sexprops.dictionaryKey == reverse);
                    var restored = ReloadBeastOrder(actor, target, mark);
                    Require(restored.Sexprops?.dictionaryKey == reverse && restored.Partner == target);
                    return restored.Sexprops.isRevese;
                }
                Equal(ReloadReverse(false), ReloadReverse(true));
            });

            Check("欲兽配种：提交后不再重跑入口规则，旧档任务来源及临时节点不改变执行", () =>
            {
                var (actor, target, mark) = Pair();
                DesireBeastMatingMenu.NativeOptions(new(actor), target, true).Single().action();
                // 模拟旧测试版写入的任务来源与姿势节点。加载后只有 RJW 自己的字段有效。
                actor.CurJob.source = mark;
                var legacy = ReloadBeastOrder(actor, target, mark, doc =>
                    doc.Descendants("curDriver").Single().Add(new XElement("sscDesireBeastPendingMating",
                        new XElement("pawn", actor.GetUniqueLoadID()), new XElement("partner", target.GetUniqueLoadID()),
                        new XElement("dictionaryKey", reverse.defName))));
                Require(legacy.job.source == mark && actor.GetRMBSexPropsCache() == null);
                // 提交后才征召目标。新菜单已不可用，旧任务由 RJW 接收驱动自行处理。
                target.drafter = new Pawn_DraftController(target);
                target.drafter.Drafted = true;
                Require(!DesireBeastMating.CanPair(new(actor), target));
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(legacy));
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.Start_Prefix(legacy));
            });

            // 对照直接点击 RJW 选项的结果，不把某个 RJW 版本的缓存保留策略写成 SSC 契约。
            // 预约、寻路等边界相同，唯一变量是是否经过欲兽入口和通用指挥作用域。
            FloatMenuOption Forward(Pawn actor, Pawn target, bool viaSsc, int index) => viaSsc
                ? DesireBeastMatingMenu.NativeOptions(new(actor), target, false)[index]
                : RMB_Menu.GenerateNonSoloSexRoleOptions(actor, target, xxx.animalMate, false).ElementAt(index);

            Check("欲兽配种：原生强制分类与中途取消后的缓存状态和直接点击 RJW 一致", () =>
            {
                bool Cancel(bool viaSsc)
                {
                    var (actor, target, _) = Pair();
                    Forward(actor, target, viaSsc, 1).action();
                    var driver = (JobDriver_Mating)actor.jobs.curDriver;
                    var props = actor.GetRMBSexPropsCache();
                    Require(driver.job.source == null && props?.dictionaryKey == forced &&
                        props.isRape && props.isRapist && !props.canBeGuilty);
                    Require(SSCRestrictionJobContext.TryCreate(driver, out var req) && req.Kind == SSCInteractionKind.Forced);
                    driver.ended = true;
                    driver.Cleanup(JobCondition.InterruptForced);
                    return actor.GetRMBSexPropsCache() == props;
                }
                Equal(Cancel(false), Cancel(true));
            });

            Check("欲兽配种：原版接单入队后保留顺序和任务来源，只做通用编号追踪", () =>
            {
                var (actor, target, mark) = Pair();
                var other = new Job(xxx.animalMate, target);
                actor.jobs.jobQueue.EnqueueLast(other);
                queueBeastOrder = true;
                try
                {
                    Forward(actor, target, true, 0).action();
                    Require(queuedBeastOrder != null && queuedBeastOrder.source == null && mark.Orders.Contains(queuedBeastOrder));
                    var queue = actor.jobs.jobQueue;
                    Require(queue.Count == 2 && queue[0].job == other && queue[1].job == queuedBeastOrder);
                    Require(!mark.Orders.Contains(other) && !DesireBeastOrders.CheckingCommand);
                }
                finally { queueBeastOrder = false; queuedBeastOrder = null; }
            });

            Check("欲兽配种：拒单时不改写 RJW 缓存，不把其他目标的缓存当成本任务的分类", () =>
            {
                InteractionDef Reject(bool viaSsc)
                {
                    var (actor, target, _) = Pair();
                    rejectBeastOrder = true;
                    try { Forward(actor, target, viaSsc, 0).action(); }
                    finally { rejectBeastOrder = false; }
                    Require(actor.CurJob == null && !DesireBeastOrders.CheckingCommand);
                    return actor.GetRMBSexPropsCache()?.dictionaryKey;
                }
                Equal(Reject(false), Reject(true));
                var (actor, target, _) = Pair();
                Forward(actor, target, true, 0).action();
                var unrelated = new SexProps(actor, animal()) { interaction = new SexInteraction(normal) };
                actor.GetRJWPawnData().SexProps = unrelated;
                Require(SSCRestrictionJobContext.TryCreate((JobDriver_Mating)actor.jobs.curDriver, out var request) &&
                    request.Kind == SSCInteractionKind.Forced && actor.GetRMBSexPropsCache() == unrelated);
            });
        }
        finally
        {
            foreach (var (method, hook) in hooks) patches.Unpatch(method, hook.method);
            language.keyedReplacements = previousKeys;
            beastMessages.Clear();
            defs.Clear();
            defs.AddRange(original);
            beastFallback = null;
            RJWPreferenceSettings.sex_wear = wear;
            (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled, RJWSettings.DevMode,
                RJWSettings.bestiality_enabled) = settings;
        }
    }
}
