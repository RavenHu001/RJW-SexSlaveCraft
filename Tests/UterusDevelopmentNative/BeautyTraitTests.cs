// AI 辅助生成
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;
using Status = SexSlaveCraft.SSCBeautyTraitStatus;

internal static partial class Program
{
    // 仅在原版已经执行增删后插入一次外部变更，不代替正常增删和通知。
    private static Action<Trait> afterBeautyRemoval, afterBeautyGain;
    private static TraitDef brokenBeautyLabel;

    private static void CheckBeautyLabel(Trait __instance)
    {
        if (brokenBeautyLabel != null && __instance.def == brokenBeautyLabel)
            throw new InvalidOperationException("Simulated trait label failure");
    }

    private static void BeautyGainCallback(Trait __0)
    {
        var callback = afterBeautyGain;
        afterBeautyGain = null;
        callback?.Invoke(__0);
    }

    private static void BeautyRemovalCallback(Trait __0)
    {
        var callback = afterBeautyRemoval;
        afterBeautyRemoval = null;
        callback?.Invoke(__0);
    }

    // 复用转化舱的真实项目 XML、殖民地、研究、信件和 Scribe 环境，以及第一批的特质夹具。
    private static void BeautyPodTests(Func<Pawn> member, Func<Building_SSCConversionPod> testPod,
        Action<Pawn> release, Action unlock, SSCConversionProjectDef project, SSCConversionSelection will,
        TraitDef charm, TraitDef plain, TraitDef shared, TraitDef other)
    {
        var key = new SSCBeautyTraitKey(charm.defName, 0);
        var choice = new SSCConversionSelection(project, TargetTrait: key);
        void Add(Pawn p, TraitDef def) => p.story.traits.GainTrait(new Trait(def));
        SSCConversionQuote Quote(Pawn p, params SSCConversionSelection[] choices)
        {
            Require(SSCConversionUtility.TryQuote(p, choices, out var quote, out var reason), reason);
            return quote;
        }

        Check("beauty pod requires research and explicit choice, keeps confirmed objects through mixed requotes", () =>
        {
            var p = member();
            p.guest.will = 4;
            var pod = testPod();
            Require(pod.innerContainer.TryAdd(p));
            Require(ConversionWorker_BeautyTrait.Availability(p, project) == "SSC_Conversion_Research");
            unlock();
            Require(!SSCConversionUtility.TryQuote(p, new[] { new SSCConversionSelection(project) }, out _, out _));
            Require(!SSCConversionUtility.TryQuote(p, new[] { will with { TargetTrait = key } }, out _, out _));
            Add(p, plain);
            var draft = new SSCConversionDraft(pod, p);
            draft.Change(project, 0);
            Require(draft.Count == 0 && draft.OptionsFor(project).Length == 0);
            var shown = Quote(p, choice).Items.Single();
            Require(draft.ChooseTrait(shown) && draft.Matches(pod, p));
            Add(p, other);
            p.story.traits.allTraits.Reverse();
            draft.Change(will.Project, 0);
            Require(draft.Matches(pod, p) && draft.Count == 2 && draft.Quote.PnaCost == 20);
            Require(draft.Quote.Items.Last().TraitChange == shown.TraitChange);
            Add(p, shared);
            draft.Change(will.Project, null);
            Require(draft.Quote == null && !draft.ChooseTrait(shown) && !draft.Matches(pod, p));
            var updated = Quote(p, choice).Items.Single();
            Require(draft.ChooseTrait(updated) && draft.Matches(pod, p));
            p.story.traits.RemoveTrait(updated.TraitChange.Originals.First(), true);
            Add(p, plain);
            Require(!draft.Matches(pod, p));
            draft.Change(will.Project, 0);
            Require(draft.Quote == null);
            draft.Change(project, null);
            Require(draft.ConfirmedTrait == null && draft.Matches(pod, p));
            Require(pod.innerContainer.Remove(p) && pod.innerContainer.TryAdd(p));
            Require(!draft.ChooseTrait(Quote(p, choice).Items.Single()));
        });

        unlock();
        Check("beauty pod retains zero degree and multiple conflicts through blocked release, pays once and reports actual changes", () =>
        {
            var p = member();
            Add(p, shared);
            Add(p, plain);
            var quote = Quote(p, choice);
            Require(quote.PnaCost == 15 && quote.WorkTicks == 6 * GenDate.TicksPerHour &&
                quote.Items.Single().RemovedTraits.Count == 2);
            var plan = new SSCConversionPlan(p, quote);
            Require(plan.Advance(true, true));
            plan.MarkBlocked();
            plan = ReloadConversion(plan, p);
            Add(p, other);
            p.story.traits.allTraits.Reverse();
            plan = ReloadConversion(plan, p);
            Require(plan.Bind(p) && plan.WaitingForSpace && plan.Quote.Items.Single().Selection == choice);
            release(p);
            conversionLetters.Clear();
            plan.Settle(p);
            plan.Settle(p);
            Require(p.story.traits.HasTrait(charm) && p.story.traits.HasTrait(other) &&
                !p.story.traits.HasTrait(shared) && !p.story.traits.HasTrait(plain));
            var body = conversionLetters.Single().body;
            // 夹具的三个 0 级特质显示名相同。信件中必须能区分实际获得和失去的条目。
            Require(body.Contains("+ ") && body.Count(c => c == '−') == 2 &&
                new[] { charm, shared, plain }.All(def => body.Contains(def.defName)), body);
        });

        Check("beauty pod settles and reports the exact key when a label mod fails after gain", () =>
        {
            var p = member();
            var plan = new SSCConversionPlan(p, Quote(p, choice));
            release(p);
            Require(plan.Advance(true, true));
            conversionLetters.Clear();
            afterBeautyGain = _ => brokenBeautyLabel = charm;
            try
            {
                plan.Settle(p);
                plan.Settle(p);
                Require(p.story.traits.HasTrait(charm) && SSCCorruptionGelEffectUtility.Find(p)?.Severity == 1f &&
                    HediffComp_SSCConversionRecovery.Find(p) != null);
                Require(conversionLetters.Single().body.Contains(charm.defName + " (0)"));
            }
            finally { brokenBeautyLabel = null; afterBeautyGain = null; }
        });

        Check("beauty pod rolls back only its suppressed addition and identifies a protected remainder", () =>
        {
            var p = member();
            var plan = new SSCConversionPlan(p, Quote(p, choice));
            release(p);
            Require(plan.Advance(true, true));
            var incoming = new Trait(plain);
            afterBeautyGain = _ => p.story.traits.GainTrait(incoming, true);
            plan.Settle(p);
            Require(p.story.traits.allTraits.Single() == incoming && !incoming.Suppressed);
            p.story.traits.RemoveTrait(incoming, true);
            Require(!p.story.traits.HasTrait(charm), "a rejected trait reactivated");

            // 回调接管了来源时不可绕过基因保护，也不能把受抑制的残留项报告为生效。
            p = member();
            plan = new SSCConversionPlan(p, Quote(p, choice));
            release(p);
            Require(plan.Advance(true, true));
            conversionLetters.Clear();
            var gene = new Gene { pawn = p, def = new GeneDef { defName = "SSC_ExternalSuppressor" } };
            afterBeautyGain = t => t.suppressedByGene = gene;
            plan.Settle(p);
            var retained = p.story.traits.allTraits.Single();
            Require(retained.def == charm && retained.suppressedByGene == gene && retained.Suppressed);
            var body = conversionLetters.Single().body;
            Require(body.Contains("SSC_Beauty_Retained".Translate().ToString()) && !body.Contains("+ "), body);
        });

        Check("beauty pod reports partial replacement once without claiming the rejected trait", () =>
        {
            var p = member();
            Add(p, plain);
            var plan = new SSCConversionPlan(p, Quote(p, choice));
            var incoming = new TraitDef { defName = "SSC_Interruption",
                degreeDatas = new() { new TraitDegreeData { label = "interruption" } },
                conflictingTraits = new() { plain, charm } };
            afterBeautyRemoval = _ => Add(p, incoming);
            try
            {
                release(p);
                Require(plan.Advance(true, true));
                conversionLetters.Clear();
                plan.Settle(p);
                plan.Settle(p);
                var letter = conversionLetters.Single();
                var body = letter.body;
                // 部分写入已经改变角色，不能同时宣称全部失效或把它列为未执行。
                Require(letter.def == LetterDefOf.NeutralEvent &&
                    !body.Contains("SSC_Pod_LetterNoChanges".Translate(p.LabelShort)) &&
                    !body.Contains("SSC_Pod_LetterSkipped".Translate()) &&
                    body.Contains("SSC_Beauty_Partial".Translate().ToString()) && body.Contains("− ") &&
                    !body.Contains("+ ") && p.story.traits.allTraits.Single().def == incoming, body);
            }
            finally { afterBeautyRemoval = null; }
        });

        Check("beauty pod distinguishes a confirmed empty list from missing fields or an unloaded trait", () =>
        {
            foreach (string field in new[] { null, "targetTrait/degree", "removedTraits", "targetTrait/defName" })
            {
                var p = member();
                var plan = ReloadConversion(new SSCConversionPlan(p, Quote(p, choice)), p, doc =>
                {
                    if (field == null) return;
                    var node = doc.SelectSingleNode("//" + field);
                    if (field.EndsWith("defName")) node.InnerText = "RemovedMod";
                    else node.ParentNode.RemoveChild(node);
                });
                Require(plan.Bind(p), field);
                release(p);
                Require(SSCConversionUtility.ApplyProjects(p, plan.Quote) == (field == null), field);
                Require(p.story.traits.HasTrait(charm) == (field == null), field);
            }
        });

        Check("beauty pod refuses changed conflicts, same-key replacements and swapped trackers without blocking other paid rows", () =>
        {
            foreach (string drift in new[] { "added", "removed", "same", "tracker" })
            {
                var p = member();
                Add(p, plain);
                p.guest.will = 5;
                var plan = new SSCConversionPlan(p, Quote(p, choice, will));
                if (drift == "added") Add(p, shared);
                else
                {
                    if (drift == "tracker") p.story = new Pawn_StoryTracker(p);
                    else p.story.traits.RemoveTrait(p.story.traits.GetTrait(plain), true);
                    if (drift != "removed") Add(p, plain);
                }
                if (drift == "same" || drift == "tracker") plan = ReloadConversion(plan, p);
                Require(plan.Bind(p));
                release(p);
                var results = new List<SSCConversionResult>();
                Require(SSCConversionUtility.ApplyProjects(p, plan.Quote, results));
                Require(p.guest.will == 0 && !p.story.traits.HasTrait(charm) &&
                    results.Single(r => r.Measure == SSCConversionMeasure.BeautyTrait).SkipReason != null, drift);
            }
        });
    }

    private static void BeautyTraitTests(Func<Pawn> member, Func<Building_SSCConversionPod> testPod,
        Action<Pawn> release, Action unlock, SSCConversionProjectDef project, SSCConversionSelection will)
    {
        var patch = new Harmony("ssc.tests.conversion.beauty");
        var flesh = AccessTools.Field(typeof(RaceProperties), "fleshType");
        var oldFlesh = flesh.GetValue(human.race);
        var oldBeauty = StatDefOf.PawnBeauty;
        var oldReaction = SSCDefOf.SSC_Hediff_NanoCosmeticReaction;
        var fixtures = new List<TraitDef>();
        try
        {
            flesh.SetValue(human.race, new FleshTypeDef { defName = "Normal", isOrganic = true });
            StatDefOf.PawnBeauty = GelIngestionStat("PawnBeauty", 0);
            SSCDefOf.SSC_Hediff_NanoCosmeticReaction ??= new HediffDef { defName = "SSC_Hediff_NanoCosmeticReaction" };
            patch.Patch(AccessTools.Method(typeof(Pawn), nameof(Pawn.Notify_DisabledWorkTypesChanged)),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            patch.Patch(AccessTools.PropertyGetter(typeof(Trait), nameof(Trait.LabelCap)),
                prefix: new HarmonyMethod(typeof(Program), nameof(CheckBeautyLabel)));
            patch.Patch(AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait)),
                postfix: new HarmonyMethod(typeof(Program), nameof(BeautyRemovalCallback)));
            patch.Patch(AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
                postfix: new HarmonyMethod(typeof(Program), nameof(BeautyGainCallback)));

            TraitDegreeData Degree(int degree, float offset) => new()
            {
                degree = degree, label = "trait " + degree,
                statOffsets = new() { new StatModifier { stat = StatDefOf.PawnBeauty, value = offset } }
            };
            TraitDef Define(string name, params TraitDegreeData[] degrees)
            {
                var def = new TraitDef { defName = "SSC_TestBeauty_" + name, degreeDatas = degrees.ToList() };
                DefDatabase<TraitDef>.Add(def);
                fixtures.Add(def);
                return def;
            }
            Trait Add(Pawn p, TraitDef def, int degree = 0)
            {
                var t = new Trait(def, degree);
                p.story.traits.GainTrait(t);
                return t;
            }
            var face = Define("Face", Degree(-2, -2), Degree(1, 1), Degree(2, 2));
            var charm = Define("Charm", Degree(0, 1));
            var plain = Define("Plain", Degree(0, 0));
            var shared = Define("Shared", Degree(0, 0));
            var other = Define("Other", Degree(0, 0));
            var key = new SSCBeautyTraitKey(charm.defName, 0);
            plain.conflictingTraits = new() { charm };
            shared.exclusionTags = charm.exclusionTags = new() { "SSC_TestMutual" };
            SSCBeautyTraitChange Prepare(Pawn p)
            {
                var status = SSCBeautyTraitUtility.Preview(p, key, out var plan, out _);
                Require(status == Status.Ready, status.ToString());
                return plan;
            }

            BeautyPodTests(member, testPod, release, unlock, project, will, charm, plain, shared, other);

            Check("beauty candidates use real signed and zero degrees, reject missing, malformed and non-beauty entries", () =>
            {
                var bad = Define("Bad", Degree(1, float.NaN), Degree(2, float.PositiveInfinity), Degree(3, 1), Degree(3, 2));
                var candidates = SSCBeautyTraitUtility.Candidates().ToList();
                Require(candidates.Contains(key) && candidates.Contains(new(face.defName, -2)));
                Require(!candidates.Any(c => c.DefName == plain.defName || c.DefName == bad.defName));
                var p = GelConsumer();
                Require(SSCBeautyTraitUtility.Preview(p, new(face.defName, 0), out _, out _) == Status.InvalidTarget);
                Require(SSCBeautyTraitUtility.Preview(p, new("RemovedModTrait", 1), out _, out _) == Status.InvalidTarget);
                p.health.hediffSet.hediffs.Add(new Hediff { pawn = p, def = SSCDefOf.SSC_Hediff_NanoCosmeticReaction });
                Require(SSCBeautyTraitUtility.Preview(p, key, out _, out _) == Status.Recovering);
            });

            Check("beauty replaces a degree directly, keeps compatible traits and follows personality capture", () =>
            {
                var p = GelConsumer();
                Add(p, face, 2);
                var target = new SSCBeautyTraitKey(face.defName, -2);
                Require(SSCBeautyTraitUtility.Preview(p, target, out var change, out _) == Status.Ready);
                Require(change.Removed.Single() == new SSCBeautyTraitKey(face.defName, 2));
                Require(SSCBeautyTraitUtility.Apply(change) == Status.Applied);
                Require(SSCBeautyTraitUtility.Preview(p, target, out _, out _) == Status.AlreadyOwned);
                var second = Prepare(p);
                Require(second.Removed.Count == 0 && SSCBeautyTraitUtility.Apply(second) == Status.Applied);
                var saved = PersonalityTraitUtility.CaptureTraits(p).Select(t => new SSCBeautyTraitKey(t)).ToList();
                Require(saved.Count == 2 && saved.Contains(key) && saved.Contains(target));
                Require(SSCBeautyTraitUtility.Apply(second) == Status.Changed);
            });

            Check("beauty confirms all reverse and tag conflicts but ignores unrelated changes and list order", () =>
            {
                var p = GelConsumer();
                var a = Add(p, shared);
                var b = Add(p, plain);
                var plan = Prepare(p);
                Require(plan.Removed.SequenceEqual(new[] { new SSCBeautyTraitKey(b), new SSCBeautyTraitKey(a) }));
                Require(p.story.traits.allTraits.SequenceEqual(new[] { a, b }));
                p.story.traits.allTraits.Reverse();
                var keep = Add(p, other);
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Applied);
                Require(p.story.traits.allTraits.Count == 2 && p.story.traits.allTraits.Contains(keep) &&
                    p.story.traits.HasTrait(charm));
            });

            Check("beauty refuses gene, suppressed, derived and duplicate conflicts or an actively suppressed target", () =>
            {
                var p = GelConsumer();
                var t = Add(p, plain);
                var source = new Gene { pawn = p, def = new GeneDef { defName = "BeautySource" } };
                t.sourceGene = source;
                Require(SSCBeautyTraitUtility.Preview(p, key, out _, out var blocker) == Status.Protected && blocker == t);
                t.sourceGene = null;
                t.suppressedByTrait = true;
                Require(SSCBeautyTraitUtility.Preview(p, key, out _, out _) == Status.Protected);
                t.suppressedByTrait = false;
                p.story.traits.allTraits.Add(new Trait(plain) { pawn = p });
                Require(SSCBeautyTraitUtility.Preview(p, key, out _, out _) == Status.Duplicate);
                foreach (string name in new[] { "SexSlaveCraft_SexSlave", "SSC_Trait_PE" })
                {
                    p = GelConsumer();
                    var marker = new TraitDef { defName = name, conflictingTraits = new() { charm }, degreeDatas = new() { Degree(0, 0) } };
                    p.story.traits.allTraits.Add(new Trait(marker) { pawn = p });
                    Require(SSCBeautyTraitUtility.Preview(p, key, out _, out _) == Status.Protected);
                }
                p = GelConsumer();
                p.genes = new Pawn_GeneTracker(p);
                source.pawn = p;
                source.def.suppressedTraits = new() { new GeneticTraitData { def = charm, degree = 0 } };
                p.genes.GenesListForReading.Add(source);
                Require(SSCBeautyTraitUtility.Preview(p, key, out _, out _) == Status.Suppressed);
            });

            Check("beauty refuses a stale conflict list and stops on tracker or personality replacement", () =>
            {
                var p = GelConsumer();
                var plan = Prepare(p);
                var t = Add(p, plain);
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed && p.story.traits.allTraits.Single() == t);
                plan = Prepare(p);
                p.story = new Pawn_StoryTracker(p);
                Add(p, plain);
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed);
                plan = Prepare(p);
                afterBeautyRemoval = _ =>
                {
                    Require(SSCPersonalityRuntimeUtility.TryBeginMutation(p, out var mutation));
                    mutation.Dispose();
                };
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed && afterBeautyRemoval == null);
                Require(!p.story.traits.HasTrait(charm) && !p.story.traits.HasTrait(plain));
            });

            Check("beauty callback cannot authorize a replacement instance or reenter, and removed traits recover", () =>
            {
                var p = GelConsumer();
                var first = Add(p, plain);
                var second = Add(p, shared);
                var plan = Prepare(p);
                Trait replacement = null;
                afterBeautyRemoval = _ =>
                {
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Changed);
                    p.story.traits.RemoveTrait(second);
                    replacement = Add(p, shared);
                };
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed);
                Require(replacement != null && p.story.traits.allTraits.Contains(first) &&
                    p.story.traits.allTraits.Contains(replacement) && !p.story.traits.HasTrait(charm));
            });

            Check("beauty preserves the original shared ability and its cooldown", () =>
            {
                var p = GelConsumer();
                p.abilities = new Pawn_AbilityTracker(p);
                // 跳过定义构造时对 Unity 图标与着色器的加载，能力实例、增删和冷却走原版。
                var skill = Bare<AbilityDef>();
                skill.defName = "BeautySharedSkill";
                skill.abilityClass = typeof(Ability);
                skill.comps = new();
                skill.verbProperties = new VerbProperties { verbClass = typeof(Verb_CastAbility) };
                plain.degreeDatas[0].abilities = new() { skill };
                other.degreeDatas[0].abilities = new() { skill };
                try
                {
                    Add(p, plain);
                    Add(p, other);
                    var original = p.abilities.GetAbility(skill);
                    original.StartCooldown(100);
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Applied);
                    Require(p.abilities.GetAbility(skill) == original && original.CooldownTicksRemaining == 100);

                    // 此次没有待移除项。新特质也授予相同能力，撤销它时不应带走原有能力。
                    p = GelConsumer();
                    p.abilities = new Pawn_AbilityTracker(p);
                    Add(p, other);
                    original = p.abilities.GetAbility(skill);
                    original.StartCooldown(80);
                    charm.degreeDatas[0].abilities = new() { skill };
                    afterBeautyGain = _ => Add(p, shared);
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Changed);
                    Require(p.story.traits.HasTrait(shared) && !p.story.traits.HasTrait(charm));
                    Require(p.abilities.GetAbility(skill) == original && original.CooldownTicksRemaining == 80,
                        "rolling back the new trait lost an unrelated ability");

                    // 无任何特质或基因提供此能力。原版按定义去重，撤销新增项仍会删除先前独立获得的实例。
                    p = GelConsumer();
                    p.abilities = new Pawn_AbilityTracker(p);
                    p.abilities.GainAbility(skill);
                    original = p.abilities.GetAbility(skill);
                    original.StartCooldown(70);
                    afterBeautyGain = _ => Add(p, shared);
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Changed);
                    Require(p.abilities.GetAbility(skill) == original && original.CooldownTicksRemaining == 70,
                        "rollback lost a pre-existing independent ability");

                    p.story.traits.RemoveTrait(p.story.traits.GetTrait(shared));
                    afterBeautyGain = t => p.story.traits.RemoveTrait(t, true);
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Changed &&
                        p.abilities.GetAbility(skill) == original, "external rejection lost an independent ability");

                    afterBeautyGain = t =>
                    {
                        p.story.traits.RemoveTrait(t, true);
                        p.abilities = new Pawn_AbilityTracker(p);
                    };
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Changed &&
                        p.abilities.GetAbility(skill) == null, "an old ability leaked into a replacement tracker");

                    // 回调换入的能力载体独立持有同名能力。撤销刚被抑制的新增项时不能将它一起删除。
                    Ability replacement = null;
                    afterBeautyGain = _ =>
                    {
                        p.abilities = new Pawn_AbilityTracker(p);
                        p.abilities.GainAbility(skill);
                        replacement = p.abilities.GetAbility(skill);
                        replacement.StartCooldown(60);
                        p.story.traits.GainTrait(new Trait(shared), true);
                    };
                    var rejected = SSCBeautyTraitUtility.Apply(Prepare(p));
                    Require(rejected == Status.Partial && p.story.traits.allTraits.Single(t => t.def == charm).Suppressed);
                    Require(replacement != null && p.abilities.GetAbility(skill) == replacement &&
                        replacement.CooldownTicksRemaining == 60, "rollback removed the replacement tracker's ability");

                    // 成功移除唯一授予来源时，不得把旧能力补回。
                    charm.degreeDatas[0].abilities = null;
                    p = GelConsumer();
                    p.abilities = new Pawn_AbilityTracker(p);
                    Add(p, plain);
                    Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Applied &&
                        p.abilities.GetAbility(skill) == null);
                }
                finally { plain.degreeDatas[0].abilities = other.degreeDatas[0].abilities = charm.degreeDatas[0].abilities = null; }
            });

            Check("beauty rollback restores an original trait that suppressed another existing trait", () =>
            {
                var p = GelConsumer();
                var dormant = Define("Dormant", Degree(0, 0));
                dormant.conflictingTraits = new() { plain };
                var hidden = Add(p, dormant);
                var original = new Trait(plain);
                p.story.traits.GainTrait(original, true);
                Require(hidden.Suppressed && !original.Suppressed, "expected a suppressed trait before replacement");
                var plan = Prepare(p);
                afterBeautyRemoval = _ => Add(p, shared);
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed, "failed to restore original suppression");
                Require(hidden.Suppressed && p.story.traits.allTraits.Contains(original) &&
                    p.story.traits.HasTrait(shared) && !p.story.traits.HasTrait(charm));
            });

            Check("beauty rechecks the final removal and never rolls back over a new incompatible trait", () =>
            {
                var incoming = Define("Incoming", Degree(0, 0));
                incoming.conflictingTraits = new() { charm };
                var p = GelConsumer();
                var first = Add(p, plain);
                var second = Add(p, shared);
                var plan = Prepare(p);
                // 两次回调后出现未获授权的第三个冲突。两个原条目仍兼容时都应恢复。
                afterBeautyRemoval = _ => afterBeautyRemoval = _ => Add(p, incoming);
                Require(SSCBeautyTraitUtility.Apply(plan) == Status.Changed);
                Require(p.story.traits.HasTrait(incoming) && p.story.traits.allTraits.Contains(first) &&
                    p.story.traits.allTraits.Contains(second) && !p.story.traits.HasTrait(charm));

                // 回调新增的条目也排斥旧特质时，不能为了恢复而删除它或制造互斥共存。
                p = GelConsumer();
                Add(p, plain);
                incoming.conflictingTraits.Add(plain);
                afterBeautyRemoval = _ => Add(p, incoming);
                Require(SSCBeautyTraitUtility.Apply(Prepare(p)) == Status.Partial);
                Require(p.story.traits.allTraits.Single().def == incoming);
            });
        }
        finally
        {
            afterBeautyGain = afterBeautyRemoval = null;
            patch.UnpatchAll(patch.Id);
            var remove = AccessTools.Method(typeof(DefDatabase<TraitDef>), "Remove");
            foreach (var fixture in fixtures) remove.Invoke(null, new object[] { fixture });
            StatDefOf.PawnBeauty = oldBeauty;
            SSCDefOf.SSC_Hediff_NanoCosmeticReaction = oldReaction;
            flesh.SetValue(human.race, oldFlesh);
        }
    }
}
