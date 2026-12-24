using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 壁の貼り紙の整理（2026-12-24）：自動で足した貼り紙が 1 部屋に 16 枚あり、多くは棚の裏、一部は扉の縁や看板にまたがっていた。
    //   物の裏・縁にまたがる物は外し、残りは離れた 3 枚まで。足す物は無い（描く物は減るだけ）
    public static class TidyNotes
    {
        const int Keep = 3; const float Gap = 3.5f; public static int Removed;
        public static void Apply(GameObject g)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_TIDY") == "0") return;
            var root = g.transform; var notes = new List<(Transform t, Bounds b)>(); var others = new List<(Transform t, Bounds b)>(); bool shop = g.name.StartsWith("Shop_");
            foreach (var mr in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled) continue; var t = mr.transform; var b = Kit.LocalBounds(t, root); string n = t.name;
                bool note = n.StartsWith("notice") && t.parent != null && t.parent.name.StartsWith("fill"), print = n.StartsWith("poster") && t.parent != null && (shop && t.parent == root || t.parent.name.StartsWith("d:dust"));
                if (note || print) notes.Add((t, b));
                if (!n.Contains("wall") && !n.Contains("clad") && !n.Contains("band") && !n.Contains("skirt") && !n.Contains("floor") && !n.Contains("ceiling") && !(n.StartsWith("d:") && !n.StartsWith("d:print")) && !n.StartsWith("decal")) others.Add((t, b));
            }
            if (notes.Count == 0) return;
            int behind = 0, edge = 0, many = 0; var kept = new List<Vector3>();
            foreach (var (t, b) in notes)
            {
                bool xThin = b.size.x < b.size.z, note = t.name.StartsWith("notice"); var c = b.center;
                // 部屋の内側へ 0.6 m の箱に、紙の 1/4 以上を隠す物があるか
                var inward = xThin ? new Vector3(-Mathf.Sign(c.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(c.z));
                bool hid = false, cut = false;
                foreach (var (o, q) in others)
                {
                    if (o == t || o == null) continue;
                    float oy = Mathf.Min(b.max.y, q.max.y) - Mathf.Max(b.min.y, q.min.y), oh = xThin ? Mathf.Min(b.max.z, q.max.z) - Mathf.Max(b.min.z, q.min.z) : Mathf.Min(b.max.x, q.max.x) - Mathf.Max(b.min.x, q.min.x);
                    float w = xThin ? b.size.z : b.size.x; if (oy < 0.02f || oh < 0.02f) continue;
                    float near = xThin ? (inward.x > 0f ? q.min.x - c.x : c.x - q.max.x) : (inward.z > 0f ? q.min.z - c.z : c.z - q.max.z), far = xThin ? (inward.x > 0f ? q.max.x - c.x : c.x - q.min.x) : (inward.z > 0f ? q.max.z - c.z : c.z - q.min.z);
                    if (far < -0.03f || near > 0.6f) continue;
                    bool full = oy > b.size.y - 0.01f && oh > w - 0.01f;
                    if (near < 0.05f && far < 0.12f) { if (!full) cut = true; }                       // 同じ面の物（扉の縁・看板・ほかの紙）にまたがる
                    else if (far > 0.12f && near > -0.1f && oy * oh > b.size.y * w * 0.25f) hid = true;   // 前に物がある
                }
                if (cut) edge++; else if (hid && (note || t.parent != root)) behind++;
                else if (note && (kept.Count >= Keep || kept.Any(k => (k - c).magnitude < Gap))) many++;
                else { if (note) kept.Add(c); continue; }
                others.RemoveAll(x => x.t == t); Object.DestroyImmediate(t.gameObject); Removed++;
            }
            Main.Log($"[notes] {g.name}: {notes.Count} notes, removed {behind} behind things, {edge} across an edge, {many} too many");
        }
    }
}
