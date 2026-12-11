namespace SexSlaveCraft
{
    public interface ICorruptionModifierSource
    {
        /// <summary>仅供旧版结算。1.7 的健康状态通过阶段属性修正 SSC_CorruptionDecayFactor。</summary>
        float GetDecayMultiplier();

        /// <summary>1.7 仍由恶堕需求结合历史最高值和当前阶段判断该下限是否有效。</summary>
        float GetMinCorruption();
    }
}
