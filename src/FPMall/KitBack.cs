using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 改装工事区画（8）・境界部（4）・バックヤード（8）
    public static partial class Kit
    {
        static Material Plastic => Lib.Glass(new Color(0.75f, 0.78f, 0.75f, 0.45f));
        // 養生シート（半透明の垂れ幕、下がめくれている）
        // 更衣室の長椅子：板の座面と鉄の脚（壁のロッカーの前、壁に沿う向き）
        static void LockerBench(GameObject g, Vector3 p)
        {
            var b = Child(g, "locker bench"); b.transform.localPosition = p;
            B(b, "bench seat", new Vector3(0f, 0.44f, 0f), new Vector3(0.34f, 0.04f, 2.0f), Lib.M("wood_cabinet_worn_long", new Color(0.55f, 0.45f, 0.35f)), "wood_cabinet_worn_long");
            foreach (var z in new[] { -0.8f, 0.8f }) B(b, "bench leg", new Vector3(0f, 0.21f, z), new Vector3(0.3f, 0.42f, 0.05f), DarkSteel);
            Settle.Tag(b, "x");
        }
        static void Sheeting(GameObject g, Vector3 a, Vector3 b, float h)
        {
            if (Patterns) return;   // play1 8：謎の透明な板（養生シート）→ なくす
            var d = b - a; float len = d.magnitude; var mid = (a + b) / 2f;
            var s = Patterns ? B(g, "sheeting", mid + new Vector3(0f, h / 2f + 0.06f, 0f), new Vector3(len, h - 0.12f, 0.01f), Plastic, col: false)
                             : B(g, "sheeting", mid + new Vector3(0f, h / 2f + 0.3f, 0f), new Vector3(len, h - 0.6f, 0.01f), Plastic, col: false);
            s.transform.localRotation = Quaternion.LookRotation(Vector3.Cross(d.normalized, Vector3.up));
            if (Patterns)
            {
                // r27「宙に浮いた板」：シートを吊る枠（両端の支柱と上の桁）を見せる
                var rot = Quaternion.LookRotation(Vector3.Cross(d.normalized, Vector3.up));
                foreach (var e in new[] { a, b }) B(g, "sheeting post", e + new Vector3(0f, h / 2f, 0f), new Vector3(0.06f, h, 0.06f), Galv, col: false);
                var rail = B(g, "sheeting rail", mid + new Vector3(0f, h, 0f), new Vector3(len + 0.1f, 0.06f, 0.06f), Galv, col: false); rail.transform.localRotation = rot;
                foreach (var e in new[] { a, b }) B(g, "sheeting foot", e + new Vector3(0f, 0.08f, 0f), new Vector3(0.45f, 0.16f, 0.45f), Lib.M("brushed_concrete", new Color(0.5f, 0.5f, 0.5f)), "brushed_concrete");
            }
            Lib.Decal(g, "gen_d_dust", mid + new Vector3(0f, h / 2f, 0f), Vector3.Cross(d.normalized, Vector3.up), new Vector2(len, h * 0.8f), 0f, new Color(1f, 1f, 1f, 0.6f), 0f, "d:dust sheeting");
        }
        static void Materials(GameObject g, Vector3 p, float yaw, int kind)
        {
            if (Patterns) { Mdl(g, kind == 0 ? "board_pallet" : kind == 1 ? "bag_pallet" : "stud_bundle", p, yaw); return; }   // FIX_REQUEST 3：低い資材の山 → 大物
            var m = Child(g, "materials"); m.transform.localPosition = p; m.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            bool fab = Lib.PartAvailable("ms_wooden_pallet") && Lib.PartAvailable("ms_plywood_l");
            var pal = fab ? Cc(m, "ms_wooden_pallet", 0f, 0f, 90f, 0f, true) : P(m, "Pallet", 0f, 0f, 0f);
            // パレットの上の面に平らな当たり（板の隙間で、載せた板が落ちたり浮いて見えたりしない）
            if (pal != null) { var pb = LocalBounds(pal, pal.transform); var dc = new GameObject("pallet deck"); dc.transform.SetParent(pal.transform, false); var bc = dc.AddComponent<BoxCollider>(); bc.center = new Vector3(pb.center.x, pb.max.y - 0.012f, pb.center.z); bc.size = new Vector3(pb.size.x, 0.02f, pb.size.z); }
            if (kind == 0 && fab)
            {
                // パレットの上に厚みどおりに積む（物理で落とすと板の端が載って浮きになる：audit）
                float y = pal != null ? LocalBounds(pal, m.transform).max.y + 0.001f : 0.15f;
                for (int k = 0; k < 5; k++)
                {
                    var sh = Cc(m, k % 2 == 0 ? "ms_plywood_l" : "ms_panel_drywall_s", 0.02f * k, 0.03f * (k % 3), 90f + k * 2f, 0f, k == 0);
                    if (sh == null) continue;
                    int ti = sh.name.IndexOf(" ~", StringComparison.Ordinal); if (ti >= 0) sh.name = sh.name.Substring(0, ti); Settle.Tag(sh, "t");
                    var sb = LocalBounds(sh, m.transform); sh.transform.localPosition += new Vector3(0f, y - sb.min.y, 0f); y += sb.size.y + 0.001f;
                }
            }
            else if (kind == 0) B(m, "board stack", new Vector3(0f, 0.4f, 0f), new Vector3(1.2f, 0.5f, 0.95f), Board, "plastered_wall_02");
            else if (kind == 1) { for (int k = 0; k < 6; k++) B(m, "cement bag", new Vector3(-0.3f + (k % 2) * 0.6f, 0.22f + (k / 2) * 0.13f, -0.2f + (k / 4) * 0.4f), new Vector3(0.55f, 0.12f, 0.38f), Lib.Plain("bag", new Color(0.55f, 0.5f, 0.42f), 0.1f), col: true); }
            else { for (int k = 0; k < 4; k++) Lib.Tube(m, "stud bundle", new Vector3(0f, 0.2f + k * 0.06f, -0.3f + k * 0.2f), 3f, 0.05f, 0, Galv, true); }
        }

        // ---------- 工事の床（Corridor、6 つなぎ目）：天井をはがした骨組みの階 ----------
        static GameObject WorksFloor(string name, int v)
        {
            float L = 24f, SZ = 18f, H = v == 2 ? 9f : 6f;
            var cons = new List<(Side, float)> { (Side.E, 0f), (Side.W, 0f), (Side.N, -8f), (Side.N, 8f), (Side.S, -8f), (Side.S, 8f) };
            var g = Room(name, L, SZ, H, Zone.Works, cons);
            var i = I(g);
            Keep(g, -L / 2f, -1.6f, L / 2f, 1.6f);
            // 工事の隣でまだ残っている店の区画（北の壁の中央）
            Bay(g, new Vector3(0f, 0f, SZ / 2f - 4f), 9f, 3.8f, 4.4f, Vector3.back); Keep(g, -5f, SZ / 2f - 6f, 5f, SZ / 2f);
            {   // 店の外側の壁が無地だった（2026-12-24）→ 今ある染みの絵を貼る（貼り絵はまとめて描くので重くならない）
                var by = Child(g, "bay outer stains"); float bz = SZ / 2f - 4f;
                foreach (var sx in new[] { -1f, 1f })
                {
                    float bx = sx * 4.706f; var bn = new Vector3(sx, 0f, 0f);
                    Lib.Decal(by, "gen_d_wall_drip", new Vector3(bx, 3.3f, bz + (sx > 0f ? 1.0f : 2.7f)), bn, new Vector2(1.7f, 2.0f), 0f, null, 0f, "d:water passage");
                    Lib.Decal(by, "gen_d_wear", new Vector3(bx, 0.62f, bz + 1.9f), bn, new Vector2(3.5f, 1.2f), 0f, null, 0f, "d:wear wall base");
                    Lib.Decal(by, sx > 0f ? "gen_d_cracks" : "gen_d_mold", new Vector3(bx, 2.1f, bz + (sx > 0f ? 2.8f : 1.1f)), bn, new Vector2(1.5f, 1.5f), 0f, null, 0f, "d:water passage");
                }
            }
            // 天井の構造：梁・ダクト・配線のはしご
            for (float x = -L / 2f + 4f; x < L / 2f; x += 8f) B(g, "beam", new Vector3(x, H - 0.35f, 0f), new Vector3(0.4f, 0.7f, SZ), Lib.M("brushed_concrete", new Color(0.5f, 0.5f, 0.5f)), "brushed_concrete", false);
            DuctRun(g, true, 4f, H - 1.15f, L - 0.2f, H);
            B(g, "cable tray", new Vector3(0f, H - 0.9f, -4.5f), new Vector3(L, 0.06f, 0.4f), Galv, col: false);
            Mdl(g, "cables_a", new Vector3(-4f, H - 0.9f, -4.5f), 0f, false);
            // 柱の列
            foreach (var x in new[] { -8f, 0f, 8f }) foreach (var z in new[] { -5f, 5f }) B(g, "column", new Vector3(x, H / 2f, z), new Vector3(0.6f, H, 0.6f), Lib.M("brushed_concrete", new Color(0.62f, 0.62f, 0.6f)), "brushed_concrete");
            switch (v)
            {
                case 0:   // 骨組み：軽量鉄骨の間仕切りが途中まで
                    if (Patterns) { PalletStack(g, new Vector3(-8f, 0f, 2.9f), 90f); PalletStack(g, new Vector3(8f, 0f, 2.9f), 90f); RollCage(g, new Vector3(-6f, 0f, -6.5f), 0f); PalletStack(g, new Vector3(6f, 0f, -4.5f), 0f); }   // 単独で立つ作りかけの壁は支えがなく浮いて見えた（2026-12-11 ユーザー指摘）
                    else { Lib.Tint(Mdl(g, "stud_wall_a", new Vector3(-8f, 0f, 2.4f), 90f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_b", new Vector3(8f, 0f, 2.4f), 90f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_b", new Vector3(-6f, 0f, -6.5f), 0f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_a", new Vector3(6f, 0f, -4.5f), 90f), 0.62f); }
                    Materials(g, new Vector3(-9.5f, 0f, -3.5f), 10f, 0); Materials(g, new Vector3(10f, 0f, 3.5f), 80f, 1);
                    Mdl(g, "scaffold", new Vector3(2f, 0f, -7.5f), 0f);
                    break;
                case 1:   // はがした店の床：床材をはがした跡、撤去した什器の山
                    if (Patterns && Lib.PartAvailable("bl2_strip_floor")) Lib.Tint(Lib.Model(g, "strip_floor", new Vector3(-4.7f, 0.002f, 3.1f), 0f, 1f, false), 0.5f);   // はがしかけの床（自作）：四角い板の縁が見えていた
                    else B(g, "tile remnant", new Vector3(-6f, 0.004f, 3f), new Vector3(8f, 0.008f, 6f), Lib.M("gen_mall_tile", new Color(0.6f, 0.58f, 0.55f)), "gen_mall_tile", false);
                    Lib.Decal(g, "gen_d_cracks", new Vector3(-2.5f, 0.01f, 3f), Vector3.up, Vector2.one * 3f);
                    // 撤去した什器の山：南の壁ぎわに寝かせて積んだ棚（物理で積む）と、横倒しの冷蔵ケース
                    {
                        var sf = Child(g, "set:stripped_fixtures"); sf.transform.localPosition = new Vector3(1f, 0f, -SZ / 2f + 0.1f);
                        Drop(P(sf, "Shelf_09", -0.6f, 1.2f, 90f), 0f, -90f, 0.05f); Drop(P(sf, "Shelf_09", -3.4f, 1.2f, 96f), 0f, -90f, 0.05f);   // 積むと枠の隙間で浮き（audit）：並べて寝かせる
                        Drop(P(sf, "Displayfridge", 2.6f, 1.0f, 0f), 90f, 0f, 0.05f);
                    }
                    if (Patterns) { Container(g, new Vector3(-10.6f, 0f, -4.6f), 90f); PalletStack(g, new Vector3(10.6f, 0f, 6.2f), 0f); PalletStack(g, new Vector3(10.6f, 0f, 4.9f), 6f); Mdl(g, "scaffold", new Vector3(-6f, 0f, 6.8f), 0f); }
                    if (Patterns)
                    {
                        // verify（0-3/0-4：広い床に遮蔽物が少ない）：本編のパレット積み・発電機・シートを掛けた棚・台車を床の中ほどに
                        PalletStack(g, new Vector3(-4f, 0f, -4.2f), 15f); PalletStack(g, new Vector3(4.5f, 0f, -4.6f), -10f);
                        Ex(P(g, "Generator", -10.4f, 3.4f, 0f)); Ex(P(g, "Rack", 6.6f, 3.4f, 90f)); Ex(P(g, "Trolley", 8.6f, -2.8f, 30f));
                    }
                    else Materials(g, new Vector3(-9f, 0f, -6f), 0f, 2);
                    break;
                case 2:   // 足場のある吹き抜け：高い天井、足場の塔、仮設の床
                    {
                        // 仮設の床は下の足場の上の端に載せ、上の足場はその床の上に立てる（audit：めり込み）
                        var lo = Mdl(g, "scaffold", new Vector3(-6f, 0f, -6.5f), 0f);
                        float top = lo != null ? LocalBounds(lo, g.transform).max.y : 4.1f;
                        B(g, "temp deck", new Vector3(-6f, top + 0.026f, -6.5f), new Vector3(2.2f, 0.05f, 1.2f), Ply, "plywood");
                        Mdl(g, "scaffold", new Vector3(-6f, top + 0.056f, -6.5f), 0f, false);
                    }
                    Mdl(g, "scaffold", new Vector3(9f, 0f, 5f), 90f);
                    Sheeting(g, new Vector3(2f, 0f, -SZ / 2f + 0.5f), new Vector3(2f, 0f, -3f), H * 0.8f);
                    Materials(g, new Vector3(9f, 0f, -6f), 15f, 0); Materials(g, new Vector3(-10f, 0f, 6f), 80f, 1);
                    if (Patterns) { Container(g, new Vector3(-10.6f, 0f, -4.6f), 90f); BoardStack(g, new Vector3(5.5f, 0f, 3.0f), 90f); }
                    break;
            }
            // 現場の生活感：柱に立てかけた石膏ボード、塗料缶、ごみの山、柱の墨出しと落書き、床の養生シート
            {
                var board = Lib.M("plastered_wall_02", new Color(0.6f, 0.59f, 0.56f));
                int vk = 0;
                foreach (var x in new[] { -8f, 0f, 8f }) foreach (var z in new[] { -5f, 5f })
                    {
                        vk++;
                        if (!Patterns) { var bd = B(g, "drywall sheet", new Vector3(x + (Patterns ? 0.568f : 0.55f), Patterns ? 1.177f : 1.2f, z + (z > 0 ? -0.15f : 0.15f)), new Vector3(0.03f, 2.4f, 1.2f), board, "plastered_wall_02", false); bd.transform.localRotation = Quaternion.Euler(0f, 0f, Patterns ? 12f : -12f); }   // 上端を柱に預ける（r27：反対に倒れて浮いて見えた）。エディタで見て不自然なので部屋パターンでは置かない
                        if (vk % 2 == 0) { P(g, "Barrel_Blue", x - 0.7f, z + 0.6f, vk * 40f); P(g, "BoxPortable_B", x + 0.2f, z - (z > 0 ? 0.9f : -0.9f), vk * 25f); }
                        Lib.Decal(g, vk % 3 == 0 ? "gen_d_graffiti" + (vk % 3) : "gen_d_rust_streak", new Vector3(x, 1.4f, z + (z > 0 ? -0.31f : 0.31f)), new Vector3(0f, 0f, z > 0 ? -1f : 1f), new Vector2(0.6f, 1.2f), 0f, null, 0f, "d:combat column mark");
                    }
                P(g, "Garbage_Set_A", -2.4f, -7.6f, 30f); P(g, "Garbage_Set_C", 9.5f, -7.4f, 200f); P(g, "Pallet", -10.6f, 6.8f, 10f);
                if (!Patterns) B(g, "floor sheet", new Vector3(4f, 0.006f, -2.6f), new Vector3(5f, 0.01f, 3f), Lib.Plain("poly sheet", new Color(0.32f, 0.34f, 0.36f), 0.7f), col: false).transform.localRotation = Quaternion.Euler(0f, 8f, 0f);
            }
            Sheeting(g, new Vector3(-L / 2f + 6.5f, 0f, -SZ / 2f + 0.3f), new Vector3(-L / 2f + 10f, 0f, -SZ / 2f + 0.3f), 4f);   // 南の扉（x -8）の前を塞がない（audit：通り道）
            // play2 2：開口に張った黄黒テープ 2 本は支えが無く宙に浮いて見えた → なし
            // 照明：仮設（作業灯と裸電球）か、停電
            var lt = LightOpt(g, "temp", 3);
            WorkLamp(lt, new Vector3(-9f, 0f, 3f), 120f, true); WorkLamp(lt, new Vector3(9f, 0f, -3f), 290f, false);
            StringLights(lt, new Vector3(-L / 2f + 1f, H - 1.4f, -1f), new Vector3(L / 2f - 1f, H - 1.4f, 1f), 9, 0.8f, H);
            var le = LightOpt(g, "emergency", 1); Emergency(le, WallPoint(i, Side.N, 0f, 3.4f).p, Vector3.back, 10f, 0.8f, true); WorkLamp(le, new Vector3(-9f, 0f, 3f), 120f, false, 2f);
            // 部屋パターン：どの照明でも、奥の作業場所に投光器を 1 台（r28：ほとんど真っ黒、見える光源が無い）。全体は暗いまま、一か所だけ明るい
            if (Patterns) WorkLamp(g, new Vector3(v == 2 ? 5f : -5f, 0f, v == 2 ? -6.6f : 6.6f), v == 2 ? 330f : 150f, false, 3f);
            Decay(g, new DecayOpt { Amount = 0.9f, CeilingHoles = false, CeilY = H - 0.7f });
            Loot(g, new Vector3(-9.5f, 0.05f, -3.5f)); Loot(g, new Vector3(4f, 0.05f, 5f)); Loot(g, new Vector3(-3f, 0.05f, -5.5f));
            Chance(g, new Vector3(-11.3f, 0f, 8.3f), 90f, 1);   // r43：白い引き出しは工事現場で浮く→書類棚。資材のパレットと重なっていた（audit）
            Spawner(g, new Vector3(0f, 0.05f, -3f)); Spawner(g, new Vector3(9f, 0.05f, 6f));
            return g;
        }

        // ---------- 工事の部屋（Office_Medium、12 × 16）----------
        static GameObject WorksRoom(string name, int v)
        {
            float SX = 12f, SZ = 16f, H = 5f;
            var cons = new List<(Side, float)> { (Side.W, 0f), (Side.E, -4.5f), (Side.E, 4.5f) };
            var g = Room(name, SX, SZ, H, Zone.Works, cons, ceiling: v == 2);
            var i = I(g);
            if (v != 2) { B(g, "deck", new Vector3(0f, H + 0.1f, 0f), new Vector3(SX, 0.2f, SZ), Lib.M("brushed_concrete", new Color(0.45f, 0.45f, 0.45f)), "brushed_concrete", false); DuctRun(g, false, 0f, H - 0.95f, SZ - 0.2f, H); }
            Keep(g, -SX / 2f, -1.4f, 2.6f, 1.4f); Keep(g, 2.6f, -SZ / 2f, 5f, SZ / 2f);
            // 入口（W）：仮囲いの開口
            B(g, "hoarding frame", new Vector3(-SX / 2f - 0.1f, DoorH + 0.15f, 0f), new Vector3(0.1f, 0.3f, DoorW + 0.3f), Ply, "plywood", false);
            B(g, "keepout", new Vector3(-SX / 2f + 0.11f, 1.6f, -DoorW / 2f - 0.5f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M("gen_notice_keepout"), col: false, fit: true, yaw: 180f);
            switch (v)
            {
                case 0:   // 間仕切り途中の部屋
                    if (Patterns) { PalletStack(g, new Vector3(-0.9f, 0f, 3.7f), 0f); RollCage(g, new Vector3(-2.0f, 0f, -2.9f), 0f); RollCage(g, new Vector3(-1.0f, 0f, -2.9f), 0f); Ex(P(g, "Rack", -5.6f, 5.6f, 0f)); PalletStack(g, new Vector3(1.3f, 0f, -5.3f), 90f); }   // 単独で立つ作りかけの壁は支えがなく浮いて見えた（2026-12-11 ユーザー指摘）
                    else { Lib.Tint(Mdl(g, "stud_wall_a", new Vector3(-1.5f, 0f, 3.6f), 0f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_b", new Vector3(-1.5f, 0f, -3.6f), 0f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_a", new Vector3(-4f, 0f, 5.8f), 90f), 0.62f); Lib.Tint(Mdl(g, "stud_wall_b", new Vector3(1f, 0f, -5.8f), 90f), 0.62f); }
                    if (!Patterns) { Materials(g, new Vector3(-4.2f, 0f, -6.5f), 0f, 2); Materials(g, new Vector3(0.5f, 0f, 6.8f), 90f, 0); }   // 部屋パターンの資材は config/room_fixes.json
                    Mdl(g, "scaffold", new Vector3(-3.5f, 0f, 1.8f), 90f);
                    if (Patterns)
                    {   // 追加依頼 1-3：探せる家具が 1 つもなかった。工事の道具箱の棚・ロッカー・木箱を壁ぎわに（本編のモデル）
                        Ex(P(g, "Rack", -5.6f, -3.4f, 0f)); Ex(P(g, "Rack_A", -5.6f, -5.2f, 0f)); Ex(P(g, "Metal_Shelf", 0.2f, -7.4f, 0f));
                    }
                    break;
                case 1:   // 資材置き場
                    if (!Patterns) for (int k = 0; k < 3; k++) { Materials(g, new Vector3(-4f + k * 2.2f, 0f, 6.4f), 0f, k); Materials(g, new Vector3(-4f + k * 2.2f, 0f, -6.4f), 0f, (k + 1) % 3); }
                    P(g, "Barrel_Blue", 1.6f, 4.5f); P(g, "Barrel_Blue", 2f, 5f, 30f); P(g, "SM_Bucket_01", 1.2f, -4f); if (!Patterns) P(g, "SM_Cables_04", -1.5f, 2.6f, 20f);
                    P(g, "Rack", -5.6f, 3.2f, 0f); P(g, "Rack", -5.6f, -3f, 0f);
                    // CC0：台車・発電機・ボンベ・携行缶・道路の柵（工事の現場らしさ）
                    Cc(g, "ph_tool_cart", 2.6f, 1.2f, 75f); Cc(g, "ph_portable_generator", 3.2f, -2.4f, 200f); Cc(g, "ph_propane_tank", 2.9f, -3.3f, 10f); Cc(g, "ph_propane_tank", 3.3f, -3.5f, 60f);
                    Cc(g, "ph_metal_jerrycan", 1.1f, -3.4f, 30f); Cc(g, "ph_concrete_road_barrier_02", -1.2f, 0.4f, 90f);
                    if (Patterns)
                    {
                        // verify：資材置き場の中ほどが空いていた。本編のパレット積みと棚を足す
                        PalletStack(g, new Vector3(-2.6f, 0f, 3.6f), 0f); PalletStack(g, new Vector3(-2.4f, 0f, -3.4f), 8f);
                        Ex(P(g, "Rack", -5.6f, -5.0f, 0f)); Ex(P(g, "Rack_A", -5.6f, 5.0f, 0f));
                    }
                    break;
                case 2:   // 現場事務所：工程表・図面の机、ロッカー、休憩の机
                    B(g, "plan table", new Vector3(-2f, 0.85f, 5.5f), new Vector3(2.4f, 0.05f, 1.2f), Ply, "plywood");
                    foreach (var dx in new[] { -3.1f, -0.9f }) foreach (var dz in new[] { 5f, 6f }) B(g, "trestle", new Vector3(dx, 0.42f, dz), new Vector3(0.06f, 0.84f, 0.06f), Galv);
                    B(g, "drawings", new Vector3(-2f, 0.88f, 5.5f), new Vector3(1.8f, 0.005f, 0.9f), Lib.M("gen_hoarding", new Color(0.7f, 0.75f, 0.85f)), col: false, fit: true);
                    B(g, "schedule board", new Vector3(-1f, 1.7f, SZ / 2f - 0.12f), new Vector3(3.2f, 1.4f, 0.04f), Lib.M("gen_notice_keepout", new Color(0.8f, 0.8f, 0.8f)), col: false, fit: true, yaw: 180f);
                    P(g, "Locker", -5.6f, -3f, 90f); P(g, "Locker", -5.6f, -3.6f, 90f); P(g, "Locker", -5.6f, -4.2f, 90f);
                    Mdl(g, "food_table", new Vector3(0.5f, 0f, -4.5f), 90f); P(g, "Service_Lamp", 1.6f, 6.6f, 200f);
                    Cc(g, "ph_plastic_monobloc_chair_01", -0.5f, -4.4f, 80f); Cc(g, "ph_plastic_monobloc_chair_01", 1.6f, -4.9f, 250f);
                    Cc(g, "ph_metal_office_desk", 3.6f, 5.6f, 180f); Cc(g, "ph_television_02", 3.3f, 5.7f, 170f, 0.79f, false);
                    Chance(g, new Vector3(-5.4f, 0f, 2.6f), 90f, 1);
                    break;
                case 3:   // はがした店：床も天井もない、むき出しのコンクリート
                    B(g, "old sign band", new Vector3(-SX / 2f + 0.15f, 4.1f, 4.5f), new Vector3(0.05f, 0.7f, 4f), Lib.M("gen_sign_Electronics", new Color(0.35f, 0.35f, 0.35f)), col: false, fit: true);
                    // はがした店に残った空の棚（北の壁ぎわに立てたまま）とショーケース（西の壁ぎわ）。斜めに転がった棚とマネキンは撤去（PLACEMENT_REQUEST 1）
                    P(g, "Shelf_09", -3.8f, SZ / 2f - 0.45f, 180f); P(g, "Shelf_09", -1.6f, SZ / 2f - 0.45f, 180f);
                    Mdl(g, "display_case", new Vector3(-SX / 2f + 0.7f, 0f, 4.2f), 90f);
                    Materials(g, new Vector3(1.4f, 0f, 6.5f), 0f, 2);
                    break;
                case 4:   // 解体中：壁を壊した跡、瓦礫の山、ブレーカー
                    // 壊した壁（出どころ）の足元に崩れたブロック
                    {
                        var wb = Child(g, "set:wall_breach");
                        B(wb, "half wall", new Vector3(-1.5f, 0.7f, 2.8f), new Vector3(4f, 1.4f, 0.2f), Lib.M("concrete_block_wall", new Color(0.75f, 0.74f, 0.7f)), "concrete_block_wall");
                        Vary(Mdl(wb, "rubble_a", new Vector3(-2.2f, 0f, 4.4f), 10f), wb, new Vector3(-2.2f, 0f, 4.4f), new System.Random(41));
                        Vary(Mdl(wb, "rubble_b", new Vector3(-3.6f, 0f, 4.9f), 70f), wb, new Vector3(-3.6f, 0f, 4.9f), new System.Random(42));
                        var wb2 = Child(g, "set:wall_breach");
                        B(wb2, "half wall 2", new Vector3(-0.5f, 1.2f, -2.8f), new Vector3(3f, 2.4f, 0.2f), Lib.M("concrete_block_wall", new Color(0.75f, 0.74f, 0.7f)), "concrete_block_wall");
                        Vary(Mdl(wb2, "rubble_a", new Vector3(-0.6f, 0f, -5.1f), 200f), wb2, new Vector3(-0.6f, 0f, -5.1f), new System.Random(43));
                    }
                    P(g, "SM_Bucket_01", 1.6f, 1.2f); P(g, "Wheelbarrow", 1.2f, -6.4f, 40f);
                    Lib.Decal(g, "gen_d_dust", new Vector3(-1f, 0.01f, 0f), Vector3.up, Vector2.one * 6f);
                    break;
            }
            WorksShell(g, v, SX, SZ, H);
            var lt = LightOpt(g, "temp", 3); WorkLamp(lt, new Vector3(-4.5f, 0f, -1.5f), 70f, true); if (v == 0 || v == 1 || v == 4) { var bu = Child(g, "bulb hanging"); B(bu, "bulb cable", new Vector3(1.5f, H - 0.6f, 4f), new Vector3(0.015f, 1.2f, 0.015f), DarkSteel, col: false); B(bu, "bulb", new Vector3(1.5f, H - 1.25f, 4f), new Vector3(0.09f, 0.12f, 0.09f), Lib.Glow("bulb", new Color(1f, 0.78f, 0.5f), 2.5f), col: false); Lib.Lamp(bu, new Vector3(1.5f, H - 1.4f, 4f), new Color(1f, 0.78f, 0.5f), 5f, 0.6f); } if (v == 0 || v == 1) StringLights(lt, new Vector3(-SX / 2f + 0.6f, H - 0.9f, -6f * (v == 0 ? 1f : -1f)), new Vector3(SX / 2f - 1f, H - 0.9f, 6f * (v == 0 ? 1f : -1f)), 7, 0.4f, H);   // m2：どの工事部屋も同じ電球の列 3/3
            if (v == 2) { var tb = Child(lt, "office tube"); foreach (var tz in new[] { -3f, 3f }) { B(tb, "tube", new Vector3(-1f, H - 0.4f, tz), new Vector3(1.2f, 0.04f, 0.08f), Lib.Glow("tube", Cool, 2.5f), col: false); Lib.Lamp(tb, new Vector3(-1f, H - 0.8f, tz), Cool, 7f, 0.7f); } }
            if (v == 3) WorkLamp(lt, new Vector3(1.8f, 0f, 5.6f), 200f, false, 2.4f);
            var le = LightOpt(g, "emergency", 1); Emergency(le, WallPoint(i, Side.N, 0f, 3.2f).p, Vector3.back, 9f, 0.8f, true);
            Decay(g, new DecayOpt { Amount = 0.9f, CeilingHoles = v == 2, Camp = v != 2 });
            Loot(g, new Vector3(-4f, 0.05f, 2f)); Loot(g, new Vector3(1.5f, 0.05f, -6.5f)); Loot(g, new Vector3(-4.2f, 0.05f, -6.5f));
            Spawner(g, new Vector3(1.2f, 0.05f, 0f));
            return g;
        }

        // 工事部屋の壁（m2：5 つの部屋の外殻が同じ 3/3）：種類ごとに横の壁（N・S）の仕上げを変える
        static void WorksShell(GameObject g, int v, float SX, float SZ, float H)
        {
            (string tex, Color c, float h) s = v switch
            {
                0 => (Lib.Alt("ms_mudded_drywall|plastered_wall_02"), new Color(0.62f, 0.62f, 0.6f), H),          // 石こうボード張りかけ
                1 => ("plywood", new Color(0.55f, 0.5f, 0.42f), 2.4f),                // 合板の腰壁（資材置き場）
                2 => ("painted_plaster_wall", new Color(0.55f, 0.6f, 0.62f), H),     // 仮の事務所：塗装した壁
                3 => (Lib.Alt("ms_damaged_plaster_wall|concrete_floor_damaged_01"), new Color(0.45f, 0.45f, 0.44f), H),  // はがした店：むき出し
                _ => ("concrete_block_wall", new Color(0.6f, 0.58f, 0.55f), H),      // 解体中：ブロック
            };
            var wm = Lib.M(s.tex, s.c, bump: 0.8f);
            foreach (var sz in new[] { -1f, 1f })
            {
                float z = sz * (SZ / 2f - 0.115f);
                float w = v == 0 ? SX * 0.55f : SX - 1.2f, x = v == 0 ? -SX / 2f + w / 2f + 0.3f : 0.3f;   // 0：途中まで張った
                B(g, "works clad", new Vector3(x, s.h / 2f, z), new Vector3(w, s.h, 0.02f), wm, s.tex, false);
                if (v == 1 || v == 4) Lib.Decal(g, "gen_d_water_stain", new Vector3(sz * 1.5f, 1.2f, z - sz * 0.02f), sz > 0 ? Vector3.back : Vector3.forward, new Vector2(2.5f, 2f));
            }
            // 壁の設備（surface review s2：工事の部屋の壁が無地で暗い 3/3）。ライトの光が当たる凹凸を足す（部屋は暗いまま）
            var red = Lib.Plain("chalk red", new Color(0.5f, 0.1f, 0.08f), 0.1f);
            foreach (var sz in new[] { -1f, 1f })
            {
                float z = sz * (SZ / 2f - 0.2f);
                Lib.Tube(g, "works pipe", new Vector3(0.3f, H - 0.75f, z), SX - 1.4f, 0.14f, 0, Galv);
                Lib.Tube(g, "works conduit", new Vector3(0.3f, H - 1.1f, z - sz * 0.05f), SX - 1.4f, 0.05f, 0, DarkSteel);
                for (float x = -SX / 2f + 1.2f; x < SX / 2f - 0.6f; x += 2.4f)
                    B(g, "pipe bracket", new Vector3(x, H - 0.9f, z + sz * 0.07f), new Vector3(0.05f, 0.5f, 0.06f), DarkSteel, col: false);
                float bx = sz * 2.2f;
                Lib.Tube(g, "conduit drop", new Vector3(bx, (H - 1.1f + 1.45f) / 2f, z - sz * 0.05f), H - 1.1f - 1.45f, 0.05f, 1, DarkSteel);
                B(g, "switch box", new Vector3(bx, 1.35f, z - sz * 0.05f), new Vector3(0.16f, 0.22f, 0.08f), Galv, col: false);
                B(g, "chalk line", new Vector3(0.3f, 1.0f, z + sz * 0.08f), new Vector3(SX - 2f, 0.012f, 0.004f), red, col: false);
            }
            // 東の壁：補修の合板 2 枚（扉の間）
            foreach (var pz in new[] { -1.0f, 0.4f })
                B(g, "patch board", new Vector3(SX / 2f - 0.13f, 1.22f, pz), new Vector3(0.018f, 2.44f, 1.22f), Ply, "plywood", false);
            // 西の壁：内張りの下地（軽量鉄骨の間柱、扉の両側）
            if (v == 0 || v >= 3) foreach (var zs in new[] { -1f, 1f })   // 1・2 は棚とロッカーが西の壁ぎわ
                for (float zz = 1.8f; zz < SZ / 2f - 0.6f; zz += 0.6f)
                    B(g, "lining stud", new Vector3(-SX / 2f + 0.18f, H / 2f, zs * zz), new Vector3(0.1f, H, 0.05f), Galv, col: false);
            if (v == 3) B(g, "slab scar", new Vector3(0f, 0.004f, 0f), new Vector3(SX - 1f, 0.008f, SZ - 1f), Lib.M("concrete_floor_damaged_01", new Color(0.45f, 0.44f, 0.42f)), "concrete_floor_damaged_01", false);
        }

        // ---------- 境界部（Office_Medium、8 × 12）：モール側（W）の仕上げから、奥（E）のバックヤードへ ----------
        static GameObject Border(string name, int v)
        {
            float SX = 9f, SZ = 12f, H = 4.2f;
            var cons = new List<(Side, float)> { (Side.W, 0f), (Side.E, -3.5f), (Side.E, 3.5f) };
            var g = Room(name, SX, SZ, H, v == 3 ? Zone.Works : Zone.Back, cons);
            var i = I(g);
            Keep(g, -SX / 2f, -1.4f, SX / 2f, 1.4f); Keep(g, 1.5f, -SZ / 2f, 3.5f, SZ / 2f);
            // 手前半分はモールの仕上げ（床タイル・明るい壁）
            B(g, "mall tile", new Vector3(-SX / 4f, 0.004f, 0f), new Vector3(SX / 2f, 0.008f, SZ - 0.4f), FloorM(Zone.Mall), "gen_mall_tile", false);
            foreach (var s in new[] { -1f, 1f }) B(g, "mall finish", new Vector3(-SX / 4f, H / 2f, s * (SZ / 2f - 0.11f)), new Vector3(SX / 2f, H, 0.02f), WallM(Zone.Mall), "painted_plaster_wall", false);
            switch (v)
            {
                case 0:   // 仮囲いの開口
                    foreach (var s in new[] { -1f, 1f }) B(g, "hoarding", new Vector3(0f, 1.6f, s * 3.2f), new Vector3(0.06f, 3.2f, SZ / 2f - 3.2f + 2f), Ply, "plywood").transform.localPosition = new Vector3(0f, 1.6f, s * (1.7f + (SZ / 2f - 1.7f) / 2f));
                    B(g, "hoarding print", new Vector3(-0.04f, 1.7f, 4f), new Vector3(0.01f, 2f, 3.6f), Lib.M("gen_hoarding"), col: false, fit: true, yaw: 270f);
                    B(g, "keepout", new Vector3(-0.04f, 1.5f, -2.6f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M("gen_notice_keepout"), col: false, fit: true, yaw: 0f);
                    // 空っぽだった（m1 3/3）：開口の黄黒テープ、工事側の投光器・コンクリートの車止め（遮蔽）・セメント袋
                    // play2 2：開口の黄黒テープは宙に浮いて見えた → なし
                    WorkLamp(g, new Vector3(3.6f, 0f, -4.6f), -40f, true, 2.6f);
                    Cc(g, "ph_concrete_road_barrier", 0.6f, 3.4f, 95f); Cc(g, "ph_concrete_road_barrier_02", 1.0f, -3.0f, 80f);
                    Cc(g, "ph_cement_bag", 3.6f, 4.6f, 20f); Cc(g, "ph_cement_bag", 3.9f, 4.2f, 70f); P(g, "Cone", 0.8f, 1.9f, 0f);
                    break;
                case 1:   // シャッター半開き（くぐる）
                    foreach (var s in new[] { -1f, 1f }) B(g, "shutter wall", new Vector3(0f, H / 2f, s * (1.7f + (SZ / 2f - 1.7f) / 2f)), new Vector3(0.25f, H, SZ / 2f - 1.7f), WallM(Zone.Back), "grey_plaster");
                    B(g, "shutter head", new Vector3(0f, 3.6f, 0f), new Vector3(0.25f, H - 3.0f, 3.4f), WallM(Zone.Back), "grey_plaster");
                    // 自前のシャッター：開口（幅 3.4 m）の両側のレールに収め、腰の高さまで降りた幕と下の框（柱・壁と交差しない）
                    foreach (var s in new[] { -1f, 1f })
                    {
                        B(g, "shutter rail", new Vector3(-0.08f, 1.5f, s * 1.66f), new Vector3(0.1f, 3.0f, 0.08f), DarkSteel, col: false);
                        B(g, "shutter rail lip", new Vector3(-0.08f, 1.5f, s * 1.61f), new Vector3(0.02f, 3.0f, 0.02f), DarkSteel, col: false);
                    }
                    B(g, "shutter box", new Vector3(-0.24f, 2.82f, 0f), new Vector3(0.24f, 0.36f, 3.4f), DarkSteel, col: false);
                    B(g, "shutter curtain", new Vector3(-0.08f, 1.82f, 0f), new Vector3(0.03f, 1.36f, 3.24f), Shutter, "painted_metal_shutter");
                    B(g, "shutter bottom bar", new Vector3(-0.08f, 1.12f, 0f), new Vector3(0.06f, 0.05f, 3.24f), DarkSteel);
                    Lib.Decal(g, "gen_d_rust_streak", new Vector3(-0.1f, 1.8f, 0.8f), Vector3.left, new Vector2(0.6f, 1.2f), 0f);
                    break;
                case 2:   // 従業員用ドア（扉は開いたまま、壁に「関係者以外」）
                    foreach (var s in new[] { -1f, 1f }) B(g, "staff wall", new Vector3(0f, H / 2f, s * (1.2f + (SZ / 2f - 1.2f) / 2f)), new Vector3(0.2f, H, SZ / 2f - 1.2f), WallM(Zone.Back), "grey_plaster");
                    // ゲームの扉（事務所と同じ、蹴破れる）を開口に入れる。扉の型がないときは開いたままの板
                    var sd = Child(g, "doorset"); sd.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    if (!DoorIn(sd, i, 2.4f, H))
                    {
                        B(g, "door head", new Vector3(0f, (2.2f + H) / 2f, 0f), new Vector3(0.2f, H - 2.2f, 2.4f), WallM(Zone.Back), "grey_plaster");
                        var door = B(g, "door leaf", new Vector3(0.5f, 1.05f, 1.15f), new Vector3(1.0f, 2.1f, 0.05f), Lib.Plain("door", new Color(0.35f, 0.38f, 0.4f), 0.35f, 0.3f)); door.transform.localRotation = Quaternion.Euler(0f, 70f, 0f);
                    }
                    B(g, "staff sign", new Vector3(-0.106f, 1.6f, -1.6f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M("gen_notice_closed"), col: false, fit: true, yaw: 0f);
                    // 空っぽだった（m1 3/3）：裏側に掃除用の台車・棚・電気の箱、積んだパレット（遮蔽）
                    Cc(g, "ph_utility_box_01", 0.2f, -2.2f, 90f); P(g, "Trolley", 4.0f, -3.6f, 30f); P(g, "Rack", SX / 2f - 0.4f, -1.8f, 0f);
                    P(g, "Pallet", 0.6f, 3.4f, 10f); P(g, "BoxPortable_B", 0.6f, 3.4f, 20f, 0.15f); P(g, "BoxPortable_D", 0.5f, 3.5f, 60f, 0.55f);
                    Cc(g, "ph_steel_frame_shelves_02", -2.2f, 5.0f, 180f); P(g, "Cone", -1.2f, -1.9f, 30f);
                    break;
                case 3:   // 養生シートの幕
                    Sheeting(g, new Vector3(0f, 0f, -SZ / 2f + 0.3f), new Vector3(0f, 0f, -0.8f), H);   // 重ねた 2 枚の間は 1.6 m あける（audit：通り道）
                    Sheeting(g, new Vector3(0.6f, 0f, 0.8f), new Vector3(0.6f, 0f, SZ / 2f - 0.3f), H);
                    Mdl(g, "scaffold", new Vector3(2.5f, 0f, -4.5f), 90f);
                    break;
            }
            // 消火器は南の壁の消火器ボックスの中（壁に浮いて斜めだった：PLACEMENT_REQUEST 1）
            {
                float cz = -SZ / 2f + WallT / 2f, cx = SX / 2f - 0.75f;
                var cab = Wl(Child(g, "extinguisher cabinet"));
                var red = Lib.Plain("cabinet red", new Color(0.5f, 0.08f, 0.06f), 0.45f, 0.2f);
                B(cab, "cabinet back", new Vector3(cx, 1.12f, cz + 0.01f), new Vector3(0.4f, 0.8f, 0.02f), red);
                foreach (var sx in new[] { -1f, 1f }) B(cab, "cabinet side", new Vector3(cx + sx * 0.19f, 1.12f, cz + 0.13f), new Vector3(0.02f, 0.8f, 0.24f), red, col: false);
                B(cab, "cabinet bottom", new Vector3(cx, 0.73f, cz + 0.13f), new Vector3(0.4f, 0.02f, 0.24f), red);
                B(cab, "cabinet top", new Vector3(cx, 1.51f, cz + 0.13f), new Vector3(0.4f, 0.02f, 0.24f), red, col: false);
                B(cab, "cabinet glass", new Vector3(cx, 1.12f, cz + 0.25f), new Vector3(0.36f, 0.76f, 0.01f), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.18f)), col: false);
                B(cab, "cabinet label", new Vector3(cx, 1.42f, cz + 0.258f), new Vector3(0.3f, 0.08f, 0.004f), Lib.Plain("label white", new Color(0.8f, 0.8f, 0.78f), 0.2f), col: false);
                var ext = Lib.PropOnFloor(_holder, cab, "Extinguisher", new Vector3(cx, 0.74f, cz + 0.13f), 0f);   // ボックスの一部（印なし）
            }
            P(g, "TrashBin", SX / 2f - 0.5f, 5.4f);
            // 奥半分の壁（m2：境界部の壁が無地 3/3）：配管・電線管・巾木の黄黒の帯・水の染み
            {
                var bk = WallM(Zone.Back);
                foreach (var s in new[] { -1f, 1f })
                {
                    float z = s * (SZ / 2f - 0.2f);
                    Lib.Tube(g, "conduit", new Vector3(SX / 4f, H - 0.35f - (s > 0 ? 0f : 0.25f), z), SX / 2f, 0.06f, 0, Galv);
                    Lib.Tube(g, "pipe", new Vector3(SX / 4f, H - 0.7f, z + s * 0.05f), SX / 2f, 0.14f, 0, s > 0 ? Galv : DarkSteel);
                    B(g, "kick stripe", new Vector3(SX / 4f, 0.12f, s * (SZ / 2f - 0.115f)), new Vector3(SX / 2f - 0.2f, 0.24f, 0.015f), Lib.M("gen_tape"), "gen_tape", false);
                    Lib.Decal(g, (v + (s > 0 ? 1 : 0)) % 2 == 0 ? "gen_d_water_stain" : "gen_d_rust_streak", new Vector3(SX / 4f + s * 0.8f, 2.2f, s * (SZ / 2f - 0.13f)), s > 0 ? Vector3.back : Vector3.forward, new Vector2(1.6f, 2.2f));
                }
                Cc(g, "ph_utility_box_01", SX / 2f - 1.2f, SZ / 2f - 0.35f, 180f, 0f, false);
            }
            // 境目のバリケードの名残：パレットと箱、モール側の壁の落書きと貼り紙、ごみ
            P(g, "Pallet", -3.8f, 4.6f, 80f); P(g, "Cardboard_Box_A", -3.6f, -4.8f, 20f); P(g, "BoxOpen", -2.9f, -5.2f, 70f); P(g, "Garbage_Set_B", -2.6f, 3.6f, 140f);
            Lib.Decal(g, "gen_d_graffiti" + (v % 3), new Vector3(-SX / 4f, 1.5f, SZ / 2f - 0.13f), Vector3.back, new Vector2(2.6f, 1.3f), 0f, null, 0f, "d:combat border tag");
            B(g, "poster", new Vector3(-2.4f, 1.7f, -SZ / 2f + 0.13f), new Vector3(0.84f, 1.2f, 0.01f), Lib.M("gen_poster_3", new Color(0.7f, 0.7f, 0.7f)), col: false, fit: true);
            var le = LightOpt(g, "emergency", 3); Emergency(le, WallPoint(i, Side.E, 0f, 2.45f).p, Vector3.left, 8f, 0.8f, true); ExitSign(le, WallPoint(i, Side.W, 3.5f, 3.4f).p, Vector3.right);
            var lp = LightOpt(g, "partial", 1); var tb = Child(lp, "tube"); B(tb, "tube", new Vector3(2.5f, H - 0.06f, 0f), new Vector3(0.05f, 0.03f, 1.2f), Lib.Glow("tube", Cool, 3f), col: false); Lib.Lamp(tb, new Vector3(2.5f, H - 0.4f, 0f), Cool, 7f, 0.9f);
            Decay(g, new DecayOpt { Amount = 1f, Camp = v != 3 });
            Loot(g, new Vector3(3f, 0.05f, -4.5f)); Loot(g, new Vector3(-3f, 0.05f, 4.5f));
            return g;
        }

        // ---------- バックヤード（Office_Thin：行き止まり、つなぎ目は N に 1 つ） ----------
        static GameObject BackRoom(string name, int v)
        {
            float SX = v == 1 ? 12f : v == 0 ? 6f : 8f, SZ = v == 0 ? 16f : 12f, H = v == 1 ? 5.5f : 3.6f;
            var g = Room(name, SX, SZ, H, Zone.Back, new List<(Side, float)> { (Side.N, 0f) });
            var i = I(g);
            Keep(g, -1.6f, -SZ / 2f + 1f, 1.6f, SZ / 2f);
            // 腰から下の塗装と配管（全部屋共通）
            // 部屋ごとに腰壁を変える（m1：裏方の部屋が全部同じ 2/3）。トイレはタイル 2 m、倉庫・機械室はむき出し、他は塗装の色違い
            var (wsTex, wsCol, wsH) = v switch { 5 => ("dirty_tiles", new Color(0.72f, 0.74f, 0.72f), 2.0f), 2 or 3 => ("", Color.white, 0f), 4 => ("concrete_block_wall", new Color(0.55f, 0.6f, 0.72f), 1.2f), 7 => ("concrete_block_wall", new Color(0.72f, 0.66f, 0.52f), 1.2f), _ => ("concrete_block_wall", new Color(0.62f, 0.72f, 0.66f), 1.2f) };
            if (wsH > 0f) { var paint = Lib.M(wsTex, wsCol, bump: 0.6f); foreach (var s in new[] { -1f, 1f }) B(g, "wainscot", new Vector3(s * (SX / 2f - 0.11f), (wsH + 0.125f) / 2f, 0f), new Vector3(0.02f, wsH - 0.125f, SZ), paint, wsTex, false); /* play2 4：幅木と前の面が同じ平面でちらついた → 幅木の上から */ }
            Lib.Tube(g, "pipe red", new Vector3(SX / 2f - 0.4f, H - 0.25f, 0f), SZ, 0.14f, 2, Lib.M("rusty_painted_metal", new Color(0.6f, 0.32f, 0.3f)));
            Lib.Tube(g, "pipe grey", new Vector3(SX / 2f - 0.7f, H - 0.2f, 0f), SZ, 0.1f, 2, Steel);
            // 吊り天井（配管の下）：格子の天井板。何か所か外れて垂れている
            if (v != 1 && v != 3)   // 機械室は天井を張らない（配管とダクトがむき出し）
            {
                GameCeiling(g, H - 0.45f, -SX / 2f + 0.12f, SX / 2f - 0.12f, -SZ / 2f + 0.12f, SZ / 2f - 0.12f, StableHash(name), 0.1f);   // ゲームの吊り天井（配管の下）
                if (CeilDrop == 0f) B(g, "drop ceiling", new Vector3(0f, H - 0.45f, 0f), new Vector3(SX - 0.25f, 0.02f, SZ - 0.25f), Lib.M("gen_ceiling_grid", new Color(0.55f, 0.55f, 0.53f)), "gen_ceiling_grid", false);
                CeilDrop += 0.45f;
            }
            if (Patterns && (v == 1 || v == 3))
            {
                // 吊り天井のない部屋（r27：天井が真っ黒で、設備が闇に浮いて見えた）：打ち放しの床版の下面と、壁ぎわの梁を見せる
                var deck = Lib.M("brushed_concrete", new Color(0.46f, 0.46f, 0.45f));
                B(g, "deck soffit", new Vector3(0f, H - 0.005f, 0f), new Vector3(SX - 0.2f, 0.01f, SZ - 0.2f), deck, "brushed_concrete", false);
                foreach (var sx in new[] { -1f, 1f }) B(g, "edge beam", new Vector3(sx * (SX / 2f - 0.15f), H - 0.25f, 0f), new Vector3(0.18f, 0.5f, SZ - 0.2f), deck, "brushed_concrete", false);
                Lib.Decal(g, "gen_d_water_stain", new Vector3(SX * 0.2f, H - 0.012f, -SZ * 0.15f), Vector3.down, new Vector2(2.6f, 2.2f), 30f, null, 0f, "d:water soffit");
                Lib.Decal(g, "gen_d_mold", new Vector3(-SX * 0.25f, H - 0.013f, SZ * 0.25f), Vector3.down, new Vector2(1.8f, 1.6f), 0f, null, 0f, "d:water soffit mold");
            }
            switch (v)
            {
                case 0:   // 従業員通路（行き止まり、扉の並び）
                    for (int k = 0; k < 3; k++) { B(g, "side door", new Vector3(-SX / 2f + 0.12f, 1.05f, -4f + k * 4f), new Vector3(0.05f, 2.1f, 1f), Patterns ? Lib.Plain("service door", new Color(0.25f, 0.29f, 0.31f), 0.42f, 0.2f) : Lib.M("rusty_painted_metal", new Color(0.42f, 0.5f, 0.55f), smooth: 0.6f), Patterns ? null : "rusty_painted_metal"); if (Patterns) ServiceDoor(g, new Vector3(-SX / 2f + 0.145f, 0f, -4f + k * 4f)); B(g, "door frame", new Vector3(-SX / 2f + 0.11f, 1.1f, -4f + k * 4f), new Vector3(0.04f, 2.25f, 1.15f), DarkSteel, col: false); B(g, "door kick plate", new Vector3(-SX / 2f + 0.15f, 0.15f, -4f + k * 4f), new Vector3(0.01f, 0.25f, 0.95f), Steel, col: false); }
                    P(g, "Trolley", 1.8f, -3f, 0f); P(g, "Rack", 2.4f, 3f, 0f); P(g, "TrashBin", -2.3f, -6.8f); P(g, "GarbageBag_A", -1.8f, -6.4f, 60f);
                    // 通路の途中の物：積んだ段ボール、置き去りの椅子、ロッカー、消火栓、天井の蛍光灯（1 本だけ点いている）
                    P(g, "Cardboard_Box_A", 2.4f, -0.8f, 10f); P(g, "Box_Cardboard", 2.5f, -0.1f, 35f); P(g, "BoxOpen", 2.2f, 0.6f, 80f);
                    if (Cc(g, "ms_office_chair_old", -2.0f, 1.8f, 120f) == null) P(g, "Chair_02_B", -2.1f, 1.8f, 120f); P(g, "Locker", 2.65f, 6.2f, 270f); P(g, "FireHoseReel", -2.85f, 6f, 90f);
                    Cc(g, "ph_utility_box_01", -2.75f, -3.0f, 90f); if (Patterns) { OnWall(g, "Electric_Panel", Side.E, -3.4f, 1.2f); OnWall(g, "Pipe_Set_A", Side.E, 4.9f, 0.5f); OnWall(g, "StandpipeCover_LG", Side.E, -0.9f, 0.7f); foreach (var py in new[] { 2.9f, 3.02f, 3.14f }) Lib.Tube(g, "conduit", new Vector3(SX / 2f - 0.16f, py, 0f), SZ - 0.2f, 0.05f, 2, Galv); Lib.Tube(g, "pipe", new Vector3(-SX / 2f + 0.22f, 3.05f, 0f), SZ - 0.2f, 0.13f, 2, Lib.M("rusty_painted_metal", null)); }   // 業務の通路らしい配管・盤（r35 3/3） Cc(g, "ph_power_box_01", 2.6f, -5.0f, 270f);
                    P(g, "Papers", -2.0f, -1.5f, 40f); P(g, "PaperStack_A", 2.3f, 3.9f, 15f); if (Patterns) { Ex(P(g, "Metal_Shelf", 2.6f, 1.6f, 270f)); Ex(P(g, "Metal_Shelf_Tarped", 2.35f, -6.6f, 270f)); }   // census 66%：通路の壁ぎわに本編の金属棚
                    for (int k = 0; k < 4; k++) Panel(g, new Vector3(0f, H, -6f + k * 4f), k == 1 ? 1 : k == 2 ? 2 : 0, 6f, 0.8f);
                    for (int k = 0; k < 3; k++) B(g, "door sign", new Vector3(-SX / 2f + 0.14f, 2.45f, -4f + k * 4f), new Vector3(0.01f, 0.3f, 0.42f), Lib.M(k == 1 ? "gen_notice_keepout" : "gen_notice_closed", new Color(0.75f, 0.75f, 0.72f)), col: false, fit: true);
                    break;
                case 1:   // 搬入口：大きなシャッター（降りている）、段差、パレット
                    var sh = Ex(Mdl(g, "shutter_down", new Vector3(0f, 0f, -SZ / 2f + 0.3f), 0f, true)); if (sh != null) sh.transform.localScale = new Vector3(1.6f, 1.2f, 1f);
                    Keep(g, -SX / 2f, -SZ / 2f, SX / 2f, -SZ / 2f + 1.5f);   // シャッター前の段差の帯には置かない
                    B(g, "dock edge", new Vector3(0f, 0.15f, -SZ / 2f + 1.2f), new Vector3(SX - 0.4f, 0.04f, 0.2f), Lib.M("gen_tape"), "gen_tape", false);
                    if (Patterns)
                    {
                        // FIX_REQUEST 6（バックヤード）：コンテナ・パレットの山・カゴ台車の大物で、狭い撃ち合いの区切りを作る
                        Container(g, new Vector3(-SX / 2f + 1.45f, 0f, 0.2f), 90f);
                        PalletStack(g, new Vector3(4.9f, 0f, -3.2f), 0f); PalletStack(g, new Vector3(4.9f, 0f, -1.85f), 4f); PalletStack(g, new Vector3(3.55f, 0f, -3.2f), -3f);
                        RollCage(g, new Vector3(2.5f, 0f, 1.2f), 90f); RollCage(g, new Vector3(2.5f, 0f, 2.1f), 94f); RollCage(g, new Vector3(3.55f, 0f, 1.6f), 15f);
                        P(g, "Dumpster", -3.6f, 4.8f, 0f);
                        Cc(g, "ms_pallet_racking", SX / 2f - 0.6f, 4.5f, 270f); Cc(g, "ms_pallet_racking", SX / 2f - 0.6f, 2.9f, 270f);
                        P(g, "ElectricBox", SX / 2f - 0.2f, -1.5f, 270f, 0.5f);
                        break;
                    }
                    for (int k = 0; k < 3; k++) { P(g, "Pallet", -4f + k * 2.2f, -2f, k * 7f); P(g, "BoxPortable_B", -4f + k * 2.2f, -2f, k * 30f, 0.15f); }
                    P(g, "Trolley", 4f, 2f, 60f); P(g, "Barrel_Blue", -5.2f, 4f);
                    // ゲームのごみ収集箱・コーン・床の養生板・電気の箱
                    P(g, "Dumpster", -4.7f, 1.6f, 90f); P(g, "Cone", 2.6f, -3.6f, 0f);
                    Cc(g, "ms_trash_bag_pack", -4.6f, 3.2f, 70f, 0f, false); Cc(g, "ms_pallet_racking", SX / 2f - 0.6f, 4.5f, 270f); Cc(g, "ms_pallet_racking", SX / 2f - 0.6f, 2.9f, 270f); Cc(g, "ms_wooden_pallet", 3.4f, 5.6f, 20f); P(g, "Cone", 3.4f, -3.9f, 40f);
                    P(g, "ElectricBox", SX / 2f - 0.2f, -1.5f, 270f, 0.5f); P(g, "GarbageBag_B", -4.4f, 3.1f, 30f);
                    break;
                case 2:   // 倉庫
                    for (int k = 0; k < 3; k++) { P(g, "Rack", -SX / 2f + 0.5f, -4f + k * 3f, 0f); if (Cc(g, "ms_rusty_metal_shelf", SX / 2f - 0.45f, -4f + k * 3f, 270f) == null) P(g, "Metal_Shelf", SX / 2f - 0.5f, -4f + k * 3f, 270f); }
                    Cc(g, "ms_cardboard_box", 0.8f, -2.0f, 30f, 0f, false); Cc(g, "ms_plastic_crate", -1.2f, -4.6f, 15f); Cc(g, "ms_plastic_crate", -1.15f, -4.6f, 40f, 0.26f);
                    P(g, "Pallet", 0f, -4.5f, 3f); P(g, "BoxPortable_D", 0.2f, -4.3f, 20f, 0.15f);
                    // CC0 の鉄の棚（中央の列）と段ボール
                    Cc(g, "ms_pallet_racking|ph_steel_frame_shelves_03", 0f, 1.5f, 0f); Cc(g, "ms_pallet_racking|ph_steel_frame_shelves_03", 0f, 4.2f, 180f);
                    Cc(g, "ph_cardboard_box_01", 0.6f, -2.6f, 20f); Cc(g, "ph_cardboard_box_01", 0.9f, -2.2f, 75f); Cc(g, "ms_trash_bag_pack|ph_trashbag", -1.0f, -5.2f, 40f);
                    break;
                case 3:   // 機械室
                    if (Patterns) MachineWalls(g, i, H, SZ);
                    P(g, "SM_Ventilation_stack_01a", -2f, -3f); P(g, "Barrel_Blue", -3.2f, 4.4f); P(g, "Barrel_Blue", -2.6f, 4.9f, 40f);
                    // ゲームの発電機・配電盤・制御盤・空調機
                    P(g, "Generator", 2.5f, -3.4f, 90f); P(g, "ElectricBox", -SX / 2f + 0.2f, -0.6f, 90f, 0.5f); P(g, "ElectricBox", -SX / 2f + 0.2f, 0.4f, 90f, 0.5f);
                    P(g, "ControlPanel_01_A", SX / 2f - 0.15f, 4.4f, 270f, 0.9f); P(g, "AirConditioner_A", -2.9f, 1.6f, 90f);
                    Lib.Tube(g, "pipe riser", new Vector3(-SX / 2f + 0.4f, H / 2f, 2f), H, 0.25f, 1, Lib.M("rusty_painted_metal", null), true);
                    var tank = P(g, "UtilitiesBox", 2.6f, 2.4f, 0f); if (tank == null) tank = B(g, "tank", new Vector3(2.6f, 1f, 2.4f), new Vector3(1.6f, 2f, 1.6f), Lib.M("rusty_painted_metal", new Color(0.6f, 0.6f, 0.55f)), "rusty_painted_metal"); if (Patterns) Settle.Tag(tank, "x");   // 本編の配電盤（採点 7）
                    Lib.Lamp(g, Patterns ? new Vector3(1.7f, 1.2f, -3.4f) : new Vector3(0f, 1.2f, -4.5f), new Color(1f, 0.3f, 0.15f), 4f, 0.5f);   // 部屋パターン：発電機の警告灯の光（器具のない光をなくす）
                    // むき出しの天井：ダクトと配管の束、裸電球のケージ灯 1 つ（m1：機械室に見えない）
                    // 天井のダクト：吊り物の印（c）に付け替える。床の物（f）のままだと支えを探して床まで下ろされ、吊りボルトの付いた板が床で傾いていた（r27/r28）
                    foreach (var dz in new[] { -2f, 2.2f }) { var du = P(g, "Duct_SM", -1.5f, dz, 0f, H - 0.6f); if (du != null) { int ti = du.name.IndexOf(" ~", StringComparison.Ordinal); if (ti >= 0) du.name = du.name.Substring(0, ti); Settle.Tag(du, "c"); } }
                    if (!Patterns) Cc(g, "ph_modular_industrial_pipes_01", 1.8f, 0f, 90f, H - 1.1f, false);   // 両端がどこにもつながらず宙に浮いて見えた（r31 3/3）
                    { var cg = Cc(g, "ph_caged_hanging_light", 0.5f, -1.5f, 0f, H - 0.9f, false); if (Patterns && cg != null) cg.transform.localPosition += new Vector3(0f, H - 0.01f - LocalBounds(cg, g.transform).max.y, 0f); } Lib.Lamp(g, new Vector3(0.5f, H - (Patterns ? 1.0f : 1.2f), -1.5f), new Color(1f, 0.75f, 0.45f), 6f, 0.6f, true);
                    break;
                case 4:   // 警備室
                    if (Patterns) SecurityDesk(g, SX, SZ);
                    P(g, "Table_CCTV", 0f, -4.5f, Patterns ? 0f : 180f); P(g, "CCTVMonitor_Mounted_02", 1.5f, -5.6f, 180f, 1.6f); P(g, "LockerRooms", -SX / 2f + 0.3f, 0f, 90f);
                    Chance(g, new Vector3(SX / 2f - 0.5f, 0f, -2f), 270f, 1);
                    // ゲームの事務椅子・書類棚・壁のモニター・時計
                    if (Cc(g, "ms_office_chair_old", 0.4f, -3.6f, 200f) == null) P(g, "ChairOffice02_black", 0.4f, -3.6f, 200f); PDown(g, "Chair_02_B", -1.9f, -2.2f, 60f);
                    P(g, "FileCabinet_01", SX / 2f - 0.3f, 1.2f, 270f); P(g, "FileCabinet_02", SX / 2f - 0.3f, 1.7f, 270f);
                    P(g, "CCTVMonitor_Mounted_01", -1.2f, -5.6f, 180f, 1.6f); P(g, "Clock", -SX / 2f + 0.12f, 2.5f, 90f, 2.3f);
                    if (false) { var lk = P(g, "Locker_01_LG", 0f, 0f, 180f); if (lk != null) { var lb = LocalBounds(lk.transform, g.transform); lk.transform.localPosition += new Vector3(-0.2f - lb.center.x, 0f, SZ / 2f - 0.06f - lb.max.z); } }   // 本編の大型ロッカー（3.5 m・高さ 2.2 m）を奥の壁に（大物の面積 44%：FIX_REQUEST 3）
                    break;
                case 5:   // トイレ（ゲームの便器・個室・洗面台・ハンドドライヤーを使う）
                    foreach (var s in new[] { -1f, 1f }) B(g, "tiles", new Vector3(s * (SX / 2f - 0.12f), 0.9f, 0f), new Vector3(0.02f, 1.8f, SZ), Lib.M("dirty_tiles", new Color(0.8f, 0.8f, 0.78f), smooth: 1.6f), "dirty_tiles", false);
                    for (int k = 0; k < 4; k++)
                    {
                        float z = -SZ / 2f + 1.2f + k * 1.4f;
                        // 個室（ゲームの個室には便器も入っている）。ないときだけ自前の仕切りと便器
                        if (P(g, "ToiletCabin", -SX / 2f + 1.05f, z, 90f) == null) { B(g, "stall", new Vector3(-SX / 2f + 1.2f, 1.0f, z - 0.7f), new Vector3(1.6f, 1.9f, 0.04f), Lib.Plain("stall", new Color(0.42f, 0.46f, 0.47f), 0.4f)); P(g, "Toilet", -SX / 2f + 0.45f, z, 90f); }
                        if (k == 1) P(g, "ToiletPaper", -SX / 2f + 0.9f, z + 0.3f, 30f);
                    }
                    PDown(g, "ToiletDoor", -SX / 2f + 2.6f, -0.9f, 15f, 88f);   // 外れて倒れた個室の扉
                    // 洗面台：壁付けのカウンター（受け金具）、はめ込んだ洗面器、蛇口、給水管と止水栓、排水のトラップ（床に置かれていた：PLACEMENT_REQUEST 1）
                    {
                        float wx = SX / 2f - 0.13f, d = 0.55f, top = 0.86f, cx = wx - d / 2f;
                        var van = Wl(Child(g, "vanity counter"));
                        var stone = Granite(0.62f); var white = Lib.Plain("ceramic", new Color(0.78f, 0.79f, 0.78f), 0.75f);
                        B(van, "counter top", new Vector3(cx, top - 0.02f, 0f), new Vector3(d, 0.04f, 3.4f), stone, "granite_tile");
                        B(van, "counter apron", new Vector3(wx - d + 0.01f, top - 0.1f, 0f), new Vector3(0.02f, 0.14f, 3.4f), stone, "granite_tile", false);
                        B(van, "backsplash", new Vector3(wx - 0.01f, top + 0.06f, 0f), new Vector3(0.02f, 0.12f, 3.4f), stone, "granite_tile", false);
                        foreach (var z in new[] { -1.5f, 0f, 1.5f }) { B(van, "bracket", new Vector3(wx - 0.2f, top - 0.2f, z), new Vector3(0.4f, 0.04f, 0.03f), Steel, col: false); B(van, "bracket leg", new Vector3(wx - 0.02f, top - 0.3f, z), new Vector3(0.03f, 0.24f, 0.03f), Steel, col: false); }
                        for (int k = -1; k <= 1; k++)
                        {
                            float z = k * 1.1f, bx = cx - 0.03f;
                            B(van, "basin", new Vector3(bx, top - 0.09f, z), new Vector3(0.36f, 0.14f, 0.44f), white, col: false);
                            B(van, "basin bowl", new Vector3(bx, top - 0.001f, z), new Vector3(0.3f, 0.002f, 0.38f), Lib.Plain("bowl shade", new Color(0.32f, 0.33f, 0.32f), 0.8f), col: false);
                            Lib.Tube(van, "faucet", new Vector3(wx - 0.08f, top + 0.08f, z), 0.16f, 0.03f, 1, Steel);
                            B(van, "spout", new Vector3(wx - 0.14f, top + 0.15f, z), new Vector3(0.12f, 0.025f, 0.025f), Steel, col: false);
                            foreach (var sz in new[] { -0.08f, 0.08f }) { Lib.Tube(van, "supply pipe", new Vector3(wx - 0.05f, top - 0.32f, z + sz), 0.36f, 0.015f, 1, Steel); B(van, "stop valve", new Vector3(wx - 0.04f, top - 0.5f, z + sz), new Vector3(0.05f, 0.04f, 0.04f), Steel, col: false); }
                            Lib.Tube(van, "drain pipe", new Vector3(bx, top - 0.3f, z), 0.28f, 0.04f, 1, Lib.Plain("pvc", new Color(0.55f, 0.55f, 0.53f), 0.4f));
                            Lib.Tube(van, "drain trap", new Vector3((bx + wx) / 2f, top - 0.44f, z), wx - bx, 0.04f, 0, Lib.Plain("pvc", new Color(0.55f, 0.55f, 0.53f), 0.4f));
                        }
                    }
                    B(g, "mirror", new Vector3(SX / 2f - 0.13f, 1.6f, 0f), new Vector3(0.01f, 0.9f, 3.2f), Lib.Plain("mirror", new Color(0.3f, 0.32f, 0.33f), 0.95f, 0.4f), col: false);
                    Lib.Decal(g, "gen_d_cracked_glass", new Vector3(SX / 2f - 0.14f, 1.6f, 0.5f), Vector3.left, new Vector2(1f, 0.9f), 0f, null, 0f, "d:glass mirror");
                    Wl(P(g, "HandDryer", SX / 2f - 0.15f, 2.2f, 270f, 1.1f));
                    P(g, "WetFloorSign_Open", 1f, 1f, 40f); P(g, "SM_Bucket_01", 1.6f, 0.4f, 0f); P(g, "TrashCanB", SX / 2f - 0.4f, 2.9f, 0f);
                    Lib.Decal(g, "gen_d_puddle", new Vector3(SX / 2f - 1.3f, 0f, -0.4f), Vector3.up, new Vector2(2.6f, 2f), 30f, null, 0f, "d:water overflow");
                    Lib.Decal(g, "gen_d_water_stain", new Vector3(SX / 2f - 0.13f, 0.5f, -1f), Vector3.left, new Vector2(1.6f, 0.9f), 0f, null, 0f, "d:water vanity stain");
                    break;
                case 6:   // 階段（上は瓦礫で塞がれている）
                    for (int k = 0; k < 12; k++) B(g, "step", new Vector3(-1.4f, (k + 1) * 0.09f, -SZ / 2f + 1f + k * 0.3f), new Vector3(2.2f, (k + 1) * 0.18f, 0.3f), Lib.M("brushed_concrete", new Color(0.6f, 0.6f, 0.6f)), "brushed_concrete").transform.localScale = Vector3.one;
                    Lib.Tube(g, "stair rail", new Vector3(-0.25f, 1.9f, -SZ / 2f + 2.8f), 4f, 0.05f, 2, Steel);
                    { var sc = Child(g, "set:ceiling_collapse"); B(sc, "collapse hole", new Vector3(-1.4f, H - CeilDrop - 0.004f, -SZ / 2f + 4.8f), new Vector3(1.8f, 0.01f, 1.6f), Patterns ? Plenum : Black, col: false); Mdl(sc, "rubble_a", new Vector3(-1.4f, 2.2f, -SZ / 2f + 4.6f), 0f); }
                    B(g, "landing", new Vector3(-1.4f, 2.15f, -SZ / 2f + 5f), new Vector3(2.2f, 0.1f, 1.2f), Lib.M("brushed_concrete", null), "brushed_concrete");
                    break;
                case 7:   // ロッカー室
                    if (!Patterns)
                    {
                        for (int k = 0; k < 4; k++) P(g, "Locker", -SX / 2f + 0.3f, -4f + k * 0.6f, 90f);
                        for (int k = 0; k < 3; k++) P(g, "Locker", SX / 2f - 0.3f, -3f + k * 0.6f, 270f);
                        Mdl(g, "bench", new Vector3(0f, 0f, -2f), 90f);
                    }
                    else
                    {
                        // r27：ロッカー（扉 1 枚の模型）が倒れかけの板の列に見えた・待合の椅子が部屋の真ん中。大きいロッカーの列と、更衣室の長椅子にする
                        foreach (var lz in new[] { -4.2f, -3.2f, -2.2f }) P(g, "LockerRooms", -SX / 2f + 0.35f, lz, 90f);   // Locker_01_LG は扉も背板も無い枠（採点 2）
                        P(g, "LockerRooms", SX / 2f - 0.35f, -3.6f, 270f);
                        foreach (var (bx, bz) in new[] { (-SX / 2f + 1.25f, -3.2f), (SX / 2f - 1.2f, 0.6f) }) LockerBench(g, new Vector3(bx, 0f, bz));
                        /* Handsink_01・Dryer：ゲーム内では蛇口の無い白い箱が壁に浮いて見えた（r42）→ 置かない */ P(g, "SM_Water_cooler_NN", SX / 2f - 0.4f, 4.6f, 270f); Ex(P(g, "Fan", 2.9f, -4.8f, 220f));
                    }
                    Chance(g, new Vector3(-SX / 2f + 0.5f, 0f, 2f), 90f, 1);   // 白い事務用引き出し（Drawer06）がロッカーの間で白い箱に見えた（r43）→ 灰色の書類棚
                    // ゲームの大きいロッカー（並び）
                    foreach (var lz in new[] { 1.7f, 2.7f }) P(g, "LockerRooms", SX / 2f - 0.35f, lz, 270f); P(g, "CoatRack", 2.9f, -5.3f, 0f);
                    break;
            }
            if (v != 1 && v != 3) CeilingRuin(g, H - CeilDrop, -SX / 2f + 1f, SX / 2f - 1.5f, -SZ / 2f + 2f, SZ / 2f - 2f, v == 0 ? 3 : 2, StableHash(name));   // 家具を置いた後（穴の下が空いた所だけ）
            var lp = LightOpt(g, "partial", 2);
            for (int k = 0; k < 2; k++) { float z = -SZ / 4f + k * SZ / 2f; if (Patterns) { Panel(lp, new Vector3(0f, H, z), k == 0 ? 1 : 0, 7f, 0.8f); continue; } B(lp, "tube", new Vector3(0f, H - 0.06f, z), new Vector3(0.05f, 0.03f, 1.2f), Lib.Glow("tube", Cool, 3f), col: false); if (k == 0) Lib.Lamp(lp, new Vector3(0f, H - 0.35f, z), Cool, 7f, 0.9f); }
            var le = LightOpt(g, "emergency", 2); Emergency(le, WallPoint(i, Side.S, 0f, H - 0.6f).p, Vector3.forward, 9f, 0.8f, true);
            ExitSign(g, WallPoint(i, Side.N, 0f, DoorH + 0.2f).p, Vector3.back);
            Decay(g, new DecayOpt { Amount = 1.1f });
            Loot(g, new Vector3(-SX / 2f + 0.6f, 0.05f, -SZ / 4f)); Loot(g, new Vector3(SX / 2f - 0.8f, 0.05f, SZ / 4f));
            if (SX * SZ > 90f) Spawner(g, new Vector3(0f, 0.05f, -SZ / 4f));
            return g;
        }
    }
}
