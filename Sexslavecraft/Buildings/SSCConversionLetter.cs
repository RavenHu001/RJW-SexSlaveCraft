// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 在结算调用栈内生成原版信件。所有数字立即转成文本，历史记录只用角色引用定位，
    /// 不依赖已拆掉的舱、已清空的计划或读信时的健康状态。
    /// </summary>
    internal static class SSCConversionLetter
    {
        private static string DescribeTraits(Pawn pawn, SSCBeautyTraitResult result)
        {
            var labels = result.Lost.Select(k => new SSCBeautyTraitLabel(pawn, k)).ToList();
            if (result.Target is { } target) labels.Insert(0, new SSCBeautyTraitLabel(pawn, target));
            SSCBeautyTraitLabel.Disambiguate(labels);
            var lines = new List<string>();
            foreach (var entry in labels)
            {
                if (entry.Key != result.Target) lines.Add("− " + entry.LabelText);
                else if (result.Suppressed) lines.Add("SSC_Beauty_Retained".Translate() + "   " + entry.LabelText);
                else lines.Add("+ " + entry.LabelText);
            }
            return string.Join("\n", lines);
        }

        internal static void Send(Pawn pawn, IReadOnlyList<SSCConversionResult> results, DestroyMode? interruptedBy,
            int paid, int elapsedTicks, int workTicks)
        {
            // 有结果列表就代表已经完工，哪怕没有任何项目通过复核。中断只认原版拆除和损毁原因。
            // Vanish 也用于普通移除，不能仅凭舱体离开地图判定它被摧毁。
            bool completed = results != null;
            if (!completed && interruptedBy is not (DestroyMode.Deconstruct or DestroyMode.KillFinalize
                or DestroyMode.KillFinalizeLeavingsOnly)) return;
            if (Current.Game == null || Find.LetterStack == null || Scribe.mode != LoadSaveMode.Inactive) return;

            try
            {
                string name = pawn.LabelShort;
                var sections = new List<string>();
                LetterDef def;
                if (completed)
                {
                    var changes = new List<string>();
                    var skipped = new List<string>();
                    string interruptedTrait = null;
                    foreach (var result in results)
                    {
                        var measure = result.Measure;
                        string label = SSCConversionUtility.MeasureLabel(measure);
                        if (result.Target != null) label += " · " + result.Target.Label;
                        if (measure == SSCConversionMeasure.Specialization && result.Specialization != SexSlaveSpecializationType.None)
                            label += " · " + ITab_SexSlaveTraining.GetSpecializationName(result.Specialization);
                        if (result.SkippedTrait is { } key)
                            label += " · " + new SSCBeautyTraitLabel(pawn, key).LabelText;
                        if (result.TraitChange != null)
                        {
                            // 每次最多一项魅力塑造。中断后可能已有实际损失，必须与完全跳过区分。
                            var details = DescribeTraits(pawn, result.TraitChange);
                            if (result.SkipReason == null) changes.Add(label + "   " + details);
                            else
                            {
                                interruptedTrait = label + "   " + result.SkipReason.Translate();
                                if (details.Length != 0) interruptedTrait += "\n" + details;
                            }
                            continue;
                        }
                        if (result.SkipReason != null)
                        {
                            skipped.Add(label + "   " + result.SkipReason.Translate());
                            continue;
                        }
                        if (result.IdeologyChange != null)
                        {
                            changes.Add(label + "   " + result.IdeologyChange);
                            continue;
                        }
                        if (result.Target != null)
                        {
                            string change = result.BodyWorker.DescribeResult(pawn, result.Target);
                            if (change == null) skipped.Add(label + "   " + "SSC_Pod_LetterChanged".Translate());
                            else changes.Add(label + change);
                            continue;
                        }
                        // 特化使用对账时记录的实值，后续回调可能已切换方向或替换组件。
                        // 原四项仍在所有效果落地后读数，保留封顶和同步回调产生的变化。
                        string before = SSCConversionUtility.FormatValue(measure, result.Before);
                        float? value = result.CompletedValue ?? SSCConversionUtility.ReadValue(pawn, measure);
                        string after = SSCConversionUtility.FormatValue(measure, value);
                        changes.Add(label + "   " + before + " → " + after);
                    }
                    // 部分成功仍只发一封，跳过原因附在同一封信里。全部失效时保留工时与费用说明。
                    if (changes.Count > 0)
                    {
                        def = DefDatabase<LetterDef>.GetNamedSilentFail("SSC_ConversionComplete") ?? LetterDefOf.PositiveEvent;
                        sections.Add("SSC_Pod_LetterDone".Translate(name) + "\n\n" + string.Join("\n", changes));
                    }
                    else
                    {
                        def = LetterDefOf.NeutralEvent;
                        sections.Add((interruptedTrait == null ? "SSC_Pod_LetterNoChanges" : "SSC_Pod_LetterDone").Translate(name));
                    }
                    if (interruptedTrait != null) sections.Add(interruptedTrait);
                    if (skipped.Count > 0)
                        sections.Add("SSC_Pod_LetterSkipped".Translate() + "\n" + string.Join("\n", skipped));
                    sections.Add("SSC_Pod_LetterCost".Translate(paid, Hours(elapsedTicks)));
                }
                else
                {
                    def = LetterDefOf.NegativeEvent;
                    string key = interruptedBy == DestroyMode.Deconstruct
                        ? "SSC_Pod_LetterDismantled" : "SSC_Pod_LetterDestroyed";
                    sections.Add(key.Translate(name));
                    // 对有效工时和百分比向下取整，最后一 tick 前不能报告为已经完工。
                    int percent = (int)(100L * elapsedTicks / workTicks);
                    sections.Add("SSC_Pod_LetterProgress".Translate(percent, Hours(elapsedTicks), Hours(workTicks), paid));
                }
                // 两类信件都记录出舱后的身体状态。立即拆毁也会施加催眠，但零工时不会生成后遗症。
                float hypnosis = SSCCorruptionGelEffectUtility.Find(pawn)?.Severity ?? 0f;
                int remaining = HediffComp_SSCConversionRecovery.Find(pawn)?.ticksToDisappear ?? 0;
                sections.Add("SSC_Pod_Hypnosis".Translate() + "   " + hypnosis.ToStringPercent() + "\n" +
                    "SSC_Pod_Effects".Translate() + "   " + Building_SSCConversionPod.RecoveryText(remaining));
                var title = (completed ? "SSC_Pod_LetterComplete" : "SSC_Pod_LetterInterrupted").Translate(name);
                Find.LetterStack.ReceiveLetter(title, string.Join("\n\n", sections), def, pawn);
            }
            catch (Exception ex)
            {
                // 信件属于出舱后的通知。不能为补发信件重试扣费、项目或健康效果。
                Log.Warning($"[SSC] Could not send conversion pod letter for pawn {pawn.thingIDNumber}: {ex}");
            }
        }

        private static string Hours(int ticks)
        {
            long hundredths = 100L * ticks / GenDate.TicksPerHour;
            // 不足百分之一小时也可能产生后遗症，需和零工时区分开。小数分隔符沿用当前区域设置。
            string value = ticks > 0 && hundredths == 0 ? "<" + 0.01d.ToString("0.00") : (hundredths / 100d).ToString("0.##");
            return "SSC_Pod_Hours".Translate(value);
        }
    }
}
