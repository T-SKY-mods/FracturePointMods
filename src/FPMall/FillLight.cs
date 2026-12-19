using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FPMall
{
    // 真っ暗で何も見えない所にだけ、弱い照り返しの光を足す（追加依頼 2-2.4：暗くて見えない部屋を見えるように）。
    //   照明の案が決まった後の部屋で、床から 1.2 m の高さの格子に届く光を計算し、足りない所が多い順に 1 つずつ置く
    public static class FillLight
    {
        public static float Need = 0.42f, Power = 4.2f, Range = 10f; public static int Added;
        static float At(Vector3 q, Vector3 p, Vector3 dir, float range, float intensity, float spot)
        {
            var v = q - p; float d = v.magnitude; if (d >= range) return 0f;
            float win = 1f - Mathf.Pow(d / range, 4f); float e = intensity * win * win / Mathf.Max(1f, d * d);
            if (spot > 0f) { float a = Vector3.Angle(dir, v), o = spot / 2f; e *= Mathf.Clamp01((o - a) / (o * 0.45f)); }
            return e;
        }
        public static void Apply(GameObject g, Kit.Info i)
        {
            if (i == null) return;
            var pts = new List<Vector3>(); for (float x = -i.SX / 2f + 1f; x <= i.SX / 2f - 0.9f; x += 2f) for (float z = -i.SZ / 2f + 1f; z <= i.SZ / 2f - 0.9f; z += 2f) pts.Add(new Vector3(x, 1.2f, z));
            var sum = new float[pts.Count]; int n0 = 0;
            foreach (var l in g.GetComponentsInChildren<Light>(true))
            {
                if (!l.enabled || !l.gameObject.activeSelf) continue; n0++;
                var p = g.transform.InverseTransformPoint(l.transform.position); var d = g.transform.InverseTransformDirection(l.transform.forward); float li = Lib.Orig(l);
                for (int k = 0; k < pts.Count; k++) sum[k] += At(pts[k], p, d, l.range, li, l.type == LightType.Spot ? l.spotAngle : 0f);
            }
            int dark0 = sum.Count(s => s < Need), max = Mathf.Clamp(Mathf.RoundToInt(i.SX * i.SZ / 50f), 2, 10), add = 0; float y = Mathf.Min(i.H - 1.1f, 3.0f);
            var banned = new HashSet<int>();   // すでに灯した器具のそば（同じ器具に 3 つ重なり天井が白く飛んでいた、r37）
            while (add < max && sum.Count(s => s < Need) > pts.Count * 0.08f)
            {
                int best = -1; float bv = 0f;
                for (int c = 0; c < pts.Count; c++)
                {
                    if (banned.Contains(c)) continue;
                    if (Mathf.Abs(pts[c].x) > i.SX / 2f - 1.8f || Mathf.Abs(pts[c].z) > i.SZ / 2f - 1.8f) continue;
                    float v = 0f; var lp = new Vector3(pts[c].x, y, pts[c].z);
                    for (int k = 0; k < pts.Count; k++) if (sum[k] < Need) v += Mathf.Min(Need - sum[k], At(pts[k], lp, Vector3.down, Range, Power, 165f));
                    if (v > bv) { bv = v; best = c; }
                }
                if (best < 0) break;
                var pos = new Vector3(pts[best].x, y, pts[best].z);
                if (Kit.FillTaken(g, pos)) { banned.Add(best); continue; }
                pos = Kit.FillFixture(g, pos, i.H);   // 光には必ず器具（監査 light）：近くの消えた天井灯を弱く生かすか、天井灯・吊り下げ灯を足す
                Lib.Lamp(g, pos, new Color(0.80f, 0.84f, 0.86f), Range / Lib.RangeScale, Power / Lib.LightScale / Lib.LampScale, false, 165f, Vector3.down).name = "FPMall fill light";
                for (int k = 0; k < pts.Count; k++) sum[k] += At(pts[k], pos, Vector3.down, Range, Power, 165f);
                add++; Added++;
            }
            Main.Log($"fill light {g.name}: lights {n0}, dark {dark0}/{pts.Count} -> {sum.Count(s => s < Need)}, added {add}");
        }
    }
}
