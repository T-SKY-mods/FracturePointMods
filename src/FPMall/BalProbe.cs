using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppBallistics;
using UnityEngine;

namespace FPMall
{
    // 跳弾・貫通の調べ（FP_MALL_BALPROBE=1 のときだけ。ログだけ）：
    //   ゲームの弾は当たった物の BallisticObject（材質 MatID）で跳弾・貫通・着弾の効果を決める。
    //   本編の部屋で、どの見た目の材質にどの MatID が付いているか、当たり判定のうち何割に付いているかを数える
    public static class BalProbe
    {
        public static bool On => Environment.GetEnvironmentVariable("FP_MALL_BALPROBE") == "1";

        public static void Settings()
        {
            foreach (var s in Resources.FindObjectsOfTypeAll<BallisticsSettings>())
            {
                if (s == null) continue;
                Main.Log($"[balprobe] settings '{s.name}': materials on {s.useBallisticMaterials}, count {s.MaterialData?.Count ?? -1}");
                for (int i = 0; s.MaterialData != null && i < s.MaterialData.Count; i++) { var d = s.MaterialData[i]; Main.Log($"[balprobe]   mat {i} '{d.Name}' loss {d.EnergylossPerUnit:0.###} spread {d.RndSpread:0.###}/{d.RndSpreadRic:0.###} ric@0 {Ev(d.RicochetPropability, 0f)} ric@0.5 {Ev(d.RicochetPropability, 0.5f)} ric@1 {Ev(d.RicochetPropability, 1f)}"); }
            }
        }
        static string Ev(AnimationCurve c, float t) { try { return c == null ? "-" : c.Evaluate(t).ToString("0.00"); } catch { return "?"; } }

        // 本編の部屋（またはモールの部屋）の当たり判定を数える
        public static void Scan(string what, IEnumerable<GameObject> roots)
        {
            int cols = 0, with = 0, onParent = 0; var byMat = new Dictionary<string, int>(); var types = new Dictionary<string, int>(); var missing = new Dictionary<string, int>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger) continue; cols++;
                    var bo = c.GetComponent<BallisticObject>(); bool parent = false;
                    if (bo == null) { bo = c.GetComponentInParent<BallisticObject>(); parent = bo != null; }
                    var r = c.GetComponent<Renderer>() ?? c.GetComponentInParent<Renderer>(); string mat = r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "(none)";
                    if (bo == null) { string k = c.gameObject.name.Split(' ')[0] + " / " + mat; missing[k] = missing.TryGetValue(k, out var n0) ? n0 + 1 : 1; continue; }
                    with++; if (parent) onParent++;
                    string t = bo.GetIl2CppType().Name; types[t] = types.TryGetValue(t, out var n1) ? n1 + 1 : 1;
                    string key = $"id {bo.MatID} static {bo.isStatic} | {mat}"; byMat[key] = byMat.TryGetValue(key, out var n2) ? n2 + 1 : 1;
                }
            }
            Main.Log($"[balprobe] {what}: colliders {cols}, with BallisticObject {with} (on a parent {onParent}), types {string.Join(", ", types.Select(kv => kv.Key + " x" + kv.Value))}");
            foreach (var kv in byMat.OrderByDescending(k => k.Value).Take(60)) Main.Log($"[balprobe] {what} has {kv.Value} | {kv.Key}");
            foreach (var kv in missing.OrderByDescending(k => k.Value).Take(25)) Main.Log($"[balprobe] {what} none {kv.Value} | {kv.Key}");
        }
    }
}
