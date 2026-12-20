// AI 辅助生成
using HarmonyLib;
using RimWorld;
using rjw;
using rjw.Modules.Interactions;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    private static void PrepareMatureAnimal(Pawn pawn)
    {
        pawn.kindDef = new PawnKindDef { race = pawn.def };
        pawn.RaceProps.lifeStageAges = new() { new LifeStageAge
            { def = new LifeStageDef { reproductive = true } } };
        pawn.ageTracker = new Pawn_AgeTracker(pawn);
        AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex").SetValue(pawn.ageTracker, 0);
        AccessTools.Field(typeof(ThingWithComps), "comps").SetValue(pawn,
            new List<ThingComp> { new CompRJW { parent = pawn } });
    }

    // 独立宿主没有完整种族及姿势库。只代替 RJW 针对指定定义的部位评分，
    // 记录实际传入的定义，避免只验证写回值而漏掉解析了另一姿势的问题。
    private static SexInteractionResolved poseResult;
    private static SexProps poseRequest;
    private static bool ResolveBeastPose(SexProps __0, ref SexInteractionResolved __result)
    {
        poseRequest = __0;
        __result = poseResult;
        return false;
    }

    // 测试地图没有寻路、预约和下一份 AI 工作。只隔离原版结束动作，保留守卫挑选清理对象的逻辑。
    private static bool EndBeastOrder(Pawn_JobTracker __instance, JobCondition __0)
    {
        Require(__0 == JobCondition.Incompletable);
        __instance.curJob = null;
        __instance.curDriver = null;
        return false;
    }

    private static void DesireBeastPoseTests(Harmony patches,
        Func<(Pawn pawn, Hediff_DesireBeast mark)> marked, Func<Pawn> animal)
    {
        InteractionDef Pose(params SexInteractionTag[] tags)
        {
            var def = new InteractionDef { defName = "TestBeastPose" + ++nextId,
                modExtensions = new() { new SexInteractionExtension
                    { rjwSextype = "Vaginal", RMBLabel = "test", tags = tags.ToList() } } };
            DefDatabase<InteractionDef>.Add(def);
            return def;
        }
        var normal = Pose(SexInteractionTag.Animal);
        var reverse = Pose(SexInteractionTag.Animal, SexInteractionTag.Reverse);
        var unrelated = Pose();
        var mating = new JobDef { defName = "TestBeastMating" + ++nextId, driverClass = typeof(JobDriver_Mating) };
        DefDatabase<JobDef>.Add(mating);
        Job Order(Pawn target, Hediff_DesireBeast mark, InteractionDef choice)
        {
            var job = new Job { def = mating, loadID = ++nextId, targetA = target, playerForced = true };
            DesireBeastMatingJob.BindChoice(job, mark, choice);
            return job;
        }
        Check("欲兽姿势：同名正逆向分组，按定义去重，只解析所选方向，无可用姿势不跨组回退", () =>
        {
            var other = Pose(SexInteractionTag.Animal);
            var defs = new[] { null, normal, unrelated, reverse, normal, other, reverse };
            var checkedDefs = new List<InteractionDef>();
            bool Available(SexInteraction pose)
            {
                checkedDefs.Add(pose.Def);
                return true;
            }
            var forward = DesireBeastMatingMenu.Choices(defs, false, Available);
            Require(forward.SequenceEqual(new[] { normal, other }) && checkedDefs.SequenceEqual(forward));
            checkedDefs.Clear();
            var backward = DesireBeastMatingMenu.Choices(defs, true, Available);
            Require(backward.SequenceEqual(new[] { reverse }) && checkedDefs.SequenceEqual(backward));
            Require(DesireBeastMatingMenu.Choices(defs, true, pose => pose.Def != reverse).Count == 0);
        });

        Check("欲兽姿势：点击时重查原定义及方向，拒绝同名替换或标签改变", () =>
        {
            var choice = Pose(SexInteractionTag.Animal);
            var defs = new List<InteractionDef> { choice, normal };
            Require(DesireBeastMatingMenu.CurrentChoice(defs, choice, false)?.Def == choice);
            // 菜单已捕获原定义，列表内仍有显示名相同的另一项也不得接替。
            defs.Remove(choice);
            Require(DesireBeastMatingMenu.CurrentChoice(defs, choice, false) == null);
            defs.Add(choice);
            var tags = choice.GetModExtension<SexInteractionExtension>().tags;
            tags.Add(SexInteractionTag.Reverse);
            Require(DesireBeastMatingMenu.CurrentChoice(defs, choice, false) == null);
            Require(DesireBeastMatingMenu.CurrentChoice(defs, choice, true)?.Def == choice);
            tags.Remove(SexInteractionTag.Animal);
            Require(DesireBeastMatingMenu.CurrentChoice(defs, choice, true) == null);
        });

        Check("欲兽姿势：原版队列读档恢复各自指定的姿势和改造引用，旧版未指定姿势的任务保持原样", () =>
        {
            var (_, mark) = marked();
            var target = animal();
            var queue = new JobQueue();
            foreach (var choice in new[] { normal, reverse })
                queue.EnqueueLast(Order(target, mark, choice));
            // 旧版自动命令没有写入 source 或 interaction。直接模拟旧任务，避免借用新版手选入口。
            queue.EnqueueLast(new Job { def = mating, loadID = ++nextId, targetA = target, playerForced = true });
            string path = Path.Combine(saveDirectory, "beast-poses-" + ++nextId + ".xml");
            Scribe.saver.InitSaving(path, "BeastPoseFixture");
            Scribe_Deep.Look(ref queue, "queue");
            Scribe.saver.FinalizeSaving();
            JobQueue loaded = null;
            Scribe.loader.InitLoading(path);
            var directory = (LoadedObjectDirectory)AccessTools.Field(typeof(CrossRefHandler), "loadedObjectDirectory")
                .GetValue(Scribe.loader.crossRefs);
            directory.RegisterLoaded(mark);
            directory.RegisterLoaded(target);
            Scribe_Deep.Look(ref loaded, "queue");
            Scribe.loader.FinalizeLoading();
            Require(loaded.Count == 3);
            foreach (var choice in new[] { normal, reverse, null })
            {
                var job = loaded.Dequeue().job;
                Require(job.targetA.Pawn == target && job.interaction == choice);
                Require(job.source == (choice == null ? null : mark));
            }
        });

        Check("欲兽姿势：抵达后已无可用组合，步骤守卫只取消发起任务并保留对方原工作", () =>
        {
            var (actor, mark) = marked();
            var target = animal();
            PrepareMatureAnimal(actor);
            PrepareMatureAnimal(target);
            var job = actor.jobs.curJob = Order(target, mark, normal);
            job.playerForced = false; // 隔离拒绝时的 UI 消息。SSC 手动命令由 job.source 标识。
            var driver = new JobDriver_Mating { pawn = actor, job = job };
            actor.jobs.curDriver = driver;
            AccessTools.Field(typeof(JobDriver), "curToilIndex").SetValue(driver, 0);
            var work = target.jobs.curJob = new Job { def = new JobDef(), loadID = ++nextId };
            var working = target.jobs.curDriver = new JobDriver_Goto { pawn = target, job = work };
            var resolve = AccessTools.Method(typeof(SexInteractionHelper), nameof(SexInteractionHelper.ResolveInteraction));
            var end = AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob));
            var resolver = new HarmonyMethod(typeof(Program), nameof(ResolveBeastPose));
            var cleanup = new HarmonyMethod(typeof(Program), nameof(EndBeastOrder));
            var old = (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled);
            try
            {
                patches.Patch(resolve, prefix: resolver);
                patches.Patch(end, prefix: cleanup);
                RJWSettings.RMB_enabled = RJWSettings.animal_on_animal_enabled = true;
                Require(!Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver));
                Require(poseRequest?.dictionaryKey == normal && driver.Sexprops == null);
                Require(actor.CurJob == null && target.CurJob == work && target.jobs.curDriver == working);
            }
            finally
            {
                patches.Unpatch(end, cleanup.method);
                patches.Unpatch(resolve, resolver.method);
                (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled) = old;
                poseRequest = null;
            }
        });

        Check("欲兽姿势：接收就绪后重新解析并沿用原生分类，失配不回退也不覆盖其他姿势", () =>
        {
            var (actor, mark) = marked();
            var target = animal();
            PrepareMatureAnimal(actor);
            PrepareMatureAnimal(target);
            var job = Order(target, mark, reverse);
            var driver = new JobDriver_Mating { pawn = actor, job = job };
            actor.jobs.curDriver = driver;
            actor.jobs.curJob = job;
            var method = AccessTools.Method(typeof(SexInteractionHelper), nameof(SexInteractionHelper.ResolveInteraction));
            var hook = new HarmonyMethod(typeof(Program), nameof(ResolveBeastPose));
            var old = (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled);
            patches.Patch(method, prefix: hook);
            try
            {
                RJWSettings.RMB_enabled = RJWSettings.animal_on_animal_enabled = true;
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver) &&
                    poseRequest == null && driver.Sexprops == null, "walk");
                // BeforeToil 读取的是即将离开的步骤。模拟已到达的走位任务，以及目标原本正在做的工作。
                AccessTools.Field(typeof(JobDriver), "curToilIndex").SetValue(driver, 0);
                var work = target.jobs.curJob = new Job { def = new JobDef(), loadID = ++nextId };
                var working = target.jobs.curDriver = new JobDriver_Goto { pawn = target, job = work };
                poseResult = new SexInteractionResolved { Initiator = actor, Recipient = target,
                    Interaction = new SexInteraction(reverse), Penetrations = new(),
                    InitiatorParts = new() { new VanillaLewdablePart(actor, actor.RaceProps.body.corePart, LewdablePartFamily.Vagina) },
                    RecipientParts = new() { new VanillaLewdablePart(target, target.RaceProps.body.corePart, LewdablePartFamily.Penis) } };
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver), "valid preflight");
                Require(driver.Sexprops == null && target.CurJob == work && target.jobs.curDriver == working,
                    "preflight must not commit");
                var preflight = poseRequest;
                Require(preflight?.dictionaryKey == reverse && preflight.isRape && !preflight.canBeGuilty);
                var valid = poseResult;
                // 安装接收任务后第一次解析失败，第二次故意让兼容补丁返回其他动作，均不得使用预检快照。
                poseResult = null;
                target.jobs.curJob = new Job { targetA = actor, def = new JobDef() };
                target.jobs.curDriver = new JobDriver_SexBaseRecieverLoved { pawn = target, job = target.jobs.curJob };
                Require(!DesireBeastMatingJob.Prepare(driver, mark) && driver.Sexprops == null, "no compatible parts");
                Require(poseRequest != preflight && poseRequest?.dictionaryKey == reverse, "fresh receiver check");
                poseResult = valid;
                poseResult.Interaction = new SexInteraction(normal);
                Require(!DesireBeastMatingJob.Prepare(driver, mark) && driver.Sexprops == null, "wrong result");
                poseResult.Interaction = new SexInteraction(reverse);
                Require(Patch_JobDriver_Sex_ProtectChainOfSexSlave.NextToil_Prefix(driver), "valid selection");
                var props = driver.Sexprops;
                Require(props._resolved == poseResult && props.dictionaryKey == reverse && props.isRevese);
                Require(props != preflight && props.isRape && !props.canBeGuilty && !props.isRapist);
                var recipientProps = props.GetForPartner();
                Require(recipientProps.isReceiver && recipientProps.isRevese && recipientProps.isRape &&
                    !recipientProps.canBeGuilty && recipientProps.dictionaryKey == reverse);
                job.interaction = normal;
                Require(!DesireBeastMatingJob.Prepare(driver, mark) && driver.Sexprops == props);
                job.interaction = null;
                Require(!DesireBeastMatingJob.Prepare(driver, mark), "missing definition");
            }
            finally
            {
                patches.Unpatch(method, hook.method);
                (RJWSettings.RMB_enabled, RJWSettings.animal_on_animal_enabled) = old;
                poseRequest = null;
                poseResult = null;
            }
        });
    }
}
