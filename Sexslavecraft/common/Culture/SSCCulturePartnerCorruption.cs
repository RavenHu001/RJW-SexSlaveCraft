// 捕获传道资格，由共用账本处理受益人每场的累计与写入。
using System;
using System.Collections.Generic;
using RimWorld;
using rjw;
using Verse;

namespace SexSlaveCraft
{
    internal static class SSCCulturePartnerCorruption
    {
        private static readonly string[] PreceptNames = {
            "SSC_Precept_PartnerCorruption_Off", "SSC_Precept_PartnerCorruption_MaleOnly",
            "SSC_Precept_PartnerCorruption_FemaleOnly", "SSC_Precept_PartnerCorruption_Unrestricted"
        };

        // 保持原人、原 Job 与原资格。调用原方法期间换来的参与者不能取得这一次旧事件的结算。
        internal sealed class Observation
        {
            internal SSCPartnerCorruptionScene Scene;
            internal Need_Corruption Need;
            internal Gender Gender;
            internal readonly List<Source> Sources = new List<Source>(1);
        }

        internal readonly record struct Source(SSCPartnerCorruptionScene.Member Member, Hediff SlaveRecord,
            Ideo Ideo, PreceptDef Precept, object Personality);

        /// <summary>只认施加者自己的现行戒律；缺失、关闭或同组冲突都不启用。</summary>
        private static PreceptDef MatchingPrecept(Ideo ideo, Gender gender)
        {
            if (ideo == null) return null;
            PreceptDef match = null;
            for (int i = 0; i < PreceptNames.Length; i++)
            {
                var def = DefDatabase<PreceptDef>.GetNamedSilentFail(PreceptNames[i]);
                if (def == null || !ideo.HasPrecept(def)) continue;
                // 关闭优先；限定档只用 Pawn.gender，性别不限包含 None。
                if (match != null || i == 0 || (i == 1 && gender != Gender.Male) || (i == 2 && gender != Gender.Female))
                    return null;
                match = def;
            }
            return match;
        }

        /// <summary>在可能触发的 Orgasm 调用前固定场次和合格施加者。嵌套事件各自捕获。</summary>
        internal static Observation Capture(JobDriver_Sex driver, Need_Corruption need, SSCCorruptionGainLedger ledger)
        {
            Pawn target = driver.pawn;
            var profile = SSCCorruptionGainDefOf.SSC_CorruptionGain_Partner;
            if (need == null || !SSCCorruptionGainUtility.HasRoom(ledger, profile, profile?.TermsAt(0) ?? default) ||
                !ModsConfig.IdeologyActive || SSCCultureStateUtility.IsMaster(target)) return null;
            if (!SSCPartnerCorruptionScene.TryCapture(driver, out var scene, out var people)) return null;

            var gender = target.gender;
            Observation observation = null;
            // 普通 RJW 的接收者不在自己的伴侣表中；UAP 的完整名单已经包含接收者。
            var receiver = scene.RjwReceiver;
            if (receiver != null) CaptureSource(receiver, people);
            foreach (Pawn other in people) CaptureSource(other, people);
            return observation;

            void CaptureSource(Pawn other, List<Pawn> participants)
            {
                // 按共用戒律口径捕获施加者当前的性奴记录，供原调用完成后复核。
                if (other == target || other?.Ideo == null || !scene.TryGetMember(other, participants, out var member)) return;
                var slaveRecord = SSCCultureStateUtility.GetSexSlaveRecord(other);
                if (slaveRecord == null || SSCPersonalityRuntimeUtility.IsMutating(other)) return;
                var ideo = other.Ideo;
                var precept = MatchingPrecept(ideo, gender);
                if (precept == null) return;
                // 只在第一名施加者满足条件时分配记录，并保留所有合格施加者供原调用完成后复核。
                observation ??= new Observation { Scene = scene, Need = need, Gender = gender };
                observation.Sources.Add(new Source(member, slaveRecord, ideo, precept, SSCPersonalityRuntimeUtility.Capture(other)));
            }
        }

        /// <summary>确认受益者本人的高潮后，只要一名原施加者通过复查即可提交已观察到的次数。</summary>
        internal static void Record(Pawn target, Observation observation, SSCCorruptionGainLedger ledger, long count)
        {
            if (observation == null || !ModsConfig.IdeologyActive || target.gender != observation.Gender ||
                SSCCultureStateUtility.IsMaster(target) || !ReferenceEquals(target.needs?.TryGetNeed<Need_Corruption>(), observation.Need) ||
                !observation.Scene.TryGetParticipants(out var people)) return;

            var profile = SSCCorruptionGainDefOf.SSC_CorruptionGain_Partner;
            foreach (var source in observation.Sources)
            {
                // 仍须是同场、同一个已捕获的参与任务和施加资格；第一名离开不影响另一名原本有效的人。
                Pawn other = source.Member.Pawn;
                if (!source.Member.Current || !observation.Scene.TryGetMember(other, people, out var member) ||
                    member.Driver != source.Member.Driver || other.Ideo != source.Ideo ||
                    !ReferenceEquals(SSCCultureStateUtility.GetSexSlaveRecord(other), source.SlaveRecord) ||
                    !SSCPersonalityRuntimeUtility.IsCurrent(other, source.Personality) || SSCPersonalityRuntimeUtility.IsMutating(other) ||
                    MatchingPrecept(source.Ideo, observation.Gender) != source.Precept) continue;

                // 按本人的真实高潮次数入账，施加者人数不参与计算。
                SSCCorruptionGainUtility.Record(ledger, profile, profile?.TermsAt(0) ?? default, count);
                return;
            }
        }
    }
}
