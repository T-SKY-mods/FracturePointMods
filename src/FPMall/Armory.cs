using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 武器部屋（2026-12-15 の依頼、docs/rework/keycard/KEYCARD_REQUEST.md）：吹き抜けの 2 階の北側、3 軒並んだ店の真ん中。元は銃砲店で、いまは警備の武器庫。
    //   吹き抜け（Atrium_Skylight）は生成の規則でどの階にも必ず 1 つあり、エスカレーターで上がった先がこの回廊。部屋は固定の形で吹き抜けの部品の中に作る
    //   （生成の抽選に足さないので、必ず出て、ほかの部屋と重ならない）。入口はシャッターだけ
    public static partial class Kit
    {
        public const float ArmM = 4.4f, ArmZ = 13.9f, ArmBack = 5f, ArmHW = 4.4f, ArmD = 4.9f, ArmH = 3.3f, ArmDoorW = 3.2f, ArmDoorH = 2.8f;
        public const string ArmName = "FPMall armory";
        static GameObject ArmModel(GameObject p, string n, Vector3 pos, float yaw, params (Vector3 c, Vector3 s)[] cols)
        {
            var g = Lib.CC0(p, n, false); if (g == null) return null;
            // てかりを抑える（布や木の天板が真っ白に飛んでいた、採点 3/3）
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true)) foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") > 0.45f) m.SetFloat("_Smoothness", 0.4f);
            g.name = "armory " + n.Replace("bl2_", ""); g.transform.localPosition = pos; g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            foreach (var (c, s) in cols) { var b = g.AddComponent<BoxCollider>(); b.center = c; b.size = s; }
            return g;
        }
        // 武器部屋の分だけ、吹き抜けの北の外形を 5 m 奥へ広げる：北の壁の 2 階の真ん中に部屋の正面が入る穴をあけ、1 階の北の 2 つの出入口は短い通路で奥の境目までつなぐ
        static void ArmoryBay(GameObject g, Info info)
        {
            float S = info.SX, z0 = info.SZ / 2f, ow = ArmHW + 0.15f, y0 = ArmM - 0.3f, y1 = ArmM + ArmH + 0.22f, zc = z0 - WallT / 4f, hw = 10f - DoorW / 2f; var wm = WallM(info.Z); var ws = WallS(info.Z);
            GameObject mid = null; for (int i = 0; i < g.transform.childCount; i++) { var c = g.transform.GetChild(i); if (c.name == "wall N" && Mathf.Abs(c.localPosition.x) < 0.1f) mid = c.gameObject; }
            if (mid == null) { Main.Log("armory bay: north wall not found"); return; }
            Object.DestroyImmediate(mid);
            void W(float xa, float xb, float ya, float yb) => B(g, "wall N", new Vector3((xa + xb) / 2f, (ya + yb) / 2f, zc), new Vector3(xb - xa, yb - ya, WallT / 2f), wm, ws);
            W(-hw, hw, 0f, y0); W(-hw, hw, y1, info.H); W(-hw, -ow, y0, y1); W(ow, hw, y0, y1);
            for (int i = 0; i < g.transform.childCount; i++)
            {
                var c = g.transform.GetChild(i); if (c.name != "FPMall door N") continue; float x = c.localPosition.x, zm = z0 + ArmBack / 2f;
                c.localPosition += new Vector3(0f, 0f, ArmBack);
                // 使われない口は、前と同じ所（吹き抜けの壁）でも塞ぐ
                var plug = c.Find("plug"); if (plug != null) { var q = Object.Instantiate(plug.gameObject, plug); q.name = "plug front"; q.transform.localPosition = new Vector3(0f, 0f, -ArmBack); q.transform.localRotation = Quaternion.identity; }
                var p = Child(g, "north passage");
                B(p, "floor", new Vector3(x, -0.1f, zm), new Vector3(DoorW + 0.2f, 0.2f, ArmBack), FloorM(info.Z), FloorS(info.Z));
                B(p, "ceiling", new Vector3(x, DoorH + 0.1f, zm), new Vector3(DoorW + 0.2f, 0.2f, ArmBack), CeilM(info.Z), CeilS(info.Z), col: false);
                foreach (var s in new[] { -1f, 1f })
                {
                    B(p, "wall passage", new Vector3(x + s * (DoorW / 2f + 0.05f), DoorH / 2f, zm), new Vector3(0.1f, DoorH, ArmBack), wm, ws);
                    B(p, "skirting", new Vector3(x + s * (DoorW / 2f - 0.01f), 0.06f, zm), new Vector3(0.02f, 0.12f, ArmBack - 0.02f), DarkSteel, col: false);
                }
                Downlight(p, new Vector3(x, DoorH, zm), true, 6f, 0.6f);
                Lib.Decal(p, "gen_d_dust", new Vector3(x - 0.5f, 0f, zm + 0.6f), Vector3.up, new Vector2(2f, 2.6f), x * 13f, null, 0f, "d:dust passage");
                Lib.Decal(p, "gen_d_wall_drip", new Vector3(x - DoorW / 2f + 0.003f, 2.3f, zm - 0.7f), Vector3.right, new Vector2(1.6f, 1.5f), 0f, null, 0f, "d:water passage");
            }
        }
        // 部屋の局所：原点 = 正面の壁の真ん中・床、x = 横、z = 奥（0 = 正面、4.9 = 奥の壁）。-z が吹き抜けの側の通路
        static void BuildArmory(GameObject room)
        {
            var g = Child(room, ArmName); g.transform.localPosition = new Vector3(0f, ArmM, ArmZ);
            var tile = Lib.M("gen_mall_tile_worn", new Color(0.8f, 0.79f, 0.77f), smooth: 1.2f, bump: 0.8f); var plaster = Lib.M("painted_plaster_wall", new Color(0.72f, 0.71f, 0.68f));
            var inner = Lib.M("painted_plaster_wall", new Color(0.74f, 0.75f, 0.70f), bump: 0.6f); var front = Lib.M("painted_plaster_wall", new Color(0.60f, 0.61f, 0.57f), bump: 0.6f);
            // 2026-12-17（ユーザー指摘：隣の入れない店より飛び出している）：正面を隣の店のシャッターの並び（奥の壁の面）にそろえ、部屋は壁の奥 5 m に入れた（前は回廊の幅いっぱいの箱と、2 m 張り出した通路）
            B(g, "armory slab", new Vector3(0f, -0.15f, ArmBack / 2f + 0.05f), new Vector3((ArmHW + 0.15f) * 2f, 0.3f, ArmBack - 0.1f), tile, "gen_mall_tile_worn");
            var glass = Lib.Glass(new Color(0.62f, 0.7f, 0.7f, 0.25f));
            // 壁・天井・床
            float top = ArmH + 0.1f, ow = ArmHW + 0.15f, dw = ArmDoorW / 2f;
            foreach (var s in new[] { -1f, 1f })
            {
                B(g, "armory wall side", new Vector3(s * (ArmHW + 0.075f), top / 2f, ArmD / 2f + 0.05f), new Vector3(0.15f, top, ArmD - 0.1f), inner, "painted_plaster_wall");
                B(g, "armory wall front", new Vector3(s * (dw + ow) / 2f, top / 2f, 0f), new Vector3(ow - dw, top, 0.2f), front, "painted_plaster_wall");
                B(g, "armory door frame", new Vector3(s * (dw + 0.056f), ArmDoorH / 2f, -0.06f),   /* 内側の面を壁の端（x = dw）から 4mm 開口へ出す：同じ面だとシャッターを開けた後ちらつく（2026-12-19 ユーザー指摘） */ new Vector3(0.12f, ArmDoorH, 0.2f), Lib.M("brushed_concrete", new Color(0.34f, 0.34f, 0.33f), metal: 0.35f), "brushed_concrete");
                B(g, "armory corner", new Vector3(s * (ow - 0.16f), top / 2f, -0.08f), new Vector3(0.34f, top, 0.2f), Granite(0.5f), "granite_tile");
                B(g, "armory skirting", new Vector3(s * (dw + 0.06f + ArmHW) / 2f, 0.06f, 0.11f), new Vector3(ArmHW - dw - 0.08f, 0.12f, 0.02f), DarkSteel, col: false);
                B(g, "armory skirting", new Vector3(s * (ArmHW - 0.01f), 0.06f, ArmD / 2f), new Vector3(0.02f, 0.12f, ArmD - 0.22f), DarkSteel, col: false);
            }
            B(g, "armory wall front", new Vector3(0f, (ArmDoorH + top) / 2f, 0f), new Vector3(ArmDoorW, top - ArmDoorH, 0.2f), front, "painted_plaster_wall");
            B(g, "armory door box", new Vector3(0f, ArmDoorH + 0.17f, 0.24f), new Vector3(ArmDoorW + 0.3f, 0.34f, 0.28f), DarkSteel, col: false);   // 巻き上げたシャッターの入る箱
            B(g, "armory wall back", new Vector3(0f, top / 2f, ArmD + 0.02f), new Vector3(ArmHW * 2f, top, 0.12f), inner, "painted_plaster_wall");   // 後ろに吹き抜けの壁が無くなったので、ここで止める（当たり付き。手前の面は前と同じ所）
            B(g, "armory roof", new Vector3(0f, top + 0.06f, ArmD / 2f), new Vector3(ow * 2f, 0.12f, ArmD + 0.2f), plaster, "painted_plaster_wall");
            B(g, "armory ceiling", new Vector3(0f, ArmH + 0.04f, ArmD / 2f + 0.04f), new Vector3(ArmHW * 2f, 0.08f, ArmD - 0.12f), Lib.M("painted_plaster_wall", new Color(0.62f, 0.61f, 0.57f), bump: 0.7f), "painted_plaster_wall", false);   // 格子の絵には鮮やかな染みが入っていて絵の具に見えた（採点 3/3）→ 板と桟を形で作る
            for (int k = -3; k <= 3; k++) B(g, "armory ceiling bar", new Vector3(k * 1.22f, ArmH - 0.006f, ArmD / 2f), new Vector3(0.028f, 0.012f, ArmD - 0.16f), Steel, col: false);
            for (int k = 0; k < 8; k++) B(g, "armory ceiling bar", new Vector3(0f, ArmH - 0.005f, 0.3f + k * 0.61f), new Vector3(ArmHW * 2f, 0.010f, 0.024f), Steel, col: false);
            B(g, "armory floor mat", new Vector3(0f, 0.006f, ArmD / 2f + 0.04f), new Vector3(ArmHW * 2f - 0.02f, 0.012f, ArmD - 0.16f), Lib.M("concrete_floor_worn_001", new Color(0.50f, 0.50f, 0.48f), bump: 1.2f), "concrete_floor_worn_001");
            // 看板と、正面を照らす明かり（外から武器部屋と分かるように）
            ArmModel(g, "bl2_armory_sign", new Vector3(0f, ArmDoorH + 0.12f, -0.19f), 180f);
            foreach (var s in new[] { -1f, 1f }) { B(g, "armory sign lamp", new Vector3(s * 1.3f, ArmDoorH + 0.95f, -0.62f), new Vector3(0.3f, 0.07f, 0.12f), DarkSteel, col: false); B(g, "armory sign lamp arm", new Vector3(s * 1.3f, ArmDoorH + 0.95f, -0.34f), new Vector3(0.03f, 0.03f, 0.5f), DarkSteel, col: false); }
            Lib.Lamp(g, new Vector3(0f, ArmDoorH + 0.9f, -1.1f), new Color(1f, 0.9f, 0.72f), 6.5f, 1.7f, false, 125f, new Vector3(0f, -0.75f, 0.6f));
            Lib.Lamp(g, new Vector3(2.9f, ArmDoorH + 0.55f, -1.3f), new Color(1f, 0.9f, 0.72f), 5f, 0.9f, false, 120f, new Vector3(-0.1f, -0.8f, 0.6f));   // 読み取り機のまわり
            // 中：奥の壁いっぱいの銃の棚、真ん中のカウンター、左に弾の棚、右に整備の机
            ArmModel(g, "bl2_gun_wall", new Vector3(0f, 0f, ArmD - 0.23f), 180f, (new Vector3(0f, 0.37f, 0f), new Vector3(3.94f, 0.74f, 0.38f)), (new Vector3(0f, 1.6f, -0.155f), new Vector3(3.94f, 1.75f, 0.05f)));
            Dim(ArmModel(g, "bl2_gun_counter", new Vector3(0f, 0f, 2.55f), 180f, (new Vector3(0f, 0.43f, 0f), new Vector3(2.62f, 0.855f, 0.64f))), 0.62f);
            foreach (var (c, s) in new[] { (new Vector3(0.42f, 0.925f, 2.25f), new Vector3(1.72f, 0.13f, 0.006f)), (new Vector3(-1.2f, 0.905f, 2.25f), new Vector3(0.16f, 0.09f, 0.006f)), (new Vector3(-1.289f, 0.925f, 2.55f), new Vector3(0.006f, 0.13f, 0.58f)), (new Vector3(1.289f, 0.925f, 2.55f), new Vector3(0.006f, 0.13f, 0.58f)) }) B(g, "armory case glass", c, s, glass, col: false);
            ArmModel(g, "bl2_ammo_rack", new Vector3(-ArmHW + 0.23f, 0f, 3.35f), 90f, (new Vector3(0f, 1f, 0f), new Vector3(1.5f, 2f, 0.42f)));
            Dim(ArmModel(g, "bl2_gun_bench", new Vector3(ArmHW - 0.41f, 0f, 3.1f), 270f, (new Vector3(0f, 0.45f, 0f), new Vector3(1.9f, 0.9f, 0.7f)), (new Vector3(0f, 1.38f, -0.33f), new Vector3(1.9f, 0.96f, 0.05f))), 0.6f);
            ArmModel(g, "bl2_target_board", new Vector3(-ArmHW + 0.015f, 1.15f, 1.35f), 90f); ArmModel(g, "bl2_target_board", new Vector3(ArmHW - 0.015f, 1.15f, 1.1f), 270f);
            // 明かり（ほかの部屋より少し明るい）：下向きなので外へは漏れない
            //   左の灯りは落ちて消えている（荒れた部屋）。右の灯りと棚の灯りで武器は見える
            B(g, "armory ceiling light", new Vector3(2.3f, ArmH - 0.012f, 2.1f), new Vector3(1.14f, 0.024f, 0.26f), Lib.Glow("armory panel", new Color(1f, 0.94f, 0.82f), 1.15f), col: false);
            foreach (var z in new[] { -0.145f, 0.145f }) B(g, "armory light frame", new Vector3(2.3f, ArmH - 0.022f, 2.1f + z), new Vector3(1.24f, 0.044f, 0.03f), Steel, col: false); foreach (var x in new[] { -0.605f, 0.605f }) B(g, "armory light frame", new Vector3(2.3f + x, ArmH - 0.022f, 2.1f), new Vector3(0.03f, 0.044f, 0.3f), Steel, col: false); for (int k = 0; k < 9; k++) B(g, "armory light louvre", new Vector3(1.82f + k * 0.12f, ArmH - 0.032f, 2.1f), new Vector3(0.008f, 0.016f, 0.26f), Steel, col: false); Lib.Lamp(g, new Vector3(2.3f, ArmH - 0.08f, 2.1f), new Color(1f, 0.97f, 0.9f), 6.5f, 2.6f, false, 150f, Vector3.down);
            {   // 片側が外れて、2 本の線でぶら下がった灯具：枠・割れた管・線・天井の差し込み口
                var dl = Child(g, "armory dead light"); dl.transform.localPosition = new Vector3(-2.0f, ArmH - 0.34f, 2.35f); dl.transform.localRotation = Quaternion.Euler(0f, 9f, 19f);
                B(dl, "armory dead light body", Vector3.zero, new Vector3(1.2f, 0.045f, 0.28f), Lib.M("painted_plaster_wall", new Color(0.66f, 0.65f, 0.60f)), "painted_plaster_wall", false); foreach (var z in new[] { -0.13f, 0.13f }) B(dl, "armory dead light lip", new Vector3(0f, -0.035f, z), new Vector3(1.2f, 0.05f, 0.012f), Steel, col: false);
                Lib.Tube(dl, "armory dead tube", new Vector3(-0.22f, -0.04f, 0.05f), 0.7f, 0.028f, 0, Lib.Plain("armory dead tube", new Color(0.5f, 0.5f, 0.47f), 0.6f)); B(dl, "armory dead light cap", new Vector3(0.57f, -0.04f, 0f), new Vector3(0.05f, 0.05f, 0.2f), DarkSteel, col: false);
                foreach (var x in new[] { -0.5f, 0.5f }) { var e = g.transform.InverseTransformPoint(dl.transform.TransformPoint(new Vector3(x, 0.02f, 0f))); Lib.Tube(g, "armory light wire", new Vector3(e.x, (e.y + ArmH) / 2f, e.z), ArmH - e.y, 0.016f, 1, DarkSteel); B(g, "armory light socket", new Vector3(e.x, ArmH - 0.015f, e.z), new Vector3(0.09f, 0.03f, 0.09f), Steel, col: false); }
            }
            Lib.Lamp(g, new Vector3(0f, 2.2f, 1.5f), new Color(1f, 0.97f, 0.92f), 5.5f, 0.42f);   // 天井と壁の上への照り返し
            Lib.Lamp(g, new Vector3(0f, ArmH - 0.15f, 2.5f), new Color(1f, 0.96f, 0.88f), 5.5f, 1.4f, false, 130f, new Vector3(0f, -0.8f, 0.7f));
            // シャッター：横長の板を積んだ形。開くと上の板から順に箱へ入る
            var sh = Child(g, "armory shutter"); sh.transform.localPosition = Vector3.zero; int ns = 14; float h = ArmDoorH / ns;
            var slat = Lib.M("painted_metal_shutter", new Color(0.46f, 0.50f, 0.46f), metal: 0.35f);   // 塗った鉄板（壁の材料だと漆喰に見えた、採点 3/3）
            for (int k = 0; k < ns; k++) { var o = Child(sh, "slat " + k); o.transform.localPosition = new Vector3(0f, h * k, 0f); B(o, "armory slat", new Vector3(0f, h / 2f, 0.02f), new Vector3(ArmDoorW, h - 0.004f, 0.045f), k == 0 ? DarkSteel : slat, k == 0 ? null : "painted_metal_shutter", false).transform.localRotation = Quaternion.Euler(k == 0 ? 0f : 5f, 0f, 0f); if (k == 0) { B(o, "armory shutter bar", new Vector3(0f, 0.05f, -0.016f), new Vector3(ArmDoorW, 0.10f, 0.05f), DarkSteel, col: false); foreach (var x in new[] { -0.9f, 0.9f }) B(o, "armory shutter grip", new Vector3(x, 0.075f, -0.055f), new Vector3(0.22f, 0.025f, 0.035f), Steel, col: false); B(o, "armory shutter lock", new Vector3(0f, 0.06f, -0.052f), new Vector3(0.10f, 0.08f, 0.03f), Steel, col: false); } }
            B(g, "armory threshold", new Vector3(0f, 0.009f, -0.01f), new Vector3(ArmDoorW, 0.018f, 0.24f), Lib.M("brushed_concrete", new Color(0.42f, 0.42f, 0.41f), metal: 0.3f), "brushed_concrete", false); foreach (var z in new[] { -0.035f, 0.075f }) B(g, "armory threshold rail", new Vector3(0f, 0.013f, z), new Vector3(ArmDoorW, 0.022f, 0.012f), Steel, col: false);
            var block = sh.AddComponent<BoxCollider>(); block.center = new Vector3(0f, ArmDoorH / 2f, 0.02f); block.size = new Vector3(ArmDoorW, ArmDoorH, 0.1f);
            // カードの読み取り機（シャッターの右の壁、胸の高さ）
            var rd = Child(g, "armory reader"); rd.transform.localPosition = new Vector3(dw + 0.62f, 1.28f, -0.1f);
            B(rd, "armory reader plate", new Vector3(0f, 0f, -0.012f), new Vector3(0.30f, 0.46f, 0.024f), Steel, col: false); B(rd, "armory reader body", new Vector3(0f, 0.02f, -0.05f), new Vector3(0.18f, 0.28f, 0.06f), Lib.Plain("armory reader", new Color(0.05f, 0.05f, 0.055f), 0.45f), col: false);
            B(rd, "armory reader slot", new Vector3(0f, -0.035f, -0.083f), new Vector3(0.13f, 0.012f, 0.008f), Lib.Plain("armory slot", new Color(0.6f, 0.6f, 0.58f), 0.5f, 0.3f), col: false); B(rd, "armory reader card mark", new Vector3(0f, 0.035f, -0.081f), new Vector3(0.085f, 0.054f, 0.003f), Lib.Plain("armory card mark", new Color(0.72f, 0.68f, 0.55f), 0.3f), col: false); B(rd, "armory reader card band", new Vector3(0f, 0.05f, -0.083f), new Vector3(0.085f, 0.014f, 0.003f), Lib.Plain("armory card band", new Color(0.55f, 0.05f, 0.04f), 0.3f), col: false);
            B(rd, "armory led red", new Vector3(0f, 0.125f, -0.083f), new Vector3(0.10f, 0.022f, 0.008f), Lib.Glow("armory red", new Color(1f, 0.08f, 0.04f), 3f), col: false); B(rd, "armory led green", new Vector3(0f, 0.125f, -0.083f), new Vector3(0.10f, 0.022f, 0.008f), Lib.Glow("armory green", new Color(0.1f, 1f, 0.25f), 3f), col: false).SetActive(false);
            Lib.Tube(rd, "armory reader conduit", new Vector3(0f, 1.2f, -0.02f), 1.95f, 0.03f, 1, Steel);
            Lib.Decal(g, "gen_d_rust_streak", new Vector3(-3.1f, 2.2f, -0.105f), Vector3.back, new Vector2(0.9f, 1.8f), 0f, null, 0f, "d:water armory front"); Lib.Decal(g, "gen_d_dust", new Vector3(2.6f, 0f, -1.1f), Vector3.up, new Vector2(2.4f, 1.6f), 20f, null, 0f, "d:dust armory walkway");
            ArmoryDecay(g);
        }
        // 形どおりの当たり：上に捨てた物（カードなど）が下に埋もれて見えなくならないように
        static GameObject Solid(GameObject o) { if (o == null) return null; foreach (var mf in o.GetComponentsInChildren<MeshFilter>(false)) if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; return o; }
        static void Dim(GameObject o, float k) { if (o == null) return; foreach (var r in o.GetComponentsInChildren<MeshRenderer>(true)) { var ms = r.sharedMaterials; var n = new Material[ms.Length]; for (int i = 0; i < ms.Length; i++) { n[i] = ms[i] == null ? null : new Material(ms[i]) { hideFlags = HideFlags.DontUnloadUnusedAsset }; if (n[i] != null && n[i].HasProperty("_BaseColor")) { var c = n[i].GetColor("_BaseColor"); n[i].SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k, c.a)); } } r.sharedMaterials = n; } }
        // 荒れ（2026-12-15 の追加依頼）：ほかの部屋と同じ部品。武器・読み取り機・シャッターの面と、入口から棚までの通り道には置かない
        static void ArmoryDecay(GameObject g)
        {
            var plasterEdge = Lib.M("painted_plaster_wall", new Color(0.5f, 0.49f, 0.45f));
            float back = ArmD - 0.042f, side = ArmHW - 0.002f, fl = 0.013f;
            void W(string slug, Vector3 p, Vector3 n, float w, float h, string t, float spin = 0f) => Lib.Decal(g, slug, p, n, new Vector2(w, h), spin, null, 0f, t + " armory");
            void C(float x, float z, float w, float d) => Lib.Decal(g, "gen_d_contact", new Vector3(x, fl, z), Vector3.up, new Vector2(w, d), 0f, null, 0f, "d:contact armory");
            C(0f, ArmD - 0.32f, 5.2f, 1.2f); C(0f, 2.55f, 3.5f, 1.45f); C(0f, 2.55f, 3.0f, 1.0f); C(ArmHW - 0.45f, 3.1f, 1.0f, 2.2f); C(0f, ArmD - 0.28f, 4.5f, 0.8f); C(-ArmHW + 0.3f, 3.35f, 1.0f, 2.3f); C(ArmHW - 0.45f, 3.1f, 1.3f, 2.7f); C(-3.2f, 1.1f, 2.6f, 2.2f);
            // 左前の天井が抜けて、真下に落ちた天井材（板・鉄筋の付いた塊・灯具）と水たまり
            B(g, "armory ceiling hole", new Vector3(-3.2f, ArmH - 0.014f, 1.1f), new Vector3(1.9f, 0.012f, 1.5f), Black, col: false); foreach (var z in new[] { 0.35f, 1.85f }) B(g, "armory hole edge", new Vector3(-3.2f, ArmH - 0.03f, z), new Vector3(1.95f, 0.05f, 0.03f), plasterEdge, col: false); foreach (var x in new[] { -4.15f, -2.25f }) B(g, "armory hole edge", new Vector3(x, ArmH - 0.03f, 1.1f), new Vector3(0.03f, 0.05f, 1.5f), plasterEdge, col: false);
            Mdl(g, "ceiling_hang", new Vector3(-3.2f, ArmH, 1.1f), 25f, false, 0.9f);
            var rub = Mdl(g, "ceiling_debris", new Vector3(-3.4f, 0.012f, 1.0f), 20f, false, 0.52f); if (rub != null) { Solid(rub); Dim(rub, 0.62f); var b = LocalBounds(rub, g.transform); Main.Log($"armory debris {b.min:0.00} .. {b.max:0.00}"); }
            W("gen_d_debris", new Vector3(-3.0f, fl, 1.2f), Vector3.up, 2.4f, 2.1f, "d:rubble", 15f); W("gen_d_puddle", new Vector3(-2.3f, fl, 1.9f), Vector3.up, 1.9f, 1.4f, "d:water", 40f);
            // 壁：上から垂れた水の筋・ひび・弾の跡（輪郭だけの染みと黒い斑点は貼り物に見えたので使わない、採点 3/3）
            W("gen_d_wall_drip", new Vector3(-3.1f, 2.35f, back), Vector3.back, 2.4f, 1.9f, "d:water");
            W("gen_d_wall_drip", new Vector3(-side, 2.25f, 1.05f), Vector3.right, 2.2f, 2.1f, "d:water"); W("gen_d_bullet_holes", new Vector3(side, 1.5f, 0.95f), Vector3.left, 1.3f, 1.2f, "d:combat"); W("gen_d_scorch", new Vector3(-side, 0.3f, 4.35f), Vector3.right, 1.0f, 1.1f, "d:water");
            // 床：ほこり・擦れ・紙・棚から落ちた弾の箱。割れたガラスはカウンターの割れた角の下に
            W("gen_d_dust", new Vector3(1.8f, fl, 1.4f), Vector3.up, 4.2f, 2.4f, "d:dust", 8f); W("gen_d_dust", new Vector3(-0.6f, fl, 3.85f), Vector3.up, 4.6f, 1.5f, "d:dust"); W("gen_d_wear", new Vector3(0f, fl, 0.9f), Vector3.up, 2.6f, 1.5f, "d:wear", 90f); W("gen_d_wear", new Vector3(2.4f, fl, 3.0f), Vector3.up, 2.0f, 2.2f, "d:wear");
            Solid(ArmModel(g, "bl2_ammo_spill", new Vector3(-3.0f, 0.012f, 3.15f), 70f)); C(-3.0f, 3.15f, 1.3f, 1.3f);
            Dim(Solid(ArmModel(g, "bl2_gun_safe", new Vector3(-3.06f, 0.012f, ArmD - 0.80f), 180f)), 1.1f); C(-3.06f, ArmD - 0.45f, 1.4f, 1.2f);   // 位置は開いた扉も入れた箱の真ん中が基準。前は本体が壁に 43 cm 埋まっていた   // こじ開けられて空になった銃の保管庫（荒らされた跡）
            Solid(ArmModel(g, "bl2_ammo_rack", new Vector3(2.78f, 0.012f, ArmD - 0.28f), 180f)); C(2.78f, ArmD - 0.3f, 1.8f, 0.8f);
            Solid(ArmModel(g, "bl2_gear_case", new Vector3(3.45f, 0.012f, 0.42f), 0f)); C(3.45f, 0.45f, 1.7f, 0.95f);
            foreach (var (x, y, m, w, h) in new[] { (-2.55f, 1.62f, "gen_notice_closed", 0.42f, 0.6f), (-3.3f, 1.66f, "gen_poster_3", 0.6f, 0.85f), (3.5f, 1.75f, "gen_poster_5", 0.6f, 0.85f) }) { var n = B(g, "armory notice", new Vector3(x, y, 0.106f), new Vector3(w, h, 0.008f), Lib.M(m, new Color(0.55f, 0.54f, 0.5f)), col: false, fit: true); n.transform.localRotation = Quaternion.Euler(0f, 0f, x > 0f ? 4f : x < -3f ? -2f : 0f); }
            // こぼれた弾の箱：印刷のある箱を、重ならないように床へ（前は無地の板に見えて、互いにめり込んでいた）
            foreach (var (x, y, z, yaw, k, flat) in new[] { (-2.62f, 0f, 3.02f, 24f, 0, false), (-2.30f, 0f, 3.18f, -8f, 1, false), (-2.45f, 0.15f, 3.11f, 6f, 2, false), (-2.72f, 0f, 2.62f, 62f, 1, false), (-2.10f, 0f, 2.72f, -38f, 0, true), (-3.35f, 0f, 2.52f, 12f, 2, true) })
            { var sz = flat ? new Vector3(0.30f, 0.022f, 0.26f) : new Vector3(0.25f, 0.15f, 0.17f); B(g, "armory ammo carton", new Vector3(x, 0.013f + y + sz.y / 2f, z), sz, Lib.M("gen_carton_ammo" + k, new Color(0.62f, 0.60f, 0.56f)), yaw: yaw, fit: true); if (y == 0f) Lib.Decal(g, "gen_d_contact", new Vector3(x, fl, z), Vector3.up, new Vector2(0.42f, 0.34f), yaw, null, 0f, "d:contact armory"); }
            Lib.Decal(g, "gen_d_papers2", new Vector3(2.9f, fl, 1.2f), Vector3.up, new Vector2(1.3f, 1.1f), 50f, new Color(0.55f, 0.53f, 0.48f), 0f, "d:litter flat armory"); Lib.Decal(g, "gen_d_glass_shards", new Vector3(-1.1f, fl, 2.0f), Vector3.up, new Vector2(1.0f, 0.7f), 0f, new Color(0.45f, 0.5f, 0.5f), 0f, "d:glass armory");
            // 正面の壁（外）：シャッターと読み取り機には重ねない
            W("gen_d_wall_drip", new Vector3(3.3f, 2.6f, -0.102f), Vector3.back, 2.0f, 1.5f, "d:water front"); W("gen_d_wall_drip", new Vector3(-3.2f, 2.5f, -0.102f), Vector3.back, 2.1f, 1.7f, "d:water front"); W("gen_d_cracks", new Vector3(-3.0f, 1.0f, -0.102f), Vector3.back, 1.8f, 1.7f, "d:dust front"); W("gen_d_bullet_holes", new Vector3(3.55f, 1.3f, -0.102f), Vector3.back, 1.1f, 1.0f, "d:combat front"); W("gen_d_dust", new Vector3(-2.9f, 0.002f, -1.0f), Vector3.up, 2.6f, 1.5f, "d:dust walkway");
        }
    }

    public static class Armory
    {
        public static int Main_ = 3, Sub = 3; public static Tier Rarity = Tier.Legendary; static bool _cfg;
        static void Log(string m) => Main.Log("[armory] " + m);
        static void LoadConfig()
        {
            if (_cfg) return; _cfg = true;
            try
            {
                using var d = JsonDocument.Parse(Keycard.ReadConfig("weapon_room.json") ?? "{}"); var r = d.RootElement;
                if (r.TryGetProperty("main_count", out var a)) Main_ = Mathf.Clamp(a.GetInt32(), 0, 9); if (r.TryGetProperty("sub_count", out var b)) Sub = Mathf.Clamp(b.GetInt32(), 0, 6);
                if (r.TryGetProperty("rarity", out var t) && Enum.TryParse<Tier>(t.GetString(), true, out var v)) Rarity = v;
            }
            catch (Exception e) { Log("config: " + e.Message); }
        }
        public static Transform Root; static GameObject _shutter; static EventOnInteraction _button; public static EventOnInteraction Button => _button; static NavMeshObstacle _obst;
        public static bool IsOpen { get; private set; }
        public static bool ClosedSolid => _shutter != null && _shutter.GetComponent<BoxCollider>().enabled;
        public static readonly List<(LootableItem li, WeaponItem wi)> Placed = new();
        public static bool Inside(Vector3 world)
        {
            if (Root == null) return false; var p = Root.InverseTransformPoint(world);
            return Mathf.Abs(p.x) < Kit.ArmHW + 0.15f && p.z > -0.1f && p.z < Kit.ArmD + 0.1f && p.y > -0.3f && p.y < Kit.ArmH + 0.2f;
        }
        static Transform Find(Transform t, string n) { for (int i = 0; i < t.childCount; i++) if (t.GetChild(i).name == n) return t.GetChild(i); return null; }

        // 候補：レアリティ mod が動いていれば、どの武器もその等級にできる（RPG は除く）。無ければ本編でその等級の武器だけ
        public static List<WeaponItem> Pool(WeaponItem.SlotType slot)
        {
            var l = new List<WeaponItem>(); var all = Refs.Inv?.WeaponData?.Weapons; if (all == null) return l;
            bool tiers = Link.RarityActive && Link.SetGroundTier != null;
            foreach (var w in all) if (w != null && w.Type == slot && w.Id != 26 && w.price > 0 && w.Prefab != null && w.Prefab.GetComponentInChildren<LootableItem>(true) != null && true) l.Add(w);
            if (tiers) return l;
            // レアリティ mod が無いとき：本編でその等級の武器だけ。1 つも無ければ（本編の副武器に Legendary は無い。最高は Elite の Eagle .50）、その枠でいちばん高い等級
            var same = l.Where(w => (int)w.GetRarity() == (int)Rarity).ToList(); if (same.Count > 0 || l.Count == 0) return same;
            int best = l.Max(w => (int)w.GetRarity()); return l.Where(w => (int)w.GetRarity() == best).ToList();
        }
        // 種類の重ならない組。候補が足りないときだけ重なりを許す（DECISIONS）
        public static List<WeaponItem> Pick(WeaponItem.SlotType slot, int n, System.Random rng)
        {
            var pool = Pool(slot); var o = new List<WeaponItem>(); if (pool.Count == 0) return o;
            while (o.Count < n) foreach (var w in pool.OrderBy(_ => rng.Next()).ToList()) { if (o.Count >= n) break; o.Add(w); }
            return o;
        }

        // 階ができるたび（敵・戦利品の処理の後）：部屋の中のふつうの湧きを止め、武器を置き、読み取り機をつなぐ
        public static void Prepare(IEnumerable<Transform> mall, uint seed)
        {
            LoadConfig(); Root = null; _shutter = null; _button = null; IsOpen = false; Placed.Clear();
            foreach (var m in mall) if (m.name.StartsWith("Atrium_Skylight")) { var r = Find(m, Kit.ArmName); if (r != null) { Root = r; break; } }
            if (Root == null) { Log("no armory on this floor"); return; }
            var room = Root.parent; int off = 0;
            foreach (var x in room.GetComponentsInChildren<LootSpawnPoint>(true)) if (Inside(x.transform.position)) { x.gameObject.SetActive(false); off++; }
            foreach (var x in room.GetComponentsInChildren<EnemySpawner>(true)) if (Inside(x.transform.position)) { x.gameObject.SetActive(false); off++; }
            foreach (var x in room.GetComponentsInChildren<LootableChanceItems>(true)) if (Inside(x.transform.position)) { x.gameObject.SetActive(false); off++; }
            _shutter = Find(Root, "armory shutter").gameObject; try { FindSound(); } catch (Exception e) { Log("sound: " + e.Message); } Wire();
            var rng = new System.Random(unchecked((int)(seed * 2654435761u) ^ 0x4B43)); var mains = Pick(WeaponItem.SlotType.Big, Main_, rng); var subs = Pick(WeaponItem.SlotType.Small, Sub, rng);
            for (int i = 0; i < mains.Count; i++) Place(mains[i], MainSpot(i, mains.Count), true);
            for (int i = 0; i < subs.Count; i++) Place(subs[i], SubSpot(i, subs.Count), false);
            Log($"ready (seed {seed}): main {string.Join(", ", mains.Select(w => w.GetName()))}; sub {string.Join(", ", subs.Select(w => w.GetName()))}; {Rarity}; ordinary spawns removed inside {off}");
        }
        // 主武器は奥の壁の棚（中段、左から）。副武器はカウンターの上の敷物
        static Vector3 MainSpot(int i, int n) => new((i % 3 - 1) * 1.28f, 1.53f + (i / 3 == 0 ? 0f : i / 3 == 1 ? -0.5f : 0.5f), Kit.ArmD - 0.23f + 0.075f);
        static Vector3 SubSpot(int i, int n) => new((i - (n - 1) / 2f) * (n <= 3 ? 0.867f : 2.4f / n), 0.872f, 2.57f);

        // 描く物の範囲（置く物の座標で）。骨の付いた形（SkinnedMeshRenderer）は今の姿勢を焼いて測る
        static Bounds MeshBounds(GameObject g)
        {
            bool first = true; var bb = new Bounds();
            void Add(Transform t, Bounds b) { for (int k = 0; k < 8; k++) { var p = g.transform.InverseTransformPoint(t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)))); if (first) { bb = new Bounds(p, Vector3.zero); first = false; } else bb.Encapsulate(p); } }
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(false)) { var mr = mf.GetComponent<MeshRenderer>(); if (mf.sharedMesh != null && mr != null && mr.enabled) Add(mf.transform, mf.sharedMesh.bounds); }
            foreach (var sr in g.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (sr.sharedMesh == null || !sr.enabled) continue; var m = new Mesh(); sr.BakeMesh(m, true); m.RecalculateBounds(); Add(sr.transform, m.bounds); Object.Destroy(m);
            }
            return bb;
        }
        // 武器の形ごとの向きの直し（写真 key_chart_* で確認）：1 = 上下が逆、2 = 左右が逆
        static readonly Dictionary<int, int> Turn = new() { [27] = 1, [28] = 1, [29] = 1, [90001] = 1 /* UNP45（新武器mod） */, [15] = 2, [17] = 2, [18] = 2, [21] = 2 };
        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
        public static void Place(WeaponItem wi, Vector3 spot, bool wall)
        {
            try
            {
                var g = Object.Instantiate(wi.Prefab, Root); g.name = "armory weapon " + wi.Id; g.transform.localRotation = Quaternion.identity; g.transform.localPosition = Vector3.zero; g.SetActive(true);
                foreach (var rb in g.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.useGravity = false; }
                var b = MeshBounds(g); var s = Vector3.Scale(b.size, g.transform.localScale);
                int lng = s.x >= s.y && s.x >= s.z ? 0 : s.y >= s.z ? 1 : 2, thin = -1; for (int i = 0; i < 3; i++) if (i != lng && (thin < 0 || s[i] < s[thin])) thin = i; int mid = 3 - lng - thin;
                // 長い向きを棚の横に。壁では薄い向きを奥行きに（立てて掛ける）、台では薄い向きを上に（寝かせる）
                Turn.TryGetValue(wi.Id, out var turn); float su = (turn & 1) != 0 ? -1f : 1f, sf = (turn & 2) != 0 ? -1f : 1f;
                var up = wall ? Axis(mid) * su : Axis(thin) * sf; var fwd = wall ? Axis(thin) * sf : Axis(mid) * su;
                g.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(fwd, up)); var c = g.transform.localRotation * Vector3.Scale(b.center, g.transform.localScale);
                g.transform.localPosition = spot - c + (wall ? Vector3.zero : Vector3.up * (s[thin] / 2f + 0.002f));
                var li = g.GetComponentInChildren<LootableItem>(true); li.ItemType = LootableItem.LootType.Weapon; li.ItemId = wi.Id;
                bool set = false; try { set = Link.SetGroundTier?.Invoke(li, Rarity) == true; } catch (Exception e) { Log("tier: " + e.Message); }
                Placed.Add((li, wi)); if (TestMode.Active) Log($"  {(wall ? "main" : "sub")} '{wi.GetName()}' id {wi.Id} size {s:0.00} axes long {lng} thin {thin}, tier set {set}");
            }
            catch (Exception e) { Log($"place {wi?.Id}: {e}"); }
        }

        // 試験用：全種類を 9 丁ずつ棚に掛けて、向きを写真で見る
        public static string ChartForTest(int page)
        {
            foreach (var (li, _) in Placed) if (li != null) { var t = li.transform; while (t.parent != null && t.parent != Root) t = t.parent; Object.DestroyImmediate(t.gameObject); }
            Placed.Clear(); var l = Pool(WeaponItem.SlotType.Big).Concat(Pool(WeaponItem.SlotType.Small)).Skip(page * 9).Take(9).ToList(); for (int i = 0; i < l.Count; i++) Place(l[i], MainSpot(i, 9), true);
            return string.Join(", ", l.Select((w, i) => $"{"middle bottom top".Split(' ')[i / 3]}{i % 3} {w.Id} {w.GetName()}"));
        }

        // ---------- 読み取り機とシャッター ----------
        static void Wire()
        {
            var rd = Find(Root, "armory reader").gameObject; var b = new GameObject("armory reader button"); b.SetActive(false); b.transform.SetParent(rd.transform, false); b.layer = Kit.ChanceTemplates.Count > 0 ? Kit.ChanceTemplates[0].layer : 0;
            var bc = b.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0f, -0.05f); bc.size = new Vector3(0.34f, 0.5f, 0.12f);
            _button = b.AddComponent<EventOnInteraction>(); _button.Description = Core.T("カードキーを使う", "Use keycard"); _button.Hold = false; _button.Event = new UnityEngine.Events.UnityEvent();
            _button.Event.AddListener((UnityEngine.Events.UnityAction)(Action)Press); b.SetActive(true);
            // 敵の経路：歩ける面は中まで作り、閉まっている間だけ入口を切る
            _obst = _shutter.AddComponent<NavMeshObstacle>(); _obst.shape = NavMeshObstacleShape.Box; _obst.center = new Vector3(0f, Kit.ArmDoorH / 2f, 0f); _obst.size = new Vector3(Kit.ArmDoorW + 0.2f, Kit.ArmDoorH, 0.4f); _obst.carving = true;
        }
        static void Notify(bool ok, string t) { try { var n = Refs.Inv?.NotificationsManager; if (ok) n?.NotifySuccess(t); else n?.NotifyError(t); } catch (Exception e) { Log("notify: " + e.Message); } LastMessage = t; }
        public static string LastMessage = "";
        public static void Press()
        {
            if (IsOpen || Root == null) return;
            if (!Keycard.Use()) { Notify(false, Core.T("カードキーが必要", "Keycard required")); return; }
            IsOpen = true;   // ここから先は何度押しても使わない
            Notify(true, Core.T("武器庫のシャッターが開いた", "The armory shutter is open")); if (_button != null) _button.gameObject.SetActive(false);
            var rd = Find(Root, "armory reader"); for (int i = 0; i < rd.childCount; i++) { var n = rd.GetChild(i); if (n.name == "armory led red") n.gameObject.SetActive(false); else if (n.name == "armory led green") n.gameObject.SetActive(true); }
            Log("opened with a keycard"); MelonLoader.MelonCoroutines.Start(Raise(_shutter));
        }
        // 音も本編のシャッター（GarageDoor の AudioSource）の物を使う。読み込まれていなければ音なし
        static AudioClip _clip; static UnityEngine.Audio.AudioMixerGroup _mix; static bool _soundTried; public static string SoundName => _clip != null ? _clip.name : "none";
        static void FindSound()
        {
            if (_clip != null || _soundTried) return; _soundTried = true;
            foreach (var a in Resources.FindObjectsOfTypeAll<AudioSource>()) if (a != null && a.clip != null && a.gameObject.name.StartsWith("GarageDoor")) { _clip = a.clip; _clip.hideFlags |= HideFlags.DontUnloadUnusedAsset; _mix = a.outputAudioMixerGroup; break; }
            Log("shutter sound: " + SoundName);
        }
        static void Sound(GameObject sh)
        {
            if (_clip == null) return; var a = sh.AddComponent<AudioSource>(); a.clip = _clip; a.outputAudioMixerGroup = _mix; a.spatialBlend = 1f; a.minDistance = 2f; a.maxDistance = 30f; a.volume = 1f; a.Play();
        }
        static IEnumerator Raise(GameObject sh)
        {
            var slats = new List<(Transform t, float y)>(); for (int i = 0; i < sh.transform.childCount; i++) slats.Add((sh.transform.GetChild(i), sh.transform.GetChild(i).localPosition.y));
            float h = Kit.ArmDoorH, t = 0f; var bc = sh.GetComponent<BoxCollider>(); const float time = 2.3f;   // 本編の警備隊長の部屋のシャッター（garagedoor1）と同じ：2.3 秒でまっすぐ上へ
            Sound(sh);
            while (t < time)
            {
                if (sh == null || sh.WasCollected) yield break; t += Time.deltaTime; float up = Mathf.SmoothStep(0f, 1f, t / time) * (h - 0.06f);
                foreach (var (s, y) in slats) { s.localPosition = new Vector3(0f, y + up, 0f); if (y + up > h - 0.02f && s.gameObject.activeSelf) s.gameObject.SetActive(false); }
                bc.center = new Vector3(0f, (h + up) / 2f, 0.02f); bc.size = new Vector3(Kit.ArmDoorW, Mathf.Max(0.02f, h - up), 0.1f); yield return null;
            }
            bc.enabled = false; var ob = sh.GetComponent<NavMeshObstacle>(); if (ob != null) ob.enabled = false; Log("shutter up");
        }
    }
}
