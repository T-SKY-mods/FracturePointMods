using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FPMall
{
    // play2（2026-12-12 ユーザーのプレイ）で見つかったのに検査を通っていた物を数える。
    //   前の検査は「例外（~x）」の印の物（決めて置いた組み物：銀行の窓口・警備室の机・自販機など）のめり込み・浮きを調べていなかった（play2 10：書類棚がサーバーの棚にめり込んでいた）。
    //   ここでは印に関係なく、部屋に直接置いた物どうしを調べる。
    public static partial class Audit
    {
        static readonly string[] Mounted = { "TV_for_wall", "Clock", "sign", "Sign", "poster", "lamp", "Lamp", "light", "Light", "Emergency", "Pipe", "pipe", "Duct", "duct", "cable", "Cable", "ceiling", "hanging", "mounted", "ad print", "banner", "Monitor_", "Keyboard", "Fire_Extinguisher", "Extinguisher", "OnWall", "Airduct" };
        // 植え込み（island）の鉢の土に植えた植物（登録した例外：鉢の当たりは土の上まで詰まった箱）
        static bool Planted(Transform t) { if (!BaseName(t).StartsWith("Plant")) return false; for (var p = t.parent; p != null; p = p.parent) if (p.name.StartsWith("island")) return true; return false; }
        static bool IsSearchBox(Transform t) { for (var p = t; p != null; p = p.parent) if (p.name.StartsWith(LootLayout.SearchName) || p.name.StartsWith("FPMall loot")) return true; return false; }
        // 部屋に置いた物の単位：名前が prop / model / cc0 で始まり、同じ種類の上の物の中に入っていない物
        static List<Transform> Units(Transform room) => room.GetComponentsInChildren<Transform>(false)
            .Where(t => (t.name.StartsWith("prop ") || t.name.StartsWith("model ") || t.name.StartsWith("cc0 ") || (t.name.StartsWith("FPMall search ") && !t.name.StartsWith(LootLayout.SearchName))) && !IsSearchBox(t))
            .Where(t => { for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name.StartsWith("prop ") || p.name.StartsWith("model ") || p.name.StartsWith("cc0 ") || p.name.StartsWith("FPMall search ")) return false; return true; }).ToList();
        static string Unit(Transform t) { var n = BaseName(t); return n; }

        static void Try(string what, Action f) { var sw = System.Diagnostics.Stopwatch.StartNew(); try { f(); if (sw.ElapsedMilliseconds > 1500) Main.Log($"[play2 check] {what} took {sw.ElapsedMilliseconds} ms"); } catch (Exception e) { Main.Log("[play2 check] " + what + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split((char)10).FirstOrDefault(l => l.Contains("FPMall"))); } }
        static bool LiveLog;
        public static readonly bool LiveOn = Environment.GetEnvironmentVariable("FP_MALL_LIVECHECK") == "1";
        // 本番の階（本編の部屋の壁・天井を含む）で同じ検査をする（FP_MALL_LIVECHECK=1）
        public static void Live(IEnumerable<Transform> mall)
        {
            LiveLog = true;
            try
            {
                foreach (var room in mall)
                {
                    if (room == null) continue;
                    var info = Kit.InfoOf(room.name.Replace("(Clone)", "").Trim()); Main.Log("[live] room " + room.name + " info " + (info != null)); Try("zfight2", () => ZFightBounds(room)); Try("visfloat", () => VisFloat(room)); Try("shelfover", () => ShelfOverlap(room)); if (info != null) Try("gaps", () => Gaps(room, info)); Try("core", () => CheckPlay2(room, null));
                }
            }
            finally { LiveLog = false; }
        }
        static void CheckPlay2(Transform room, Kit.Info info)
        {
            float fy = room.position.y;
            var units = Units(room);
            // ---- 浮き（印に関係なく）：底が床より 5 cm 以上上にあり、真下 6 cm に何も無い ----
            foreach (var t in units)
            {
                var tg = Settle.TagOf(t); if (tg == "c" || tg == "w" || Planted(t)) continue; var nm = BaseName(t); if (Mounted.Any(w => nm.Contains(w))) continue;
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; if (b.min.y < fy + 0.05f || b.min.y > fy + 2.6f) continue;
                if (b.size.y < 0.03f) continue;
                var cs = t.GetComponentsInChildren<Collider>(false); var was = cs.Select(c => c.enabled).ToArray(); foreach (var c0 in cs) c0.enabled = false;
                bool sup = false;
                foreach (var (dx, dz) in new[] { (0f, 0f), (-0.35f, -0.35f), (0.35f, -0.35f), (-0.35f, 0.35f), (0.35f, 0.35f) })
                {   // BoxCastAll は本編の版で使えない（Method unstripping failed）→ 下向きの光線 5 本
                    foreach (var h in Physics.RaycastAll(new Vector3(b.center.x + dx * b.size.x, b.min.y + 0.03f, b.center.z + dz * b.size.z), Vector3.down, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                        if (!IsSearchBox(h.transform) && h.transform.IsChildOf(room)) { sup = true; break; }
                    if (sup) break;
                }
                for (int i = 0; i < cs.Length; i++) cs[i].enabled = was[i];
                if (!sup) { var lp = room.InverseTransformPoint(b.center); V("float2", room.name, nm + " ~" + tg, $"{b.min.y - fy:0.00} m up at ({lp.x:0.0},{lp.z:0.0}) < {t.parent?.name}"); }
            }
            // ---- めり込み（印に関係なく）：置いた物どうしが 4 cm 以上重なる ----
            var seenP = new HashSet<string>();
            foreach (var t in units)
            {
                var tg = Settle.TagOf(t); if (tg == "c") continue;
                var cols = t.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger && !IsSearchBox(c.transform)).ToArray();
                foreach (var ca in cols)
                    foreach (var cb in Physics.OverlapBox(ca.bounds.center, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room) || IsSearchBox(cb.transform) || cb.GetComponentInParent<CharacterController>() != null) continue;
                        var ot = units.FirstOrDefault(u => cb.transform.IsChildOf(u)); if (ot == null || ot == t) continue;
                        if (Settle.TagOf(ot) == "c") continue;
                        if (t.IsChildOf(ot) || ot.IsChildOf(t) || Planted(t) || Planted(ot)) continue;
                        { string n1 = BaseName(t), n2 = BaseName(ot); if ((n1 == "ceiling grid" || n2 == "ceiling grid") && new[] { "light", "shutter", "escalator", "scaffold", "lamp" }.Any(w => n1.Contains(w) || n2.Contains(w))) continue; if ((n1.Contains("escalator") || n2.Contains("escalator")) && (n1.Contains("ceiling") || n2.Contains("ceiling"))) continue; }   // 天井に埋め込んだ照明（登録した例外）
                        if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                        string key = Math.Min(t.GetInstanceID(), ot.GetInstanceID()) + ":" + Math.Max(t.GetInstanceID(), ot.GetInstanceID()); if (seenP.Contains(key)) continue;
                        if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var dist) && dist > 0.04f)
                        {
                            seenP.Add(key); var lp = room.InverseTransformPoint(t.position);
                            V("over2", room.name, BaseName(t) + " x " + BaseName(ot), $"{dist * 100f:0}cm at ({lp.x:0.0},{lp.z:0.0}) < {t.parent?.name} / {ot.parent?.name}");
                        }
                    }
            }
            // ---- ちらつき：同じ向きの面が同じ平面（2 mm 以内）で重なる（play2 4） ----
            Try("zfight", () => ZFight(room)); if (LiveLog) return; if (info != null) Try("gaps", () => Gaps(room, info)); Try("zfight2", () => ZFightBounds(room)); Try("visfloat", () => VisFloat(room)); Try("shelfover", () => ShelfOverlap(room));
            // ---- 漁る面が家具に付いていない／戦利品が浮く（Play2Fix の後に 0 のはず） ----
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(LootLayout.SearchName + " ") && !t.name.StartsWith(LootLayout.SearchName + " unify")))
                if (!Play2Fix.Supported(t.gameObject, room)) { var lp = room.InverseTransformPoint(t.position); V("spot", room.name, t.name.Substring(LootLayout.SearchName.Length).Trim(), $"no furniture at ({lp.x:0.0},{lp.y:0.0},{lp.z:0.0})"); }
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(LootLayout.LootName) && !t.name.EndsWith(" group")))
            {
                var g = Play2Fix.Gap(t, room, out _); if (g > 0.08f || g < -1f) { var lp = room.InverseTransformPoint(t.position); V("lootfloat", room.name, "loot point", $"{g:0.00} m above support at ({lp.x:0.0},{lp.y:0.0},{lp.z:0.0})"); }
            }
            // ---- 自販機・ATM の正面が壁・物に向いていない ----
            foreach (var t in units.Where(u => Play2Fix.Working.Contains(BaseName(u))))
            {
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; var o = new Vector3(b.center.x, b.min.y + 1.0f, b.center.z);
                float ext = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(t.forward.x), 0f, Mathf.Abs(t.forward.z))));
                foreach (var h in Physics.RaycastAll(o, new Vector3(t.forward.x, 0f, t.forward.z).normalized, ext + 0.6f, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.transform.IsChildOf(t) && h.transform.IsChildOf(room) && !IsSearchBox(h.transform) && h.distance > ext - 0.05f) { var lp = room.InverseTransformPoint(b.center); V("facing", room.name, BaseName(t), $"front blocked by {Path(h.transform, room)} at {h.distance - ext:0.00} m, ({lp.x:0.0},{lp.z:0.0})"); break; }
            }
        }

        // 同じ平面・同じ向きで重なる面（読める形だけ：自作の箱・板・貼り絵）
        static void ZFight(Transform room)
        {
            var tris = new List<(int r, Vector3 n, float d, Vector3 a, Vector3 b, Vector3 c, string who)>();
            var rs = room.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled).ToList();
            for (int ri = 0; ri < rs.Count; ri++)
            {
                var mf = rs[ri].GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = mf.sharedMesh; if (m.vertexCount > 8000) continue;
                var vs = m.vertices; var ix = m.triangles; var tr = mf.transform;
                var mat = rs[ri].sharedMaterial; if (mat != null && mat.renderQueue >= 2900 && !Settle.IsDecal(mf)) continue;   // 透明の物（ガラス）は数えない
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    Vector3 a = tr.TransformPoint(vs[ix[i]]), b = tr.TransformPoint(vs[ix[i + 1]]), c = tr.TransformPoint(vs[ix[i + 2]]);
                    var cr = Vector3.Cross(b - a, c - a); float area = cr.magnitude * 0.5f; if (area < 0.02f) continue;
                    var n = cr.normalized; tris.Add((ri, n, Vector3.Dot(n, a), a, b, c, Path(tr, room)));
                }
            }
            // 平面ごとの箱に分ける（向き 0.05、距離 1 cm）
            var bins = new Dictionary<(int, int, int, int), List<int>>();
            for (int i = 0; i < tris.Count; i++) { var t = tris[i]; var k = (Mathf.RoundToInt(t.n.x * 20f), Mathf.RoundToInt(t.n.y * 20f), Mathf.RoundToInt(t.n.z * 20f), Mathf.RoundToInt(t.d * 100f)); if (!bins.TryGetValue(k, out var l)) bins[k] = l = new List<int>(); l.Add(i); }
            var seen = new HashSet<string>();
            foreach (var kv in bins)
            {
                var l = new List<int>(kv.Value);
                foreach (var dk in new[] { -1, 1 }) if (bins.TryGetValue((kv.Key.Item1, kv.Key.Item2, kv.Key.Item3, kv.Key.Item4 + dk), out var l2)) l.AddRange(l2);
                if (l.Count < 2 || l.Count > 600) continue;
                foreach (var i in kv.Value)
                    foreach (var j in l)
                    {
                        if (j <= i && kv.Value.Contains(j)) continue; var A = tris[i]; var B = tris[j]; if (A.r == B.r) continue; if (SameLod(rs[A.r], rs[B.r]) || IsDec(rs[A.r]) || IsDec(rs[B.r])) continue;
                        if (Vector3.Dot(A.n, B.n) < 0.999f || Mathf.Abs(A.d - B.d) > 0.002f) continue;
                        if (A.n.y < -0.9f && (A.a.y - room.position.y) < 0.02f) continue;
                        if (A.n.y > 0.9f && (A.a.y - room.position.y) > 2.2f) continue;   // 床に接した底面（見えない）
                        var cB = (B.a + B.b + B.c) / 3f; var cA = (A.a + A.b + A.c) / 3f;
                        if (!InTri(cB, A.a, A.b, A.c, A.n) && !InTri(cA, B.a, B.b, B.c, B.n)) continue;
                        if ((A.who.StartsWith("SM_Ceiling_Grid") && (B.who.StartsWith("ceiling") || B.who.StartsWith("gallery slab"))) || (B.who.StartsWith("SM_Ceiling_Grid") && (A.who.StartsWith("ceiling") || A.who.StartsWith("gallery slab")))) continue;   // 吊り天井の板の上の面（下から見えない）
                        string key = string.CompareOrdinal(A.who, B.who) < 0 ? A.who + " x " + B.who : B.who + " x " + A.who; if (!seen.Add(key)) continue;
                        var lp = room.InverseTransformPoint(cA); V("zfight", room.name, key, $"at ({lp.x:0.0},{lp.y:0.0},{lp.z:0.0}) normal {room.InverseTransformDirection(A.n):0.0}");
                    }
            }
        }
        // 壁のすき間（play2 8）：壁の 0.5 m 手前から壁へ向けて 2 cm ごとに光線を撃ち、40 m 先まで何にも当たらない所（扉の口は除く）
        static void Gaps(Transform room, Kit.Info info)
        {
            float hx = info.SX / 2f, hz = info.SZ / 2f; var hit = new List<string>();
            foreach (var side in new[] { Kit.Side.N, Kit.Side.S, Kit.Side.E, Kit.Side.W })
            {
                bool ns = side == Kit.Side.N || side == Kit.Side.S; float len = ns ? info.SX : info.SZ; float sg = side == Kit.Side.N || side == Kit.Side.E ? 1f : -1f;
                var dirL = ns ? new Vector3(0f, 0f, sg) : new Vector3(sg, 0f, 0f);
                int run = 0; float runAt = 0f, runY = 0f;
                for (float u = -len / 2f + 0.3f; u <= len / 2f - 0.3f; u += 0.02f)
                {
                    bool door = info.Cons.Any(c => c.side == side && Mathf.Abs(c.off - u) < Kit.DoorW / 2f + 0.35f);
                    bool leakU = false; float ly = 0f;
                    if (!door)
                        foreach (var y in new[] { 0.4f, 1.3f, 2.2f })
                        {
                            var o = ns ? new Vector3(u, y, sg * (hz - 0.5f)) : new Vector3(sg * (hx - 0.5f), y, u);
                            var wo = room.TransformPoint(o); var wd = room.TransformDirection(dirL);
                            bool any = false; foreach (var h in Physics.RaycastAll(wo, wd, 1.2f, ~0, QueryTriggerInteraction.Ignore)) if (!IsSearchBox(h.transform) && h.collider.GetComponentInParent<CharacterController>() == null) { any = true; break; }
                            if (!any) { leakU = true; ly = y; break; }
                        }
                    if (leakU) { if (run == 0) { runAt = u; runY = ly; } run++; }
                    if ((!leakU || u + 0.02f > len / 2f - 0.3f) && run > 0)
                    {
                        V("gap", room.name, side.ToString(), $"open {run * 2} cm wide at {side} {runAt:0.00}..{runAt + run * 0.02f:0.00} (height {runY:0.0})"); run = 0;
                    }
                }
            }
        }

        static bool IsDec(Renderer r) { var n = r.name; for (var p = r.transform; p != null && p.parent != null; p = p.parent) if (p.name.StartsWith("decal") || p.name.StartsWith("d:") || p.name.Contains("FPMall decal")) return true; return n.Contains("decal") || n.Contains("Decal"); }
        static bool SameLod(Renderer a, Renderer b)
        {   // LODGroup の型は本編の版で使えない（Method unstripping failed）→ 名前（..._LOD0 と ..._LOD1）と親で見る
            string na = a.name, nb = b.name; int ia = na.LastIndexOf("_LOD", StringComparison.Ordinal), ib = nb.LastIndexOf("_LOD", StringComparison.Ordinal);
            if (ia < 0 || ib < 0) return false; if (na == nb) return a.transform.parent == b.transform.parent;
            return na.Substring(0, ia) == nb.Substring(0, ib) && a.transform.parent == b.transform.parent;
        }
        // 本編の部屋の壁（読めない形）と、こちらの面が同じ平面・同じ向きで重なる（play2 4：レンガの壁と漆喰の壁がまだらに見えた）
        static void ZFightBounds(Transform room)
        {
            var rs = room.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && !IsDec(r) && !(r.sharedMaterial != null && r.sharedMaterial.renderQueue >= 2900)).Select(r => (r, b: r.bounds)).Where(x => x.b.size.magnitude > 0.3f).ToList();
            var seen = new HashSet<string>();
            for (int i = 0; i < rs.Count; i++)
                for (int j = i + 1; j < rs.Count; j++)
                {
                    var (ra, A) = rs[i]; var (rb, Bb) = rs[j];
                    if (!A.Intersects(new Bounds(Bb.center, Bb.size + Vector3.one * 0.01f))) continue;
                    if (SameLod(ra, rb) || ra.transform.IsChildOf(rb.transform) || rb.transform.IsChildOf(ra.transform)) continue;
                    for (int ax = 0; ax < 3; ax++)
                        foreach (var sg in new[] { -1, 1 })
                        {
                            float fa = sg > 0 ? A.max[ax] : A.min[ax], fb = sg > 0 ? Bb.max[ax] : Bb.min[ax]; if (Mathf.Abs(fa - fb) > 0.003f) continue; if (ax == 1 && sg < 0 && fa < room.position.y + 0.03f) continue; if (ax == 1 && sg > 0 && fa > room.position.y + 2.2f) continue;   // 目の高さより上の上面（見えない）   // 床に置いた物の底（見えない）
                            int u = (ax + 1) % 3, v = (ax + 2) % 3;
                            float ou = Mathf.Min(A.max[u], Bb.max[u]) - Mathf.Max(A.min[u], Bb.min[u]), ov = Mathf.Min(A.max[v], Bb.max[v]) - Mathf.Max(A.min[v], Bb.min[v]);
                            if (ou < 0.3f || ov < 0.3f) continue;
                            // 本当に面があるか：その面の少し手前から当てて、両方の当たりが同じ距離にあるか（形が箱でない物を除く）
                            var c = new Vector3(); c[ax] = fa + sg * 0.05f; c[u] = (Mathf.Max(A.min[u], Bb.min[u]) + Mathf.Min(A.max[u], Bb.max[u])) / 2f; c[v] = (Mathf.Max(A.min[v], Bb.min[v]) + Mathf.Min(A.max[v], Bb.max[v])) / 2f;
                            var d = Vector3.zero; d[ax] = -sg;
                            var ca = ra.GetComponent<Collider>(); var cb = rb.GetComponent<Collider>();
                            bool okA = ca == null || (ca.Raycast(new Ray(c, d), out var ha, 0.1f) && Mathf.Abs(ha.distance - 0.05f) < 0.01f);
                            bool okB = cb == null || (cb.Raycast(new Ray(c, d), out var hb, 0.1f) && Mathf.Abs(hb.distance - 0.05f) < 0.01f);
                            if (!okA || !okB) continue;
                            string key = Path(ra.transform, room) + " x " + Path(rb.transform, room); if (!seen.Add(key)) continue;
                            var lp = room.InverseTransformPoint(c); V("zfight2", room.name, key, $"{ou:0.0}x{ov:0.0} m at ({lp.x:0.0},{lp.y:0.0},{lp.z:0.0}) axis {"xyz"[ax]}{(sg > 0 ? "+" : "-")}");
                        }
                }
        }
        // 見た目で浮く小物：真下の当たりが、目に見える物の中に無い（棚が見えないのに箱が棚の高さにある：play2 11）
        static void VisFloat(Transform room)
        {
            float fy = room.position.y;
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("prop ") || t.name.StartsWith("cc0 ") || t.name.StartsWith("model ") || t.name.StartsWith("loot ") || t.name.StartsWith("FPMall loot item")))
            {
                if (IsSearchBox(t) && !t.name.StartsWith("FPMall loot")) continue;
                { bool onBeams = false; for (var p = t.parent; p != null; p = p.parent) if (p.name.StartsWith("cc0 ms_pallet_racking")) { onBeams = true; break; } if (onBeams) continue; }   // パレット棚の梁（1 つの形で当たりが箱）に載せたパレット
                var tg = Settle.TagOf(t); if (tg == "c" || tg == "w" || Planted(t)) continue; var nm = BaseName(t); if (Mounted.Any(w => nm.Contains(w))) continue;
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; if (b.min.y < fy + 0.05f || b.min.y > fy + 2.6f || Mathf.Max(b.size.x, b.size.z) > 1.6f) continue;
                int sup = 0, n = 0;
                foreach (var (dx, dz) in new[] { (0f, 0f), (-0.3f, -0.3f), (0.3f, -0.3f), (-0.3f, 0.3f), (0.3f, 0.3f) })
                {
                    var o = new Vector3(b.center.x + dx * b.size.x, b.min.y + 0.02f, b.center.z + dz * b.size.z); n++;
                    foreach (var h in Physics.RaycastAll(o, Vector3.down, 0.08f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                    {
                        if (h.transform.IsChildOf(t) || IsSearchBox(h.transform)) continue;
                        if (VisibleAt(h.collider, h.point, t)) sup++;
                        break;
                    }
                }
                if (sup == 0)   // 当たりの無い薄い板（合板の棚板・梁）の上
                    foreach (var r in room.GetComponentsInChildren<Renderer>(false))
                    {
                        if (!r.enabled || r.transform.IsChildOf(t) || IsDec(r)) continue; var rb = r.bounds; if (rb.size.y > 0.15f) continue;
                        if (rb.max.y < b.min.y - 0.06f || rb.max.y > b.min.y + 0.02f) continue;
                        if (rb.min.x < b.center.x && rb.max.x > b.center.x && rb.min.z < b.center.z && rb.max.z > b.center.z) { sup = 1; break; }
                    }
                if (sup == 0) { var lp = room.InverseTransformPoint(b.center); V("visfloat", room.name, nm, $"{b.min.y - fy:0.00} m up, no visible surface below at ({lp.x:0.0},{lp.z:0.0}) < {Path(t.parent, room)}"); }
            }
        }
        // 当たった所に見える物があるか：当たりの持ち主（同じ物の中）で、表示している描画の箱がその点を含む
        static bool VisibleAt(Collider c, Vector3 hp, Transform self)
        {
            var own = c.transform; for (var p = c.transform; p != null; p = p.parent) { var n = p.name; if (n.StartsWith("prop ") || n.StartsWith("cc0 ") || n.StartsWith("model ") || n.StartsWith("FPMall search ")) { own = p; break; } if (p.parent == null) break; }
            if (own == c.transform && c.transform.parent != null) own = c.transform.parent;
            foreach (var r in own.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(self) || IsDec(r)) continue; var b = r.bounds; b.Expand(0.06f);
                if (b.Contains(hp)) return true;
            }
            return false;
        }
        // 棚・ラックどうしが食い込む（play2 1）
        static void ShelfOverlap(Transform room)
        {
            var sh = Units(room).Where(t => { var n = BaseName(t); return n.StartsWith("Rack") || n.StartsWith("Shelf_") || n.StartsWith("Metal_Shelf") || n.Contains("shelf") || n.Contains("Shelf") || n.Contains("racking") || n.StartsWith("Locker") || n.StartsWith("Cupboard") || n.StartsWith("FileCabinet") || n.StartsWith("gondola"); })
                .Select(t => (t, b: RB(t))).Where(x => x.b != null && x.b.Value.size.y > 0.8f).ToList();
            for (int i = 0; i < sh.Count; i++) for (int j = i + 1; j < sh.Count; j++)
                {
                    var A = sh[i].b.Value; var B = sh[j].b.Value; if (sh[i].t.IsChildOf(sh[j].t) || sh[j].t.IsChildOf(sh[i].t)) continue;
                    float ox = Mathf.Min(A.max.x, B.max.x) - Mathf.Max(A.min.x, B.min.x), oz = Mathf.Min(A.max.z, B.max.z) - Mathf.Max(A.min.z, B.min.z), oy = Mathf.Min(A.max.y, B.max.y) - Mathf.Max(A.min.y, B.min.y);
                    if (ox > 0.05f && oz > 0.05f && oy > 0.3f) { var lp = room.InverseTransformPoint(A.center); V("shelfover", room.name, BaseName(sh[i].t) + " x " + BaseName(sh[j].t), $"{Mathf.Min(ox, oz) * 100f:0}cm at ({lp.x:0.0},{lp.z:0.0}) < {sh[i].t.parent?.name} / {sh[j].t.parent?.name}"); }
                }
        }
        static bool InTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            float s1 = Vector3.Dot(Vector3.Cross(b - a, p - a), n), s2 = Vector3.Dot(Vector3.Cross(c - b, p - b), n), s3 = Vector3.Dot(Vector3.Cross(a - c, p - c), n);
            return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
        }
    }
}
