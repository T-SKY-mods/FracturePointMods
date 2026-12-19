using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 店舗（7 種 × 2 配置）。奥行き 12（x：-6 が正面＝モール側）、間口 16（z）、高さ 5。
    //   正面の入口（W）と、奥の従業員口 2 つ（E、z = ±4.5）。
    //   状態（v:state）：open = 営業当時のまま残る（商品が残り、ガラスは割れかけ）、closed = 閉店・撤去中（棚は空、段ボール、シャッター半開き）、demo = 解体中（什器なし、間仕切り・足場）
    public static partial class Kit
    {
        // ベルトの仕切り：支柱の間隔をベルトの長さに合わせ（端が宙に浮いていた、r35 3/3）、空いた端には支柱を足す
        static void BeltRow(GameObject g, float z)
        {
            float x = -1.9f, pitch = 0.97f, dir = 1f; Vector3 top = Vector3.zero; var made = new System.Collections.Generic.List<GameObject>();
            for (int k = 0; k < 5; k++)
            {
                var o = P(g, "BeltBarrier", x + k * pitch, z, 0f); if (o == null) return; Ex(o); made.Add(o);
                if (k > 0) continue; var b = LocalBounds(o.transform, g.transform); float r = b.max.x - x, l = x - b.min.x; dir = r > l ? 1f : -1f; pitch = Mathf.Max(r, l) - 0.02f; top = new Vector3(0f, b.max.y, 0f);
            }
            float e = dir > 0f ? x + 5 * pitch : x - pitch; Lib.Tube(g, "belt end post", new Vector3(e, top.y / 2f, z), top.y, 0.045f, 1, Galv); Lib.Tube(g, "belt end foot", new Vector3(e, 0.012f, z), 0.024f, 0.32f, 1, Galv);
        }

        // 自作の商品棚：支柱・棚板・商品の面。both = 両面（島の棚）。yaw は向き
        // 棚の商品（平らな箱に商品の絵を貼ったもの）を置かない。棚はアイテムが湧く場所にする（ユーザー指示 2026-12-05）
        const bool NoGoods = true;
        static string ProdSlug = "gen_products";   // 棚の商品の帯（薬局は gen_products_rx）
        static void Gondola(GameObject g, Vector3 p, float len, bool both, int tiers = 5, float yaw = 0f, bool stocked = true)
        {
            var o = Child(g, "gondola"); o.transform.localPosition = p; o.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (VanillaShelf && GondolaRack(o, len, both, stocked)) return;
            if (Lib.PartAvailable("bl2_gondola_s0")) { GondolaBl(o, p, len, both, stocked); return; }
            var frame = Lib.M("painted_metal_shutter", new Color(0.44f, 0.46f, 0.47f), smooth: 0.5f);
            var strip = Lib.Plain("price strip", new Color(0.82f, 0.8f, 0.72f), 0.3f);
            float depth = both ? 0.9f : 0.45f, hgt = 0.25f + tiers * 0.35f;
            B(o, "gondola back", new Vector3(0f, hgt / 2f, both ? 0f : 0.2f), new Vector3(len, hgt, 0.05f), frame);
            B(o, "gondola base", new Vector3(0f, 0.1f, 0f), new Vector3(len, 0.2f, depth), frame);
            foreach (var sx in new[] { -1f, 1f }) B(o, "gondola end", new Vector3(sx * len / 2f, hgt / 2f, 0f), new Vector3(0.04f, hgt, depth), frame);
            var prod = Lib.M(ProdSlug, new Color(0.75f, 0.73f, 0.7f), smooth: 0.8f, bump: 0f);
            var r = new System.Random((int)(p.x * 100 + p.z * 37 + len * 11));
            for (int i = 0; i < tiers; i++)
            {
                float y = 0.25f + i * 0.35f;
                B(o, "shelf", new Vector3(0f, y, 0f), new Vector3(len, 0.03f, depth), frame, col: false);
                foreach (var side in both ? new[] { -1f, 1f } : new[] { -1f }) B(o, "price strip", new Vector3(0f, y - 0.01f, side * (depth / 2f + 0.005f)), new Vector3(len, 0.045f, 0.01f), strip, col: false);
                if (NoGoods) continue;   // 棚の商品は置かない（ユーザー指示 2026-12-05：質が低い・棚はアイテムが湧く場所）
                foreach (var side in both ? new[] { -1f, 1f } : new[] { -1f })
                {
                    int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.2f)); float sw = (len - 0.06f) / n;
                    for (int k = 0; k < n; k++)
                    {
                        if (r.NextDouble() < (stocked ? 0.3 : 0.72)) continue;   // 抜けた所（持ち去られた。荒らされた店はほとんど空）
                        B(o, "products", new Vector3(-len / 2f + 0.03f + sw * (k + 0.5f), y + 0.17f, side * (depth / 2f - 0.12f)), new Vector3(sw * 0.95f, 0.3f, 0.2f), prod, col: false, yaw: side > 0 ? 180f : 0f, fit: true);
                    }
                }
            }
            // 床に落ちた商品（荒らされた店ほど多い）
            if (!NoGoods) for (int k = 0; k < (stocked ? 3 : 9); k++) { var b = B(o, "dropped", new Vector3((float)r.NextDouble() * len - len / 2f, 0.06f, -depth / 2f - 0.3f - (float)r.NextDouble() * 0.5f), new Vector3(0.22f, 0.12f, 0.16f), prod, col: false, fit: true); b.transform.localRotation = Quaternion.Euler(0f, r.Next(360), 0f); b.name = "d:fallen goods"; }
        }

        // Blender で作ったお手本の棚（bl2_gondola、1 区画 1.00 m、背面が原点で正面は +Z）を並べる。tools/blender/gold_gondola.py
        //   状態：営業当時のまま（stocked）は 無傷か使い古し、荒らされた店は 使い古しか破損。棚板の高さ・奥行きは模型と同じ
        static readonly float[] GH = { 0.55f, 0.92f, 1.29f, 1.62f }, GD = { 0.37f, 0.37f, 0.32f, 0.30f };
        // 本編の金属ラック（幅 1.22・高さ 1.83・奥行き 0.61、正面 +Z）を並べて棚の列にする（ユーザー指示 2026-12-06：ゲームの物を流用）
        //   片面＝背面を +Z（壁）側にして正面は -Z。両面＝背中合わせ 2 列。FP_MALL_VSHELF=0 で前の自作の棚
        static readonly bool VanillaShelf = Environment.GetEnvironmentVariable("FP_MALL_VSHELF") != "0";
        // ラックの棚板（本編の Rack：板 5 枚、上の面の高さ。スタジオ写真から）
        static readonly float[] RackLevels = { 0.15f, 0.56f, 0.97f, 1.37f };
        static readonly bool RackStock = Environment.GetEnvironmentVariable("FP_MALL_RACKSTOCK") != "0";
        static bool GondolaRack(GameObject o, float len, bool both, bool stocked = true)
        {
            // 本編のラックは yaw 0 で長い辺が z。列（x 方向）に並べるので 90 度回す。前後どちらも同じ開いた棚
            int n = Mathf.Max(1, Mathf.FloorToInt((len + 0.05f) / 1.22f)); float mw = 1.22f;
            // play2 1：背中合わせの 2 列を ±0.32 m に置くと、ラックの奥行き（測る）より狭く 30 cm 食い込んでいた → 測った奥行きの半分 + 1 cm
            float half = 0.32f;
            { var pr = P(o, "Rack", 0f, 0f, 90f); if (pr != null) { var pb = LocalBounds(pr.transform, o.transform); if (both) half = Mathf.Max(0.32f, pb.size.z / 2f + 0.01f); mw = Mathf.Max(mw, pb.size.x + 0.01f); Object.DestroyImmediate(pr); n = Mathf.Max(1, Mathf.FloorToInt((len - 0.01f) / mw)); } }   // 列の長さを超えない（隣の棚と 5 cm 重なった）
            foreach (var side in both ? new[] { -1f, 1f } : new[] { -1f })
                for (int k = 0; k < n; k++)
                {
                    float x = -mw * n / 2f + mw * (k + 0.5f), z = both ? side * half : 0f;   // 片面：中心を元の棚の中心に（壁から 4.5 cm。audit_v3：側板に刺さった）
                    var r = P(o, "Rack", x, z, side < 0 ? 270f : 90f);
                    if (r == null) return k > 0;
                    { var lb = LocalBounds(r.transform, o.transform); r.transform.localPosition += new Vector3(x - lb.center.x, 0f, z - lb.center.z); }   // play2 1：ラックの原点が形の真ん中に無く、向きで 8〜10 cm ずれて隣と重なった → 形の真ん中を合わせる
                    // verify（0-2/0-3：空の棚ばかり）：本編の段ボール箱を棚板に並べる（荒らされて所々抜けている）。ラックごとに 1 つのまとまり（固定）
                    if (RackStock)
                    {
                        var rnd = new System.Random(StableHash(o.name) ^ (int)(x * 100f) ^ (int)(side * 7f) ^ (int)(o.transform.position.x * 13f));
                        var st = Child(o, "rack stock"); st.transform.localPosition = new Vector3(x, 0f, z); st.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); var rl = new System.Random(StableHash(o.name) ^ (int)(x * 77f) ^ (int)(side * 5f) ^ 0x5bd1);
                        foreach (var lv in RackLevels)
                            foreach (var sz in new[] { -0.31f, 0.29f })
                                if (rnd.NextDouble() < (stocked ? 0.62 : 0.42)) ShelfGood(st, RackGoods, rnd, lv + 0.012f, sz, side < 0);
                                else ShelfLoot(st, rl, lv + 0.012f, sz, 0.45);   // play3 1：空いた区画に拾える物
                        if (st.transform.childCount == 0) Object.DestroyImmediate(st); else { Settle.Tag(st, "x"); st.transform.SetParent(r.transform, true); }   // play2 11：ラックを後で外すと箱だけ宙に残った → ラックの子に
                    }
                }
            return true;
        }
        static void GondolaBl(GameObject o, Vector3 p, float len, bool both, bool stocked)
        {
            var r = new System.Random((int)(p.x * 100 + p.z * 37 + len * 11));
            int n = Mathf.Max(1, Mathf.RoundToInt(len)); float mw = len / n;
            var prod = Lib.M(ProdSlug, new Color(0.75f, 0.73f, 0.7f), smooth: 0.8f, bump: 0f);
            // 列の両端の側板（塗装した鋼板）と、床に接する陰
            var endMat = Lib.Plain("gondola end panel", new Color(0.56f, 0.55f, 0.52f), 0.25f);
            float d0 = both ? 0.96f : 0.47f, zc = 0f;
            // 側板：塗装の鋼板＋前後の縁の折り返し・上のキャップ・下の黒い巾木（ただの白い板に見えた r34 3/3）と擦れ・汚れ
            var capMat = Lib.Plain("gondola end cap", new Color(0.30f, 0.30f, 0.31f), 0.35f);
            var kickMat = Lib.Plain("gondola end kick", new Color(0.09f, 0.09f, 0.095f), 0.3f);
            foreach (var ex in new[] { -1f, 1f })
            {
                float xe = ex * (len / 2f + 0.012f);
                B(o, "gondola end panel", new Vector3(xe, 0.965f, zc), new Vector3(0.016f, 1.67f, d0 - 0.03f), endMat);
                foreach (var ez in new[] { -1f, 1f }) B(o, "gondola end flange", new Vector3(xe, 0.965f, zc + ez * (d0 / 2f - 0.0075f)), new Vector3(0.024f, 1.67f, 0.015f), endMat, col: false);
                B(o, "gondola end cap", new Vector3(xe, 1.81f, zc), new Vector3(0.028f, 0.02f, d0 + 0.004f), capMat, col: false);
                B(o, "gondola end kick", new Vector3(xe, 0.065f, zc), new Vector3(0.022f, 0.13f, d0), kickMat);
                var nx = new Vector3(ex, 0f, 0f); float xd = xe + ex * 0.0125f;
                Lib.Decal(o, "gen_d_wear", new Vector3(xd, 0.24f, zc + (float)(r.NextDouble() - 0.5) * 0.2f), nx, new Vector2(d0 * 0.9f, 0.25f), 0f, new Color(1f, 1f, 1f, 0.8f), 0f, "d:end panel scuffs");
                Lib.Decal(o, "gen_d_water_stain", new Vector3(xd, 0.9f + (float)r.NextDouble() * 0.5f, zc), nx, new Vector2(d0 * 0.8f, 0.6f), (float)r.NextDouble() * 360f, new Color(1f, 1f, 1f, 0.55f), 0f, "d:end panel stain");
            }
            Lib.Decal(o, "gen_d_contact", new Vector3(0f, 0.002f, zc), Vector3.up, new Vector2(len + 0.35f, d0 + 0.35f), 0f, new Color(1f, 1f, 1f, stocked ? 0.75f : 0.9f), 0f, "d:shelf contact shadow");
            foreach (var side in both ? new[] { -1f, 1f } : new[] { -1f })
            {
                float back = both ? -side * 0.008f : 0.235f;   // 背面の位置（両面は背中合わせ）
                for (int k = 0; k < n; k++)
                {
                    double q = r.NextDouble();
                    int st = stocked ? (q < 0.7 ? 1 : 0) : (q < 0.65 ? 1 : 2);
                    var m = Lib.CC0(o, "bl2_gondola_s" + st, true); if (m == null) continue;
                    float x = -len / 2f + mw * (k + 0.5f);
                    m.transform.localPosition = new Vector3(x, 0f, back); m.transform.localRotation = Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f);
                    m.transform.localScale = new Vector3(mw / 1.014f, 1f, 1f);   // 模型の幅 1.014 m（支柱の外側まで）。隣と重ならない
                    // 商品（棚板の上・底の台の上）。破損した区画の 3・4 段目は落ちているので置かない
                    if (!NoGoods) for (int t = -1; t < GH.Length; t++)
                    {
                        if (st == 2 && t >= 2) continue;
                        float y = t < 0 ? 0.15f : GH[t], d = t < 0 ? 0.44f : GD[t], top = t < 0 ? GH[0] : (t + 1 < GH.Length ? GH[t + 1] : 2.0f);
                        int cells = 3;
                        for (int c = 0; c < cells; c++)
                        {
                            if (r.NextDouble() < (stocked ? 0.35 : 0.8)) continue;
                            float hh = Mathf.Min(0.3f, (top - y) * (0.55f + 0.35f * (float)r.NextDouble()));
                            float dz = t < 0 ? 0.02f : 0.075f;
                            var cpos = new Vector3(x - mw / 2f + mw * (c + 0.5f) / cells, y + hh / 2f + 0.002f, back + side * (dz + d * 0.5f));
                            B(o, "products", cpos, new Vector3(mw / cells * 0.9f, hh, d * 0.8f), prod, col: false, yaw: side > 0 ? 180f : 0f, fit: true);
                        }
                    }
                }
            }
            if (!NoGoods) for (int k = 0; k < (stocked ? 3 : 9); k++) { var b = B(o, "dropped", new Vector3((float)r.NextDouble() * len - len / 2f, 0.06f, -0.55f - (float)r.NextDouble() * 0.5f), new Vector3(0.22f, 0.12f, 0.16f), prod, col: false, fit: true); b.transform.localRotation = Quaternion.Euler(0f, r.Next(360), 0f); b.name = "d:fallen goods"; }
        }

        static GameObject Shop(string name, string type, int layout)
        {
            float SX = 12f, SZ = 16f, H = 5f, f = layout == 0 ? 1f : -1f;
            var cons = new List<(Side, float)> { (Side.W, 0f), (Side.E, -4.5f), (Side.E, 4.5f) };
            var g = Room(name, SX, SZ, H, Zone.Mall, cons);
            var i = I(g);
            // 床は店ごとに違う
            var floor = type switch { "Pharmacy" => (Lib.Alt("ms_dirty_floor_tiles|dirty_tiles"), new Color(0.75f, 0.76f, 0.74f)), "Electronics" => ("laminate_floor", new Color(0.55f, 0.55f, 0.55f)), "Outdoor" => ("oak_wood_planks", new Color(0.6f, 0.55f, 0.48f)), "Apparel" => ("oak_wood_planks", new Color(0.7f, 0.64f, 0.58f)), "Grocery" => ("old_linoleum_flooring_01", new Color(0.7f, 0.7f, 0.66f)), "FoodCourt" => (Lib.Alt("ms_dirty_floor_tiles|terrazzo_tiles"), new Color(0.66f, 0.64f, 0.6f)), _ => ("marble_tiles", new Color(0.6f, 0.6f, 0.58f)) };
            B(g, "shop floor", new Vector3(0f, 0.003f, 0f), new Vector3(SX - 0.4f, 0.006f, SZ - 0.4f), Lib.M(floor.Item1, floor.Item2, smooth: 1.1f), floor.Item1, false);
            ShopShell(g, type, SX, SZ, H);
            Keep(g, -SX / 2f, -1.4f, 2.6f, 1.4f);   // 正面から奥への通り道
            Keep(g, 2.6f, -SZ / 2f, 5f, SZ / 2f);    // 奥の横の通り道（従業員口へ）
            // 正面（W の壁を店の正面に作り替える）：腰壁・ガラス・看板の帯
            foreach (var x in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "wall W").ToList()) Object.DestroyImmediate(x.gameObject);
            float X = -SX / 2f;
            foreach (var s in new[] { -1f, 1f })
            {
                float z0 = s * DoorW / 2f, z1 = s * (SZ / 2f - 0.005f), zc = (z0 + z1) / 2f, w = Mathf.Abs(z1 - z0);
                B(g, "front base", new Vector3(X, 0.3f, zc), new Vector3(0.25f, 0.6f, w), Granite(0.5f), "granite_tile");
                for (int k = 0; k <= 2; k++) B(g, "mullion", new Vector3(X, 1.9f, z0 + s * w * k / 2f), new Vector3(0.12f, 2.6f, 0.1f), DarkSteel, col: false);
                B(g, "front transom", new Vector3(X, 3.25f, zc), new Vector3(0.14f, 0.1f, w), DarkSteel, col: false);
            }
            B(g, "front head", new Vector3(X, (3.3f + H) / 2f, 0f), new Vector3(0.25f, H - 3.3f, SZ - 0.01f), Lib.M("painted_plaster_wall", new Color(0.62f, 0.61f, 0.58f)), "painted_plaster_wall");
            B(g, "sign", new Vector3(X - 0.15f, 4.15f, 0f), new Vector3(0.04f, 0.8f, 4f), Lib.M("gen_sign_" + type), col: false, fit: true, yaw: 0f);
            var u = Child(g, "unit:shop:" + type);
            // ---- 状態 ----
            var open = Child(u, "v:state:open");
            foreach (var s in new[] { -1f, 1f })
            {
                float z0 = s * DoorW / 2f, z1 = s * (SZ / 2f - 0.005f), zc = (z0 + z1) / 2f, w = Mathf.Abs(z1 - z0);
                B(open, "front glass", new Vector3(X, 1.95f, zc), new Vector3(0.03f, 2.7f, w), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.22f)));
                if (Patterns)
                {
                    // ショーウインドウの背板（店の窓から空が見えない：REBUILD_REQUEST 3）。内側にはポスター
                    B(open, "display backing", new Vector3(X + 0.2f, 1.9f, zc), new Vector3(0.04f, 2.6f, w - 0.2f), Lib.M("grey_plaster", new Color(0.42f, 0.41f, 0.39f)), "grey_plaster");
                    for (int pk = 0; pk < 2; pk++) B(open, "poster", new Vector3(X + 0.23f, 1.75f, zc + (pk == 0 ? -1f : 1f) * w / 4f), new Vector3(0.56f, 0.8f, 0.01f), Lib.M("gen_poster_" + (1 + pk), new Color(0.8f, 0.8f, 0.8f)), col: false, fit: true, yaw: 90f);
                }
                Lib.Decal(open, "gen_d_cracked_glass", new Vector3(X - 0.03f, 1.8f, zc + s * 1.2f), Vector3.left, new Vector2(2f, 2f), s * 50f, null, 0f, "d:glass front");
            }
            Fixtures(open, i, type, f, true);
            Litter(open, type, f, true, StableHash(name));
            Loot(open, new Vector3(-3f, 1.0f, -5.4f * f));
            var closed = Child(u, "v:state:closed");
            foreach (var s in new[] { -1f, 1f })
            {
                float z0 = s * DoorW / 2f, z1 = s * (SZ / 2f - 0.005f), zc = (z0 + z1) / 2f, w = Mathf.Abs(z1 - z0);
                B(closed, "front glass", new Vector3(X, 1.95f, zc), new Vector3(0.03f, 2.7f, w), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.22f)));
                B(closed, "whitewash", new Vector3(X + 0.03f, 1.95f, zc), new Vector3(0.01f, 2.7f, w), Lib.DecalMat("gen_d_dust", new Color(0.9f, 0.9f, 0.88f)), col: false, fit: true);
                var sh = Ex(Mdl(closed, Patterns ? "shutter_down" : "shutter_half", new Vector3(X - 0.3f, 0f, zc), 90f, false)); if (sh != null) sh.transform.localScale = new Vector3(w / 3.2f, 1f, 1f);
            }
            B(closed, "notice", new Vector3(X - 0.04f, 1.5f, -DoorW / 2f - 0.6f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M("gen_notice_closed"), col: false, fit: true);
            Fixtures(closed, i, type, f, false);
            Litter(closed, type, f, false, StableHash(name) + 7);
            // 閉店の箱とパレット：什器と重ならない所（audit：棚・ラックにめり込んでいた）
            {
                var occ = BuildOcc(g, i);
                var bc = new List<Vector2>(); foreach (var z in new[] { 4.6f, 3.4f, 5.8f, 2.2f, -2.2f, -3.4f }) foreach (var x in new[] { -1f, -0.4f, 0.2f, 0.8f, 1.4f, 2.0f, 2.6f }) bc.Add(new Vector2(x, z * f));
                for (int k = 0; k < 5; k++) if (Spot(occ, bc, 0.3f, out var c)) P(closed, k % 2 == 0 ? "BoxPortable_B" : "BoxPortable_D", c.x, c.y, k * 33f);
                var pcs = new List<Vector2>(); foreach (var x in new[] { 1.6f, 0.2f, -1.2f, 2.8f }) foreach (var z in new[] { -6.4f, -5.6f, 6.4f }) pcs.Add(new Vector2(x, z * f));
                if (Spot(occ, pcs, 0.65f, out var pc)) P(closed, "Pallet", pc.x, pc.y, 5f);
            }
            var demo = Child(u, "v:state:demo");
            foreach (var s in new[] { -1f, 1f })
            {
                float z0 = s * DoorW / 2f, z1 = s * (SZ / 2f - 0.005f), zc = (z0 + z1) / 2f, w = Mathf.Abs(z1 - z0);
                B(demo, "hoarding", new Vector3(X - 0.1f, 1.6f, zc), new Vector3(0.05f, 3.2f, w), Ply, "plywood");
                B(demo, "hoarding print", new Vector3(X - 0.14f, 1.7f, zc), new Vector3(0.01f, 2.0f, Mathf.Min(4f, w - 0.4f)), Lib.M("gen_hoarding"), col: false, fit: true);
            }
            Demolition(demo, i, f, g);
            // ---- 照明（停電：非常灯、一部のダウンライト、看板の明かり） ----
            GameCeiling(g, H, -SX / 2f + 0.15f, SX / 2f - 0.15f, -SZ / 2f + 0.15f, SZ / 2f - 0.15f, StableHash(name));
            for (float x = -4f; x <= 4f; x += 2.7f) foreach (var z in new[] { -5f, 0f, 5f }) Panel(g, new Vector3(x, H, z), 0);
            float ez = type switch { "Pharmacy" => 2.4f, "Grocery" => -2.4f, "Bank" => 1.2f, "Apparel" => -1.2f, _ => 0f } * f;   // 非常灯の位置を店ごとに（m2：全部同じ位置 3/3）
            var lo = LightOpt(g, "emergency", 3); Emergency(lo, WallPoint(i, Side.E, ez, 3.6f).p, Vector3.left, 10f, 0.9f, true); Emergency(lo, new Vector3(X + 0.3f, 3.6f, 6f), Vector3.right, 7f, 0.5f);
            var lp = LightOpt(g, "partial", 1); Panel(lp, new Vector3(-1.3f, H, 5f * f), 1, 8f, 1.2f); Emergency(lp, WallPoint(i, Side.E, 0f, 3.6f).p, Vector3.left, 8f, 0.7f);
            ExitSign(g, WallPoint(i, Side.E, 4.5f, DoorH + 0.35f).p, Vector3.left); ExitSign(g, WallPoint(i, Side.E, -4.5f, DoorH + 0.35f).p, Vector3.left, false);
            Decay(g, new DecayOpt { Amount = 0.8f, Walls = new[] { Side.N, Side.S, Side.E } });
            Loot(g, new Vector3(4.2f, 0.05f, 6.5f)); Loot(g, new Vector3(-2f, 0.05f, 2.5f * f));
            Chance(g, new Vector3(5.4f, 0f, -7.2f), 270f, 0); Chance(g, new Vector3(5.4f, 0f, 7.2f), 270f, 1);
            CeilingRuin(g, H - CeilDrop, -4f, 4f, -6f, 6f, 3, StableHash(name));
            CeilDrop = 0f;
            // 店内のポスター（棚より上、横の壁）。店の種類ごとの架空ブランド
            {
                int pi = type == "Pharmacy" ? 0 : type == "Grocery" ? 1 : type == "Electronics" ? 2 : 3;
                // 帯にかからず、腰壁の上の端から出ない高さ（帯が腰壁の中なら帯の下、腰壁が高ければその上の端の下、低ければ帯の上の壁）
                var (ch, by) = ShellBand(type);
                float py = by < ch ? by - 0.5f : ch >= 2.4f ? ch - 0.45f : Mathf.Max(2.75f, by + 0.52f);
                foreach (var (px, ps) in new[] { (-3.6f, 1f), (0.6f, 1f), (-1.8f, -1f) })
                    B(g, "poster", new Vector3(px, py, ps * (SZ / 2f - 0.12f)), new Vector3(0.56f, 0.8f, 0.01f), Lib.M("gen_poster_" + (ps < 0 ? 3 : pi), new Color(0.8f, 0.8f, 0.8f)), col: false, fit: true, yaw: ps > 0 ? 180f : 0f);
            }
            P(g, "GarbageBag_A", -4.9f, 7.1f, 20f);   // 正面の隅に残ったごみ
            Spawner(g, new Vector3(1.5f, 0.05f, 0f));
            if (Patterns)
            {
                // 正面（W）がどこにもつながらなかったとき、ガラスの向こうが空にならないよう外に仮囲いを立てる（つながれば plug ごと消える）
                var wp = g.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "plug" && t.parent != null && t.parent.localPosition.x < -SX / 2f + 0.05f);
                if (wp != null)
                {
                    B(wp.gameObject, "front hoarding", new Vector3(0f, H / 2f, 0.45f), new Vector3(SZ + 0.4f, H, 0.06f), Ply, "plywood");
                    B(wp.gameObject, "front hoarding print", new Vector3(2.5f, 1.8f, 0.41f), new Vector3(4.4f, 2.2f, 0.01f), Lib.M("gen_hoarding"), col: false, fit: true, yaw: 180f);
                }
            }
            return g;
        }

        // 店の内装（m2：14 の店の外殻が全部同じ 3/3）：横の壁（N・S）の仕上げ・腰壁・色の帯、天井の下がり壁を種類ごとに

        static (string tex, Color c, float h, Color band, float bandY, bool soffit) ShellStyle(string type) => type switch
        {
                "Pharmacy" => ("painted_plaster_wall", new Color(0.82f, 0.84f, 0.84f), 3.3f, new Color(0.1f, 0.45f, 0.25f), 2.45f, true),
                "Grocery" => ("painted_concrete", new Color(0.72f, 0.72f, 0.68f), 1.3f, new Color(0.55f, 0.12f, 0.08f), 1.35f, false),
                "Electronics" => ("wood_cabinet_worn_long", new Color(0.3f, 0.3f, 0.31f), 3.3f, new Color(0.1f, 0.25f, 0.6f), 3.0f, true),
                "Bank" => ("granite_tile", new Color(0.5f, 0.48f, 0.45f), 1.4f, new Color(0.45f, 0.38f, 0.2f), 1.45f, true),
                "Apparel" => ("oak_wood_planks", new Color(0.62f, 0.55f, 0.47f), 2.6f, new Color(0.12f, 0.12f, 0.12f), 2.65f, false),
                "Outdoor" => ("plywood", new Color(0.6f, 0.55f, 0.45f), 3.0f, new Color(0.15f, 0.32f, 0.18f), 3.05f, false),
                "FoodCourt" => ("dirty_tiles", new Color(0.8f, 0.78f, 0.72f), 2.0f, new Color(0.7f, 0.35f, 0.08f), 2.05f, true),
                _ => ("painted_plaster_wall", new Color(0.7f, 0.7f, 0.7f), 1.2f, new Color(0.3f, 0.3f, 0.3f), 1.25f, false),
            };
        static (float h, float bandY) ShellBand(string type) { var s = ShellStyle(type); return (s.h, s.bandY); }
        static void ShopShell(GameObject g, string type, float SX, float SZ, float H)
        {
            var s = ShellStyle(type);
            var wm = Lib.M(s.tex, s.c, bump: 0.7f); var bm = Lib.Plain("band " + type, s.band, 0.35f);
            // 奥の壁（従業員口の間）：壁の棚 2 段と店のポスター（surface review s2：店の壁が真っ暗で何も無い 3/3）
            float ex = SX / 2f - 0.12f; var shelf = Lib.Plain("wall shelf", new Color(0.36f, 0.35f, 0.33f), 0.3f);
            if (!Patterns && type != "Outdoor") foreach (var y in new[] { 1.15f, 1.65f })   // Outdoor はカヤックのラックがこの壁
            {
                B(g, "wall shelf", new Vector3(ex - 0.17f, y, 0.4f), new Vector3(0.34f, 0.025f, 2.2f), shelf, col: false);
                foreach (var bz in new[] { -0.55f, 1.35f }) B(g, "shelf bracket", new Vector3(ex - 0.12f, y - 0.09f, bz), new Vector3(0.24f, 0.16f, 0.02f), DarkSteel, col: false);
            }
            if (!Patterns && type != "Outdoor") foreach (var rz in new[] { -0.55f, 1.35f }) B(g, "shelf rail", new Vector3(ex - 0.01f, 1.45f, rz), new Vector3(0.015f, 1.1f, 0.03f), DarkSteel, col: false);
            B(g, "wall poster", new Vector3(ex - 0.005f, 2.35f, -2.2f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M("gen_poster_" + (type.Length % 4)), col: false, fit: true, yaw: 0f);
            foreach (var sz in new[] { -1f, 1f })
            {
                float z = sz * (SZ / 2f - 0.115f);
                B(g, "shell clad", new Vector3(0.3f, s.h / 2f, z), new Vector3(SX - 1.2f, s.h, 0.02f), wm, s.tex, false);
                B(g, "shell band", new Vector3(0.3f, s.bandY, z - sz * 0.012f), new Vector3(SX - 1.2f, 0.12f, 0.02f), bm, col: false);
                B(g, "shell skirt", new Vector3(0.3f, 0.06f, z - sz * 0.02f), new Vector3(SX - 1.2f, 0.12f, 0.025f), Lib.Plain("skirt shop", new Color(0.12f, 0.12f, 0.12f), 0.3f), col: false);
                if (s.soffit) B(g, "shell soffit", new Vector3(0.3f, H - 0.35f, sz * (SZ / 2f - 0.5f)), new Vector3(SX - 1.2f, 0.7f, 0.8f), Lib.M("painted_plaster_wall", new Color(0.5f, 0.5f, 0.48f)), "painted_plaster_wall", false);
            }
        }
        // 店の什器（種類ごと）。f = 1 / -1 で配置を z に反転（2 つ目の配置）。stocked = 商品が残っている
        // FIX_REQUEST 6（小型店）：壁一面の背の高い棚（片面の陳列棚 1.8 m）と、中央の両面の棚の列。どれも全身が隠れる大物で、戦利品は棚に湧く
        static void WallRun(GameObject o, float bw, float f, float side, float x0, float x1, bool stocked)
        {
            float z = side * bw * f; Gondola(o, new Vector3((x0 + x1) / 2f, 0f, z), x1 - x0, false, 5, side * f > 0 ? 0f : 180f, stocked);
        }
        static void MidRow(GameObject o, float z, float x0, float x1, bool stocked) => Gondola(o, new Vector3((x0 + x1) / 2f, 0f, z), x1 - x0, true, 5, 0f, stocked);
        static void Fixtures(GameObject o, Info i, string t, float f, bool stocked)
        {
            float bw = i.SZ / 2f - 0.35f;   // 奥の壁ぎわ（z = ±bw）
            RackGoods = t;
            switch (t)
            {
                case "Pharmacy":
                    ProdSlug = "gen_products_rx";
                    Mdl(o, Patterns ? "cash_desk" : "checkout", new Vector3(-3.5f, 0f, -5.6f * f), 90f);
                    B(o, "dispensary counter", new Vector3(1.2f, 0.5f, -5.2f * f), new Vector3(3.6f, 1.0f, 0.7f), Lib.M("wood_cabinet_worn_long", new Color(0.45f, 0.45f, 0.43f)), "wood_cabinet_worn_long");   // 白い無地の箱が白飛び（m2 3/3）
                    B(o, "dispensary top", new Vector3(1.2f, 1.02f, -5.2f * f), new Vector3(3.7f, 0.04f, 0.78f), Lib.M("granite_tile", new Color(0.4f, 0.4f, 0.4f)), "granite_tile", false);
                    Gondola(o, new Vector3(1.2f, 0f, -bw * f), 3.6f, false, 5, f > 0 ? 180f : 0f, stocked);
                    Gondola(o, new Vector3(-2f, 0f, bw * f), 6.5f, false, 5, f > 0 ? 0f : 180f, stocked);
                    Gondola(o, new Vector3(-1.5f, 0f, 3.4f * f), 4.5f, true, 4, 0f, stocked);
                    P(o, "Displayfridge", 2.3f, 6.8f * f, f > 0 ? 180f : 0f);
                    var green = Lib.Glow("cross", new Color(0.15f, 0.7f, 0.35f), stocked ? 2.2f : 0.3f);
                    B(o, "cross h", new Vector3(5.85f, 3.9f, -2.2f * f), new Vector3(0.04f, 0.25f, 0.8f), green, col: false);
                    B(o, "cross v", new Vector3(5.85f, 3.9f, -2.2f * f), new Vector3(0.04f, 0.8f, 0.25f), green, col: false);
                    B(o, "hanging sign", new Vector3(1.2f, 3.8f, -5.2f * f), new Vector3(2.4f, 0.6f, 0.04f), Lib.M("gen_sign_Pharmacy", new Color(0.65f, 0.65f, 0.63f)), col: false, fit: true);
                    B(o, "sign backing", new Vector3(1.2f, 3.8f, -5.2f * f), new Vector3(2.5f, 0.66f, 0.03f), DarkSteel, col: false);
                    foreach (var hx in new[] { 0.2f, 2.2f }) B(o, "sign rod", new Vector3(hx, 4.45f, -5.2f * f), new Vector3(0.015f, 1.1f, 0.015f), DarkSteel, col: false);
                    B(o, "cross box", new Vector3(5.9f, 3.9f, -2.2f * f), new Vector3(0.04f, 0.95f, 0.95f), DarkSteel, col: false);
                    ProdSlug = "gen_products";
                    break;
                case "Electronics":
                    // 店の顔：TV の壁（m1：机とモニターだけでオフィスに見えた 3/3）、ガラスの陳列ケース
                    if (!Patterns) Mdl(o, "tv_wall", new Vector3(-1.6f, 0f, (bw - 0.1f) * f), f > 0 ? 0f : 180f);
                    else
                    {
                        // TV の壁（自作・採点 4）の代わりに、本編の金属ラック 3 台にモニターと TV を載せた展示（物理で棚板に落とす）
                        float tz = (bw - 0.36f) * f, ty = f > 0 ? 180f : 0f;
                        foreach (var sx in new[] { -3.4f, -2.15f, -0.9f }) P(o, "Rack", sx, tz, 90f);
                        // 棚に物理で落とした画面は途中の段に引っかかって棚を突き抜けた（2026-12-11）→ 棚は空け（アイテムの場所）、画面は修理の机に固定で置く
                    }
                    if (Patterns) { WallRun(o, bw, f, -1f, -2.8f, 2.2f, stocked); MidRow(o, 4.0f * f, -3.6f, 0.4f, stocked); MidRow(o, -3.8f * f, -3.6f, 0.4f, stocked); Mdl(o, "tv_island", new Vector3(2.9f, 0f, 0f), 90f); Mdl(o, "tv_island", new Vector3(3.4f, 0f, -4.6f * f), 90f); }   // 床の真ん中に、入口どうしの見通しを切る島（本編のラック）
                    else
                    {
                        for (int k = 0; k < 2; k++) Mdl(o, "display_el", new Vector3(-3f + k * 3f, 0f, -3.6f * f), 0f);
                        for (int k = 0; k < 2; k++) Mdl(o, "display_el", new Vector3(-3f + k * 3f, 0f, 3.6f * f), 0f);   // 白いガラスケースは冷凍庫に見えた（m2 3/3）
                        P(o, "Rack_1m", -4.4f, (bw - 0.2f) * f, f > 0 ? 180f : 0f); Cc(o, "ph_television_02", -4.4f, (bw - 0.3f) * f, f > 0 ? 180f : 0f, 1.0f);
                        P(o, "Rack_1m", 1.6f, -6.8f * f, 0f); Cc(o, "ph_steel_frame_shelves_02", 0.4f, -7.2f * f, f > 0 ? 0f : 180f);
                    }
                    Mdl(o, Patterns ? "cash_desk" : "checkout", new Vector3(-4.2f, 0f, -6.2f * f), Patterns && f < 0f ? 180f : 0f);
                    if (Patterns)
                    {
                        // 修理カウンター（REBUILD_REQUEST 4）：奥の壁ぎわ、分解中のテレビ
                        float rz = (bw - 0.45f) * f;
                        var rc = Child(o, "service counter"); Ex(P(rc, "MeetingTable", 0.8f, rz - 0.1f * f, 90f)); P(o, "Rack", 2.5f, (bw - 0.36f) * f, 90f);   // 本編の机。"repair counter" は禁止の名前で丸ごと消える。大物（棚）から 0.5 m 以内でないと小物として消える
                        Ex(Cc(rc, "ph_television_02", 0.35f, rz - 0.1f * f, f > 0 ? 180f : 0f, 0.76f)); Ex(P(rc, "Monitor_", 1.25f, rz - 0.1f * f, f > 0 ? 90f : 270f, 0.76f));
                    }
                    if (stocked) { P(o, "BoxPortable_E", 1.8f, 5.8f * f, 15f); }
                    break;
                case "Outdoor":
                    if (Patterns) for (int k = 0; k < 5; k++) Ex(P(o, "Rack", -4f + k * 1.24f, bw * f, 90f)); else for (int k = 0; k < 3; k++) P(o, "Metal_Shelf", -4f + k * 1.4f, bw * f, f > 0 ? 180f : 0f);   // 空の骨組みの棚（r35 3/3）→ 商品の載る棚を壁いっぱいに
                    // 店の顔：展示のテントとカヤックのラック（m1：何の店か読めない 3/3）
                    if (Patterns) Tent(o, new Vector3(-1.6f, 0f, 3.4f * f), f > 0 ? 180f : 0f); else Mdl(o, "tent_dome", new Vector3(-1.6f, 0f, 3.4f * f), stocked ? 15f : 40f);
                    Mdl(o, "kayak_rack", new Vector3(5.55f, 0f, 0f), 90f);
                    if (!Patterns) P(o, "Metal_Shelf_Tarped", 1.2f, 7.0f * f, f > 0 ? 180f : 0f);
                    if (Patterns) { WallRun(o, bw, f, -1f, -2.6f, 2.2f, stocked); MidRow(o, -4.0f * f, -3.4f, 0.6f, stocked); Gondola(o, new Vector3(2.6f, 0f, 0f), 2.4f, true, 5, 90f, stocked); }   // 床の真ん中に、入口どうしの見通しを切る島（本編のラック）
                    else { P(o, "Wooden_Crate", -2.5f, -3f * f, 15f); P(o, "Wooden_Crate", -1.4f, -4.2f * f, 80f); P(o, "Barrel_Blue", 1.8f, -6.8f * f); }
                    if (!Patterns) Rack(o, new Vector3(-3.9f, 0f, 4.4f * f), 0f, 1); else { Mdl(o, "garment_rail", new Vector3(3.4f, 0f, -4.6f * f), 90f); Mdl(o, "garment_rail", new Vector3(2.6f, 0f, 4.6f * f), 90f); }   // 上着の吊り台
                    Mdl(o, Patterns ? "cash_desk" : "checkout", new Vector3(-4.2f, 0f, -6.4f * f), Patterns && f < 0f ? 180f : 0f);
                    if (stocked) Mdl(o, "mannequin", new Vector3(-5.2f, 0f, 5.5f * f), 270f);
                    break;
                case "Apparel":
                    if (Patterns) { WallRun(o, bw, f, 1f, -4.2f, -0.2f, stocked); WallRun(o, bw, f, -1f, -2.6f, 2.2f, stocked); Mdl(o, "garment_rail", new Vector3(-2.42f, 0f, 3.9f * f), 0f); Mdl(o, "garment_rail", new Vector3(-0.42f, 0f, 3.9f * f), 180f); Mdl(o, "garment_rail", new Vector3(-1.5f, 0f, 5.75f * f), 180f);
                        Mdl(o, "fold_table", new Vector3(-2.42f, 0f, -3.9f * f), 0f); Mdl(o, "garment_rail", new Vector3(-0.35f, 0f, -3.9f * f), 0f); Mdl(o, "garment_rail", new Vector3(-1.2f, 0f, -5.75f * f), 180f); Mdl(o, "fold_table", new Vector3(3.5f, 0f, -4.4f * f), 90f); Gondola(o, new Vector3(2.9f, 0f, 0f), 2.4f, true, 5, 90f, stocked); }   // 床の真ん中に、入口どうしの見通しを切る島（本編のラック）
                    else
                    {
                        for (int k = 0; k < 3; k++) Rack(o, new Vector3(-3.6f + k * 2.2f, 0f, 3.8f * f), k * 30f, k + 2);
                        Rack(o, new Vector3(-2.4f, 0f, -3.8f * f), 10f, 5);
                    }
                    foreach (var z in new[] { 2.6f, 4.6f, 6.4f }) Mdl(o, stocked ? "mannequin" : "mannequin_broken", new Vector3(-5.3f, 0f, z * f), 270f);
                    P(o, "Curtains", 1.6f, bw * f, f > 0 ? 180f : 0f);
                    Cc(o, "fab_shopping_basket", -1.2f, -5.8f * f, 30f, 0f, false);
                    if (Patterns)
                    {   // 試着室の仕切りの板が 1 枚だけ支えなしで立っていた（2026-12-11 ユーザー指摘）→ 奥の壁についた 2 室：側板 3 枚、上の横木、腰掛け、鏡
                        var fr = Group(o, "fitting room", new Vector3(1.75f, 0f, i.SZ / 2f * f), f > 0 ? 180f : 0f); var wood = Lib.M("wood_cabinet_worn_long", new Color(0.5f, 0.48f, 0.45f));
                        foreach (var sx in new[] { -1.2f, 0f, 1.2f }) B(fr, "fitting side", new Vector3(sx, 1.1f, 0.65f), new Vector3(0.08f, 2.2f, 1.3f), wood, "wood_cabinet_worn_long");
                        B(fr, "fitting header", new Vector3(0f, 2.28f, 1.25f), new Vector3(2.48f, 0.16f, 0.1f), wood, "wood_cabinet_worn_long");
                        foreach (var sx in new[] { -0.6f, 0.6f }) { B(fr, "fitting seat", new Vector3(sx, 0.24f, 0.2f), new Vector3(1.12f, 0.48f, 0.36f), wood, "wood_cabinet_worn_long"); B(fr, "fitting mirror", new Vector3(sx, 1.35f, 0.03f), new Vector3(0.6f, 1.3f, 0.03f), Lib.Plain("mirror", new Color(0.55f, 0.58f, 0.6f), 0.9f), col: false); }
                    }
                    else B(o, "fitting walls", new Vector3(1.6f, 1.2f, (bw - 1.1f) * f), new Vector3(3f, 2.4f, 0.05f), Lib.Plain("partition", new Color(0.45f, 0.43f, 0.4f), 0.3f));
                    if (!Patterns) Mdl(o, "checkout", new Vector3(0.6f, 0f, -4.4f * f), 90f);   // 部屋パターン：床の真ん中のレジは置かない（壁ぎわの 1 台だけ）
                    Mdl(o, Patterns ? "cash_desk" : "checkout", new Vector3(-4.2f, 0f, -6.4f * f), Patterns && f < 0f ? 180f : 0f);
                    break;
                case "Grocery":
                    foreach (var z in new[] { 2.6f, 5.0f }) { P(o, "Shelf_09", -2.6f, z * f, 90f); P(o, "Shelf_09", -0.4f, z * f, 270f); }   // 商品の詰まった棚は使わない（NoGoods）
                    Gondola(o, new Vector3(-1.5f, 0f, -4.6f * f), 4.8f, true, 4, 0f, stocked);
                    P(o, "Displayfridge", 1.8f, 7.0f * f, f > 0 ? 180f : 0f); P(o, "Displayfridge", 0.4f, 7.0f * f, f > 0 ? 180f : 0f);
                    Mdl(o, "checkout", new Vector3(-4.6f, 0f, -2.6f * f), 0f); Mdl(o, "checkout", new Vector3(-4.6f, 0f, -6.2f * f), 0f);
                    P(o, "Trolley", 1.6f, -2.2f * f, 30f);
                    for (int k = 0; k < (stocked ? 3 : 2); k++) Cc(o, "fab_shopping_basket", -4.0f + k * 0.15f, (-4.4f + k * 0.05f) * f, k * 12f, k * 0.12f, k == 0);   // Fab：買い物かご（積んだ物と床に落ちた物）
                    if (!stocked) Cc(o, "fab_shopping_basket", 0.9f, 2.4f * f, 70f, 0f, false);
                    // 壁ぎわの棚、青果の木箱、レジの上の案内板
                    Gondola(o, new Vector3(0.6f, 0f, -bw * f), 3.2f, false, 5, f > 0 ? 180f : 0f, stocked);
                    P(o, "Wooden_Crate", 1.6f, 3.4f * f, 12f); P(o, "Wooden_Crate", 1.7f, 4.4f * f, 80f);
                    if (!stocked) P(o, "Cardboard_Box_C", 0.9f, 3.9f * f, 40f);
                    B(o, "checkout sign", new Vector3(-4.6f, 2.9f, -4.4f * f), new Vector3(0.04f, 0.45f, 2.6f), Lib.M("gen_sign_Grocery", new Color(0.7f, 0.7f, 0.7f)), col: false, fit: true);
                    break;
                case "FoodCourt":
                    // 店の顔：厨房（フライヤー・鉄板・排気フード）（m1：机が数個だけ 3/3）
                    Mdl(o, "food_stall", new Vector3(-2.3f, 0f, (bw - 0.15f) * f), f > 0 ? 0f : 180f);
                    foreach (var tz in new[] { 2.4f, -3.4f }) { Mdl(o, "food_table", new Vector3(1.5f, 0f, tz * f), tz * 9f); Cc(o, "ph_plastic_monobloc_chair_01", 2.1f, (tz + 0.6f) * f, tz * 40f + 120f); }   // 通り道（z ±1.4）は空ける
                    B(o, "serving counter", new Vector3(1.2f, 0.5f, 5.6f * f), new Vector3(4.2f, 1.0f, 0.8f), Lib.M("granite_tile", new Color(0.5f, 0.5f, 0.5f), smooth: 1.4f), "granite_tile");
                    B(o, "menu board", new Vector3(1.8f, 3.2f, bw * f), new Vector3(4.4f, 1.1f, 0.05f), Lib.M("gen_sign_FoodCourt", new Color(0.6f, 0.6f, 0.6f)), col: false, fit: true, yaw: f > 0 ? 180f : 0f);
                    P(o, "SM_Refrigerator_NN", 4.4f, 7.2f * f, f > 0 ? 180f : 0f);
                    for (int k = 0; k < 2; k++) { Mdl(o, "food_table", new Vector3(-3.6f + k * 3f, 0f, -3.6f * f), k * 20f); Mdl(o, "food_table", new Vector3(-3.6f + k * 3f, 0f, 3.2f * f), 10f); }
                    for (int k = 0; k < 2; k++) { Cc(o, "ph_plastic_monobloc_chair_01", -3.6f + k * 3f, -2.6f * f, k * 40f + 170f); Cc(o, "ph_plastic_monobloc_chair_01", -3.0f + k * 3f, 4.3f * f, k * 25f); }
                    P(o, "TrashCan", -4.9f, -6.5f * f); P(o, "GarbageBag_B", -4.6f, -7f * f, 40f);
                    break;
                case "Bank":
                    if (!Patterns) for (int k = 0; k < 3; k++) P(o, "ReceptionTable_straight", -0.5f + k * 1.8f, 3.6f * f, f > 0 ? 180f : 0f);
                    else
                    {
                        // 窓口の列：前板 1 枚に天板が載っただけの形で「物理的におかしい」と指摘（2026-12-11）→ 床まで箱になった窓口カウンター（heroes2.py、自作）に置き換え
                        //   当たりは見える形に合わせる：客側の高い棚板、行員側の机、窓口の仕切り 3 枚
                        var tc = Mdl(o, "teller_counter", new Vector3(1.3f, 0f, 3.7f * f), f > 0 ? 180f : 0f, false);
                        if (tc != null)
                        {
                            void Tb(Vector3 c, Vector3 sz) { var q = new GameObject("teller col"); q.transform.SetParent(tc.transform, false); q.transform.localPosition = c; q.AddComponent<BoxCollider>().size = sz; }
                            Tb(new Vector3(0f, 0.57f, 0.29f), new Vector3(5.26f, 1.14f, 0.36f)); Tb(new Vector3(0f, 0.485f, -0.13f), new Vector3(5.22f, 0.97f, 0.56f));
                            for (int wk = -1; wk <= 1; wk++) Tb(new Vector3(wk * 1.3f, 1.18f, 0f), new Vector3(0.05f, 0.44f, 0.56f));
                            Ex(tc);
                        }
                        foreach (var dx in new[] { -0.2f, 2.8f }) { Ex(P(o, "MeetingTable", dx, 5.4f * f, 90f)); if (!Patterns || (dx > 0f) != (f > 0)) Ex(P(o, "ChairOffice02_black", dx + 0.3f, 4.6f * f, f > 0 ? 200f : 20f)); }   // 窓口の椅子は 1 脚（大物の面積 80% の決まり）
                        Ex(P(o, "Cupboard", 5.1f, (bw - 0.3f) * f, f > 0 ? 270f : 90f)); Ex(P(o, "Cupboard", 3.9f, -(bw - 0.3f) * f, f > 0 ? 90f : 270f));   // 正面は -x：横向きに立ち無地の側面だけが見えていた（r36 3/3）
                          // 書類棚（FileCabinetC は 1.65 m で大物に入らない：census）
                        // 窓口ごとの端末（本編のモニターとキーボード）。カウンターの行員側の天板 0.97 m の上
                        foreach (var wx in new[] { -0.65f, 0.65f, 1.95f, 3.25f }) { Ex(P(o, "Monitor_", wx, 3.76f * f, f > 0 ? 270f : 90f, 0.975f)); Ex(P(o, "Keyboard", wx, 4.0f * f, f > 0 ? 0f : 180f, 0.975f)); }   // 仕切り（1.3 m ごと）の間。模型の正面は +x
                        // 待合：本編の 4 人掛けの椅子 2 列（大物）と鉢植え、並ぶ列のベルト
                        B(o, "sign", new Vector3(1.3f, 2.85f, (i.SZ / 2f - 0.14f) * f), new Vector3(3.4f, 0.85f, 0.04f), Lib.M("gen_sign_Bank", new Color(0.75f, 0.75f, 0.75f)), col: false, fit: true, yaw: f > 0 ? 180f : 0f);   // 窓口の後ろの店名（銀行と分からない r36 3/3）
                        BankLounge(o, new Vector3(1.6f, 0f, -2.6f * f), f > 0 ? 0f : 180f);   // 待合：本編のソファと低い台、鉢植え
                        { var ql = Group(o, "queue line", new Vector3(0.7f, 0f, 1.3f * f), 0f); foreach (var qz in new[] { 0.6f, -0.6f }) BeltRow(ql, qz); Fixed(ql); }   // 並ぶ列：2 列に仕切る
                        Ex(P(o, "MetalDetector", -4.6f, 0f, 90f)); Ex(P(o, "Podium", -4.5f, 1.5f * f, 90f)); Ex(P(o, "Exchanger", -5.4f, -1.7f * f, 90f));   // 入口の金属探知機・警備の立ち台・両替機（本編）
                        Ex(P(o, "PrinterPro", 4.7f, 4.6f * f, 270f));
                    }
                    if (!Patterns) B(o, "teller glass", new Vector3(1.3f, Patterns ? 1.52f : 1.8f, (Patterns ? 3.75f : 3.2f) * f), new Vector3(Patterns ? 5.2f : 5.4f, Patterns ? 1.1f : 1.0f, 0.03f), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.25f)));
                    P(o, "ATM", -5.3f, -3f * f, 90f); P(o, "ATM", -5.3f, -4.4f * f, 90f);
                    P(o, "safe sketchfab animated", 2.2f, bw * f, f > 0 ? 180f : 0f); P(o, Patterns ? "Cupboard" : "LockerRooms", 0f, (Patterns ? bw - 0.3f : bw) * f, f > 0 ? (Patterns ? 270f : 180f) : (Patterns ? 90f : 0f));
                    if (Patterns) Ex(P(o, "Bench_04", -2.6f, -5.8f * f, 90f)); else P(o, "Sofa", -2.6f, -5.8f * f, 0f);   // 待合の大物（census：ソファは低く大物に入らない）
                    if (Patterns)
                    {
                        AdBoard(o, new Vector3(-4.4f, 0f, 5.6f * f), 90f, 2);   // 店内の広告板（大物、正面から見える）
                        // 従業員ロッカーは客の広間に合わない（r35 3/3）
                        // 窓口の奥の書類棚（本編の Shelf_09_Full、採点 7、高さ 2.3 m）：大物の面積 36〜40%（FIX_REQUEST 3）
                        P(o, "SM_Water_cooler_NN", i.SX / 2f - 0.4f, 0.6f * f, 270f); Ex(P(o, "Cupboard", i.SX / 2f - 0.62f, -1.6f * f, 0f));   // 売り場の冊子の棚は銀行に合わない（r34 3/3）
                        // 金庫室の扉（REBUILD_REQUEST 4）：奥の壁の枠と、蝶番で開いた厚い扉。物語は「金庫を狙った戦闘の跡」、扉は全身が隠れる遮蔽物
                        float vx = -3.2f, vz = bw * f;
                        var vm = Lib.M("metal_plate", new Color(0.45f, 0.46f, 0.47f), 1.2f, 1f, 0.6f);
                        B(o, "vault frame top", new Vector3(vx, 2.45f, vz - 0.12f * f), new Vector3(2.6f, 0.5f, 0.24f), vm, "metal_plate");
                        foreach (var sx in new[] { -1.1f, 1.1f }) B(o, "vault frame side", new Vector3(vx + sx, 1.1f, vz - 0.12f * f), new Vector3(0.4f, 2.2f, 0.24f), vm, "metal_plate");
                        B(o, "vault inside", new Vector3(vx, 1.1f, vz - 0.02f * f), new Vector3(1.8f, 2.2f, 0.01f), Lib.Plain("vault inside", new Color(0.08f, 0.08f, 0.085f)), col: false);
                        var hinge = Child(o, "vault door"); hinge.transform.localPosition = new Vector3(vx + 0.9f, 0f, vz - 0.24f * f); hinge.transform.localRotation = Quaternion.Euler(0f, -100f * f, 0f);
                        B(hinge, "vault door slab", new Vector3(-0.9f, 1.1f, 0f), new Vector3(1.8f, 2.15f, 0.4f), vm, "metal_plate");
                        foreach (var wz in new[] { -0.22f, 0.22f }) { B(hinge, "vault wheel", new Vector3(-0.9f, 1.15f, wz), new Vector3(0.7f, 0.07f, 0.05f), DarkSteel, col: false); B(hinge, "vault wheel", new Vector3(-0.9f, 1.15f, wz), new Vector3(0.07f, 0.7f, 0.05f), DarkSteel, col: false); }
                        Settle.Tag(hinge, "x");
                    }
                    break;
            }
        }
        // 服の掛かったハンガーラック（REBUILD_REQUEST 4）。部屋パターンでは、自立する金属の枠と吊るした服で作る
        //   （それまでの模型は壁付けの棚で、床に置くと寝た白い板に見えた：r26 の指摘）
        static void Rack(GameObject o, Vector3 p, float yaw, int seed)
        {
            if (!Patterns) { Mdl(o, "clothes_rack", p, yaw); return; }
            var r = Child(o, "clothes_rack garment"); r.transform.localPosition = p; r.transform.localRotation = Quaternion.identity;
            var frame = Lib.M("metal_plate", new Color(0.35f, 0.36f, 0.37f), 1.2f, 1f, 0.7f);
            foreach (var sx in new[] { -0.8f, 0.8f })
            {
                B(r, "rack upright", new Vector3(sx, 0.78f, 0f), new Vector3(0.035f, 1.52f, 0.035f), frame, "metal_plate", false);
                B(r, "rack foot", new Vector3(sx, 0.03f, 0f), new Vector3(0.05f, 0.05f, 0.55f), frame, "metal_plate", false);
            }
            B(r, "rack bar", new Vector3(0f, 1.52f, 0f), new Vector3(1.66f, 0.03f, 0.03f), frame, "metal_plate", false);
            var cols = new[] { new Color(0.32f, 0.12f, 0.1f), new Color(0.14f, 0.18f, 0.3f), new Color(0.5f, 0.47f, 0.4f), new Color(0.13f, 0.13f, 0.13f), new Color(0.28f, 0.33f, 0.2f), new Color(0.55f, 0.53f, 0.5f) };
            int n = 7 + seed % 4, gone = seed % 3;   // 荒らされて何着か抜かれている
            for (int k = 0; k < n; k++)
            {
                if ((k + seed) % 5 == gone) continue;
                float x = -0.7f + k * 1.4f / (n - 1), h = 0.8f + ((k * 7 + seed) % 3) * 0.12f;
                var c = cols[(k * 3 + seed) % cols.Length];
                B(r, "garment", new Vector3(x, 1.49f - h / 2f, 0f), new Vector3(0.05f, h, 0.46f), Lib.M("plastered_wall_02", c, 0.4f, 0.5f), "plastered_wall_02", false);
                B(r, "hanger", new Vector3(x, 1.5f, 0f), new Vector3(0.01f, 0.03f, 0.4f), frame, col: false);
            }
            B(r, "rack collider", new Vector3(0f, 0.8f, 0f), new Vector3(1.7f, 1.55f, 0.5f), frame).GetComponent<Renderer>().enabled = false;
            r.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Settle.Tag(r, "f");
        }
        // 展示のテント（部屋パターン）：丸い模型は「のっぺりした置き物」に見えた（r27）。布の切妻テントを箱で組む。片側の布は外れて垂れている
        static void Tent(GameObject o, Vector3 p, float yaw)
        {
            var r = Child(o, "tent display"); r.transform.localPosition = p; r.transform.localRotation = Quaternion.identity;
            if (Lib.PartAvailable("bl2_tent_ridge"))   // 板を合わせたテントは採点 3 → 布のたるみ・支柱・張り綱のある模型（heroes2.py、自作）
            {
                Mdl(r, "tent_ridge", Vector3.zero, 0f, false);
                B(r, "tent collider", new Vector3(0f, 0.64f, 0f), new Vector3(1.7f, 1.2f, 2.4f), DarkSteel).GetComponent<Renderer>().enabled = false;
                r.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); Settle.Tag(r, "f"); return;
            }
            float L = 2.4f, W = 1.8f, H = 1.25f, ang = Mathf.Atan2(W / 2f, H) * Mathf.Rad2Deg, side = Mathf.Sqrt(W * W / 4f + H * H);
            var fab = Lib.M("plastered_wall_02", new Color(0.3f, 0.36f, 0.24f), 0.3f, 0.6f); var pole = Lib.M("metal_plate", new Color(0.3f, 0.3f, 0.3f), 1.2f, 1f, 0.7f);
            B(r, "tent groundsheet", new Vector3(0f, 0.006f, 0f), new Vector3(W + 0.3f, 0.012f, L + 0.3f), Lib.Plain("groundsheet", new Color(0.12f, 0.13f, 0.12f), 0.35f), col: false);
            foreach (var sx in new[] { -1f, 1f })
            {
                var pan = B(r, "tent fly", new Vector3(sx * W / 4f, H / 2f + 0.012f, sx > 0 ? -0.25f : 0f), new Vector3(0.025f, side, sx > 0 ? L - 0.5f : L), fab, "plastered_wall_02", false);
                pan.transform.localRotation = Quaternion.Euler(0f, 0f, sx * ang);
                foreach (var ez in new[] { -L / 2f, L / 2f })
                {
                    var a = B(r, "tent pole", new Vector3(sx * W / 4f, H / 2f, ez), new Vector3(0.025f, side, 0.025f), pole, col: false);
                    a.transform.localRotation = Quaternion.Euler(0f, 0f, sx * ang);
                    B(r, "tent stake", new Vector3(sx * (W / 2f + 0.25f), 0.06f, ez), new Vector3(0.02f, 0.12f, 0.02f), pole, col: false);
                }
            }
            B(r, "tent ridge", new Vector3(0f, H + 0.02f, 0f), new Vector3(0.03f, 0.03f, L + 0.1f), pole, col: false);
            // 外れて地面に垂れた布の端（荒らされた展示）
            var flap = B(r, "tent flap", new Vector3(W / 2f + 0.2f, 0.03f, L / 2f - 0.25f), new Vector3(0.6f, 0.02f, 0.5f), fab, "plastered_wall_02", false); flap.transform.localRotation = Quaternion.Euler(0f, 20f, 4f);
            B(r, "tent collider", new Vector3(0f, H / 2f, 0f), new Vector3(W, H, L), pole).GetComponent<Renderer>().enabled = false;
            Mdl(r, "bedroll", new Vector3(0.3f, 0f, L / 2f + 0.9f), 80f, false);   // 引きずり出した寝袋（テントの中だと布にめり込む：audit）
            r.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Settle.Tag(r, "f");
        }
        // 床に散らばる物を店の種類ごとに（m2：どの店も同じ紙吹雪 3/3）。通り道（Keep）は避ける。小物は当たり判定なし
        // 床の散乱：1 個ずつ均等に散らさず、通り道（正面の入口へ逃げた方向）に沿った 2〜3 のかたまりで（PLACEMENT_REQUEST 2-1, 2-2）。物理で落とす
        static void Litter(GameObject o, string t, float f, bool stocked, int seed)
        {
            var r = new System.Random(seed); int groups = stocked ? 2 : 3;
            var cloth = new[] { new Color(0.35f, 0.12f, 0.1f), new Color(0.15f, 0.2f, 0.32f), new Color(0.5f, 0.48f, 0.42f), new Color(0.12f, 0.12f, 0.12f), new Color(0.3f, 0.35f, 0.22f) };
            for (int gi = 0; gi < groups; gi++)
            {
                // 奥（棚の前）から入口（-x）へ：かたまりの中心は通り道の帯（z ±1.2）の上、入口へ近いほど薄く
                float cx = Mathf.Lerp(1.8f, -4.2f, (gi + (float)r.NextDouble() * 0.6f) / groups), cz = U(r, -0.9f, 0.9f);
                var s = Child(o, "set:dropped_goods"); s.transform.localPosition = new Vector3(cx, 0f, cz);
                int n = 5 - gi;
                for (int k = 0; k < n; k++)
                {
                    var c = new Vector3(U(r, -0.5f, 0.5f) - k * 0.12f, 0f, U(r, -0.35f, 0.35f));
                    switch (t)
                    {
                        case "Pharmacy": DBox(s, "pill box", c, new Vector3(0.14f, 0.06f, 0.09f), Lib.M("gen_products_rx"), r, 0.1f); break;
                        case "Grocery": DBox(s, "can box", c, new Vector3(0.2f, 0.12f, 0.15f), Lib.M("gen_products"), r, 0.1f); break;
                        case "Electronics": if (k % 2 == 0) DBox(s, "device box", c, new Vector3(0.45f, 0.1f, 0.32f), Lib.Plain("device box", new Color(0.12f, 0.13f, 0.15f), 0.4f), r, 0.1f); else DBox(s, "cable", c, new Vector3(0.9f, 0.012f, 0.012f), Lib.Plain("cable", new Color(0.05f, 0.05f, 0.05f), 0.3f), r, 0.05f, false); break;
                        case "Apparel": DBox(s, "dropped cloth", c, new Vector3(0.55f, 0.025f, 0.4f), Lib.Plain("cloth " + (k % 5), cloth[(k + gi) % 5], 0.1f), r, 0.05f, false); break;
                        case "FoodCourt": if (k % 2 == 0) DBox(s, "tray", c, new Vector3(0.42f, 0.02f, 0.3f), Lib.Plain("tray", new Color(0.45f, 0.18f, 0.08f), 0.5f), r, 0.05f, false); else Small(s, "PaperCup", c.x, c.z, 0f, true, r); break;
                        case "Bank": Small(s, k % 2 == 0 ? "Papers" : "Paper_On_Floor", c.x, c.z, U(r, 0f, 360f), false, r); break;
                        case "Outdoor": if (k % 3 == 0) DBox(s, "rope coil", c, new Vector3(0.35f, 0.08f, 0.35f), Lib.Plain("rope", new Color(0.55f, 0.42f, 0.2f), 0.2f), r, 0.05f, false); else DBox(s, "dropped cloth", c, new Vector3(0.5f, 0.025f, 0.35f), Lib.Plain("cloth " + (k % 5), cloth[(k + gi) % 5], 0.1f), r, 0.05f, false); break;
                    }
                }
            }
        }
        static void Demolition(GameObject o, Info i, float f, GameObject room)
        {
            if (Patterns) { PalletStack(o, new Vector3(-1f, 0f, 4.2f * f), 0f); PalletStack(o, new Vector3(-1f, 0f, -4.4f * f), 90f); }   // 単独で立つ壁パネルはやめる（2026-12-11 ユーザー指摘）
            else { Mdl(o, "stud_wall_a", new Vector3(-1f, 0f, 4.2f * f), 0f); Mdl(o, "stud_wall_b", new Vector3(-1f, 0f, -4.4f * f), 0f); }
            Mdl(o, "scaffold", new Vector3(1.5f, 0f, 6.6f * f), 0f);
            // 瓦礫は出どころ（天井の穴）と一緒のセットで、什器のない所に（テーブルの脚が瓦礫に沈んでいた：l_09_Shop_Electronics_A）
            P(o, "Pallet", -4f, 6.5f * f, 5f); B(o, "board stack", new Vector3(-4f, 0.32f, 6.5f * f), new Vector3(1.2f, 0.36f, 0.9f), Board, "plastered_wall_02");
            { PlaceSets(room, new DecayOpt(), i.H, new System.Random(StableHash(room.name) ^ 0x51), o, 1, "ceiling_collapse"); }
            B(o, "ceiling stripped", new Vector3(0f, i.H - 0.01f, 0f), new Vector3(i.SX - 1f, 0.01f, i.SZ - 1f), Patterns ? Plenum : Black, col: false);
            WorkLamp(o, new Vector3(-3.5f, 0f, -2f * f), 60f, true, 3.2f);
            Loot(o, new Vector3(-4f, 0.7f, 6.5f * f)); Loot(o, new Vector3(1.5f, 2.1f, 6.6f * f));
        }
    }
}
