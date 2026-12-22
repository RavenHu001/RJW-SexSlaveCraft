// AI 辅助生成：仅包装真实婴儿生成请求，不保存孕次或改写原遗传流程。
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>三项胎儿调控的生成消费者；身体预设与人格印记继续使用各自唯一保存源。</summary>
    internal static class SSCFertilityOffspringUtility
    {
        internal enum Generation { Standard, CycleBiotech, CycleMultiple }
        internal enum SpeciesResult { Inactive, Hybrid, Unchanged, Unresolved, Overridden, Applied }

        /// <summary>原版及月经入口共用：读取生成时资格，生成后只授初始印记，不修改身份或绑定。</summary>
        internal static Pawn Generate(PawnGenerationRequest request, Pawn mother, Pawn father,
            Generation generation = Generation.Standard)
        {
            var original = request;
            var context = SSCFertilityPreconceptionUtility.Capture(mother);
            // 查询不创建身体记录，不保留受孕时授权；每次真实生成只读取一次当前可用项。
            bool animalPartner = father?.RaceProps?.Animal == true;
            if (mother?.RaceProps?.Humanlike != true || (father != null && !animalPartner && father.RaceProps?.Humanlike != true) ||
                !request.AllowedDevelopmentalStages.Newborn())
                return PawnGenerator.GeneratePawn(original);
            if (Scribe.mode != LoadSaveMode.Inactive || mother.Dead || mother.Destroyed || mother.Discarded)
                return PawnGenerator.GeneratePawn(original);
            bool eligible = SSCFertilityPreconceptionUtility.TryGetApplicableSettings(mother, out var settings);
            if (!SSCFertilityPreconceptionUtility.IsCurrent(context)) return PawnGenerator.GeneratePawn(original);

            bool multiple = generation == Generation.CycleMultiple;
            // 身体保留玩家的选择，settings 只含生成时仍有资格使用的项。失格时继续观察实际结果，
            // 用于区分未生效与主动选择自然遗传，不能拿保存值重新授权。
            var preset = context.Owner.OffspringSpeciesSource;
            bool inactive = preset != SSCOffspringSpeciesSource.Natural && settings.SpeciesSource == SSCOffspringSpeciesSource.Natural;
            if (!eligible && !inactive) return PawnGenerator.GeneratePawn(original);
            bool nativeMother = generation == Generation.CycleBiotech && animalPartner &&
                eligible && SSCFertilityCycle.SelectedMother(mother, father);
            bool selectSpecies = nativeMother || ((!animalPartner || multiple) &&
                settings.SpeciesSource != SSCOffspringSpeciesSource.Natural);
            // 月经同卵循环会将首只实际性别写回后续请求，必须保留该值。
            bool selectGender = settings.Gender != SSCOffspringGender.Natural &&
                (generation == Generation.Standard || !request.FixedGender.HasValue);
            // KindDef 的 getter 会执行动态选种。仅在需要检查物种时求值，并将结果固定在
            // 当前新生儿的请求副本中。失格回退也复用同一次抽取，不污染下一只或共享 Def。
            if ((selectSpecies || selectGender) && request.PawnKindDefGetter != null)
            {
                var selected = request.KindDef;
                request.PawnKindDefGetter = null;
                request.KindDef = selected;
                original = request;
                if (!SSCFertilityPreconceptionUtility.IsCurrent(context)) return PawnGenerator.GeneratePawn(original);
            }
            ThingDef expectedRace = null;
            // 预设仅向本次实际命中的杂交规则让位。第三物种也可能是月经找不到合适 Kind 的兜底。
            bool hybrid = selectSpecies && multiple && SSCFertilityGenerationScope.IsHybrid(mother, father, request.KindDef);
            if (selectSpecies && !hybrid)
            {
                // 物种指定只调整这只新生儿的 Kind。亲代基因、异种基因型及同卵复制仍由原生成流程处理。
                Pawn source = nativeMother || settings.SpeciesSource == SSCOffspringSpeciesSource.Self ? mother : father;
                if (multiple && source?.RaceProps?.Animal == true && source.kindDef?.race == source.def)
                {
                    expectedRace = source.def;
                    if (request.KindDef?.race != source.def) request.KindDef = source.kindDef;
                }
                else if (TryResolveKind(source, request.KindDef, out PawnKindDef kind))
                {
                    expectedRace = source.def;
                    request.KindDef = kind;
                }
            }
            // 原版优先读取请求的 FixedGender，随后才处理 kind、种族强制性别和无性别。
            // 只覆盖能自由选性别的最终物种；原生限制优先时也不提示“调控失败”。
            bool setGender = selectGender && request.KindDef is { fixedGender: null,
                RaceProps: { hasGenders: true, forceGender: Gender.None } };
            if (setGender)
                request.FixedGender = settings.Gender == SSCOffspringGender.Male ? Gender.Male : Gender.Female;
            if (!SSCFertilityPreconceptionUtility.IsCurrent(context)) return PawnGenerator.GeneratePawn(original);
            Pawn baby = PawnGenerator.GeneratePawn(request);
            if (baby == null || !SSCFertilityPreconceptionUtility.IsCurrent(context)) return baby;
            // 找不到同种 Kind 时保留原请求。已指定 Kind 却生成了其他物种时，单独报告生成结果被覆盖。
            // 验收以婴儿实际的 ThingDef 为准，基因型或混血标志不能说明物种指定是否成功。
            SpeciesResult outcome = (inactive, hybrid, selectSpecies) switch
            {
                (true, _, _) => SpeciesResult.Inactive,
                (_, true, _) => SpeciesResult.Hybrid,
                (_, _, false) => SpeciesResult.Unchanged,
                _ when expectedRace == null => SpeciesResult.Unresolved,
                _ when baby.def != expectedRace => SpeciesResult.Overridden,
                _ => SpeciesResult.Applied
            };
            SSCFertilityGenerationScope.Trace(mother, baby, preset, original, request, outcome);
            if (outcome == SpeciesResult.Inactive && baby.def != (preset == SSCOffspringSpeciesSource.Self ? mother : father)?.def)
                Warn(mother, "SSC_Birth_SpeciesInactive");
            else if (outcome == SpeciesResult.Unresolved) Warn(mother, "SSC_Birth_SpeciesUnavailable");
            else if (outcome == SpeciesResult.Overridden) Warn(mother, "SSC_Birth_SpeciesOverridden");
            if (setGender && baby.RaceProps?.hasGenders != false && baby.gender != request.FixedGender &&
                SSCFertilityPreconceptionUtility.IsCurrent(context))
                Warn(mother, "SSC_Birth_ResultMismatch");
            // 可见消息也会经过外部回调；不能据旧人格的选项继续向婴儿授予印记。
            if (!SSCFertilityPreconceptionUtility.IsCurrent(context)) return baby;
            if (settings.ImprintEnabled && baby.RaceProps?.Humanlike == true &&
                SSCImprintUtility.GetKind(baby) == SSCImprintKind.None && !SSCImprintUtility.TryGrantInitial(baby))
                Warn(mother, "SSC_Birth_ImprintUnavailable");
            return baby;
        }

        /// <summary>
        /// 生成时只对类人授予初始印记。动物要等实际活产后才开始改造，不检查父方物种、
        /// 主人技能或动物归属。孕期禁止编辑不能当作开关失效，仍由原身体设置服务判断。
        /// </summary>
        internal static void ApplyAnimalImprints(SSCFertilityPreconceptionContext context, List<Pawn> offspring)
        {
            var def = DesireBeastDefOf.SSC_Hediff_DesireBeast;
            bool failed = false;
            foreach (Pawn baby in offspring)
            {
                // RJW 的后续处理可能移除个体。已有印记也直接保留，避免 AddHediff 合并
                // 严重度，或因嵌套出生通知重置成长。每只添加都可能触发其他模组的健康回调。
                if (baby.Dead || baby.Destroyed || baby.Discarded || baby.health?.hediffSet == null ||
                    baby.RaceProps is not { Animal: true, IsFlesh: true } ||
                    (def != null && baby.health.hediffSet.HasHediff(def))) continue;
                if (!SSCFertilityPreconceptionUtility.CanImprintAtBirth(context)) break;
                if (def?.hediffClass != typeof(Hediff_DesireBeast)) { failed = true; break; }
                try
                {
                    // 直接添加会走欲兽化自己的 PostAdd、XML 初值和控制资格检查。
                    // 不创建施法任务，不消耗主人冷却，也不替 RJW 修改阵营或驯服状态。
                    baby.health.AddHediff(def);
                    if (!baby.health.hediffSet.HasHediff(def)) failed = true;
                }
                catch (Exception error)
                {
                    // 已完成的分娩不能因为某只幼兽的外部健康回调失败而中断同胎其余个体。
                    failed = true;
                    Log.Error($"[SSC] Failed to apply birth imprint to {baby.ThingID}: {error}");
                }
            }
            if (failed) Warn(context.Pawn, "SSC_Birth_ImprintUnavailable");
        }

        /// <summary>优先保留已知同种类型。仅在亲代类型错配且没有 HAR 子代类型时查库。</summary>
        internal static bool TryResolveKind(Pawn source, PawnKindDef original, out PawnKindDef result)
        {
            result = null;
            if (source?.def?.race?.Humanlike != true) return false;
            // HAR 亲代的 kindDef 可能仍指向 Human。以身体 def 为准，逐个核对候选的 race，
            // 避免将错配的亲代类型直接写回请求。
            if (original?.race == source.def) result = original;
            else
            {
                // HAR为可选依赖，只读取已核对的字段链；不执行种族ResolveReferences或自然杂交选择。
                object alien = ReadField(source.def, "alienRace");
                object general = ReadField(alien, "generalSettings");
                object reproduction = ReadField(general, "reproduction");
                var child = ReadField(reproduction, "childKindDef") as PawnKindDef;
                if (child?.race == source.def) result = child;
                else if (source.kindDef?.race == source.def) result = source.kindDef;
                else if (source.def == ThingDefOf.Human && PawnKindDefOf.Colonist?.race == source.def) result = PawnKindDefOf.Colonist;
                else result = FindOrdinaryKind(source.def);
            }
            return result?.race == source.def;
        }

        /// <summary>同种常规类型的最后回退。优先殖民者类型，同级按定义名排序，避免依赖加载顺序或消耗随机数。</summary>
        private static PawnKindDef FindOrdinaryKind(ThingDef race)
        {
            PawnKindDef best = null;
            int bestRank = int.MaxValue;
            foreach (var kind in DefDatabase<PawnKindDef>.AllDefsListForReading)
            {
                if (kind.race != race || kind is CreepJoinerFormKindDef || kind.isBoss || kind.factionLeader ||
                    kind.trader || kind.hostileToAll || string.IsNullOrEmpty(kind.defName) ||
                    kind.defName.Contains("Nymph", StringComparison.OrdinalIgnoreCase)) continue;
                int rank = kind.defName.EndsWith("Colonist", StringComparison.OrdinalIgnoreCase) ? 0 :
                    kind.defName.Contains("Colonist", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                if (rank > bestRank || (rank == bestRank && string.CompareOrdinal(kind.defName, best.defName) >= 0)) continue;
                best = kind;
                bestRank = rank;
            }
            return best;
        }

        /// <summary>只读取可选HAR字段，普通ThingDef缺字段时返回空，不安装新依赖或改写配置。</summary>
        private static object ReadField(object value, string name)
            => value == null ? null : AccessTools.Field(value.GetType(), name)?.GetValue(value);

        /// <summary>调控失败保留原生成，用可见提示说明；同次分娩同原因不重复刷消息。</summary>
        internal static void Warn(Pawn mother, string reasonKey)
        {
            if (mother == null || !SSCFertilityGenerationScope.ShouldWarn(mother, reasonKey) ||
                !SSCFertilityBirthUtility.ShouldWarn(mother, reasonKey)) return;
            Messages.Message("SSC_Birth_ControlUnapplied".Translate(mother.LabelShort, reasonKey.Translate()),
                mother, MessageTypeDefOf.RejectInput, false);
        }
    }
}
