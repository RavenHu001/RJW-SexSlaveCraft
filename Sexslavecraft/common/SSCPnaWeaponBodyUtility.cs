// AI 辅助生成：两类武器共用当前身体判定，涂覆命中另保留受伤前的局部快照。
using System.Collections.Generic;
using Verse;

namespace SexSlaveCraft
{
    internal static class SSCPnaWeaponBodyUtility
    {
        internal static bool HasPart(Pawn pawn, BodyPartRecord part, bool freshLoss = false)
        {
            if (part?.def == null || pawn.RaceProps?.body?.AllParts.Contains(part) != true) return false;
            // 原版 PartIsMissing 只查直接记录。新鲜断肢允许本部位刚刚缺失，父级仍须存在。
            for (var current = freshLoss ? part.parent : part; current != null; current = current.parent)
                if (pawn.health.hediffSet.PartIsMissing(current)) return false;
            return true;
        }

        internal static bool IsOrganic(Pawn pawn, BodyPartRecord part, bool freshLoss = false)
        {
            if (!HasPart(pawn, part, freshLoss) || part.def.IsSolid(part, pawn.health.hediffSet.hediffs)) return false;
            for (var current = part; current != null; current = current.parent)
            {
                var added = pawn.health.hediffSet.GetDirectlyAddedPartFor(current);
                if (added != null && !added.def.organicAddedBodypart) return false;
            }
            return true;
        }
    }

    /// <summary>每次涂覆命中独立取样，打在护甲上时不遍历全身部位。</summary>
    internal struct SSCPnaCoatedHit
    {
        private readonly BodyDef body;
        private readonly HediffSet set;
        private readonly List<Hediff> previous;
        private readonly HashSet<BodyPartRecord> excluded;
        private Hediff candidate;
        private BodyPartRecord candidatePart;

        internal SSCPnaCoatedHit(Pawn pawn)
        {
            body = pawn.RaceProps.body;
            set = pawn.health.hediffSet;
            previous = new List<Hediff>(set.hediffs.Count);
            excluded = null;
            candidate = null;
            candidatePart = null;
            // 只扫描一次。保存原实例供旧伤排除和原版 IsSolid 查询，提前锁定被摧毁后会消失的部位限制。
            foreach (var record in set.hediffs)
            {
                previous.Add(record);
                if (record is Hediff_MissingPart || (record is Hediff_AddedPart && !record.def.organicAddedBodypart))
                    (excluded ??= new HashSet<BodyPartRecord>()).Add(record.Part);
            }
        }

        // 只复用同一新伤口的命中前判定。当前健康列表、伤势和部位资格在回调后仍逐次验证。
        internal bool WasEligible(Pawn pawn, Hediff record)
        {
            if (pawn.health.hediffSet != set || pawn.RaceProps.body != body) return false;
            var part = record.Part;
            // 传播伤害可能产生多个结果。缓存只对同一个伤口和部位生效，切换候选时重新核对。
            // 命中前有资格不保证现在仍可投送，调用方还会检查伤口归属、严重度及当前部位。
            if (candidate == record && candidatePart == part) return true;
            if (part?.def == null || body?.AllParts.Contains(part) != true || previous.Contains(record)) return false;
            if (excluded != null)
                for (var current = part; current != null; current = current.parent)
                    if (excluded.Contains(current)) return false;
            if (part.def.IsSolid(part, previous)) return false;
            candidate = record;
            candidatePart = part;
            return true;
        }
    }
}
