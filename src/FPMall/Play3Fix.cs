using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play3 5（play2 8 の続き）：壁と壁の間の細い隙間（幅 4〜40 cm、奥まで続く）が「謎の隙間」に見えた。招き猫まで湧いていた。
    //   階を縦横の線で切り、構造物（壁・柱。家具は除く）の当たりの外にある区間のうち細いものを、壁の材質の箱で埋める
    public static class Play3Fix
    {
        public static int Filled, Covered;
        // play3 4：つながったはずの口の向こうが何も無い（隣の部屋の壁が無い）→ 階の外が見えた。口を壁でふさぐ
        public static System.Collections.IEnumerator Openings(List<Transform> rooms)
        {
            foreach (var r in rooms)
                foreach (var sc in r.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true))
                {
                    var c = sc.transform; if (c.name.Contains("elevator")) continue;
                    var plug = c.Find("plug"); if (plug != null && plug.gameObject.activeInHierarchy) continue;
                    yield return null; var fwd = c.forward; var right = c.right; int miss = 0, all = 0;
                    // 口の向こう 1 m に床があれば部屋がある（広い吹き抜けの向こうまで線が届かないだけ）→ ふさがない
                    bool floorBeyond = false; foreach (float dx in new[] { -1f, 0f, 1f }) if (Physics.Raycast(c.position + fwd * 1.0f + right * dx + Vector3.up * 1.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore)) floorBeyond = true;
                    if (floorBeyond) continue;
                    foreach (float x in new[] { -1.1f, 0f, 1.1f }) foreach (float y in new[] { 0.8f, 1.8f, 2.8f })
                        {
                            var o = c.position + Vector3.up * y + right * x - fwd * 0.3f; all++;
                            bool hit = false; foreach (var h in Physics.RaycastAll(o, fwd, 150f, ~0, QueryTriggerInteraction.Ignore)) { if (h.collider.GetComponentInParent<CharacterController>() != null) continue; hit = true; break; }
                            if (!hit) miss++;
                        }
                    if (miss < 5) continue;
                    var cov = GameObject.CreatePrimitive(PrimitiveType.Cube); cov.name = "play3 void cover"; cov.transform.SetParent(c, false);
                    cov.transform.position = c.position + Vector3.up * (Kit.DoorH / 2f + 0.02f) + fwd * 0.12f; cov.transform.rotation = Quaternion.LookRotation(fwd);
                    var ps = c.lossyScale; cov.transform.localScale = new Vector3((Kit.DoorW + 0.3f) / Mathf.Max(1e-4f, ps.x), (Kit.DoorH + 0.1f) / Mathf.Max(1e-4f, ps.y), 0.2f / Mathf.Max(1e-4f, ps.z));
                    var wr = r.GetComponentsInChildren<MeshRenderer>(false).FirstOrDefault(m => m.name.StartsWith("wall")); if (wr != null) cov.GetComponent<MeshRenderer>().sharedMaterial = wr.sharedMaterial;
                    Covered++; Main.Log($"[play3] void cover {r.name}: opening at {r.InverseTransformPoint(c.position)} faced nothing ({miss}/{all} rays)");
                }
        }
        static bool Furniture(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                var n = p.name;
                if (n.StartsWith("prop ") || n.StartsWith("model ") || n.StartsWith("cc0 ") || n.StartsWith("FPMall search") || n.StartsWith("FPMall loot") || n.StartsWith("set:") || n.StartsWith("cover ") || n.StartsWith(LootLayout.SearchName) || n.StartsWith(LootLayout.LootName)) return true;
                if (n.StartsWith("Mall_") || n.StartsWith("Shop_") || n.StartsWith("Back_") || n.StartsWith("Works_") || n.StartsWith("Start_") || n.StartsWith("Atrium_") || n.StartsWith("Border_")) return false;
            }
            return false;
        }
        static bool Usable(RaycastHit h) => h.collider != null && !h.collider.isTrigger && h.collider.GetComponentInParent<CharacterController>() == null && !Furniture(h.transform);
        // 隙間の両側は、モールの部屋の壁・柱など（本編の部屋の家具や人の当たりは除く）
        static readonly string[] StructWords = { "wall", "bay", "column", "passage", "clad", "shell", "pillar", "partition", "backing", "fascia", "bulkhead", "plinth" };
        static readonly string[] NotWords = { "ramp", "esc", "stair", "slit fill", "glass", "rail" };
        static List<Transform> _mall = new();
        // play4 2：部屋どうしで同じ向きの面が同じ平面に重なる（ちらつく）所を数える。見つけたら片方を 3 mm 奥へ
        public static int Coplanar;
        public static System.Collections.IEnumerator CrossRoomFaces(List<Transform> rooms)
        { int nF = 0;
            var items = new List<(Transform room, MeshRenderer r, Bounds b)>();
            foreach (var room in rooms)
                foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (++nF % 150 == 0) yield return null; if (!r.enabled) continue; var n = r.name.ToLowerInvariant(); if (n.StartsWith("d:") || n.Contains("decal") || n.Contains("glow")) continue;
                    var b = r.bounds; if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) < 0.8f) continue; items.Add((room, r, b));
                }
            int found = 0, logged = 0;
            // 部屋ごとのまとまりの外形で先に除く（全部の組を見ると 0.7 秒）
            var blk = new List<(int from, int to, Bounds b)>(); for (int i = 0; i < items.Count;) { int e = i; var u = items[i].b; while (e < items.Count && items[e].room == items[i].room) { u.Encapsulate(items[e].b); e++; } blk.Add((i, e, u)); i = e; }
            for (int i = 0, bi = 0; i < items.Count; i++) { if (i % 40 == 0) yield return null; while (i >= blk[bi].to) bi++; var near = items[i].b; near.Expand(0.02f); for (int bj = bi + 1; bj < blk.Count; bj++) if (near.Intersects(blk[bj].b)) for (int j = blk[bj].from; j < blk[bj].to; j++)
                {
                    var A = items[i]; var B = items[j]; if (A.room == B.room) continue;
                    var a = A.b; var b = B.b; var ex = a; ex.Expand(0.01f); if (!ex.Intersects(b)) continue;
                    for (int ax = 0; ax < 3; ax++)
                    {
                        int u = (ax + 1) % 3, v = (ax + 2) % 3;
                        float ou = Mathf.Min(a.max[u], b.max[u]) - Mathf.Max(a.min[u], b.min[u]), ov = Mathf.Min(a.max[v], b.max[v]) - Mathf.Max(a.min[v], b.min[v]);
                        if (ou < 0.2f || ov < 0.2f) continue;
                        bool lo = Mathf.Abs(a.min[ax] - b.min[ax]) < 0.003f, hi = Mathf.Abs(a.max[ax] - b.max[ax]) < 0.003f;
                        if (!lo && !hi) continue;
                        found++;
                        if (logged++ < 30) Main.Log($"[play4] coplanar {A.room.name}/{A.r.name} x {B.room.name}/{B.r.name}: axis {"xyz"[ax]} {(lo ? "min" : "max")} overlap {ou:0.0}x{ov:0.0} m at {a.center}");
                        // 小さい方を 3 mm 自分の中心の側へ縮める
                        var sm = A.b.size.sqrMagnitude < B.b.size.sqrMagnitude ? A.r.transform : B.r.transform;
                        var ls = sm.localScale; var ws = sm.lossyScale; float k = 0.006f / Mathf.Max(1e-4f, (sm == A.r.transform ? a : b).size[ax]);
                        var wd = Vector3.zero; wd[ax] = 1f; var ld = sm.InverseTransformDirection(wd); int la = Mathf.Abs(ld.x) > 0.7f ? 0 : Mathf.Abs(ld.y) > 0.7f ? 1 : 2;
                        ls[la] *= 1f - k; sm.localScale = ls;
                        break;
                    }
                } }
            Coplanar += found; Main.Log($"[play4] cross-room coplanar faces: {found} (shrunk)");
        }
        static bool Struct(Collider c)
        {
            if (c == null) return false; var n = c.name.ToLowerInvariant();
            if (NotWords.Any(w => n.Contains(w)) || !StructWords.Any(w => n.Contains(w))) return false;
            return _mall.Any(r => c.transform.IsChildOf(r));
        }

        static readonly Dictionary<string, (int n, Vector3 at)> _skip = new(); public static int WallSlitsLeft;
        public static System.Collections.IEnumerator Slits(List<Transform> rooms)
        {
            _skip.Clear();
            try { yield return SlitsCore(rooms); } finally {
                // 試験用：壁どうし（ガラス・陳列の裏板・物を除く）の間に長く残った細い隙間（10 列＝2 m 以上）
                WallSlitsLeft = _skip.Count(k => k.Value.n >= 10 && k.Key.Split('|').Take(2).All(x => x.Contains("wall") || x.Contains("front base")) && !k.Key.Contains("glass") && !k.Key.Contains("backing") && !k.Key.EndsWith("w1cm") && !k.Key.EndsWith("w0cm")); foreach (var kv in _skip.Where(k => k.Value.n >= 3).OrderByDescending(k => k.Value.n).Take(40)) Main.Log($"[play5] slit not filled: {kv.Key} x{kv.Value.n} at {kv.Value.at}"); }
        }
        static System.Collections.IEnumerator SlitsCore(List<Transform> rooms)
        {
            if (rooms.Count == 0) yield break; _mall = rooms;
            var all = new Bounds(rooms[0].position, Vector3.zero);
            foreach (var r in rooms) { yield return null; foreach (var c in r.GetComponentsInChildren<Collider>(false)) if (!c.isTrigger) all.Encapsulate(c.bounds); }
            float baseY = rooms.Min(r => r.position.y);
            var cells = new List<(int axis, float row, float a, float b, Collider ca, Collider cb, float floorY)>();
            foreach (float hy in new[] { 1.0f, 0.35f })
                for (int axis = 0; axis < 2; axis++)
                {
                    float r0 = axis == 0 ? all.min.z : all.min.x, r1 = axis == 0 ? all.max.z : all.max.x;
                    float l0 = (axis == 0 ? all.min.x : all.min.z) - 1f, l1 = (axis == 0 ? all.max.x : all.max.z) + 1f;
                    var dir = axis == 0 ? Vector3.right : Vector3.forward;
                    for (float row = r0 + 0.1f; row < r1; row += 0.2f)
                    {
                        Vector3 P(float l) => axis == 0 ? new Vector3(l, baseY + hy, row) : new Vector3(row, baseY + hy, l);
                        yield return null; float len = l1 - l0;
                        var ev = new List<(float t, int d, Collider c)>();
                        foreach (var h in Physics.RaycastAll(P(l0), dir, len, ~0, QueryTriggerInteraction.Ignore)) if (Usable(h)) ev.Add((h.distance, +1, h.collider));
                        foreach (var h in Physics.RaycastAll(P(l1), -dir, len, ~0, QueryTriggerInteraction.Ignore)) if (Usable(h)) ev.Add((len - h.distance, -1, h.collider));
                        ev.Sort((x, y) => x.t != y.t ? x.t.CompareTo(y.t) : y.d.CompareTo(x.d));
                        int depth = 0; float exitT = float.NaN; Collider exitC = null;
                        foreach (var e in ev)
                        {
                            if (e.d > 0)
                            {
                                if (depth == 0 && !float.IsNaN(exitT))
                                {
                                    float w = e.t - exitT;
                                    if (w > 0.005f && w < 0.60f && !(w > 0.04f && w < 0.40f && Struct(exitC) && Struct(e.c)) && exitC != null && e.c != null && _mall.Any(r => exitC.transform.IsChildOf(r)))
                                    {   // play5 1：埋めなかった細い隙間を記録（どの物の間か・幅）
                                        var key = $"{exitC.name} | {e.c.name} | w{Mathf.Round(w * 100f)}cm";
                                        if (!_skip.TryGetValue(key, out var sk)) _skip[key] = (1, P(l0 + (exitT + e.t) / 2f)); else _skip[key] = (sk.n + 1, sk.at);
                                    }
                                    if (w > 0.04f && w < 0.40f && Struct(exitC) && Struct(e.c))
                                    {
                                        var mid = P(l0 + (exitT + e.t) / 2f);
                                        if (Physics.Raycast(mid, Vector3.down, out var fh, 1.6f, ~0, QueryTriggerInteraction.Ignore) && !Furniture(fh.transform))
                                            cells.Add((axis, row, l0 + exitT, l0 + e.t, exitC, e.c, fh.point.y));
                                    }
                                }
                                depth++;
                            }
                            else { depth = Math.Max(0, depth - 1); if (depth == 0) { exitT = e.t; exitC = e.c; } }
                        }
                    }
                }
            // 同じ隙間の続き（隣の列で位置がほぼ同じ）をまとめる
            var used = new bool[cells.Count]; int groups = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                if (used[i]) continue; used[i] = true; yield return null;
                var g = new List<int> { i }; bool grew = true;
                while (grew)
                {
                    grew = false;
                    for (int j = 0; j < cells.Count; j++)
                    {
                        if (used[j] || cells[j].axis != cells[i].axis) continue;
                        if (g.Any(k => Mathf.Abs(cells[k].row - cells[j].row) < 0.25f && Mathf.Abs(cells[k].a - cells[j].a) < 0.06f && Mathf.Abs(cells[k].b - cells[j].b) < 0.06f)) { used[j] = true; g.Add(j); grew = true; }
                    }
                }
                // 1 列だけの細い区間は、扉の枠・柱の角の当たりの形によるものが多い → 2 列（40 cm）以上続く物だけ
                var rowsIn = g.Select(k => cells[k].row).Distinct().Count(); if (rowsIn < 2) continue;
                var c0 = cells[g[0]]; int ax = c0.axis;
                float a = g.Min(k => cells[k].a), b = g.Max(k => cells[k].b), rmin = g.Min(k => cells[k].row) - 0.1f, rmax = g.Max(k => cells[k].row) + 0.1f, fy = g.Min(k => cells[k].floorY);
                float top = Mathf.Min(c0.ca.bounds.max.y, c0.cb.bounds.max.y); top = Mathf.Min(top, fy + 3.2f); if (top - fy < 0.5f) continue;
                var room = rooms.OrderBy(r => (r.position - new Vector3(ax == 0 ? (a + b) / 2f : (rmin + rmax) / 2f, fy, ax == 0 ? (rmin + rmax) / 2f : (a + b) / 2f)).sqrMagnitude).First();
                var fill = GameObject.CreatePrimitive(PrimitiveType.Cube); fill.name = "play3 slit fill";
                fill.transform.SetParent(room, true);
                var ctr = ax == 0 ? new Vector3((a + b) / 2f, (fy + top) / 2f, (rmin + rmax) / 2f) : new Vector3((rmin + rmax) / 2f, (fy + top) / 2f, (a + b) / 2f);
                fill.transform.position = ctr; fill.transform.rotation = Quaternion.identity;
                var sz = ax == 0 ? new Vector3(b - a + 0.02f, top - fy, rmax - rmin) : new Vector3(rmax - rmin, top - fy, b - a + 0.02f);
                fill.transform.localScale = new Vector3(sz.x / Mathf.Max(1e-4f, Mathf.Abs(fill.transform.lossyScale.x / fill.transform.localScale.x)), sz.y / Mathf.Max(1e-4f, Mathf.Abs(fill.transform.lossyScale.y / fill.transform.localScale.y)), sz.z / Mathf.Max(1e-4f, Mathf.Abs(fill.transform.lossyScale.z / fill.transform.localScale.z)));
                var mr = fill.GetComponent<MeshRenderer>(); var src = c0.ca.GetComponent<Renderer>() ?? c0.ca.GetComponentInParent<Renderer>() ?? c0.cb.GetComponent<Renderer>();
                if (src != null && src.sharedMaterial != null) mr.sharedMaterial = src.sharedMaterial;
                Filled++; groups++;
                Main.Log($"[play3] slit fill {room.name}: between {c0.ca.name} and {c0.cb.name}, width {(b - a) * 100f:0} cm, length {(rmax - rmin):0.0} m, height {top - fy:0.0} m at {room.InverseTransformPoint(ctr)}");
            }
            Main.Log($"[play3] slits: {cells.Count} narrow cells, {groups} filled");
        }
    }
}
namespace FPMall
{
    // play3 4：階の外（何も無い所）が見えた。検査（FP_MALL_LIVECHECK）：部屋の中の目の高さから全方向へ線を飛ばし、何にも当たらない向きを数える。
    //   見た目だけで当たりの無い物（天井板など）にも、検査の間だけ当たりを付ける
    public static class LeakCheck
    {
        public static void Run(List<Transform> rooms)
        {
            var temp = new List<Collider>();
            foreach (var r in rooms)
                foreach (var mr in r.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (mr.GetComponent<Collider>() != null) continue; var mf = mr.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    try { if (!mf.sharedMesh.isReadable) { var bc = mr.gameObject.AddComponent<BoxCollider>(); temp.Add(bc); continue; } var mc = mr.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc); } catch { }
                }
            Physics.SyncTransforms();
            var dirs = new List<Vector3>();
            for (int e = -2; e <= 6; e++) for (int a = 0; a < 16; a++) { float el = e * 12f * Mathf.Deg2Rad, az = a * 22.5f * Mathf.Deg2Rad; dirs.Add(new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az))); }
            dirs.Add(Vector3.up);
            int pts = 0, leaks = 0;
            foreach (var r in rooms)
            {
                var b = new Bounds(r.position, Vector3.zero); foreach (var c in r.GetComponentsInChildren<Collider>(false)) if (!c.isTrigger) b.Encapsulate(c.bounds);
                var found = new List<string>(); var holes = new Dictionary<string, int>();
                for (float x = b.min.x + 1f; x < b.max.x; x += 2.5f) for (float z = b.min.z + 1f; z < b.max.z; z += 2.5f)
                    {
                        if (!Physics.Raycast(new Vector3(x, r.position.y + 2.2f, z), Vector3.down, out var fh, 2.5f, ~0, QueryTriggerInteraction.Ignore) || fh.point.y > r.position.y + 0.3f || !fh.transform.IsChildOf(r)) continue;
                        var eye = fh.point + Vector3.up * 1.6f; if (Physics.CheckSphere(eye, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        pts++;
                        foreach (var d in dirs)
                        {
                            if (Physics.Raycast(eye, d, 300f, ~0, QueryTriggerInteraction.Ignore)) continue;
                            leaks++;
                            var far = eye + d * 400f; b.IntersectRay(new Ray(far, -d), out var dist); var ex = r.InverseTransformPoint(far - d * dist);
                            var key = $"{Mathf.Round(ex.x)},{Mathf.Round(ex.y)},{Mathf.Round(ex.z)}"; holes[key] = holes.TryGetValue(key, out var hc) ? hc + 1 : 1;
                            if (found.Count < 3) found.Add($"eye {r.InverseTransformPoint(eye).ToString("F1")} dir {r.InverseTransformDirection(d).ToString("F2")}");
                        }
                    }
                if (found.Count > 0) Main.Log($"[leak] {r.name}: exits (room coords, rays) {string.Join("; ", holes.OrderByDescending(k => k.Value).Take(8).Select(k => k.Key + " x" + k.Value))} | {string.Join(" | ", found)}");
            }
            foreach (var c in temp) if (c != null) Object.Destroy(c);
            Main.Log($"[leak] floor: {pts} eye points, {leaks} rays saw nothing (temp colliders {temp.Count})");
        }
    }
}
