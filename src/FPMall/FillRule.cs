using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 自動で足した什器の見直し（2026-12-24）：客の通る部屋に合わない物、ほかの物に重なる・前をふさぐ物、支えの無い事務用品を外す。並びは起動ごとに少し変わるので、位置ではなく決まりで直す
    public static partial class Kit
    {
        static readonly string[] FillOdd = { "prop BeltBarrier", "prop FileCabinet", "prop Metal_Shelf", "prop LockerRooms", "prop Cupboard" };
        static readonly string[] NeedsFront = { "prop VendingMachine", "model bins", "model ad_board", "prop ATM", "prop Exchanger" };
        static void FillRule(GameObject g)
        {
            var fill = g.transform.Find("fill"); if (fill == null) return; DeskRule(g, fill);
            if (!(g.name == "Start_Lobby" || g.name.StartsWith("Mall_") || g.name.StartsWith("Atrium_"))) return;
            var room = g.transform; var all = new List<(Transform t, Bounds b)>();
            foreach (var t in Placed(g)) { var tag = Settle.TagOf(t); if (tag == "w" || tag == "c") continue; var b = LocalBounds(t, room); if (b.size.y > 0.3f && b.min.y < 1f) all.Add((t, b)); }
            Bounds Front(Transform t, Bounds b)
            {
                var f = room.InverseTransformDirection(t.forward); f = Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector3(Mathf.Sign(f.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(f.z));
                var c = b.center + new Vector3(f.x * (b.extents.x + 0.35f), 0f, f.z * (b.extents.z + 0.35f)); return new Bounds(c, new Vector3(f.x != 0f ? 0.7f : b.size.x * 0.8f, b.size.y, f.z != 0f ? 0.7f : b.size.z * 0.8f));
            }
            bool Need(Transform t) => NeedsFront.Any(n => t.name.StartsWith(n));
            var mine = new List<Transform>(); for (int i = 0; i < fill.childCount; i++) if (fill.GetChild(i).name.StartsWith("prop ")) mine.Add(fill.GetChild(i));
            foreach (var t in mine)
            {
                int k = all.FindIndex(a => a.t == t); if (k < 0) continue; var b = all[k].b; string why = FillOdd.Any(n => t.name.StartsWith(n)) ? "does not suit the room" : null;
                if (why == null) foreach (var (o, ob) in all)
                {
                    if (o == t || o.IsChildOf(t) || t.IsChildOf(o) || ob.size.y < 0.5f) continue;
                    if (HitXZ(b, ob, -0.1f)) why = "overlaps " + o.name;
                    else if (Need(o) && HitXZ(b, Front(o, ob), -0.05f)) why = "in front of " + o.name;
                    else if (Need(t) && HitXZ(ob, Front(t, b), -0.05f)) why = "blocked by " + o.name;
                    if (why != null) break;
                }
                if (why == null) continue;
                Main.Log($"[fillrule] {g.name}: {t.name} at ({b.center.x:0.0},{b.center.z:0.0}) removed, {why}"); all.RemoveAt(k); Object.DestroyImmediate(t.gameObject);
            }
        }
        // 事務用品は机・台の上だけ（ゴミ箱や自販機の上、台が無くなった所には残さない）
        static void DeskRule(GameObject g, Transform fill)
        {
            List<Renderer> rs = null;
            for (int i = fill.childCount - 1; i >= 0; i--)
            {
                var s = fill.GetChild(i); if (s.name != "set:desk_clutter" || s.childCount == 0) continue; var p = s.position;
                rs ??= g.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).ToList(); bool ok = false;
                foreach (var r in rs)
                {
                    if (r == null) continue; var b = r.bounds; if (Mathf.Abs(b.max.y - p.y) > 0.15f || p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z || r.transform.IsChildOf(s)) continue;
                    bool bad = false; for (var q = r.transform; q != null && q != g.transform; q = q.parent) if (q.name.StartsWith("model bins") || q.name.StartsWith("prop Trash") || q.name.Contains("Chair") || q.name.Contains("chair") || q.name.StartsWith("set:")) { bad = true; break; }
                    if (!bad) { ok = true; break; }
                }
                if (ok) continue; var l = g.transform.InverseTransformPoint(p);
                Main.Log($"[fillrule] {g.name}: desk items at ({l.x:0.0},{l.y:0.00},{l.z:0.0}) removed, no desk below"); Object.DestroyImmediate(s.gameObject);
            }
        }
    }
}
