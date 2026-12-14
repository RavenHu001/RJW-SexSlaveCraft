// AI 辅助生成
using System;
using UnityEngine;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // 每 18 tick 安排一颗，出生时刻各自浮动 ±4 tick，相邻间隔 10～26 tick。
        // 跨四个间隔最多 80 tick，跨七个间隔最少 118 tick。配合 84～116 tick 的寿命，
        // 持续供电并进入稳定状态后同时存在 4～7 颗，启动和断复电期间自然增减。
        private const int BubbleInterval = 18;
        private const int BubbleJitter = 4;
        private const int BubbleMinLife = 84;
        private const int BubbleMaxLife = 116;
        internal const int BubbleCapacity = (BubbleMaxLife + 2 * BubbleJitter + BubbleInterval - 1) / BubbleInterval;

        // 只在切换供电时更新。第 0 位对应 glowChangeTick - 1，第 1 位再往前一刻，
        // 置位表示当时有电。切换之后的区间直接读 glowTarget，无需逐 tick 推进位图。
        // 调整 BubbleMaxLife 时须保证回溯范围仍在 128 位内，否则旧气泡会读到较新的供电记录。
        private UInt128 bubblePowerHistory;

        private void RecordBubblePowerChange(int now, bool powered, bool starting)
        {
            if (starting || !glowTarget.HasValue)
            {
                // 新启动从舱底出泡。读档恢复已运行的舱时按当前供电还原，仍受 startTick 限制。
                bubblePowerHistory = !starting && powered ? UInt128.MaxValue : 0;
                return;
            }

            int elapsed = now - glowChangeTick;
            if (elapsed <= 0) return;
            if (!glowTarget.Value && elapsed >= GlowFadeOutTicks)
            {
                // 已经完全淡出的旧气泡不能在复电时再次出现。
                bubblePowerHistory = 0;
                return;
            }

            // 此时 glowTarget 仍是上一段的状态。旧记录向高位移动，低位补上刚结束的整段。
            // UInt128 的移位量会对 128 取模，长时间稳定供电时直接填满。
            if (elapsed >= 128) bubblePowerHistory = UInt128.MaxValue;
            else
            {
                bubblePowerHistory <<= elapsed;
                if (glowTarget.Value) bubblePowerHistory |= (UInt128.One << elapsed) - 1;
            }
        }

        // 位置为 256×256 舱体画布上的中心点，Y 向下。Alpha 只含单颗气泡的淡入淡出，
        // DrawBubbles 提交时再乘整舱亮度，断电时原有气泡仍能边上浮边消散。
        internal readonly record struct BubbleFrame(float X, float Y, float Diameter, float Alpha);
        private enum BubbleLane { Left, Middle, Right }

        private void DrawBubbles(Material material, Matrix4x4 chamber, int now, float brightness)
        {
            Span<BubbleFrame> frames = stackalloc BubbleFrame[BubbleCapacity];
            int count = SampleBubbles(now, frames);
            for (int i = 0; i < count; i++)
            {
                BubbleFrame bubble = frames[i];
                // 以舱底为零层，人物在第一层、前玻璃在第二层。气泡夹在二者之间，随舱底同坡。
                Matrix4x4 local = Matrix4x4.identity;
                local.m00 = local.m22 = bubble.Diameter / CanvasSize;
                local.m03 = bubble.X / CanvasSize - .5f;
                local.m13 = 1.5f * ChamberLayerStep;
                local.m23 = .5f - bubble.Y / CanvasSize;
                DrawTintedPlane(chamber * local, material, new Color(1f, .88f, .94f, bubble.Alpha * brightness));
            }
        }

        /// <summary>
        /// 根据舱编号、疗程起点和游戏刻重建当前可见的气泡。暂停时取样不变，移回镜头无需补帧。
        /// 调用方与泛光共用入舱者、疗程及亮度判定，亮度归零后不再取样。
        /// </summary>
        /// <param name="now">当前游戏刻。供电记录以最近一次状态切换为基准，不用于回放更早的时刻。</param>
        /// <param name="frames">由调用方提供的临时空间。BubbleCapacity 个位置即可容纳全部候选。</param>
        /// <returns>已写入的气泡数，按出生顺序排列。</returns>
        internal int SampleBubbles(int now, Span<BubbleFrame> frames)
        {
            uint pod = unchecked((uint)thingIDNumber * 0x85ebca6bu);
            // 每座舱的首颗气泡错开出现。给最早的负偏移预留 BubbleJitter，避免出生早于开工。
            int clock = now - startTick - (int)(BubbleRandom(pod, 17) * (BubbleInterval - 2 * BubbleJitter)) - BubbleJitter;
            int latest = (clock + BubbleJitter) / BubbleInterval;
            int count = 0;
            // latest 按最早可能的出生时刻计算。窗口之外更早的气泡即便最晚出生也已消散。
            // 序号从本疗程开始，绝不沿用上一位的气泡。
            int first = Math.Max(0, latest - BubbleCapacity + 1);
            for (int n = first; n <= latest && count < frames.Length; n++)
            {
                uint seed = pod ^ unchecked((uint)n * 0x9e3779b1u);
                int jitter = (int)(BubbleRandom(seed, 0) * (2 * BubbleJitter + 1)) - BubbleJitter;
                int age = clock - n * BubbleInterval - jitter;
                if (age <= 0 || age >= BubbleMaxLife) continue;

                if (!HadPowerAtBirth(now - age)) continue;

                int life = BubbleMinLife + (int)(BubbleRandom(seed, 1) * (BubbleMaxLife - BubbleMinLife + 1));
                if (age >= life) continue;

                // 每三颗在左、中、右各安排一次。随机选起点和方向，避免固定顺序扫过舱体。
                // 六种排列由三个起点和两个方向组成。仅按出生序号分组，停电跳过某颗也不重排。
                uint group = pod ^ unchecked((uint)(n / 3) * 0x9e3779b1u);
                int order = (int)(BubbleRandom(group, 11) * 6);
                int lane = (order + n) % 3;
                if (order >= 3) lane = 2 - lane;
                frames[count++] = BubbleAt(seed, (BubbleLane)lane, age, life);
            }
            return count;
        }

        private bool HadPowerAtBirth(int birth)
        {
            // 读档后首次计时前，调用方已按实时供电决定是否绘制。切换当刻起使用新状态。
            if (!glowTarget.HasValue) return true;
            if (birth >= glowChangeTick) return glowTarget.Value;
            int bit = glowChangeTick - birth - 1;
            return (bubblePowerHistory & (UInt128.One << bit)) != 0;
        }

        private static BubbleFrame BubbleAt(uint seed, BubbleLane lane, int age, int life)
        {
            // 先慢后快地上浮，离开底座后逐渐膨胀。
            float t = (float)age / life;
            float bottom = 186f + 4f * BubbleRandom(seed, 2);
            float top = 80f + 4f * BubbleRandom(seed, 3);
            float acceleration = .04f + .16f * BubbleRandom(seed, 4);
            float y = bottom - (bottom - top) * t * (1f - acceleration * (1f - t));
            var (wallLeft, wallRight) = GlassEdgesAt(y);
            float sway = .65f + 1.35f * BubbleRandom(seed, 6);
            float turns = .48f + .8f * BubbleRandom(seed, 7);
            // 两侧仍沿内壁留出 12～18 像素。中段在玻璃中央三分之一内取起点，
            // 保持各自的横向偏移并轻微摆动，避免单列气泡遮住人物正中。
            float offset = BubbleRandom(seed, 5);
            float drift = sway * MathF.Sin(MathF.Tau * (BubbleRandom(seed, 8) + t * turns));
            float x = lane switch
            {
                BubbleLane.Left => wallLeft + 14f + 2f * offset + drift,
                BubbleLane.Right => wallRight - 14f - 2f * offset - drift,
                _ => (wallLeft + wallRight) * .5f + (offset - .5f) * (wallRight - wallLeft) / 3f + drift
            };
            // 按 256 像素舱体画布计算。初始直径 14～16 像素，上浮过程中再增大 2 像素。
            float diameter = 14f + 2f * BubbleRandom(seed, 9) + 2f * t;
            float alpha = .76f * Mathf.SmoothStep(0f, 1f, age / 10f) * Mathf.SmoothStep(0f, 1f, (life - age) / 18f);
            return new BubbleFrame(x, y, diameter, alpha);
        }

        // 每颗气泡按参数编号独立取值。取高 24 位保证转换后仍小于 1，不推进游戏随机序列。
        private static float BubbleRandom(uint seed, uint channel)
        {
            unchecked
            {
                uint v = seed ^ channel * 0x632be59bu;
                v = (v ^ (v >> 16)) * 0x7feb352du;
                v = (v ^ (v >> 15)) * 0x846ca68bu;
                return ((v ^ (v >> 16)) >> 8) * (1f / 16777216f);
            }
        }
    }
}
