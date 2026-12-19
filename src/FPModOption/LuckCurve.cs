using System;

namespace FPModOption
{
    // エンドレス調節の運 → レアリティの割合（武器＝FPRarity、戦利品＝FPEndless が同じ式を使う）。2026-12-15 ユーザー指定：
    //   運が最大（調節 4 倍）なら、ほぼエピックかレジェンダリー。階が上がるほどレジェンダリーばかり。これを基準に途中の運を決める
    //   運 1 = 本編のまま、運 4 = 下の Target、その間はなめらかにつなぐ。招き猫・花瓶で 4 を超えた分は「もっと深い階」として数える（1 倍につき 1.5 階）
    public static class LuckCurve
    {
        public const float FullLuck = 4f, FloorsPerExtraLuck = 1.5f;
        // 運が最大のときの割合（コモン〜レジェンダリー）：1 階 レジェンダリー 42%・エピック 50%、5 階 74%・22%、10 階 90%・8%
        public static float[] Target(float floor)
        {
            float rest = 0.58f * MathF.Exp(-(Math.Max(1f, floor) - 1f) / 5f);
            return new[] { rest * 0.007f, rest * 0.023f, rest * 0.11f, rest * 0.86f, 1f - rest };
        }
        // share：運 1 のときの割合（合計は何でもよい）。0 のレアリティは、その場所に無い物として 0 のまま（allowed があればそれで決める）
        public static float[] Apply(float[] share, int floor, float luck, Func<int, bool> allowed = null)
        {
            var q = new float[5]; float sum = 0f; for (int t = 0; t < 5; t++) sum += share[t];
            if (sum <= 0f) return q;
            if (luck <= 1.001f) { for (int t = 0; t < 5; t++) q[t] = share[t] / sum; return q; }
            float s = Math.Clamp((luck - 1f) / (FullLuck - 1f), 0f, 1f);
            var g = Target(floor + Math.Max(0f, luck - FullLuck) * FloorsPerExtraLuck); float n = 0f;
            for (int t = 0; t < 5; t++)
            {
                if (allowed != null ? !allowed(t) : share[t] <= 0f) continue;
                q[t] = MathF.Pow(Math.Max(share[t] / sum, 0.002f), 1f - s) * MathF.Pow(g[t], s); n += q[t];
            }
            if (n > 0f) for (int t = 0; t < 5; t++) q[t] /= n;
            return q;
        }
    }
}
