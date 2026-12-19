using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 荒れの仕上げ（r31 の採点：床と壁がきれいすぎる・壁が無地 3/3）。平らな絵だけなので歩行・当たり・小物の数には関わらない
    //   床：散らばった紙（描き直した絵）、漆喰の欠け、植木のまわりの枯れ葉。壁：額入りの広告と落書き（平らな面だけ。波板のシャッターには貼らない：play1 5）
    public static partial class Kit
    {
        public static int GrimeFloor, GrimeWall;
        static void GrimePass(GameObject g, Info i)
        {
            if (i == null) return; var r = new System.Random(StableHash(g.name) ^ 0x3b1); var k0 = KindOf(g.name); float area = i.SX * i.SZ;
            bool works = k0 is RK.Works or RK.SiteOffice or RK.Border, back = i.Z == Zone.Back, shop = g.name.StartsWith("Shop_");
            var p = Child(g, "grime pass");
            Vector3 Pt(float m) => new Vector3(U(r, -i.SX / 2f + m, i.SX / 2f - m), 0f, U(r, -i.SZ / 2f + m, i.SZ / 2f - m));
            // 床：まとまりの中心どうしを離す
            var used = new List<Vector3>();
            void Scatter(string[] slugs, int n, float s0, float s1, float gap, float tone)
            {
                int made = 0; for (int t = 0; t < n * 12 && made < n; t++)
                {
                    float s = U(r, s0, s1); var q = Pt(s * 0.5f + 0.1f); if (used.Any(u => (u - q).magnitude < gap)) continue;
                    if (Lib.Decal(p, slugs[r.Next(slugs.Length)], q, Vector3.up, Vector2.one * s, U(r, 0f, 360f), new Color(tone, tone, tone * 0.97f), 0f, "d:litter flat") != null) { used.Add(q); made++; GrimeFloor++; }
                }
            }
            int N(float per) => Mathf.Max(1, Mathf.RoundToInt(area / per));
            if (!works) Scatter(new[] { "gen_d_papers2", "gen_d_papers3", "gen_d_trash" }, N(back ? 24f : 30f), 2.2f, 2.5f, 3.2f, 0.58f);   // r37：明るい紙が浮いたカードに見えた → 床になじむ暗さ
            Scatter(new[] { "gen_d_debris" }, N(works ? 14f : 40f), 2.0f, 3.2f, 2.2f, works ? 0.85f : 0.65f);
            // 植木：枯れた色にし、まわりに落ち葉
            foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("prop Plant")).ToList())
            {
                Lib.Tint(t.gameObject, new Color(0.78f, 0.62f, 0.36f)); if (r.Next(2) == 0) continue;
                var q = g.transform.InverseTransformPoint(t.position); if (q.y > 1.5f) continue; q.y = 0f; q += new Vector3(U(r, -0.9f, 0.9f), 0f, U(r, -0.9f, 0.9f));
                if (Mathf.Abs(q.x) < i.SX / 2f - 1.1f && Mathf.Abs(q.z) < i.SZ / 2f - 1.1f) { Lib.Decal(p, "gen_d_leaves", q, Vector3.up, Vector2.one * U(r, 1.8f, 2.4f), U(r, 0f, 360f), new Color(0.8f, 0.8f, 0.8f), 0f, "d:litter flat"); GrimeFloor++; }
            }
            // シャッターは新品の白に見えた → くすませる
            foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("model shutter")).ToList()) { float v = U(r, 0.52f, 0.74f); Lib.Tint(t.gameObject, new Color(v, v * 0.94f, v * 0.85f)); }
            // 壁：立った平らな箱の面のうち、前が 0.7 m 空いている所
            var all = new List<(Transform t, Bounds b)>();
            foreach (var mr in g.GetComponentsInChildren<MeshRenderer>(true)) { if (!mr.enabled || mr.name.StartsWith("d:") || mr.name.StartsWith("decal") || mr.transform.IsChildOf(p.transform)) continue; all.Add((mr.transform, LocalBounds(mr.transform, g.transform))); }
            var spots = new List<(Vector3 c, Vector3 n)>();
            foreach (var (t, b) in all)
            {
                string nm = t.name; if (nm.Contains("floor") || nm.Contains("ceiling") || nm.Contains("collider") || nm.Contains("glass") || nm.Contains("shutter") || t.childCount > 0 || t.GetComponent<BoxCollider>() == null || !nm.Contains("wall") && !nm.Contains("bay side") && !nm.Contains("bay back") && !nm.Contains("hoarding")) continue;
                if (b.size.y < 2.3f || b.min.y > 5.5f || b.min.y > 0.6f && b.min.y < 3f) continue;
                bool xThin = b.size.x < b.size.z; float th = xThin ? b.size.x : b.size.z, len = xThin ? b.size.z : b.size.x; if (th > 0.6f || len < 1.7f) continue;
                foreach (var sg in new[] { -1f, 1f }) for (float u = -len / 2f + 0.85f; u <= len / 2f - 0.84f; u += 0.8f)
                {
                    var n = xThin ? new Vector3(sg, 0f, 0f) : new Vector3(0f, 0f, sg); var c = b.center + n * (th / 2f) + (xThin ? Vector3.forward : Vector3.right) * u; c.y = b.min.y + 1.66f;
                    if (Mathf.Abs(c.x) > i.SX / 2f + 0.01f || Mathf.Abs(c.z) > i.SZ / 2f + 0.01f) continue; var f = c + n * 0.5f; if (Mathf.Abs(f.x) > i.SX / 2f || Mathf.Abs(f.z) > i.SZ / 2f) continue;
                    if (i.Cons.Any(q => (WallPoint(i, q.side, q.off, 1.6f).p - c).magnitude < DoorW / 2f + 0.9f)) continue;
                    var box = new Bounds(c + n * 0.365f, (xThin ? new Vector3(0.71f, 1.36f, 1.1f) : new Vector3(1.1f, 1.36f, 0.71f))); if (all.Any(o => o.t != t && o.b.Intersects(box))) continue;
                    spots.Add((c, n));
                }
            }
            int want = Mathf.Clamp(Mathf.RoundToInt(area / (shop ? 60f : 45f)), 2, 9), got = 0; var put = new List<Vector3>(); string ty = shop ? g.name.Split('_')[1] : "";
            int own = PosterOf(ty);
            foreach (var (c, n) in spots.OrderBy(_ => r.Next()).ToList())
            {
                if (got >= want) break; if (put.Any(q => (q - c).magnitude < 2.6f)) continue;
                bool wideOk = spots.Count(s => s.n == n && (s.c - c).magnitude > 0.5f && (s.c - c).magnitude < 0.95f) >= 2;
                if (!shop && wideOk && (works || back ? got % 2 == 0 : got % 3 == 1)) Lib.Decal(p, "gen_d_graffiti" + (StableHash(g.name) + got & 0x7fffffff) % 3, c + Vector3.down * U(r, 0.1f, 0.35f), n, new Vector2(2.2f, 1.1f), U(r, -4f, 4f), null, 0f, "d:combat tag flat");
                else if (works) Lib.Decal(p, "gen_d_wall_drip", c + Vector3.up * 0.2f, n, new Vector2(1.1f, 2.0f), 0f, null, 0f, "d:water drip flat");
                else Poster(p, c, n, shop ? own : back ? 3 : r.Next(8));
                put.Add(c); got++; GrimeWall++;
            }
            // 棚から落ちた商品（r37 3/3：荒れが床の汚れと紙だけ）：店と倉庫の棚の前に、倒れた段ボールを 2〜3 個。棚から 0.5 m 以内・床の上・他の物と重ならない所だけ
            int fallen = 0;
            if (Patterns && (shop || g.name.StartsWith("Back_Storage")))
            {
                Physics.SyncTransforms();
                var racks = g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "prop Rack ~f" || t.name == "prop Rack ~x").OrderBy(_ => r.Next()).ToList();
                foreach (var rk in racks)
                {
                    if (fallen >= (area > 150f ? 3 : 2)) break;
                    var rb = LocalBounds(rk, g.transform); if (rb.size.y < 1.2f) continue;
                    bool alongX = rb.size.x > rb.size.z; var c = rb.center; c.y = 0f;
                    // 部屋の内側の面
                    var n = alongX ? new Vector3(0f, 0f, -Mathf.Sign(c.z == 0f ? 1f : c.z)) : new Vector3(-Mathf.Sign(c.x == 0f ? 1f : c.x), 0f, 0f);
                    var q0 = c + n * ((alongX ? rb.size.z : rb.size.x) / 2f + 0.4f) + (alongX ? Vector3.right : Vector3.forward) * U(r, -0.3f, 0.3f);
                    if (Mathf.Abs(q0.x) > i.SX / 2f - 0.8f || Mathf.Abs(q0.z) > i.SZ / 2f - 0.8f) continue;
                    if (i.Cons.Any(cn => (WallPoint(i, cn.side, cn.off, 0f).p - q0).magnitude < DoorW / 2f + 1.6f)) continue;
                    var wp = g.transform.TransformPoint(q0 + Vector3.up * 0.25f);
                    if (Physics.CheckBox(wp, new Vector3(0.38f, 0.2f, 0.38f), g.transform.rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var cl = Child(p, "spilled goods"); cl.transform.localPosition = q0;
                    for (int k = 0; k < 2 + r.Next(2); k++)
                    {
                        var bx = Ex(P(cl, "Cardboard_Box", U(r, -0.22f, 0.22f), U(r, -0.18f, 0.18f), U(r, 0f, 360f)));
                        if (bx == null) continue;
                        if (k == 0) bx.transform.localRotation = Quaternion.Euler(0f, U(r, 0f, 360f), 90f);   // 横倒し
                        // play2：箱どうし・棚と 10〜25 cm 重なっていた → 空いていなければ置かない
                        //   部屋は作る間は非表示で物理の問い合わせが効かない → 置いた物の箱（部屋の座標）で見る
                        var bb = LocalBounds(bx.transform, g.transform); bb.Expand(-0.03f); bool clash = false;
                        foreach (var u in g.GetComponentsInChildren<Transform>(true))
                        {
                            if (u == bx.transform || u.IsChildOf(bx.transform) || bx.transform.IsChildOf(u)) continue;
                            var un = u.name; if (!(un.StartsWith("prop ") || un.StartsWith("cc0 ") || un.StartsWith("model "))) continue;
                            if (LocalBounds(u, g.transform).Intersects(bb)) { clash = true; break; }
                        }
                        if (clash) { Object.DestroyImmediate(bx); continue; }
                    }
                    Lib.Decal(p, "gen_d_papers2", q0 + n * 0.3f, Vector3.up, Vector2.one * 1.2f, U(r, 0f, 360f), new Color(0.7f, 0.7f, 0.68f), 0f, "d:litter flat");
                    fallen++;
                }
            }
            Main.Log($"grime {g.name}: floor {used.Count}, wall spots {spots.Count} used {got}, fallen goods {fallen}");
        }
        // 弱い光の器具。戻り値は光の位置
        public static bool FillTaken(GameObject g, Vector3 p)
        {
            Transform near = null; float nd = 1.7f; var ts = g.GetComponentsInChildren<Transform>(true);
            foreach (var t in ts)
            {
                if (!t.name.Contains("ph_mounted_fluorescent_lights")) continue; var q = g.transform.InverseTransformPoint(t.position); if (q.y < 2.3f || q.y > 7f) continue;
                float d = new Vector2(q.x - p.x, q.z - p.z).magnitude; if (d < nd) { nd = d; near = t; }
            }
            return near != null && ts.Any(t => t.name.StartsWith("lamp glow") && Mathf.Abs(t.position.x - near.position.x) < 0.3f && Mathf.Abs(t.position.z - near.position.z) < 0.3f && Mathf.Abs(t.position.y - near.position.y) < 0.4f);
        }
        public static Vector3 FillFixture(GameObject g, Vector3 p, float H)
        {
            var dim = Lib.Glow("panel dim", new Color(0.34f, 0.37f, 0.36f), 0.55f);
            // 光る面は真っ白な板に見えた（r32）→ 暗めにし、縁と 4 本の桟を付ける
            void Panel(Vector3 c) { B(g, "lamp glow", c, new Vector3(0.5f, 0.006f, 0.8f), dim, col: false); foreach (var e in new[] { -0.265f, 0.265f }) B(g, "lamp frame", c + new Vector3(e, -0.008f, 0f), new Vector3(0.03f, 0.03f, 0.86f), DarkSteel, col: false); for (int k = 0; k < 6; k++) B(g, "lamp slat", c + new Vector3(0f, -0.010f, -0.415f + k * 0.166f), new Vector3(0.5f, 0.022f, k is 0 or 5 ? 0.03f : 0.012f), DarkSteel, col: false); }
            Transform near = null; float nd = 1.7f;
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.Contains("ph_mounted_fluorescent_lights") || t.name.Contains("fill")) continue; var q = g.transform.InverseTransformPoint(t.position); if (q.y < 2.3f || q.y > 7f) continue;
                float d = new Vector2(q.x - p.x, q.z - p.z).magnitude; if (d < nd) { nd = d; near = t; }
            }
            if (near != null) { var q = g.transform.InverseTransformPoint(near.position); Panel(q + new Vector3(0f, -0.006f, 0f)); return q + new Vector3(0f, -0.9f, 0f); }
            float ch = H; foreach (var mr in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled || mr.name.StartsWith("d:")) continue; var b = LocalBounds(mr.transform, g.transform); if (b.min.y < 2.4f || b.size.x < 0.5f && b.size.z < 0.5f) continue;
                if (b.min.x < p.x + 0.45f && b.max.x > p.x - 0.45f && b.min.z < p.z + 0.35f && b.max.z > p.z - 0.35f) ch = Mathf.Min(ch, b.min.y);
            }
            if (ch <= 4.7f)
            {
                var l = Lib.CC0(g, "ph_mounted_fluorescent_lights", false); if (l != null) { l.transform.localPosition = new Vector3(p.x, ch - 0.02f, p.z); l.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); }
                Panel(new Vector3(p.x, ch - 0.075f, p.z)); return new Vector3(p.x, ch - 0.95f, p.z);
            }
            // 高い天井：ケーブルで下げた笠つきの灯り（本体は自作の単純な筒と笠）
            float y = 3.9f; Lib.Tube(g, "lamp cable", new Vector3(p.x, (ch + y + 0.2f) / 2f, p.z), ch - y - 0.2f, 0.016f, 1, DarkSteel);
            var hl = Lib.CC0(g, "ph_hanging_industrial_lamp", false);
            if (hl != null) { hl.transform.localPosition = Vector3.zero; var lb = LocalBounds(hl.transform, g.transform); hl.transform.localPosition = new Vector3(p.x - lb.center.x, y + 0.22f - lb.max.y, p.z - lb.center.z); return new Vector3(p.x, y + 0.12f - lb.size.y, p.z); }
            return new Vector3(p.x, y, p.z);
        }
        static int PosterOf(string type) => type switch { "Pharmacy" => 0, "Grocery" => 1, "Electronics" => 2, "Bank" => 4, "Apparel" => 5, "Outdoor" => 6, "FoodCourt" => 7, _ => 3 };
        static void Poster(GameObject o, Vector3 c, Vector3 n, int k)
        {
            float w = 0.84f, h = 1.18f; var f = Child(o, "d:poster frame"); f.transform.localPosition = c; f.transform.localRotation = Quaternion.LookRotation(n);
            var m = Lib.Plain("poster frame", new Color(0.30f, 0.30f, 0.31f), 0.5f);
            foreach (var s in new[] { -1f, 1f }) { Lib.Box(f, "d:frame", new Vector3(s * (w / 2f + 0.012f), 0f, 0.012f), new Vector3(0.028f, h + 0.052f, 0.024f), m, null, false); Lib.Box(f, "d:frame", new Vector3(0f, s * (h / 2f + 0.012f), 0.012f), new Vector3(w, 0.028f, 0.024f), m, null, false); }
            Lib.Box(f, "d:print", new Vector3(0f, 0f, 0.006f), new Vector3(w, h, 0.008f), Lib.M("gen_poster_" + k, new Color(0.78f, 0.78f, 0.78f)), null, false, 180f, true);
        }
    }
}
