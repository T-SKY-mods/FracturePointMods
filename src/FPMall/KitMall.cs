using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 営業区画の部品：開始部屋・吹き抜け・大通路と、その中の店の区画（unit:bay）
    public static partial class Kit
    {
        static string W(float x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // ---------- 店の区画（大通路・吹き抜けの壁に並ぶ小さな店） ----------
        // 中心 c（床の高さ）、幅 w、奥行き d、高さ h、front = 区画から通路へ向く向き（N/S/E/W の単位）
        static GameObject Bay(GameObject g, Vector3 c, float w, float d, float h, Vector3 front)
        {
            var u = Child(g, "unit:bay"); u.transform.localPosition = c; u.transform.localRotation = Quaternion.LookRotation(-front);
            // 区画の中の座標：x = 正面に沿う、z = 奥（0 = 正面の線、+d = 奥の壁）
            var wm = Lib.M("painted_plaster_wall", new Color(0.7f, 0.68f, 0.64f), bump: 0.6f);
            B(u, "bay floor", new Vector3(0f, 0.004f, d / 2f), new Vector3(w, 0.008f, d), Lib.M("laminate_floor", new Color(0.6f, 0.58f, 0.55f)), "laminate_floor", false);
            if (Patterns) CeilPart(u, 3.745f, -w / 2f, w / 2f, 0.1f, d, StableHash(g.name) + (int)(c.x * 10f + c.z * 3f));   // 下面は垂れ壁の下端（3.6 m）にそろえる
            else B(u, "bay ceiling", new Vector3(0f, 3.6f, d / 2f), new Vector3(w, 0.1f, d), Lib.M("gen_ceiling_grid", new Color(0.6f, 0.6f, 0.58f)), "gen_ceiling_grid", false);
            foreach (var sx in new[] { -1f, 1f }) B(u, "bay side", new Vector3(sx * (w / 2f + 0.1f), h / 2f, d / 2f), new Vector3(0.2f, h, d), wm, "painted_plaster_wall");
            B(u, "bay back", new Vector3(0f, h / 2f, d + 0.106f), new Vector3(w, h, 0.2f), wm, "painted_plaster_wall");   // play2 4：巾木の前の面と同じ平面でちらついた → 6 mm 奥へ
            B(u, "bay bulkhead", new Vector3(0f, 3.6f + (h - 3.6f) / 2f, -0.05f), new Vector3(w + 0.38f, h - 3.6f, 0.29f), Lib.M("painted_plaster_wall", new Color(0.62f, 0.61f, 0.58f)), "painted_plaster_wall");
            B(u, "bay sign band", new Vector3(0f, 4.05f, -0.22f), new Vector3(w * 0.9f, 0.7f, 0.04f), Patterns ? Lib.M("painted_plaster_wall", new Color(0.42f, 0.41f, 0.39f)) : DarkSteel, col: false);   // 真っ黒な帯は看板の抜けた穴に見えた（r34）
            foreach (var sx in new[] { -1f, 1f }) B(u, "bay pilaster", new Vector3(sx * (w / 2f + 0.15f), h / 2f, -0.1f), new Vector3(0.5f, h, 0.4f), Granite(0.55f), "granite_tile");
            // 種類（看板と中身）
            foreach (var t in Compose.ShopTypes)
            {
                var o = Child(u, "v:type:" + t);
                B(o, "sign", new Vector3(0f, 4.05f, -0.25f), new Vector3(Mathf.Min(3.6f, w * 0.7f), 0.55f, 0.02f), Lib.M("gen_sign_" + t), col: false, fit: true, yaw: 180f);
                if (!Patterns && w >= 9f) foreach (var sx in new[] { -1f, 1f }) B(o, "sign side", new Vector3(sx * w * 0.35f, 4.05f, -0.25f), new Vector3(1.9f, 0.3f, 0.02f), Lib.M("gen_sign_" + t), col: false, fit: true, yaw: 180f);   // 帯の両端にも店名（r34：何も無い帯）
                BayGoods(o, t, w, d);
                if (Patterns) BayDress(o, t, w, d);
            }
            // 状態：営業当時（ガラス）／閉店（シャッター）／解体中（仮囲い）
            var open = Child(u, "v:state:open");
            // play1 11：ガラスで奥へ行けなかった → Patterns ではガラスは割れて無い（枠と床の破片だけ）、中へ入れる
            if (!Patterns) B(open, "bay glass", new Vector3(0f, 1.8f, 0f), new Vector3(w, 3.5f, 0.03f), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.22f)));
            for (int k = 0; k <= 4; k++) B(open, "mullion", new Vector3(-w / 2f + k * w / 4f, 1.8f, 0f), new Vector3(0.06f, 3.6f, 0.08f), DarkSteel, col: false);
            if (!Patterns) Lib.Decal(open, "gen_d_cracked_glass", new Vector3(w * 0.2f, 1.6f, -0.02f), Vector3.back, new Vector2(1.8f, 1.8f), 30f, null, 0f, "d:glass crack");
            Lib.Decal(open, "gen_d_glass_shards", new Vector3(w * 0.15f, 0f, -0.8f), Vector3.up, new Vector2(1.6f, 1.6f), 0f, null, 0f, "d:glass shards"); Lib.Shards(open, new Vector3(w * 0.15f, 0f, -0.8f), 0.8f, 7, (int)(w * 100));
            Lib.Lamp(open, new Vector3(-w / 4f, 3.3f, d * 0.5f), new Color(1f, 0.85f, 0.65f), 5f, 0.5f);
            B(open, "bay light", new Vector3(-w / 4f, Patterns ? 3.555f : 3.54f, d * 0.5f), new Vector3(0.5f, 0.02f, 0.5f), PanelLight, col: false);
            var closed = Child(u, "v:state:closed");
            int ns = Mathf.Max(1, Mathf.RoundToInt(w / 3.2f));
            for (int k = 0; k < ns; k++)
            {
                float x = -w / 2f + (k + 0.5f) * w / ns;
                var sm = Ex(Mdl(closed, k == ns - 1 ? "shutter_bent" : "shutter_down", new Vector3(x, 0f, -0.05f), 180f, true));
                if (sm != null) sm.transform.localScale = new Vector3(w / ns / 3.2f, 3.6f / 3.65f, 1f);
            }
            Lib.Decal(closed, "gen_d_graffiti" + Mathf.Abs((int)(c.x * 7 + c.z * 3)) % 3, new Vector3(0f, 1.4f, -0.3f), Vector3.back, new Vector2(2.6f, 1.3f), 0f, null, 0f, "d:combat graffiti");
            if (!Patterns) B(closed, "notice", new Vector3(w * 0.3f, 1.5f, Patterns ? -0.1f : -0.13f), new Vector3(0.297f, 0.42f, Patterns ? 0.002f : 0.01f), Lib.M("gen_notice_closed"), col: false, fit: true, yaw: 180f);
            var demo = Child(u, "v:state:demo");
            B(demo, "hoarding", new Vector3(0f, 1.6f, -0.2f), new Vector3(w, 3.2f, 0.05f), Ply, "plywood");
            B(demo, "hoarding print", new Vector3(0f, 1.7f, -0.235f), new Vector3(Mathf.Min(4.4f, w - 0.6f), Mathf.Min(4.4f, w - 0.6f) / 2f, 0.01f), Lib.M("gen_hoarding"), col: false, fit: true, yaw: 180f);
            B(demo, "keepout", new Vector3(-w * 0.3f, 1.5f, -0.24f), new Vector3(0.42f, 0.6f, 0.01f), Lib.M("gen_notice_keepout"), col: false, fit: true, yaw: 180f);
            return u;
        }
        // 区画の中身（奥行き d の中、正面から 0.8 m 以上奥）
        // 区画の中（部屋パターン）：r27 で「空の部屋に机 1 つ」と言われた。側の壁に棚、奥の角に箱の山、床の汚れ、落ちた天井板、壁の染み
        static void BayDress(GameObject o, string t, float w, float d)
        {
            if (w < 3f || d < 2.5f) return;
            RackGoods = t;
            int h = Compose.ShopTypes.ToList().IndexOf(t);
            bool backUsed = t == "Pharmacy" || t == "Grocery" || t == "FoodCourt";   // 奥の壁に棚・冷蔵庫がある
            if (Patterns)
            {
                // FIX_REQUEST 6：区画の両側の壁に背の高い棚（大物）。床の段ボールは置かない
                // play1 13：奥の壁の棚と角で重なった → 奥に棚のある店は横の棚を手前で止める
                float back = backUsed ? 0.85f : 0.5f, len = Mathf.Min(d - 0.7f - back, 4f);
                if (len >= 1f && t != "FoodCourt") { Gondola(o, new Vector3(-w / 2f + 0.35f, 0f, d - back - len / 2f), len, false, 5, 90f); Gondola(o, new Vector3(w / 2f - 0.35f, 0f, d - back - len / 2f), len, false, 5, 270f); }
            }
            else
            {
                if (t != "FoodCourt") P(o, "Metal_Shelf", -w / 2f + 0.35f, d * 0.4f, 90f);
                if (d > 4f && t != "Grocery") P(o, h % 2 == 0 ? "Metal_Shelf_Tarped" : "Metal_Shelf", w / 2f - 0.35f, d * 0.4f, 270f);
                if (!backUsed) { P(o, "Cardboard_Box_A", w / 2f - 0.5f, d - 0.5f, 20f + h * 15f); P(o, "Cardboard_Box_C", w / 2f - 1.1f, d - 0.45f, 80f); }
                else P(o, "Cardboard_Box_A", w / 2f - 0.5f, 0.9f, 20f + h * 15f);
            }
            Lib.Decal(o, "gen_d_dust", new Vector3(0f, 0.012f, d * 0.5f), Vector3.up, new Vector2(Mathf.Min(w - 0.5f, 4f), Mathf.Min(d - 0.5f, 3f)), h * 40f, null, 0f, "d:dust bay floor");
            Lib.Decal(o, "gen_d_trash", new Vector3(-w * 0.2f, 0.013f, d * 0.3f), Vector3.up, new Vector2(1.8f, 1.2f), h * 70f, null, 0f, "d:litter bay floor");
            Lib.Decal(o, h % 2 == 0 ? "gen_d_water_stain" : "gen_d_mold", new Vector3(w * 0.15f, 2.4f, d - 0.01f), Vector3.back, new Vector2(2.2f, 2f), 0f, null, 0f, "d:water bay back");
            Lib.Decal(o, "gen_d_graffiti" + (h % 3), new Vector3(-w * 0.25f, 1.4f, d - 0.012f), Vector3.back, new Vector2(1.8f, 0.9f), 0f, null, 0f, "d:combat bay tag");
            // 落ちた天井板は正面の近くの真ん中（什器と重ならない所：audit）
            var ft = B(o, "fallen tile", new Vector3(0f, 0.018f, 0.9f), new Vector3(0.6f, 0.02f, 1.2f), Lib.M("gen_ceiling_grid", new Color(0.55f, 0.55f, 0.53f)), "gen_ceiling_grid", false); ft.transform.localRotation = Quaternion.Euler(0f, 75f + h * 5f, 0f);
            B(o, "ceiling gap", new Vector3(0f, 3.565f, 0.9f), new Vector3(1.22f, 0.01f, 0.62f), Plenum, col: false);
        }
        static void BayGoods(GameObject o, string t, float w, float d)
        {
            float z = d * 0.62f; RackGoods = t;
            if (Patterns && t == "Apparel") { Mdl(o, "garment_rail", new Vector3(w > 5.5f ? -0.2f : 0f, 0f, z), 0f); Mdl(o, "mannequin", new Vector3(w / 5f, 0f, 1.2f), 180f); return; }
            if (Patterns && t == "Electronics" && w > 4.6f) { Mdl(o, "tv_island", new Vector3(0f, 0f, z), 0f); return; }
            switch (t)
            {
                case "Pharmacy": Gondola(o, new Vector3(0f, 0f, d - 0.35f), w - 1f, false, 4, 180f); Mdl(o, Patterns ? "cash_desk" : "checkout", new Vector3(-w / 4f, 0f, 1.4f), Patterns ? 180f : 0f); break;
                case "Electronics": Mdl(o, "display_el", new Vector3(-w / 4f, 0f, z), 0f); Mdl(o, "display_el", new Vector3(w / 4f, 0f, z), 0f); P(o, "TV_for_wall", 0f, d - 0.05f, 180f, 1.4f); break;
                case "Outdoor": P(o, "Metal_Shelf", -w / 4f, d - 0.4f, 0f); P(o, "Metal_Shelf_Tarped", w / 4f, d - 0.5f, 0f); if (Patterns) Mdl(o, "gear_case", new Vector3(0f, 0f, d - 0.35f), 180f); else P(o, "Wooden_Crate", 0f, z - 0.6f, 20f); break;
                case "Apparel": Mdl(o, "clothes_rack", new Vector3(-w / 4f, 0f, z), 0f); Mdl(o, "mannequin", new Vector3(w / 5f, 0f, 1.2f), 180f); Mdl(o, "clothes_rack", new Vector3(w / 4f, 0f, z + 0.4f), 40f); break;
                case "Grocery": Gondola(o, new Vector3(0f, 0f, d - 0.35f), w - 1f, false, 5, 180f); if (!Patterns) P(o, "Displayfridge", w / 2f - 0.85f, z, 270f); break;   // play1 13：横の棚と重なった
                case "FoodCourt": Mdl(o, "checkout", new Vector3(0f, 0f, d - 0.6f), 180f); P(o, "SM_Refrigerator_NN", -w / 2f + 0.6f, d - 0.5f, 180f); Mdl(o, "food_table", new Vector3(w / 4f, 0f, 1.2f), 0f); break;
                case "Bank": P(o, "ATM", -w / 4f, d - 0.3f, 180f); P(o, "ATM", -w / 4f + 1.0f, d - 0.3f, 180f); P(o, "ReceptionTable_straight", w / 4f, z, 180f); break;
            }
        }

        // ---------- 開始部屋：エレベーターを降りた所。東の壁にエレベーターのつなぎ目、西に出口 ----------
        public static float ElevatorOffset = 0f;
        public static GameObject StartRoomTest(float off) { var o = ElevatorOffset; ElevatorOffset = off; var g = StartRoom("Start_Test_" + off, 0); ElevatorOffset = o; return g; }
        static GameObject StartRoom(string name, int v)
        {
            float SX = 11f, SZ = 15f, H = 4.2f;
            var cons = new List<(Side, float)> { (Side.W, v == 0 ? 4f : -4f) };
            var g = Room(name, SX, SZ, H, v == 0 ? Zone.Mall : Zone.Back, cons);
            var i = I(g);
            // エレベーターの口（ゲームの開始エレベーター）：壁の開口とつなぎ目
            i.Cons.Add((Side.E, 0f));
            foreach (var x in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "wall E" || (t.name == "skirting" && t.localPosition.x > SX / 2f - 0.4f)).ToList()) Object.DestroyImmediate(x.gameObject);   // play3：作り直す壁の幅木が 2 本重なってちらついた
            Wall(g, i, Side.E, WallM(i.Z), WallS(i.Z), H);
            Connection(g, i, Side.E, 0f, elevator: true);
            var ec = g.transform.Find("FPMall elevator door E"); if (ec != null) ec.localPosition += new Vector3(ElevatorOffset, 0f, 0f);
            B(g, "elevator frame", new Vector3(SX / 2f - 0.25f, DoorH + 0.15f, 0f), new Vector3(0.3f, 0.3f, DoorW + 0.4f), Steel, col: false);
            ExitSign(g, new Vector3(-SX / 2f + 0.11f, 3.4f, cons[0].Item2), Vector3.right);
            if (Patterns && v == 0) GameCeiling(g, H, -SX / 2f + 0.12f, SX / 2f - 0.12f, -SZ / 2f + 0.12f, SZ / 2f - 0.12f, StableHash(name));   // 絵の格子 → 本編の吊り天井
            if (v == 0)
            {
                // サービス用の通路のロビー：案内板・ベンチ・カート・ATM
                B(g, "directory", new Vector3(0f, 1.2f, SZ / 2f - (Patterns ? 0.3f : 0.5f)), new Vector3(1.6f, 2.4f, 0.3f), DarkSteel);   // r37 3/3：壁から離れて床に立てかけた板に見えた → 壁に付ける
                B(g, "directory face", new Vector3(0f, 1.5f, SZ / 2f - (Patterns ? 0.46f : 0.66f)), new Vector3(1.3f, 1.6f, 0.01f), Lib.M("gen_sign_Mall"), col: false, fit: true, yaw: 180f);
                Mdl(g, "bench", new Vector3(-2.5f, 0f, -SZ / 2f + 1.2f), 0f); Mdl(g, "bench", new Vector3(1.5f, 0f, -SZ / 2f + 1.2f), 0f);
                P(g, "ATM", SX / 2f - 0.5f, SZ / 2f - 2.5f, 270f); P(g, "Trolley", -2f, 4.5f, 30f); P(g, "WetFloorSign_Open", 1.2f, -1.5f, 40f);
                B(g, "column", new Vector3(-1.5f, H / 2f, 0f), new Vector3(0.8f, H, 0.8f), Lib.M("granite_tile", new Color(0.6f, 0.6f, 0.6f), smooth: 1.2f), "granite_tile");
                if (Patterns)
                {
                    // FIX_REQUEST 3・6：ロビーの大物（自販機の列・ベンチと植え込みの島・広告板・案内カウンター）
                    VendingRow(g, new Vector3(-3.6f, 0f, SZ / 2f - 0.5f), 0f, 3);
                    Island(g, new Vector3(0.8f, 0f, -3.4f), 0f, 1);
                    AdBoard(g, new Vector3(-3.9f, 0f, -0.8f), 0f, 3);
                    var desk = Group(g, "info desk", new Vector3(1.7f, 0f, 5.5f), 0f);
                    // 本編の受付カウンター（曲面の角＋直線）を流用。無ければ前の箱
                    if (P(desk, "ReceptionTable_cornerOutside", 0f, 0.2f, 180f) != null) { if (Patterns) { Lib.Decal(desk, "gen_d_contact", new Vector3(0f, 0f, 0f), Vector3.up, new Vector2(3.6f, 2.4f), 0f, null, 0f, "d:contact desk"); Ex(P(desk, "ChairOffice02_black", 0.1f, 0.95f, 20f)); } }   // 床から浮いて見えた（r36 3/3）
                    else
                    {
                        B(desk, "info desk body", new Vector3(0f, 0.55f, 0f), new Vector3(2.6f, 1.1f, 0.8f), Lib.M("wood_cabinet_worn_long", new Color(0.5f, 0.48f, 0.45f)), "wood_cabinet_worn_long");
                        B(desk, "desk top", new Vector3(0f, 1.12f, 0f), new Vector3(2.7f, 0.04f, 0.9f), Granite(0.5f), "granite_tile");
                    }
                    Fixed(desk);
                }
            }
            else if (Patterns)
            {
                // サービス口：棚・パレットの山・カゴ台車（バックヤードの大物）
                P(g, "Rack", -SX / 2f + 0.5f, -3f, 0f); P(g, "Rack", -SX / 2f + 0.5f, 3f, 0f);
                PalletStack(g, new Vector3(2.9f, 0f, 5.2f), 6f); PalletStack(g, new Vector3(4.3f, 0f, 5.2f), -4f);
                RollCage(g, new Vector3(2.5f, 0f, -4.4f), 90f); RollCage(g, new Vector3(3.4f, 0f, -4.3f), 80f);
                ServiceWalls(g, i, H);
                P(g, "Metal_Shelf_Tarped", SX / 2f - 0.5f, 0.6f, 270f);   // 本編のシートを掛けた棚（大物の面積 57%：FIX_REQUEST 3）
                // 大物の面積 57%（census）：本編の従業員ロッカー（北の壁）と設備の箱（南の壁）
                Ex(P(g, "Locker_02_D", -1.5f, SZ / 2f - 1.05f, 180f)); Ex(P(g, "UtilitiesBox", -2.5f, -SZ / 2f + 0.45f, 180f));
                B(g, "column", new Vector3(-1.5f, H / 2f, 0f), new Vector3(0.6f, H, 0.6f), Lib.M("brushed_concrete", new Color(0.6f, 0.6f, 0.6f)), "brushed_concrete");
            }
            else
            {
                P(g, "Rack", -SX / 2f + 0.5f, -3f, 0f); P(g, "Rack", -SX / 2f + 0.5f, 3f, 0f); P(g, "Trolley", 2f, -4f, 20f);
                P(g, "Pallet", 3f, 5f, 10f); P(g, "BoxPortable_B", 3f, 5f, 15f, 0.15f); P(g, "BoxPortable_D", 3.4f, 5.4f, 70f, 0.15f);
                B(g, "column", new Vector3(-1.5f, H / 2f, 0f), new Vector3(0.6f, H, 0.6f), Lib.M("brushed_concrete", new Color(0.6f, 0.6f, 0.6f)), "brushed_concrete");
            }
            var lo = LightOpt(g, "emergency", 2); Emergency(lo, WallPoint(i, Side.N, -2f, 3.3f).p, Vector3.back, 9f, 0.9f, true); Emergency(lo, WallPoint(i, Side.S, 2f, 3.3f).p, Vector3.forward, 9f, 0.8f);
            var lp = LightOpt(g, "partial", 1); Panel(lp, new Vector3(0f, H, -3f), 1, 8f, 1.2f); Panel(lp, new Vector3(0f, H, 3f), 0); Panel(lp, new Vector3(-3f, H, 0f), 2); Emergency(lp, WallPoint(i, Side.N, -2f, 3.3f).p, Vector3.back, 7f, 0.6f);
            foreach (var z in new[] { -3f, 3f }) foreach (var x in new[] { -3f }) Panel(g, new Vector3(x, H, z), 0);
            Decay(g, new DecayOpt { Amount = 0.7f, Camp = v == 1 });
            Loot(g, new Vector3(-3f, 0.05f, 4f)); Loot(g, new Vector3(3f, 0.05f, -5f));
            return g;
        }

        // ---------- 吹き抜け A：天窓・2 階の回廊（南北）・止まったエスカレーター 2 基・水の止まった噴水・1 階の店の区画 2 つ ----------
        static GameObject AtriumA(string name)
        {
            float S = 28f, H = 11.5f, M = 4.4f, gal = 5f;
            var cons = new List<(Side, float)> { (Side.E, 0f), (Side.W, 0f), (Side.N, -10f), (Side.N, 10f), (Side.S, -10f), (Side.S, 10f) };
            var g = Room(name, S, S, H, Zone.Mall, cons, ceiling: false);
            var i = I(g); if (Patterns) ArmoryBay(g, i);
            float zg = S / 2f - gal;   // 回廊の縁（z = ±zg）
            var plaster = Lib.M("painted_plaster_wall", new Color(0.66f, 0.65f, 0.62f), bump: 0.6f);
            // 天井と天窓（中央 14 × 10 の穴）
            float hx = 7f, hz = 5f;
            B(g, "ceiling N", new Vector3(0f, H + 0.15f, (hz + S / 2f) / 2f), new Vector3(S, 0.3f, S / 2f - hz), plaster, "painted_plaster_wall", false);
            B(g, "ceiling S", new Vector3(0f, H + 0.15f, -(hz + S / 2f) / 2f), new Vector3(S, 0.3f, S / 2f - hz), plaster, "painted_plaster_wall", false);
            B(g, "ceiling E", new Vector3((hx + S / 2f) / 2f, H + 0.15f, 0f), new Vector3(S / 2f - hx, 0.3f, hz * 2f), plaster, "painted_plaster_wall", false);
            B(g, "ceiling W", new Vector3(-(hx + S / 2f) / 2f, H + 0.15f, 0f), new Vector3(S / 2f - hx, 0.3f, hz * 2f), plaster, "painted_plaster_wall", false);
            // 天井の下面：点検口の格子、ダクトとケーブルラック、外れて垂れた天井板（上が闇にならないように構造を見せる）
            var grid = Lib.M("gen_ceiling_grid", new Color(0.6f, 0.6f, 0.58f));
            if (!Patterns) B(g, "ceiling grid N", new Vector3(0f, H - 0.01f, (hz + S / 2f) / 2f), new Vector3(S, 0.02f, S / 2f - hz), grid, "gen_ceiling_grid", false);
            if (!Patterns) B(g, "ceiling grid S", new Vector3(0f, H - 0.01f, -(hz + S / 2f) / 2f), new Vector3(S, 0.02f, S / 2f - hz), grid, "gen_ceiling_grid", false);
            foreach (var s in new[] { -1f, 1f })
            {
                B(g, "duct", new Vector3(0f, H - (Patterns ? 0.31f : 0.45f), s * (hz + 2.2f)), new Vector3(S - 1f, 0.6f, 0.8f), Lib.Plain("duct", new Color(0.42f, 0.43f, 0.44f), 0.5f, 0.35f), col: false);
                B(g, "cable tray", new Vector3(0f, H - 0.9f, s * (hz + 4.5f)), new Vector3(S - 1f, 0.08f, 0.45f), DarkSteel, col: false);
                for (int k = 0; k < 5; k++) B(g, "tray hanger", new Vector3(-S / 2f + 2f + k * 6f, H - 0.45f, s * (hz + 4.5f)), new Vector3(0.03f, 0.9f, 0.03f), DarkSteel, col: false);
                var hang = B(g, "hanging tile", new Vector3(s * 4f, H - 0.5f, s * (hz + 6f)), new Vector3(0.6f, 0.02f, 1.2f), grid, col: false); hang.transform.localRotation = Quaternion.Euler(55f * s, 20f, 0f);
                Mdl(g, "cables_a", new Vector3(s * -8f, H - 0.1f, s * (hz + 3f)), 0f, false);
                B(g, "well x", new Vector3(s * hx, H + 0.9f, 0f), new Vector3(0.25f, 1.5f, hz * 2f + 0.24f), plaster, col: false);   // play3：角で同じ平面（ちらつき）
                B(g, "well z", new Vector3(0f, H + 0.9f, s * hz), new Vector3(hx * 2f, 1.5f, 0.25f), plaster, col: false);
            }
            var sky = Lib.Glow("sky", new Color(0.55f, 0.6f, 0.62f), 1.0f);
            // 天窓のガラス：格子ごと。いくつかは割れて抜けている、1 枚は板で塞いである
            for (int ix = 0; ix < 7; ix++) for (int iz = 0; iz < 5; iz++)
                {
                    float x = -hx + 1f + ix * 2f, z = -hz + 1f + iz * 2f;
                    bool broken = (ix == 2 && iz == 1) || (ix == 5 && iz == 3) || (ix == 4 && iz == 0) || (ix == 1 && iz == 3) || (ix == 6 && iz == 1) || (ix == 3 && iz == 4);
                    bool boarded = (ix == 0 && iz == 4) || (ix == 3 && iz == 2);
                    if (boarded) B(g, "boarded pane", new Vector3(x, H + 1.62f, z), new Vector3(1.9f, 0.03f, 1.9f), Ply, "plywood", false);
                    else B(g, broken ? "sky open" : "sky pane", new Vector3(x, H + 1.7f, z), new Vector3(1.9f, 0.02f, 1.9f), broken ? Lib.Glow("sky open", new Color(0.75f, 0.8f, 0.85f), 2.6f) : sky, col: false);
                    // 汚れたガラス（下から見える埃と水の跡）、割れた所の下には破片と落ちた枠
                    if (!broken && !boarded) Lib.Decal(g, (ix + iz) % 3 == 0 ? "gen_d_water_stain" : "gen_d_dust", new Vector3(x, H + 1.68f, z), Vector3.down, new Vector2(1.9f, 1.9f), (ix * 90 + iz * 45) % 360, null, 0f, "d:dust skylight");
                    if (broken)
                    {
                        Lib.Decal(g, "gen_d_glass_shards", new Vector3(x * 0.95f, 0f, z * 0.95f), Vector3.up, new Vector2(2.2f, 2.2f), ix * 37f, null, 0f, "d:glass skylight shards"); Lib.Shards(g, new Vector3(x * 0.95f, 0f, z * 0.95f), 1f, 8, ix * 31 + iz);
                        // 天窓の割れた所の下はガラスの破片だけ（天井の板の山がベンチにめり込んでいた：audit）
                        Lib.Decal(g, "gen_d_dust", new Vector3(x * 0.95f - 0.4f, 0f, z * 0.95f + 0.3f), Vector3.up, new Vector2(3f, 3f), ix * 23f, null, 0f, "d:dust skylight floor");
                        // 外れた枠：上の端は格子の梁（x + 1、下面 H + 1.4）から下がる（空中で交差した棒に見えた：f_Atrium_Skylight）
                        if (!Patterns) { float a = 12f + ix * 3f, ar = a * Mathf.Deg2Rad; var top = new Vector3(x + 1f, H + 1.4f, z); var fr = Settle.Tag(B(g, "hanging frame", top - new Vector3(-Mathf.Sin(ar), Mathf.Cos(ar), 0f) * 0.7f, new Vector3(0.08f, 1.4f, 0.08f), DarkSteel, col: false), "c"); fr.transform.localRotation = Quaternion.Euler(0f, 0f, a); }
                    }
                }
            for (int k = 0; k <= 7; k++) B(g, "truss z", new Vector3(-hx + k * 2f, H + 1.55f, 0f), new Vector3(0.14f, 0.3f, hz * 2f - 0.02f), DarkSteel, col: false);
            for (int k = 0; k <= 5; k++) B(g, "truss x", new Vector3(0f, H + 1.55f, -hz + k * 2f), new Vector3(hx * 2f - 0.02f, 0.3f, 0.14f), DarkSteel, col: false);
            // 天窓の光：影つきの強い光 1 つ、光の筋、床の光だまり
            Lib.Lamp(g, new Vector3(1.5f, H + 1.2f, 0.5f), new Color(1f, 0.95f, 0.85f), 22f, 12f, shadows: true, spotAngle: 58f, dir: new Vector3(-0.25f, -1f, -0.12f));
            Lib.Lamp(g, new Vector3(0f, H - 2f, 0f), new Color(0.7f, 0.78f, 0.88f), 18f, 1.3f);
            if (Patterns) foreach (var fx in new[] { -10f, 10f }) foreach (var fz in new[] { -1f, 1f }) Downlight(g, new Vector3(fx, M - (Patterns ? 0.445f : 0.32f), fz * (zg + 2.5f)), true, 9f, 0.55f);   // 1 階の端が真っ黒で見えなかった（追加依頼 2-2.4）→ 回廊の下の埋め込み照明
            Beam(g, new Vector3(-3f, H + 1.6f, -3f), new Vector3(-5.5f, 0f, -4.2f), 2.2f, 0.5f);
            Beam(g, new Vector3(3f, H + 1.6f, 1f), new Vector3(0.5f, 0f, -0.2f), 1.8f, 0.45f);
            Beam(g, new Vector3(5f, H + 1.6f, 3f), new Vector3(2.5f, 0f, 1.8f), 1.5f, 0.4f);
            Lib.Decal(g, "gen_d_puddle", new Vector3(-1.5f, 0f, -2f), Vector3.up, new Vector2(3.5f, 2.6f), 20f, null, 0f, "d:water puddle sky");
            // 床：石の帯と中央の模様
            B(g, "inlay", new Vector3(0f, 0.004f, 0f), new Vector3(12f, 0.008f, 12f), Granite(0.45f), "granite_tile", false);
            B(g, "inlay in", new Vector3(0f, 0.009f, 0f), new Vector3(10.6f, 0.008f, 10.6f), Lib.M("terrazzo_tiles", new Color(0.7f, 0.68f, 0.64f), smooth: 1.4f), "terrazzo_tiles", false);
            // 噴水（水は止まり、底は濁った水たまりとごみ）
            var rim = Lib.M("granite_tile", new Color(0.42f, 0.42f, 0.42f), smooth: 1.4f);
            foreach (var s in new[] { -1f, 1f })
            {
                B(g, "fountain z", new Vector3(0f, 0.32f, s * 2.6f), new Vector3(5.5f, 0.64f, 0.35f), rim, "granite_tile");
                B(g, "fountain x", new Vector3(s * 2.6f, 0.32f, 0f), new Vector3(0.35f, 0.64f, 4.85f), rim, "granite_tile");
            }
            B(g, "basin", new Vector3(0f, 0.08f, 0f), new Vector3(4.85f, 0.16f, 4.85f), Lib.M("concrete_floor_damaged_01", new Color(0.32f, 0.33f, 0.3f)), "concrete_floor_damaged_01", false);
            Lib.Decal(g, "gen_d_puddle", new Vector3(0.4f, 0.165f, -0.3f), Vector3.up, new Vector2(3.6f, 3f), 0f, new Color(0.7f, 0.75f, 0.7f), 0f, "d:water basin");
            B(g, "fountain column", new Vector3(0f, 1.2f, 0f), new Vector3(0.7f, 2.4f, 0.7f), rim, "granite_tile");
            B(g, "fountain bowl", new Vector3(0f, 2.45f, 0f), new Vector3(1.8f, 0.2f, 1.8f), rim, "granite_tile");
            P(g, "GarbageBag_A", -1.2f, 1.1f, 40f, 0.16f); P(g, "BoxPortable_B", 1.1f, -1.2f, 15f, 0.16f);
            Lib.Decal(g, "gen_d_graffiti1", new Vector3(0f, 1.4f, 0.36f), Vector3.forward, new Vector2(1.2f, 0.6f), 0f, null, 0f, "d:combat fountain tag");
            // 噴水のまわりのベンチ（腰の高さの遮蔽）
            Mdl(g, "bench", new Vector3(0f, 0f, 3.6f), 0f); Mdl(g, "bench", new Vector3(0f, 0f, -3.6f), 180f); Mdl(g, "bench", new Vector3(3.6f, 0f, 0f), 90f);
            Drop(Mdl(g, "bench", new Vector3(-3.7f, 0f, 0.6f), 80f), 75f, 0f, 0.05f);   // 倒れたベンチ（物理で落とす）
            // 回廊（南北）：床・縁・ガラスの手すり（一部割れて抜けている）・柱
            foreach (var s in new[] { -1f, 1f })
            {
                float zc = s * (zg + S / 2f) / 2f;
                B(g, "gallery slab", new Vector3(0f, M - 0.15f, zc), new Vector3(S - 0.01f, 0.3f, gal), Lib.M("gen_mall_tile_worn", new Color(0.8f, 0.79f, 0.77f), smooth: 1.2f, bump: 0.8f), "gen_mall_tile_worn");
                if (Patterns) foreach (var gx in new[] { -1f, 1f }) CeilPart(g, M - 0.3f, Mathf.Min(gx * 5.15f, gx * (S / 2f - 0.12f)), Mathf.Max(gx * 5.15f, gx * (S / 2f - 0.12f)), Mathf.Min(s * (zg + 0.07f), s * (S / 2f - 0.12f)), Mathf.Max(s * (zg + 0.07f), s * (S / 2f - 0.12f)), 31 + (int)(gx + s * 3f));   // 店の区画の左右だけ（区画には自分の天井がある）
                else B(g, "gallery soffit", new Vector3(0f, M - 0.31f, zc), new Vector3(S, 0.02f, gal), Lib.M("gen_ceiling_grid", new Color(0.55f, 0.55f, 0.53f)), "gen_ceiling_grid", false);
                // エスカレーターの上の乗り口（x = -7s）：縁の帯・手すり・ガラスをその幅だけ切る（上がった先がふさがっていた：REBUILD_REQUEST 3）
                float ex = -7f * s, eh = Patterns ? 0.85f : 0f;
                List<(float a, float b)> Cut(float x0, float x1) { var l = new List<(float, float)>(); if (eh <= 0f || x1 <= ex - eh || x0 >= ex + eh) { l.Add((x0, x1)); return l; } if (ex - eh - x0 > 0.05f) l.Add((x0, ex - eh)); if (x1 - (ex + eh) > 0.05f) l.Add((ex + eh, x1)); return l; }
                foreach (var (fa, fb) in Cut(-S / 2f, S / 2f)) B(g, "gallery fascia", new Vector3((fa + fb) / 2f, M - 0.35f, s * zg), new Vector3(fb - fa - 0.008f, 0.7f, 0.14f), Lib.M("painted_plaster_wall", new Color(0.72f, 0.71f, 0.68f)), "painted_plaster_wall", false);
                Lib.Decal(g, "gen_d_water_stain", new Vector3(s > 0 ? 9f : -4f, M - 0.5f, s * (zg + 0.08f)), new Vector3(0f, 0f, -s), new Vector2(2.4f, 1.4f), 0f, null, 0f, "d:water fascia");
                for (int k = 0; k < 7; k++)
                {
                    float x = -S / 2f + 2f + k * 4f;
                    bool gone = (s > 0 && k == 2) || (s < 0 && k == 5);
                    foreach (var (pa, pb) in Cut(x - 1.95f, x + 1.95f))
                    {
                        var pane = B(g, gone ? "rail gap" : "rail glass", new Vector3((pa + pb) / 2f, M + 0.5f, s * zg), new Vector3(pb - pa, 1.0f, 0.03f), Lib.Glass(new Color(0.62f, 0.7f, 0.7f, 0.25f)), col: !gone);
                        if (gone) Object.DestroyImmediate(pane.GetComponent<MeshRenderer>());
                    }
                    if (!gone && k % 3 == 1 && !(eh > 0f && Mathf.Abs(x - ex) < 2.9f)) Lib.Decal(g, "gen_d_cracked_glass", new Vector3(x, M + 0.5f, s * zg - s * 0.02f), new Vector3(0f, 0f, -s), new Vector2(1.6f, 1f), k * 40f, null, 0f, "d:glass rail");
                    B(g, "rail post", new Vector3(x - 1.98f, M + 0.55f, s * zg), new Vector3(0.05f, 1.1f, 0.05f), Steel, col: false);
                }
                // 抜けた手すりの所：下に落ちたガラスと、黄黒のテープ
                Lib.Decal(g, "gen_d_glass_shards", new Vector3(s > 0 ? -4f : 8f, 0f, s * (zg - 1.4f)), Vector3.up, new Vector2(2.4f, 2f), 10f, null, 0f, "d:glass fallen rail"); Lib.Shards(g, new Vector3(s > 0 ? -4f : 8f, 0f, s * (zg - 1.4f)), 1f, 8, s > 0 ? 5 : 9);
                foreach (var (ha, hb) in Cut(-S / 2f, S / 2f)) Lib.Tube(g, "handrail", new Vector3((ha + hb) / 2f, M + 1.05f, s * zg), hb - ha, 0.06f, 0, Steel);
                if (Patterns) foreach (var px in new[] { ex - eh, ex + eh }) B(g, "rail post", new Vector3(px, M + 0.55f, s * zg), new Vector3(0.06f, 1.1f, 0.06f), Steel, col: false);   // 切った所の端の柱
                foreach (var cx in new[] { -10f, -4f, 4f, 10f }) B(g, "column", new Vector3(cx, M / 2f - 0.15f, s * (zg + 0.45f)), new Vector3(0.75f, M - 0.3f, 0.75f), Lib.M("painted_plaster_wall", new Color(0.7f, 0.69f, 0.66f)), "painted_plaster_wall");
                // 回廊の下の 1 階：店の区画（大きな店の正面）
                Bay(g, new Vector3(0f, 0f, s * zg), 9.5f, gal - 0.3f, M - 0.3f, new Vector3(0f, 0f, -s));
                Keep(g, -5f, s * zg, 5f, s * (zg - 2.5f)); Keep(g, -S / 2f, s * zg, S / 2f, s * S / 2f);
                // 2 階：シャッターの店の並び（奥の壁）、ベンチ、植木、段ボールのバリケード
                for (int k = 0; k < 3; k++)
                {
                    if (Patterns && s > 0 && k == 1) continue;   // ここは武器部屋（Armory.cs）
                    float x = -9f + k * 9f;
                    var sh = Ex(Mdl(g, k == 1 && !Patterns ? "shutter_half" : "shutter_down", new Vector3(x, M, s * (S / 2f - 0.25f)), s > 0 ? 180f : 0f, true));
                    if (sh != null) sh.transform.localScale = new Vector3(2.2f, 1f, 1f);
                    // シャッターの落書きと錆の筋（閉じた店が荒らされた跡）
                    Lib.Decal(g, "gen_d_graffiti" + ((k + (s > 0 ? 0 : 1)) % 3), new Vector3(x + 1.2f * (k - 1), M + 1.3f, s * (S / 2f - 0.42f)), new Vector3(0f, 0f, -s), new Vector2(2.8f, 1.4f), 0f, null, 0f, "d:combat shutter tag");
                    Lib.Decal(g, "gen_d_rust_streak", new Vector3(x - 2f, M + 1.8f, s * (S / 2f - 0.42f)), new Vector3(0f, 0f, -s), new Vector2(1.2f, 2.4f), 0f, null, 0f, "d:water shutter rust");
                    B(g, "upper sign band", new Vector3(x, M + 4.1f, s * (S / 2f - 0.15f)), new Vector3(7f, 0.8f, 0.06f), Lib.M("painted_plaster_wall", new Color(0.6f, 0.59f, 0.56f)), col: false);
                    B(g, "upper sign", new Vector3(x, M + 4.1f, s * (S / 2f - 0.2f)), new Vector3(3.6f, 0.6f, 0.02f), Lib.M("gen_sign_" + Compose.ShopTypes[(k * 3 + (s > 0 ? 1 : 4)) % 7], new Color(0.6f, 0.6f, 0.58f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
                    // 看板の箱と店の正面（柱・梁）、看板を下から照らす弱い明かり（一部だけ生きている）
                    B(g, "upper sign box", new Vector3(x, M + 4.1f, s * (S / 2f - 0.12f)), new Vector3(4f, 0.78f, 0.16f), DarkSteel, col: false);
                    foreach (var px in new[] { -3.6f, 3.6f }) B(g, "upper pilaster", new Vector3(x + px, M + 2.2f, s * (S / 2f - 0.25f)), new Vector3(0.45f, 4.4f, 0.4f), Granite(0.5f), "granite_tile");
                    if (k != 1) { Lib.Lamp(g, new Vector3(x, M + 3.4f, s * (S / 2f - 1.0f)), new Color(1f, 0.88f, 0.7f), 5f, 0.35f, false, 100f, new Vector3(0f, 0.4f, s)); if (Patterns) { B(g, "sign lamp", new Vector3(x, M + 3.4f, s * (S / 2f - 0.95f)), new Vector3(0.36f, 0.12f, 0.18f), DarkSteel, col: false); B(g, "sign lamp arm", new Vector3(x, M + 3.4f, s * (S / 2f - 0.55f)), new Vector3(0.05f, 0.05f, 0.7f), DarkSteel, col: false); } }   // 器具の見える看板灯
                    Lib.Decal(g, "gen_d_graffiti" + ((k + (s > 0 ? 1 : 0)) % 3), new Vector3(x + 1.5f, M + 1.3f, s * (S / 2f - 0.33f)), new Vector3(0f, 0f, -s), new Vector2(2.4f, 1.2f), 0f, null, 0f, "d:combat upper tag");
                }
                Mdl(g, "bench", new Vector3(s * 7f, M, s * (zg + 2.2f)), 0f); P(g, "Plant02", s * -11.5f, s * (S / 2f - 1.2f), 30f, M);
                // play3 2・play4 1：上の階の通路のバリケード（立てた合板 2 枚）は余分 → 置かない
                { var br = Mdl(g, "bedroll", new Vector3(s * -6f, M, s * (S / 2f - 1.4f)), 90f, false); if (br != null) br.name = "d:camp bedroll gallery"; }
                Downlight(g, new Vector3(-6f, M - (Patterns ? 0.445f : 0.32f), zc), false); Downlight(g, new Vector3(6f, M - (Patterns ? 0.445f : 0.32f), zc), s > 0, 7f, 0.9f);
                // まだ生きている蛍光灯（器具が見える）：回廊の下の店の前を局所的に照らす。全体は暗いまま
                Panel(g, Patterns ? new Vector3(s * 7.5f, M - 0.445f, s * (zg + 2.2f)) : new Vector3(s * -3f, M - 0.33f, s * (zg - 1.2f)), s > 0 ? 1 : 0, 7f, 0.7f);   // 大通路が明るすぎて営業中に見えた（m2 3/3） Panel(g, new Vector3(s * 9f, M - 0.33f, s * (zg - 1.2f)), 2);
                Emergency(g, new Vector3(s * -(S / 2f - 0.11f), M + 3f, s * (zg + 2.5f)), new Vector3(s, 0f, 0f), 10f, 0.8f);
            }
            // エスカレーター 2 基（止まっている）：1 階 → 回廊
            for (int k = 0; k < 2; k++)
            {
                float s = k == 0 ? -1f : 1f;
                // 乗り口の板の上面を、上下とも床との差 2 cm 以内に。Mdl は模型の一番下（側板の下端 -0.05）を指定の高さに合わせるので、
                //   板の上面が床に合うよう -0.045 を指定する（audit で測った値）（そのままだと床 +9.5 cm の段差だった）
                // FIX_REQUEST 2：上の乗り口の板を回廊の床の端に 0.6 m 重ねる（端と端が接するだけだと、つながっていないように見えた）。
                //   模型は原点が下の端で、局所の -z へ上る。yaw 0（s = +1）は -z の回廊へ、180（s = -1）は +z の回廊へ上る
                float ov = Patterns ? 0.6f : 0f, pz = s * (zg - 9f - ov);
                var e = Mdl(g, "escalator", new Vector3(s * 7f, Patterns ? -0.04f : 0f, pz), s > 0 ? 0f : 180f, !Patterns);   // play1 11：模型全体の箱の当たりが透明な壁になり上れなかった → 段の斜面と側板だけの当たり（EscCol）
                if (e != null) e.name = "escalator " + k;
                // 上の乗り口を天井から照らす生きたダウンライト（上がった先が暗い隙間に見え、宙に浮いた箱と読まれた：verify 判定）
                if (Patterns) { var dl = new Vector3(s * 7f, H, -s * (zg + 1.0f)); B(g, "downlight ring", dl + new Vector3(0f, -0.01f, 0f), new Vector3(0.26f, 0.02f, 0.26f), DarkSteel, col: false); B(g, "downlight", dl + new Vector3(0f, -0.022f, 0f), new Vector3(0.18f, 0.01f, 0.18f), Lib.Glow("downlight", new Color(1f, 0.9f, 0.75f), 3f), col: false); Lib.Lamp(g, dl + new Vector3(0f, -0.15f, 0f), Warm, 10f, 2.2f, false, 70f, Vector3.down); }
                Keep(g, s * 7f - 1f, pz + s * 1.8f, s * 7f + 1f, pz - s * 11.5f);   // 下の乗り口の手前 1.8 m から、上がった先まで（前は反対側を空けていた）
                if (Patterns && e != null) { var ep = e.transform.localPosition; e.transform.localPosition = new Vector3(ep.x, -0.04f, ep.z); EscCol(e); }   // Mdl が底を床に合わせて 5 cm 持ち上げていた：乗り口の板の上面を床と同じ高さに
            }
            P(g, "BeltBarrier", -5.6f, -(zg - 9.8f), 90f); P(g, "WetFloorSign_Closed", 7.8f, zg - 9.8f, 20f);
            if (Patterns)
            {
                // FIX_REQUEST 6（吹き抜け）：1 階の大物（島・キオスク・広告板）と、回廊の広告板。上下の撃ち合いの遮蔽物
                Island(g, new Vector3(-10.5f, 0f, -4f), 90f, 2); Island(g, new Vector3(10.5f, 0f, 4f), 90f, 3);
                Kiosk(g, new Vector3(-3.5f, 0f, -6.6f), 0f); Kiosk(g, new Vector3(3.5f, 0f, 6.6f), 180f);
                AdBoard(g, new Vector3(-11f, 0f, 4.6f), 90f, 1); AdBoard(g, new Vector3(11f, 0f, -4.6f), 90f, 2);
                foreach (var s in new[] { -1f, 1f }) AdBoard(g, new Vector3(-s * 9.5f, M, s * (zg + 1.7f)), 90f, s > 0 ? 3 : 0);   // play4：play3 2 の板は広告板ではなくバリケードの合板だった → 広告板は戻す
            }
            // 東西の壁：2 階の高さの大きな広告の枠（はがれた跡）と案内板
            foreach (var s in new[] { -1f, 1f })
            {
                B(g, "banner frame", new Vector3(s * (S / 2f - 0.15f), M + 3.2f, 0f), new Vector3(0.08f, 3.4f, 8f), DarkSteel, col: false);
                B(g, "banner", new Vector3(s * (S / 2f - 0.2f), M + 3.2f, 0f), new Vector3(0.02f, 3.1f, 7.6f), Lib.M("gen_hoarding", new Color(0.55f, 0.55f, 0.55f)), col: false, fit: true);
                Lib.Decal(g, "gen_d_water_stain", new Vector3(s * (S / 2f - 0.24f), M + 3.5f, -2f), new Vector3(-s, 0f, 0f), new Vector2(3f, 3f), 0f, null, 0f, "d:water banner");
                if (Patterns) AdBoard(g, new Vector3(s * (S / 2f - 1.2f), 0f, -6f), 90f, s > 0 ? 1 : 3);   // 表示面の無い黒い板だった（2026-12-11）→ 広告板
                else B(g, "directory", new Vector3(s * (S / 2f - 1.2f), 1.2f, -6f), new Vector3(0.3f, 2.4f, 1.4f), DarkSteel);
                // 1 階の壁を埋める：飲み物の自販機（倒れた 1 台）、消火栓の箱、広告の枠（はがれかけ）、貼り紙
                P(g, "DrinksMachine", s * (S / 2f - 0.55f), 4.6f, s > 0 ? 270f : 90f);
                if (s > 0 && Patterns) { }   // play1 4：倒した自販機は中が透けて見えた（本編の型は裏面が描かれない）→ 倒さない
                else if (s > 0) PDown(g, "DrinksMachine", S / 2f - 1.6f, 6.6f, 200f, 80f); else P(g, "ATM", -(S / 2f - 0.5f), 6.3f, 90f);
                P(g, "FireHoseReel", s * (S / 2f - 0.55f), -3.2f, s > 0 ? 270f : 90f);   // 床に立つ消火栓の箱（高さ 2.2 m）
                var ad = B(g, "ad panel", new Vector3(s * (S / 2f - 0.12f), 1.9f, 9.5f), new Vector3(0.08f, 1.8f, 2.6f), DarkSteel, col: false);
                B(g, "ad print", new Vector3(s * (S / 2f - 0.17f), 1.9f, 9.5f), new Vector3(0.01f, 1.6f, 2.4f), Lib.M("gen_hoarding", new Color(0.6f, 0.6f, 0.58f)), col: false, fit: true);
                Lib.Decal(g, "gen_d_graffiti" + (s > 0 ? 0 : 2), new Vector3(s * (S / 2f - 0.19f), 1.6f, 9.2f), new Vector3(-s, 0f, 0f), new Vector2(2f, 1f), 0f, null, 0f, "d:combat ad tag");
                for (int k = 0; k < 3; k++) B(g, "poster", new Vector3(s * (S / 2f - 0.11f), 1.5f + (k % 2) * 0.3f, 1.5f + k * 0.55f), new Vector3(0.01f, 0.6f, 0.42f), Lib.M(k == 1 ? "gen_notice_keepout" : "gen_notice_closed", new Color(0.8f, 0.78f, 0.72f)), col: false, fit: true);
                Emergency(g, WallPoint(i, s > 0 ? Side.E : Side.W, 5f, 3.2f).p, new Vector3(-s, 0f, 0f), 10f, 0.9f, s > 0);
                ExitSign(g, WallPoint(i, s > 0 ? Side.E : Side.W, 0f, 3.5f).p, new Vector3(-s, 0f, 0f));
            }
            B(g, "mall sign", new Vector3(0f, M + 5.4f, S / 2f - 0.14f), new Vector3(8f, 1.8f, 0.06f), Lib.M("gen_sign_Mall", new Color(0.62f, 0.62f, 0.6f)), col: false, fit: true, yaw: 180f);
            // 看板の汚れと、外れた文字板（暗い穴）
            Lib.Decal(g, "gen_d_water_stain", new Vector3(1.5f, M + 5.2f, S / 2f - 0.18f), Vector3.back, new Vector2(3.5f, 2f), 0f, null, 0f, "d:water sign stain");
            Lib.Decal(g, "gen_d_dust", new Vector3(-2f, M + 5.5f, S / 2f - 0.18f), Vector3.back, new Vector2(4f, 1.8f), 90f, null, 0f, "d:dust sign");
            B(g, "missing letter", new Vector3(-1.4f, M + 5.45f, S / 2f - 0.175f), new Vector3(0.7f, 1.1f, 0.01f), Black, col: false);
            // 植え込み（腰の高さ、枯れた植木）
            if (!Patterns || !Lib.PartAvailable("bl2_planter")) foreach (var (x, z) in new[] { (-10f, -3f), (10f, 3f) })   // 部屋パターン：新しい植え込みの島（±10.5, ∓4）と二重になっていた
            {
                B(g, "planter", new Vector3(x, 0.42f, z), new Vector3(3.2f, 0.84f, 1.3f), Granite(0.5f), "granite_tile");
                B(g, "soil", new Vector3(x, 0.85f, z), new Vector3(3f, 0.02f, 1.1f), Lib.Plain("soil", new Color(0.12f, 0.1f, 0.08f), 0.1f), col: false);
                P(g, "Plant03", x - 0.6f, z, 20f, 0.86f); P(g, "Plant02", x + 0.7f, z, 70f, 0.86f);
            }
            P(g, "TrashCan", 5f, 5.5f); P(g, "TrashCan", -11f, 6f, 30f);
            var lo = LightOpt(g, "emergency", 3);
            var lp = LightOpt(g, "partial", 1); Downlight(lp, new Vector3(-10f, M - (Patterns ? 0.445f : 0.32f), -(zg + 2.5f)), true, 8f, 1f); Downlight(lp, new Vector3(10f, M - (Patterns ? 0.445f : 0.32f), zg + 2.5f), true, 8f, 1f);
            Decay(g, new DecayOpt { Amount = 0.8f, CeilingHoles = false, CeilY = M });
            Loot(g, new Vector3(0f, 0.7f, 3.0f)); Loot(g, new Vector3(-3.4f, 0.05f, -2.2f)); Loot(g, new Vector3(0.6f, 0.05f, 0.9f));
            Loot(g, new Vector3(11f, 0.05f, -3f)); Loot(g, new Vector3(-11.5f, 0.05f, 9f)); Loot(g, new Vector3(6f, M + 0.05f, zg + 2.5f)); Loot(g, new Vector3(-8f, M + 0.05f, -(zg + 3f)));
            Spawner(g, new Vector3(-9f, 0.05f, 7f)); Spawner(g, new Vector3(9f, 0.05f, -7f)); Spawner(g, new Vector3(0f, M + 0.05f, zg + 3f));
            return g;
        }

        // 止まったエスカレーターの当たり（模型の局所：原点が下の端、-z へ上る、段 1.2〜7.8 m・高さ 4.4 m）。
        //   歩ける斜面（33.7 度）と、両側の手すりの側板（見た目と同じ所だけ。透明な壁は作らない：play1 11）
        static void EscCol(GameObject e)
        {
            // 見える段の角（z -1.2 - 0.3 i、高さ 0.216 + 0.2 i）を結ぶ斜面。下は乗り口の板、上は乗り口の平らな板につながる
            float z0 = -0.94f, z1 = -7.5f, y0 = 0.045f, y1 = 4.43f, run = z0 - z1, rise = y1 - y0, ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg, len = Mathf.Sqrt(run * run + rise * rise);
            var rot = Quaternion.Euler(ang, 0f, 0f);
            void Bx(string n, Vector3 c, Vector3 sz, Quaternion r)
            {
                var o = new GameObject(n); o.transform.SetParent(e.transform, false); o.transform.localPosition = c; o.transform.localRotation = r;
                o.AddComponent<BoxCollider>().size = sz;
            }
            var mid = new Vector3(0f, (y0 + y1) / 2f, (z0 + z1) / 2f);
            Bx("walk ramp of the stopped stairs", mid - rot * Vector3.up * 0.06f, new Vector3(1.06f, 0.12f, len + 0.06f), rot);
            Bx("esc col landing low", new Vector3(0f, 0.0f, -0.6f), new Vector3(1.3f, 0.09f, 1.2f), Quaternion.identity);
            Bx("esc col landing high", new Vector3(0f, 4.385f, -8.2f), new Vector3(1.3f, 0.12f, 1.6f), Quaternion.identity);
            Bx("esc col belly", mid + rot * new Vector3(0f, -0.5f, 0.1f), new Vector3(1.5f, 0.5f, len - 1.2f), rot);   // 底板（下から弾と体を止める）
            foreach (var sx in new[] { -0.64f, 0.64f })   // 側板と手すり（見える幅 0.53〜0.75）
            {
                Bx("esc col side", mid + new Vector3(sx, 0.45f, 0f), new Vector3(0.2f, 1.1f * Mathf.Cos(ang * Mathf.Deg2Rad), len), rot);
                Bx("esc col side low", new Vector3(sx, 0.5f, -0.6f), new Vector3(0.2f, 1.0f, 1.2f), Quaternion.identity);
                Bx("esc col side high", new Vector3(sx, 4.9f, -8.2f), new Vector3(0.2f, 1.0f, 1.55f), Quaternion.identity);
            }
        }

        // ---------- 吹き抜け B（崩れた吹き抜け）：天窓は板で塞がれ暗い。回廊の一部が 1 階に落ちて斜めの板になっている ----------
        static GameObject AtriumB(string name)
        {
            float S = 26f, H = 10f, M = 4.4f, gal = 5f;
            // 南北の口は回廊の下の店の区画（東は北寄り、西は南寄り）を避ける
            var cons = new List<(Side, float)> { (Side.E, -10f), (Side.W, 0f), (Side.N, -9f), (Side.N, 3f), (Side.S, -3f), (Side.S, 9f) };
            var g = Room(name, S, S, H, Zone.Mall, cons, ceiling: false);
            var i = I(g);
            float xg = S / 2f - gal;
            var plaster = Lib.M("painted_plaster_wall", new Color(0.6f, 0.59f, 0.56f), bump: 0.6f);
            float hx = 5f;
            B(g, "ceiling E", new Vector3((hx + S / 2f) / 2f, H + 0.15f, 0f), new Vector3(S / 2f - hx, 0.3f, S), plaster, "painted_plaster_wall", false);
            B(g, "ceiling W", new Vector3(-(hx + S / 2f) / 2f, H + 0.15f, 0f), new Vector3(S / 2f - hx, 0.3f, S), plaster, "painted_plaster_wall", false);
            // 天窓（南北に長い帯）。ほとんど板で塞がれ、北の端だけ割れて光が入る
            for (int k = 0; k < 12; k++)
            {
                float z = -S / 2f + 1.1f + k * 2.2f;
                if (k >= 9) B(g, "sky open", new Vector3(0f, H + 1.2f, z), new Vector3(hx * 2f, 0.02f, 2.1f), Lib.Glow("sky open", new Color(0.7f, 0.76f, 0.82f), 2.4f), col: false);
                else B(g, "boarded", new Vector3(0f, H + 1.1f, z), new Vector3(hx * 2f, 0.04f, 2.1f), Ply, "plywood", false);
                B(g, "rafter", new Vector3(0f, H + 1.0f, z - 1.1f), new Vector3(hx * 2f, 0.25f, 0.12f), DarkSteel, col: false);
            }
            foreach (var s in new[] { -1f, 1f }) B(g, "well", new Vector3(s * hx, H + 0.6f, 0f), new Vector3(0.25f, 1.2f, S), plaster, col: false);
            Lib.Lamp(g, new Vector3(0f, H + 1f, 9f), new Color(1f, 0.95f, 0.85f), 20f, 10f, shadows: true, spotAngle: 55f, dir: new Vector3(0.1f, -1f, -0.35f));
            Beam(g, new Vector3(0f, H + 1.1f, 10f), new Vector3(0.8f, 0f, 6f), 2.6f, 0.5f);
            Beam(g, new Vector3(-2.5f, H + 1.1f, 11f), new Vector3(-1.5f, 0f, 7.5f), 1.4f, 0.4f);
            // 回廊（東西）。東の回廊の中央が落ちて、1 階へ斜めの板（登れる）
            foreach (var s in new[] { -1f, 1f })
            {
                float xc = s * (xg + S / 2f) / 2f;
                if (s < 0) B(g, "gallery slab", new Vector3(xc, M - 0.15f, 0f), new Vector3(gal, 0.3f, S - 0.01f), Lib.M("gen_mall_tile_worn", new Color(0.76f, 0.75f, 0.73f), smooth: 1.2f, bump: 0.8f), "gen_mall_tile_worn");
                else
                {
                    B(g, "gallery slab N", new Vector3(xc, M - 0.15f, 8f), new Vector3(gal, 0.3f, 10f), Lib.M("gen_mall_tile_worn", new Color(0.76f, 0.75f, 0.73f), smooth: 1.2f, bump: 0.8f), "gen_mall_tile_worn");
                    B(g, "gallery slab S", new Vector3(xc, M - 0.15f, -10f), new Vector3(gal, 0.3f, 6f), Lib.M("gen_mall_tile_worn", new Color(0.76f, 0.75f, 0.73f), smooth: 1.2f, bump: 0.8f), "gen_mall_tile_worn");
                    var cs = Child(g, "set:ceiling_collapse"); Child(cs, "source: collapsed gallery").transform.localPosition = new Vector3(xc, M, -2.5f);
                    var fall = Ex(B(cs, "d:rubble fallen slab", new Vector3(xc - 0.4f, M / 2f - 0.1f, -2.5f), new Vector3(gal, 0.3f, 7.4f), Lib.M("concrete_floor_damaged_01", new Color(0.55f, 0.53f, 0.5f)), "concrete_floor_damaged_01"));   // 例外：ギャラリーから床へ斜めに落ちた床板（両端が刺さっている）
                    fall.transform.localRotation = Quaternion.Euler(-34f, 0f, 4f);
                    Mdl(cs, "rubble_a", new Vector3(xc - 1f, 0f, -5.5f), 20f, true);
                    Mdl(cs, "rubble_b", new Vector3(xc - 2.2f, 0f, -3.8f), 120f, true);
                    Mdl(g, "cables_a", new Vector3(xc, M - 0.3f, 3f), 90f, false).name = "d:ceiling hanging cables";
                    Mdl(g, "duct_broken", new Vector3(xc, M - 0.35f, 0f), 90f, false);
                    B(g, "rebar", new Vector3(xc, M - 0.15f, 3.05f), new Vector3(gal, 0.04f, 0.1f), Lib.Plain("rebar", new Color(0.25f, 0.14f, 0.08f), 0.2f), col: false);
                    Lib.Decal(g, "gen_d_dust", new Vector3(xc - 1f, 0f, -3f), Vector3.up, Vector2.one * 5f, 0f, null, 0f, "d:dust collapse");
                }
                if (s < 0 && Patterns) { B(g, "gallery fascia", new Vector3(s * xg, M - 0.35f, (-S / 2f + 5.4f) / 2f), new Vector3(0.14f, 0.7f, S / 2f + 5.4f), plaster, "painted_plaster_wall", false); B(g, "gallery fascia", new Vector3(s * xg, M - 0.35f, (S / 2f + 7.4f) / 2f), new Vector3(0.14f, 0.7f, S / 2f - 7.4f), plaster, "painted_plaster_wall", false); }
                else B(g, "gallery fascia", new Vector3(s * xg, M - 0.35f, 0f), new Vector3(0.14f, 0.7f, S), plaster, "painted_plaster_wall", false);
                for (int k = 0; k < 6; k++)
                {
                    float z = -S / 2f + 2.2f + k * 4.3f;
                    if (s > 0 && z > -7f && z < 3f) continue;
                    if (s < 0 && Patterns && z > 4f && z < 9f) continue;   // play1 3：エスカレーターの上の乗り口
                    B(g, "rail", new Vector3(s * xg, M + 0.5f, z), new Vector3(0.05f, 1.0f, 4.2f), Lib.Glass(new Color(0.6f, 0.68f, 0.68f, 0.22f)));
                    if (k % 2 == 0) Lib.Decal(g, "gen_d_cracked_glass", new Vector3(s * xg - s * 0.03f, M + 0.5f, z), new Vector3(-s, 0f, 0f), new Vector2(1.6f, 1f), k * 50f, null, 0f, "d:glass rail");
                }
                foreach (var cz in new[] { -9f, -3f, 3f, 9f }) B(g, "column", new Vector3(s * (xg + 0.45f), M / 2f - 0.15f, cz), new Vector3(0.75f, M - 0.3f, 0.75f), plaster, "painted_plaster_wall");
                Bay(g, new Vector3(s * xg, 0f, s > 0 ? 8.5f : -8.5f), 7.5f, gal - 0.3f, M - 0.3f, new Vector3(-s, 0f, 0f));
                Keep(g, s * xg, (s > 0 ? 8.5f : -8.5f) - 4f, s * (xg - 2.5f), (s > 0 ? 8.5f : -8.5f) + 4f); Keep(g, s * xg, -S / 2f, s * S / 2f, S / 2f);
                for (int k = 0; k < 2; k++)
                {
                    float z = -6f + k * 12f;
                    var sh = Ex(Mdl(g, "shutter_down", new Vector3(s * (S / 2f - 0.25f), M, z), s > 0 ? 270f : 90f, true));
                    if (sh != null) sh.transform.localScale = new Vector3(2f, 1f, 1f);
                }
                Emergency(g, new Vector3(s * (S / 2f - 0.11f), M + 3f, -9f), new Vector3(-s, 0f, 0f), 10f, 0.7f, s < 0);
            }
            // 1 階：止まったエスカレーター 1 基（西の回廊へ）、倒れた案内板、フードコートの机の残り、焼けた跡
            // play1 3（何度も指摘）：前は南北向きで、上り切った先に床が無かった（宙で終わる）。西の回廊の端へ東から上り、上の乗り口を回廊の床に 0.8 m 重ねる
            if (Patterns) { var e = Mdl(g, "escalator", new Vector3(-xg + 8.4f, -0.045f, 6.4f), 90f, false); if (e != null) { e.name = "escalator 2"; EscCol(e); } Keep(g, -xg - 1f, 5.4f, -xg + 9.2f, 7.4f); }
            else { Mdl(g, "escalator", new Vector3(-6.5f, 0f, 4f), 180f, true); Keep(g, -7.5f, -5.4f, -5.5f, 4f); }
            for (int k = 0; k < 3; k++) Mdl(g, "food_table", new Vector3(2.5f + k * 2.6f, 0f, -9f + (k % 2) * 1.6f), k * 25f);
            Drop(Mdl(g, "food_table", new Vector3(4f, 0f, -5.5f), 30f), 0f, 80f, 0.05f);   // 倒れた机（物理で落とす）
            B(g, "directory down", new Vector3(-2f, 0.18f, 1f), new Vector3(1.4f, 0.3f, 2.4f), DarkSteel).transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            Lib.Decal(g, "gen_d_scorch", new Vector3(1.5f, 0f, 2f), Vector3.up, Vector2.one * 3.5f, 0f, null, 0f, "d:combat scorch center");
            Mdl(g, "campfire", new Vector3(1.5f, 0f, 2f), 0f, false).name = "d:camp fire center";
            Lib.Lamp(g, new Vector3(1.5f, 1.05f, 2f), new Color(1f, 0.5f, 0.2f), 4f, 0.4f);
            Mdl(g, "bedroll", new Vector3(3.2f, 0f, 3.4f), 70f, false); Mdl(g, "bedroll", new Vector3(-0.5f, 0f, 3.8f), 110f, false);
            P(g, "BoxPortable_B", 3.8f, 1.2f, 15f); P(g, "BoxPortable_D", 4.2f, 1.6f, 70f);
            B(g, "inlay", new Vector3(0f, 0.004f, 0f), new Vector3(9f, 0.008f, 20f), Lib.M("terrazzo_tiles", new Color(0.62f, 0.6f, 0.56f), smooth: 1.2f), "terrazzo_tiles", false);
            Mdl(g, "bench", new Vector3(-1f, 0f, -6f), 90f);
            var lo = LightOpt(g, "emergency", 3); Emergency(lo, WallPoint(i, Side.S, 0f, 3.2f).p, Vector3.forward, 10f, 0.9f);
            var lp = LightOpt(g, "partial", 1); Downlight(lp, new Vector3(-(xg + 2.5f), M - (Patterns ? 0.445f : 0.32f), -6f), true, 8f, 1f); Emergency(lp, WallPoint(i, Side.S, 0f, 3.2f).p, Vector3.forward, 8f, 0.7f);
            Decay(g, new DecayOpt { Amount = 0.8f, CeilingHoles = false, CeilY = M });
            Loot(g, new Vector3(3.5f, 0.05f, 2.4f)); Loot(g, new Vector3(-10f, M + 0.05f, 4f)); Loot(g, new Vector3(9f, 0.05f, -2f)); Loot(g, new Vector3(5f, 0.8f, -9f)); Loot(g, new Vector3(-9f, 0.05f, -10f));
            Spawner(g, new Vector3(-8f, 0.05f, 9f)); Spawner(g, new Vector3(8f, 0.05f, -9f)); Spawner(g, new Vector3(-10f, M + 0.05f, -8f));
            return g;
        }

        // ---------- 大通路（6 種）。中央の歩く所（幅 9）、両側に店の区画、端に左右の店へのつなぎ目 ----------
        static GameObject MallHall(string name, int v)
        {
            float L = v == 1 ? 30f : v == 4 || v == 5 ? 24f : 22f;
            float SZ = v == 4 || v == 5 ? 24f : 17f;
            float walk = v == 4 || v == 5 ? 12f : 9f, H = v == 4 ? 8f : 6.5f;
            float bz = walk / 2f, bd = SZ / 2f - bz;         // 区画の奥行き
            float cx = L / 2f - 2.6f;                           // 横のつなぎ目の位置
            var cons = new List<(Side, float)> { (Side.E, 0f), (Side.W, 0f), (Side.N, -cx), (Side.N, cx), (Side.S, -cx), (Side.S, cx) };
            if (v == 3) cons[3] = (Side.N, 0f);                 // T 字：北の中央に枝
            var g = Room(name, L, SZ, H, Zone.Mall, cons);
            var i = I(g);
            var pil = Lib.M("painted_plaster_wall", new Color(0.68f, 0.67f, 0.63f), bump: 0.6f);
            Keep(g, -L / 2f, -1.6f, L / 2f, 1.6f);              // 歩く所の真ん中は空けておく
            Keep(g, -L / 2f, bz - 0.4f, L / 2f, SZ / 2f); Keep(g, -L / 2f, -SZ / 2f, L / 2f, -bz + 0.4f);   // 両側の帯（区画・壁の裏）は荒れを置かない
            // 両側の帯：つなぎ目への通り道（幅 3.6）、店の区画、残りは柱と閉じた壁
            foreach (var s in new[] { -1f, 1f })
            {
                var side = s > 0 ? Side.N : Side.S;
                var gaps = i.Cons.Where(c => c.side == side).Select(c => c.off).ToList();
                // 区画の範囲：通り道の間
                float x0 = -L / 2f, segs = 0;
                var spans = new List<(float a, float b)>();
                foreach (var o in gaps.OrderBy(x => x)) { spans.Add((x0, o - 1.8f)); x0 = o + 1.8f; }
                spans.Add((x0, L / 2f));
                var bays = new List<(float mid, float half)>();   // 区画の前には柱を立てない（区画の柱型と看板がある）
                foreach (var (a, b) in spans)
                {
                    float w = b - a;
                    if (w < 1f)
                    {
                        // play5 1：通り道の壁と部屋の端の壁の間（50 cm）が奥まで空いた細い隙間として残っていた → 壁で埋める（前の面は 2 mm 奥）
                        float flo = a + (a <= -L / 2f + 0.01f ? WallT / 2f : 0.2f) - 0.003f, fhi = b - (b >= L / 2f - 0.01f ? WallT / 2f : 0.2f) + 0.003f;
                        if (fhi - flo > 0.01f) B(g, "passage end fill", new Vector3((flo + fhi) / 2f, H / 2f, s * (bz + 0.002f + (bd - 0.008f) / 2f)), new Vector3(fhi - flo, H, bd - 0.008f), pil, "painted_plaster_wall");
                        continue;
                    }
                    float mid = (a + b) / 2f;
                    if (w >= 7f && segs++ < 1) { Bay(g, new Vector3(mid, 0f, s * bz), w - 1.2f, bd - 0.2f, H, new Vector3(0f, 0f, -s)); bays.Add((mid, (w - 1.2f) / 2f)); continue; }
                    // 閉じた壁（正面は石の腰壁と塞がれた窓）
                    B(g, "front wall", new Vector3(mid, H / 2f, s * (bz + 0.15f)), new Vector3(w, H, 0.3f), pil, "painted_plaster_wall");
                    if (w > 2.5f)
                    {
                        B(g, "front base", new Vector3(mid, 0.3f, s * (bz - 0.02f)), new Vector3(w, 0.6f, 0.06f), Granite(0.5f), "granite_tile", false);
                        var sh = Ex(Mdl(g, "shutter_down", new Vector3(mid, 0f, s * (bz - 0.06f)), s > 0 ? 180f : 0f, false));
                        if (sh != null) sh.transform.localScale = new Vector3(Mathf.Min(w - 0.6f, 6f) / 3.2f, 0.95f, 1f);
                        // 閉じた店の看板（消えている）、シャッターの落書き、貼り紙
                        int ti = Mathf.Abs((int)(mid * 13f + s * 5f + v * 7f)) % 7;
                        B(g, "front sign", new Vector3(mid, 4.0f, s * (bz - 0.04f)), new Vector3(Mathf.Min(w - 1f, 3.6f), 0.6f, 0.02f), Lib.M("gen_sign_" + Compose.ShopTypes[ti], new Color(0.55f, 0.55f, 0.55f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
                        Lib.Decal(g, "gen_d_graffiti" + (ti % 3), new Vector3(mid + 0.4f, 1.3f, s * (bz - 0.12f)), new Vector3(0f, 0f, -s), new Vector2(Mathf.Min(w - 1f, 2.6f), 1.3f), 0f, null, 0f, "d:combat shutter tag");
                        if (!Patterns) B(g, "front notice", new Vector3(mid - Mathf.Min(w, 6f) / 2f + 0.5f, 1.5f, s * (bz - (Patterns ? 0.032f : 0.05f))), new Vector3(Patterns ? 0.297f : 0.42f, Patterns ? 0.42f : 0.6f, Patterns ? 0.002f : 0.01f), Lib.M(ti % 2 == 0 ? "gen_notice_closed" : "gen_notice_keepout", new Color(0.8f, 0.78f, 0.72f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
                    }
                    // 帯の奥の空き（壁の裏）は床だけ
                }
                // 通り道の両側の壁（区画と分ける）
                foreach (var o in gaps)
                    foreach (var e in new[] { -1f, 1f })
                        B(g, "passage wall", new Vector3(o + e * 1.9f, H / 2f, s * (bz + bd / 2f - 0.003f)), new Vector3(0.2f, H, bd - 0.006f), pil, "painted_plaster_wall");
                // play4 3：通り道の壁と隣の区画の横壁の間に 20 cm の隙間が残っていた（埋める処理が 2 回目のランで止まっていた）→ 作るときに埋める
                foreach (var o in gaps)
                    foreach (var e in new[] { -1f, 1f })
                    {
                        float pw = o + e * 2.0f;
                        foreach (var (mid, half) in bays)
                        {
                            float bsd = mid - e * (half + 0.2f); float gap = (bsd - pw) * e;
                            if (gap > 0.005f && gap < 0.6f) B(g, "passage wall fill", new Vector3((pw + bsd) / 2f, H / 2f, s * (bz + bd / 2f - 0.003f)), new Vector3(gap + 0.02f, H, bd - 0.006f), pil, "painted_plaster_wall");
                        }
                    }
                foreach (var o in gaps) B(g, "passage head", new Vector3(o, (DoorH + 0.4f + H) / 2f, s * (bz + 0.16f)), new Vector3(3.78f, H - DoorH - 0.4f, 0.28f), pil, "painted_plaster_wall");
                // 歩く所の縁：柱
                for (float x = -L / 2f + 3f; x < L / 2f - 1f; x += 6f) if (!gaps.Any(o => Mathf.Abs(o - x) < 2.2f) && !bays.Any(q => Mathf.Abs(q.mid - x) < q.half + 0.3f)) B(g, "column", new Vector3(x, H / 2f, s * (bz - 0.4f)), new Vector3(0.6f, H, 0.6f), Granite(0.42f), "granite_tile");
                // 縁の床の帯
                B(g, "floor border", new Vector3(0f, 0.004f, s * (bz - 0.9f)), new Vector3(L - 0.2f, 0.008f, 0.35f), Granite(0.4f), "granite_tile", false);
            }
            if (Patterns) foreach (var s in new[] { -1f, 1f }) foreach (var o in i.Cons.Where(c => c.side == (s > 0 ? Side.N : Side.S)).Select(c => c.off).ToList()) Passage(g, o, s, bz, bd, v);
            // 天井：中央の明かり取り（暗い）と落ちた天井板
            // 2026-12-11 ユーザー指摘「天井の作りが怪しい」：格子と換気口が平らな絵で、中央の帯は端が壁に届かない黒い板だった
            //   → 両側は本編の吊り天井、中央は端の壁まで届く石こうボードの下がり天井（浅く・明るい色・縁つき）
            float cd = Patterns ? 0.45f : 0.8f;
            if (Patterns)
            {
                var gyp = Lib.M("painted_plaster_wall", new Color(0.66f, 0.65f, 0.62f), bump: 0.4f);
                B(g, "ceiling cove", new Vector3(0f, H - cd / 2f, 0f), new Vector3(L - 0.2f, cd, 3f), gyp, "painted_plaster_wall", false);
                foreach (var s in new[] { -1f, 1f }) B(g, "cove lip", new Vector3(0f, H - cd + 0.02f, s * 1.53f), new Vector3(L - 0.2f, 0.06f, 0.06f), Lib.Plain("ceiling edge", new Color(0.42f, 0.42f, 0.41f), 0.35f, 0.2f), col: false);
                // 店へ抜ける通り道の天井（出入口の上の壁の裏が、上まで抜けた黒い穴に見えた）
                foreach (var s in new[] { -1f, 1f }) foreach (var o in i.Cons.Where(c => c.side == (s > 0 ? Side.N : Side.S)).Select(c => c.off).ToList())
                    B(g, "passage ceiling", new Vector3(o, DoorH + 0.46f, s * (bz + 0.3f + (bd - 0.4f) / 2f)), new Vector3(3.6f, 0.1f, bd - 0.4f), gyp, "painted_plaster_wall", false);
            }
            else B(g, "ceiling cove", new Vector3(0f, H - 0.4f, 0f), new Vector3(L - 1f, 0.8f, 3f), Lib.M("painted_plaster_wall", new Color(0.5f, 0.5f, 0.48f)), col: false);
            if (!Patterns) B(g, "cove underside", new Vector3(0f, H - 0.805f, 0f), new Vector3(L - 1.1f, 0.01f, 2.9f), Lib.M("gen_ceiling_grid", new Color(0.62f, 0.62f, 0.6f)), "gen_ceiling_grid", false);
            // 天井の帯の照明：ほとんど消えている。1 か所だけ生きていて、通路の先の目印になる
            for (int k = 0; k < (int)((L - 4f) / 4f); k++) { float x = -L / 2f + 3f + k * 4f; Panel(g, new Vector3(x, H - cd, 0f), k == 1 + (v % 3) ? 1 : k % 3 == 2 ? 2 : 0, 8f, 0.9f); }
            var r = R(name);
            if (Patterns)
            {
                foreach (var s in new[] { -1f, 1f }) GameCeiling(g, H, -L / 2f + 0.12f, L / 2f - 0.12f, Mathf.Min(s * 1.53f, s * bz), Mathf.Max(s * 1.53f, s * bz), StableHash(name) + (int)s);
                var cs = Tag(g, "d:ceiling"); var rc = new System.Random(StableHash(name) ^ 0x7c);
                for (int k = 0; k < (int)(L / 5f); k++) Lib.Decal(cs, k % 3 == 2 ? "gen_d_mold" : "gen_d_water_stain", new Vector3(-L / 2f + 2f + k * 5f + U(rc, 0f, 2f), H - CeilDrop - 0.02f, (k % 2 == 0 ? -1f : 1f) * (1.53f + bz) / 2f), Vector3.down, Vector2.one * U(rc, 1.6f, 2.6f), U(rc, 0f, 360f), new Color(0.3f, 0.27f, 0.24f));
            }
            if (Patterns) for (int k = 0; k < 3; k++) r.NextDouble();   // 後の物の乱数の順番を変えない
            // 天井：外れて垂れた天井板と配線、抜けた所の暗い穴
            if (!Patterns)
            {
                var gridM = Lib.M("gen_ceiling_grid", new Color(0.6f, 0.6f, 0.58f));
                for (int k = 0; k < 3; k++)
                {
                    float hx = -L / 2f + 4f + k * (L - 8f) / 2f + (float)r.NextDouble() * 2f, hz = (k % 2 == 0 ? -1f : 1f) * (bz - 2.4f);
                    var ht = B(g, "hanging tile", new Vector3(hx, H - 0.6f, hz), new Vector3(0.6f, 0.02f, 1.2f), gridM, col: false); ht.transform.localRotation = Quaternion.Euler(50f + k * 10f, k * 35f, 0f);
                    B(g, "ceiling gap", new Vector3(hx, H - 0.002f, hz), new Vector3(0.62f, 0.01f, 1.22f), Patterns ? Plenum : Lib.Plain("void", new Color(0.03f, 0.03f, 0.03f)), col: false);
                    Mdl(g, "cables_a", new Vector3(hx - 0.5f, H - 0.1f, hz), k * 60f, false);
                }
            }
            for (float x = -L / 2f + 3f; x < L / 2f - 2f; x += 3f)
                foreach (var z in new[] { -bz + 1.6f, bz - 1.6f })
                {
                    int st = r.Next(10); Panel(g, new Vector3(x, H, z), st < 7 ? 0 : st < 9 ? 2 : 0);
                }
            // 種類ごとの見どころ。部屋パターン（FIX_REQUEST 6）：中央の軸に大物を並べる。角の仮囲い・広場のステージ・フードコートは元のまま
            if (Patterns && v != 5) ConcourseAxis(g, L, bz, v);
            if (!Patterns || v == 2 || v == 4 || v == 5) switch (v)
            {
                case 0:   // 直線：キオスクと植え込み
                    Kiosk(g, new Vector3(-4f, 0f, 0f), 0f); Planter(g, new Vector3(5f, 0f, 0f));
                    Mdl(g, "bench", new Vector3(1f, 0f, -bz + 1.4f), 0f); P(g, "TrashCan", 9f, bz - 1.2f);
                    Mdl(g, "vending", new Vector3(7.6f, 0f, bz - 0.55f), 0f); Mdl(g, "vending", new Vector3(6.5f, 0f, bz - 0.6f), 8f);   // Fab：飲み物の自販機（m2：通路が単調）
                    break;
                case 1:   // 長い直線：止まったカートの列、仮設の防火扉、ベンチ
                    Planter(g, new Vector3(-8f, 0f, 0f)); Kiosk(g, new Vector3(6f, 0f, 0f), 90f);
                    for (int k = 0; k < 4; k++) Ex(P(g, "Trolley", -2f + k * 0.5f, -bz + 1.6f, 90f));   // 入れ子に重ねたカート（わざと重なる）
                    Mdl(g, "bench", new Vector3(12f, 0f, bz - 1.4f), 180f); Mdl(g, "bench", new Vector3(-13f, 0f, -bz + 1.4f), 0f);
                    Mdl(g, "vending", new Vector3(-10.5f, 0f, -bz + 0.55f), 180f);
                    break;
                case 2:   // 角：通路の半分が仮囲いで塞がれ L 字に折れる
                    if (Patterns) { Kiosk(g, new Vector3(L / 4f, 0f, 2.6f), 0f); AdBoard(g, new Vector3(L / 4f - 4f, 0f, 2.4f), 90f, 2); }   // play1 12：自立の仮囲いの板 → キオスクと広告板
                    else B(g, "corner hoarding", new Vector3(L / 4f, 1.6f, 2.2f), new Vector3(L / 2f - 3.5f, 3.2f, 0.06f), Ply, "plywood");
                    if (!Patterns) B(g, "corner hoarding print", new Vector3(L / 4f, 1.7f, 2.16f), new Vector3(4.4f, 2.2f, 0.01f), Lib.M("gen_hoarding"), col: false, fit: true);
                    if (false)
                    {
                        // r28「巨大な木目の板」：合板の継ぎ目（縦の押縁）、上の笠木、下の汚れ、落書きと張り紙
                        float hw = L / 2f - 3.5f, x0 = L / 4f - hw / 2f;
                        foreach (var zf in new[] { 2.2f - 0.045f, 2.2f + 0.045f })
                        {
                            for (float bx = x0 + 1.22f; bx < x0 + hw - 0.3f; bx += 1.22f) if (!(zf < 2.2f && Mathf.Abs(bx - L / 4f) < 2.3f)) B(g, "hoarding batten", new Vector3(bx, 1.6f, zf), new Vector3(0.07f, 3.2f, 0.03f), Lib.M("plywood", new Color(0.5f, 0.45f, 0.38f)), "plywood", false);
                            B(g, "hoarding cap", new Vector3(L / 4f, 3.22f, zf), new Vector3(hw, 0.06f, 0.03f), Lib.M("plywood", new Color(0.5f, 0.45f, 0.38f)), "plywood", false);
                            float nz = zf < 2.2f ? -1f : 1f; var nn = new Vector3(0f, 0f, nz); float fz = 2.2f + nz * 0.075f;
                            Lib.Decal(g, "gen_d_wear", new Vector3(L / 4f, 0.4f, fz), nn, new Vector2(hw, 0.8f), 0f, null, 0f, "d:wear hoarding base");
                            Lib.Decal(g, "gen_d_graffiti" + (nz > 0 ? 0 : 2), new Vector3(x0 + hw * 0.78f, 1.5f, fz), nn, new Vector2(2.4f, 1.2f), 0f, null, 0f, "d:combat hoarding tag");
                            Lib.Decal(g, "gen_d_water_stain", new Vector3(x0 + hw * 0.2f, 2.4f, fz), nn, new Vector2(1.6f, 1.6f), 0f, null, 0f, "d:water hoarding");
                        }
                    }
                    Keep(g, 0.5f, 1.5f, L / 2f - 1.5f, 3f);
                    if (!Patterns) { Planter(g, new Vector3(-6f, 0f, 0f)); Mdl(g, "scaffold", new Vector3(6f, 0f, 3.8f), 0f); }
                    break;
                case 3:   // T 字：枝の口に倒れたキオスク
                    Kiosk(g, new Vector3(-6f, 0f, -1f), 30f); Planter(g, new Vector3(6f, 0f, -1.5f));
                    Mdl(g, "bench", new Vector3(0f, 0f, -bz + 1.4f), 0f);
                    break;
                case 4:   // 広場：高い天井、中央のステージと倒れた季節の飾り（架空のセール）
                    B(g, "stage", new Vector3(0f, 0.25f, 0f), new Vector3(6f, 0.5f, 4f), Lib.M("oak_wood_planks", new Color(0.6f, 0.55f, 0.5f)), "oak_wood_planks");
                    B(g, "stage skirt", new Vector3(0f, 0.25f, -2.02f), new Vector3(6f, 0.5f, 0.02f), Lib.Plain("skirt", new Color(0.3f, 0.06f, 0.06f), 0.1f), col: false);
                    if (!Patterns) for (int k = 0; k < 5; k++) { var pole = B(g, "deco pole", new Vector3(-2.4f + k * 1.2f, 0.5f + 1.2f, 1.6f), new Vector3(0.06f, 2.4f, 0.06f), Steel, col: false); if (k == 3) pole.transform.localRotation = Quaternion.Euler(0f, 0f, 60f); }
                    if (!Patterns) B(g, "sale banner", new Vector3(0f, 3.0f, 1.62f), new Vector3(4.6f, 0.9f, 0.02f), Lib.M("gen_hoarding", new Color(0.8f, 0.6f, 0.55f)), col: false, fit: true).transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
                    if (Patterns) AdBoard(g, new Vector3(-2.0f, 0f, -3.1f), 0f, 1);   // ステージの前の広告板（見通しの区切り：audit_v6）
                    if (Patterns)
                    {
                        // verify（0-4：広場がほぼ空）：本編の 4 人掛けの椅子 2 列、ステージの角の大きな植木、売店と植え込みの島
                        Ex(P(g, "Bench_04", -6f, -4.2f, 90f)); Ex(P(g, "Bench_04", 6f, 2.4f, 270f));   // z 2.3 の見通しを切る（audit_v9）
                        P(g, "Plant01", -3.9f, 2.8f, 20f); P(g, "Plant01", 3.9f, -2.8f, 140f);
                        Kiosk(g, new Vector3(-8.5f, 0f, 3.0f), 0f); Island(g, new Vector3(6f, 0f, -3.8f), 0f, 1);
                    }
                    if (!Patterns) { Mdl(g, "bench", new Vector3(-6f, 0f, -3f), 30f); Mdl(g, "bench", new Vector3(6f, 0f, 3f), 200f); Planter(g, new Vector3(-7f, 0f, 3.5f)); }
                    break;
                case 5:   // フードコート：机と腰掛けの列、倒れた机がバリケード
                    for (int a = 0; a < 3; a++) for (int b = 0; b < 2; b++) { if (a == 1 && b == 0) continue; Mdl(g, "food_table", new Vector3(-6f + a * 6f, 0f, -2.5f + b * 5f), a * 15f + b * 40f); }
                    Drop(Mdl(g, "food_table", new Vector3(0f, 0f, -2.5f), 15f), 0f, 82f, 0.05f);   // 倒れた机（物理で落とす）
                    P(g, "TrashCan", -9f, -4.5f); P(g, "GarbageBag_B", -8.4f, -4.2f, 40f); P(g, "GarbageBag_A", 8f, 4.5f, 10f);
                    break;
            }
            var lo = LightOpt(g, "emergency", 3);
            foreach (var s in new[] { -1f, 1f }) Emergency(lo, new Vector3(s * (L / 2f - 0.11f), 3.4f, 2.5f), new Vector3(-s, 0f, 0f), 11f, 0.9f, s > 0);
            var lpar = LightOpt(g, "partial", 2);
            foreach (var s in new[] { -1f, 1f }) Emergency(lpar, new Vector3(s * (L / 2f - 0.11f), 3.4f, 2.5f), new Vector3(-s, 0f, 0f), 9f, 0.7f);
            { float ph = H - (Patterns ? cd - CeilDrop : 0f); Panel(lpar, new Vector3(-L / 4f, ph, 0f), 1, 9f, 1.4f); Panel(lpar, new Vector3(L / 4f + 1f, ph, 0f), 1, 9f, 1.2f); }   // 中央の下がり天井の下面（箱の中に埋まって、器具が見えない光になっていた）
            ExitSign(g, new Vector3(L / 2f - 0.11f, DoorH + 0.4f, 0f), Vector3.left); ExitSign(g, new Vector3(-L / 2f + 0.11f, DoorH + 0.4f, 0f), Vector3.right, false);
            Decay(g, new DecayOpt { Amount = 0.9f });
            if (Patterns) MallHallDress(g, L, H, bz, v);
            Loot(g, new Vector3(-L / 4f, 0.05f, bz - 1.2f)); Loot(g, new Vector3(L / 4f, 0.05f, -bz + 1.2f)); Loot(g, new Vector3(0f, 0.05f, 2.5f));
            Spawner(g, new Vector3(L / 2f - 3f, 0.05f, 1.5f)); Spawner(g, new Vector3(-L / 2f + 3f, 0.05f, -1.5f));
            return g;
        }
        // 部屋パターン：通路の壁と柱を本編の壁の覆われ方に近づける（r26：壁がむき出し、物語が薄い）
        //   閉じた店の壁に広告の看板、柱に巻いた広告と消火器・ごみ箱、天井から吊った案内板、シャッターの前のごみと水たまり
        static void MallHallDress(GameObject g, float L, float H, float bz, int v)
        {
            var frameM = DarkSteel; int k = 0;
            foreach (var fw in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "front wall" && t.parent == g.transform).ToList())
            {
                var p = fw.localPosition; var mf = fw.GetComponent<MeshFilter>(); float w = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.size.x : 0f; float s = Mathf.Sign(p.z); k++;
                if (w < 2.5f) continue;
                float zf = p.z - s * 0.16f;
                // r28「壁がきれい・落書きがない」：壁の上から垂れた水の跡、下の汚れの帯、大きな落書き
                var wn = new Vector3(0f, 0f, -s);
                Lib.Decal(g, "gen_d_water_stain", new Vector3(p.x + w * 0.2f, H - 1.6f, zf - s * 0.005f), wn, new Vector2(Mathf.Min(3f, w * 0.5f), 2.6f), 0f, null, 0f, "d:water wall top");
                Lib.Decal(g, "gen_d_wear", new Vector3(p.x, 0.35f, zf - s * 0.006f), wn, new Vector2(w * 0.9f, 0.7f), 0f, null, 0f, "d:wear wall base");
                Lib.Decal(g, "gen_d_graffiti" + ((k + 1) % 3), new Vector3(p.x + w * 0.22f, 1.5f, zf - s * 0.007f), wn, new Vector2(Mathf.Min(2.6f, w * 0.4f), 1.3f), 0f, null, 0f, "d:combat wall tag");
                B(g, "ad lightbox", new Vector3(p.x - w / 4f, 2.4f, zf - s * 0.05f), new Vector3(Mathf.Min(2.0f, w / 2.5f - 0.2f) > 1.75f ? 1.98f : 1.02f, 1.4f, 0.1f), frameM, col: false);
                {   // 縦長の絵を横に引き伸ばしていた → 縦横の比のまま、幅があれば 2 枚並べる
                    float lw = Mathf.Min(2.0f, w / 2.5f - 0.2f); int pn = lw > 1.75f ? 2 : 1;
                    for (int q = 0; q < pn; q++) B(g, "ad print", new Vector3(p.x - w / 4f + (pn == 1 ? 0f : (q - 0.5f) * 0.96f), 2.4f, zf - s * 0.105f), new Vector3(0.86f, 1.2f, 0.01f), Lib.M("gen_poster_" + ((k * 3 + q * 2 + g.name.Length) % 8), new Color(0.75f, 0.75f, 0.75f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
                }
                if (k % 2 == 0) P(g, "FireHoseReel", p.x + w / 4f, zf - s * 0.2f, s > 0 ? 180f : 0f);   // 床に立つ消火栓の箱
                Lib.Decal(g, "gen_d_trash", new Vector3(p.x + 0.6f, 0.012f, zf - s * 0.9f), Vector3.up, new Vector2(2.2f, 1.2f), k * 37f, null, 0f, "d:camp shutter trash");
                if (k % 3 == 1) Lib.Decal(g, "gen_d_puddle", new Vector3(p.x - 1.2f, 0.011f, zf - s * 1.8f), Vector3.up, new Vector2(2.4f, 1.6f), k * 53f, null, 0f, "d:water puddle");
            }
            int c = 0;
            foreach (var col in g.GetComponentsInChildren<Transform>(true).Where(t => t.name == "column" && t.parent == g.transform).ToList())
            {
                var p = col.localPosition; float s = Mathf.Sign(p.z); c++;
                // 柱の通路側の面に広告、2 本に 1 本はごみ箱を柱に添える
                B(g, "column ad", new Vector3(p.x, 1.9f, p.z - s * 0.31f), new Vector3(0.5f, 1.1f, 0.01f), Lib.M("gen_poster_" + ((c * 3 + v) % 8), new Color(0.72f, 0.72f, 0.72f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
                Lib.Decal(g, c % 3 == 0 ? "gen_d_graffiti" + (c % 3) : "gen_d_wear", new Vector3(p.x + 0.31f, 1.2f, p.z), Vector3.right, new Vector2(0.55f, 1.0f), 0f, null, 0f, "d:combat column mark");
                if (c % 2 == 0) P(g, "TrashCan", p.x + 0.6f, p.z - s * 0.1f);
            }
            // 床の汚れ（r27：通路がきれいすぎ）：歩いた跡のすり減り、ほこりのたまり、ひび。壁ぎわほど濃く
            int n = 0;
            for (float x = -L / 2f + 2.5f; x < L / 2f - 1.5f; x += 4.5f, n++)
            {
                float zs = (n % 2 == 0 ? 1f : -1f) * (bz - 1.3f);
                Lib.Decal(g, "gen_d_dust", new Vector3(x, 0.013f, zs), Vector3.up, new Vector2(3.2f, 2.2f), n * 41f, null, 0f, "d:dust floor edge");
                Lib.Decal(g, n % 3 == 0 ? "gen_d_cracks" : "gen_d_wear", new Vector3(x + 2f, 0.014f, (n % 3 - 1) * 1.1f), Vector3.up, new Vector2(2.6f, 2f), n * 67f, null, 0f, "d:wear floor walk");
                if (n % 3 == 1) Lib.Decal(g, "gen_d_dust", new Vector3(x + 1f, 0.015f, -zs * 0.9f), Vector3.up, new Vector2(2.2f, 1.6f), n * 23f, null, 0f, "d:dust floor edge");
            }
            // 撃ち合いの跡：通路の両側の壁・シャッターに弾痕、1 か所焦げ
            int fwi = 0;
            foreach (var fw in g.GetComponentsInChildren<Transform>(true).Where(t => (t.name == "front wall" || t.name == "column") && t.parent == g.transform).ToList())
            {
                if (fwi++ % 2 == 1) continue; var p = fw.localPosition; float s = Mathf.Sign(p.z), dz = fw.name == "column" ? 0.31f : 0.32f;
                Lib.Decal(g, "gen_d_bullet_holes", new Vector3(p.x + 0.3f, 1.3f + (fwi % 3) * 0.2f, p.z - s * dz), new Vector3(0f, 0f, -s), new Vector2(1.0f, 0.8f), fwi * 30f, null, 0f, "d:combat wall holes");
                if (fwi % 5 == 1) Lib.Decal(g, "gen_d_scorch", new Vector3(p.x - 0.4f, 0.9f, p.z - s * (dz + 0.005f)), new Vector3(0f, 0f, -s), new Vector2(1.6f, 1.6f), 0f, null, 0f, "d:combat wall scorch");
            }
            // 天井から吊った案内板（2 本の吊りワイヤー）
            for (float x = -L / 2f + 5f; x < L / 2f - 3f; x += 9f)
            {
                var sg = Child(g, "hanging sign"); sg.transform.localPosition = new Vector3(x, H - 1.3f, 0f);
                B(sg, "sign box", new Vector3(0f, 0f, 0f), new Vector3(0.1f, 0.5f, 2.2f), frameM, col: false);
                foreach (var sx in new[] { -0.06f, 0.06f }) B(sg, "sign face", new Vector3(sx, 0f, 0f), new Vector3(0.01f, 0.42f, 2.0f), Lib.M("gen_sign_Mall", new Color(0.6f, 0.6f, 0.6f)), col: false, fit: true, yaw: sx > 0 ? 90f : 270f);
                foreach (var sz in new[] { -0.9f, 0.9f }) B(sg, "sign wire", new Vector3(0f, 0.25f + (1.3f - 0.25f) / 2f - 0.02f, sz), new Vector3(0.01f, 1.3f - 0.25f, 0.01f), frameM, col: false);
                Settle.Tag(sg, "c");
            }
        }
        static void Kiosk(GameObject g, Vector3 p, float yaw)
        {
            var k = Child(g, "kiosk"); k.transform.localPosition = p; k.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            B(k, "kiosk base", new Vector3(0f, 0.55f, 0f), new Vector3(2.4f, 1.1f, 1.6f), Lib.M("wood_cabinet_worn_long", new Color(0.6f, 0.55f, 0.5f)), "wood_cabinet_worn_long");
            B(k, "kiosk top", new Vector3(0f, 1.12f, 0f), new Vector3(2.5f, 0.05f, 1.7f), Granite(0.5f), "granite_tile");
            foreach (var sx in new[] { -1.15f, 1.15f }) foreach (var sz in new[] { -0.75f, 0.75f }) B(k, "kiosk post", new Vector3(sx, 1.75f, sz), new Vector3(0.06f, 1.3f, 0.06f), DarkSteel, col: false);
            B(k, "kiosk roof", new Vector3(0f, 2.45f, 0f), new Vector3(2.7f, 0.15f, 1.9f), DarkSteel);
            B(k, "kiosk sign", new Vector3(0f, 2.75f, 0f), new Vector3(Patterns ? 1.8f : 2.2f, 0.45f, 0.04f), Lib.M(Patterns ? "gen_sign_kiosk" : "gen_sign_FoodCourt", new Color(0.7f, 0.7f, 0.7f)), col: false, fit: true);
            var sh = Patterns ? null : Ex(Mdl(k, "shutter_half", new Vector3(0f, 1.1f, -0.82f), 180f, false)); if (sh != null) sh.transform.localScale = new Vector3(0.75f, 0.35f, 0.4f);
            if (Patterns)
            {   // 何も無い台だった（r35）：レジ、飲み物の紙コップ、仕切りの板
                Ex(Cc(k, "ph_CashRegister_01", 0.75f, -0.35f, 180f, 1.146f));
                foreach (var (cx, cz) in new[] { (-0.9f, -0.5f) }) Ex(P(k, "PaperCup", cx, cz, cx * 90f, 1.146f));
                Ex(Cc(k, "ms_plastic_crate|ph_plastic_crate_03", -0.5f, 0.35f, 12f, 1.146f));
                foreach (var sz in new[] { -1f, 1f }) B(k, "d:print", new Vector3(0f, 0.6f, sz * 0.803f), new Vector3(1.38f, 0.46f, 0.004f), Lib.M("gen_sign_kiosk", new Color(0.7f, 0.7f, 0.7f)), col: false, fit: true, yaw: sz > 0 ? 180f : 0f);
            }
            if (Patterns) Settle.Tag(k, "x");   // 大物として数える（FIX_REQUEST 3）
        }
        static void Planter(GameObject g, Vector3 p)
        {
            float h = Patterns ? 1.0f : 0.84f;   // 部屋パターン：腰の高さの遮蔽物（約 1 m、REBUILD_REQUEST 2-1）
            var pl = B(g, "planter", p + new Vector3(0f, h / 2f, 0f), new Vector3(3.2f, h, 1.3f), Granite(0.5f), "granite_tile"); if (Patterns) Settle.Tag(pl, "x");
            B(g, "soil", p + new Vector3(0f, h + 0.01f, 0f), new Vector3(3f, 0.02f, 1.1f), Lib.Plain("soil", new Color(0.12f, 0.1f, 0.08f), 0.1f), col: false);
            if (!Patterns) { P(g, "Plant03", p.x - 0.7f, p.z, 20f, h + 0.02f); P(g, "Plant02", p.x + 0.7f, p.z + 0.1f, 70f, h + 0.02f); return; }
            // 部屋パターン：同じ植木の繰り返しをやめ、置き場所ごとに荒れ方を変える（枯れて抜かれた・ごみ捨て場になった）
            int v = (StableHash(g.name) ^ (int)(p.x * 7f) ^ (int)(p.z * 13f)) & 3;
            if (v == 0) { P(g, "Plant03", p.x - 0.7f, p.z, 20f, h + 0.02f); P(g, "Plant02", p.x + 0.7f, p.z + 0.1f, 70f, h + 0.02f); }
            else if (v == 1) { P(g, "Plant02", p.x + 0.8f, p.z, 110f, h + 0.02f); P(g, "GarbageBag_A", p.x - 0.8f, p.z + 0.1f, 30f, h + 0.02f); }
            else if (v == 2) { P(g, "Cardboard_Box_A", p.x - 0.5f, p.z, 15f, h + 0.02f); P(g, "GarbageBag_A", p.x + 0.7f, p.z - 0.1f, 200f, h + 0.02f); }
            else P(g, "Plant03", p.x, p.z, 200f, h + 0.02f);
            Lib.Decal(g, "gen_d_graffiti" + (v % 3), p + new Vector3(0f, h * 0.5f, 0.66f), Vector3.forward, new Vector2(1.6f, 0.7f), 0f, null, 0f, "d:combat planter tag");
            Lib.Decal(g, "gen_d_water_stain", p + new Vector3(0.6f, h * 0.45f, -0.66f), Vector3.back, new Vector2(1.4f, 0.8f), 0f, null, 0f, "d:water planter");
            Lib.Decal(g, "gen_d_trash", p + new Vector3(1.9f, 0.005f, 0.4f), Vector3.up, new Vector2(1.2f, 1f), 30f, null, 0f, "d:litter planter");
        }
    }
}
