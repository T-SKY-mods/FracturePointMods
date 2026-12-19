using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 光（実体のある照明だけ：非常灯・誘導灯・生き残ったダウンライト・作業灯・裸電球・天窓）と、荒れ（8 分類、"d:<分類>"）
    public static partial class Kit
    {
        // ---------- 照明の器具 ----------
        static Color Warm => new Color(1f, 0.86f, 0.68f);
        static Color Cool => new Color(0.82f, 0.9f, 1f);
        static Color EmerC => new Color(1f, 0.93f, 0.8f);
        // 非常灯（壁付け、2 灯）。p = 壁の面の点、n = 壁から部屋へ向く向き
        static void Emergency(GameObject g, Vector3 p, Vector3 n, float range = 8f, float power = 0.8f, bool shadows = false)
        {
            EmergencyRaw(g, p, n, range * 1.4f, power * 2.6f, shadows);
        }
        static void EmergencyRaw(GameObject g, Vector3 p, Vector3 n, float range, float power, bool shadows)
        {
            var yaw = Quaternion.LookRotation(n).eulerAngles.y;
            var e = Child(g, "emergency light"); e.transform.localPosition = p; e.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            B(e, "box", new Vector3(0f, 0f, 0.05f), new Vector3(0.38f, 0.14f, 0.1f), Lib.Plain("emer box", new Color(0.75f, 0.74f, 0.7f), 0.3f), col: false);
            foreach (var sx in new[] { -0.13f, 0.13f }) B(e, "head", new Vector3(sx, -0.02f, 0.13f), new Vector3(0.09f, 0.07f, 0.07f), Lib.Glow("emer head", EmerC, 3.5f), col: false);
            B(e, "led", new Vector3(0f, 0.04f, 0.105f), new Vector3(0.03f, 0.015f, 0.01f), Lib.Glow("emer led", new Color(0.2f, 1f, 0.3f), 3f), col: false);
            Lib.Lamp(e, new Vector3(0f, -0.2f, 0.5f), EmerC, range, power, shadows, 120f, new Vector3(0f, -0.7f, 1f));
        }
        static void ExitSign(GameObject g, Vector3 p, Vector3 n, bool lit = true)
        {
            var yaw = Quaternion.LookRotation(n).eulerAngles.y;
            var e = Child(g, "exit sign"); e.transform.localPosition = p; e.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            B(e, "case", new Vector3(0f, 0f, 0.03f), new Vector3(0.42f, 0.2f, 0.05f), Lib.Plain("exit case", new Color(0.7f, 0.7f, 0.68f), 0.3f), col: false);
            B(e, "face", new Vector3(0f, 0f, 0.058f), new Vector3(0.38f, 0.16f, 0.005f), lit ? Lib.Glow("exit face", new Color(0.12f, 0.75f, 0.3f), 1.5f) : Lib.Plain("exit dead", new Color(0.1f, 0.25f, 0.13f), 0.4f), col: false);
            if (lit) Lib.Lamp(e, new Vector3(0f, -0.1f, 0.4f), new Color(0.55f, 1f, 0.65f), 1.6f, 0.06f);   // 緑がどの部屋でも主な光になっていた（m1 3/3）
        }
        // 天井のダウンライト（生きている物だけ光を持つ）
        static void Downlight(GameObject g, Vector3 p, bool alive, float range = 8f, float power = 1.2f, bool shadows = false)
        {
            B(g, "downlight ring", p + new Vector3(0f, -0.01f, 0f), new Vector3(0.26f, 0.02f, 0.26f), DarkSteel, col: false);
            B(g, "downlight", p + new Vector3(0f, -0.022f, 0f), new Vector3(0.18f, 0.01f, 0.18f), alive ? Lib.Glow("downlight", new Color(1f, 0.9f, 0.75f), 3f) : DeadPanel, col: false);
            if (alive) { Lib.Lamp(g, p + new Vector3(0f, -0.15f, 0f), Warm, range * 1.3f, power * 2.2f, shadows, 100f, Vector3.down); Lib.Lamp(g, new Vector3(p.x, 0.4f, p.z), Warm, range * 0.8f, power * 0.35f); }
        }
        // 天井の照明板（消えている／生きている／ぶら下がった）
        static void Panel(GameObject g, Vector3 p, int state, float range = 7f, float power = 1.0f)
        {
            p.y -= CeilDrop;
            // 天井の照明器具：CC0 の蛍光灯の器具（Poly Haven mounted_fluorescent_lights、0.9×0.65 m）。採点で「照明器具が見えない」と毎回言われた所
            if (state != 2)
            {
                var l = Lib.CC0(g, "ph_mounted_fluorescent_lights", false);
                if (l != null)
                {
                    l.transform.localPosition = p + new Vector3(0f, -0.04f, 0f); l.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    if (state == 0)   // 消えた器具が白く光って見え、照らさない光に見えた（m1 3/3）：色を暗く、発光も消す
                    {
                        Lib.Tint(l, 0.3f);
                        foreach (var rr in l.GetComponentsInChildren<Renderer>(true)) foreach (var mm in rr.materials) if (mm != null && mm.HasProperty("_EmissionColor")) { mm.SetColor("_EmissionColor", Color.black); mm.DisableKeyword("_EMISSION"); }
                    }
                    if (state == 1)
                    {
                        B(g, "lamp glow", p + new Vector3(0f, -0.06f, 0f), new Vector3(0.5f, 0.006f, 0.8f), PanelLight, col: false);
                        Lib.Lamp(g, p + new Vector3(0f, Patterns ? -0.6f : -0.3f, 0f), new Color(1f, 0.95f, 0.88f), range * (Patterns ? 1.1f : 1.3f), power * (Patterns ? 2.0f : 2.2f));   // 器具のすぐ下だと天井が白く飛ぶ（r36 3/3）
                    }
                    return;
                }
            }
            if (state == 2)
            {
                if (Patterns) return;   // 斜めに宙づりの天井板はやめる（2026-12-11 ユーザー指摘：物理的におかしい板）
                var pv = Child(g, "panel hanging"); pv.transform.localPosition = p + new Vector3(0f, -0.35f, 0f); pv.transform.localRotation = Quaternion.Euler(38f, 15f, 0f);
                B(pv, "panel", Vector3.zero, new Vector3(0.6f, 0.04f, 1.2f), DeadPanel, col: false);
                Lib.Tube(g, "wire", p + new Vector3(0.2f, -0.2f, 0.1f), 0.4f, 0.01f, 1, DarkSteel);
                B(g, "panel hole", p + new Vector3(0f, -0.005f, 0f), new Vector3(0.6f, 0.01f, 1.2f), Patterns ? Plenum : Black, col: false);
                return;
            }
            B(g, "light panel", p + new Vector3(0f, -0.02f, 0f), new Vector3(0.6f, 0.04f, 1.2f), state == 1 ? PanelLight : DeadPanel, col: false);
            if (state == 1) Lib.Lamp(g, p + new Vector3(0f, Patterns ? -0.6f : -0.3f, 0f), new Color(1f, 0.95f, 0.88f), range * (Patterns ? 1.1f : 1.3f), power * (Patterns ? 2.0f : 2.2f));   // 器具のすぐ下だと天井が白く飛ぶ（r36 3/3）
        }
        // 傷んだ天井：外れて垂れた天井板、抜けた穴（奥にダクト）、垂れた配線、床に落ちた板と埃
        // ゲームの吊り天井（SM_Ceiling_Grid：3.84 m 角、格子と板に凹凸がある）を並べる。平らな天井の板の下に付く。
        //   採点で毎回「天井が真っ黒の平面」と言われた所。抜けた所（missing）は奥の暗い天井が見える。並べた後の照明板は CeilDrop だけ下げる
        public static float CeilDrop;
        static bool _ceilLogged;
        static Material _darkGrid;
        static Material DarkGrid(Material src)
        {
            if (_darkGrid != null) return _darkGrid;
            var m = new Material(src) { name = "FPMall ceiling grid unlit", hideFlags = HideFlags.DontUnloadUnusedAsset };
            var sh = m.shader; var names = new List<string>();
            for (int k = 0; k < sh.GetPropertyCount(); k++)
            {
                var pn = sh.GetPropertyName(k); var pl = pn.ToLowerInvariant(); if (!pl.Contains("emis") && !pl.Contains("glow")) continue;
                var ty = sh.GetPropertyType(k); names.Add(pn + ":" + ty);
                if (ty == UnityEngine.Rendering.ShaderPropertyType.Color) m.SetColor(pn, Color.black);
                else if (ty == UnityEngine.Rendering.ShaderPropertyType.Float || ty == UnityEngine.Rendering.ShaderPropertyType.Range) m.SetFloat(pn, 0f);
                else if (ty == UnityEngine.Rendering.ShaderPropertyType.Texture) m.SetTexture(pn, Texture2D.blackTexture);
            }
            m.DisableKeyword("_EMISSION");
            Main.Log("[ceil] grid emission props: " + string.Join(", ", names));
            return _darkGrid = m;
        }
        static void GameCeiling(GameObject g, float H, float x0, float x1, float z0, float z1, int seed, float missing = 0.07f, bool col = true)
        {
            // 大きな単位（約 3.8 m 角）を丸ごと抜くと、残った板が縁も吊り材もなく宙に浮いて見えた（2026-12-11 ユーザー指摘）→ 抜かない。荒れは板の染みで見せる
            if (Patterns) missing = 0f;
            var r = new System.Random(seed); var c = Child(g, "game ceiling");
            const float T = 3.84f;
            int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / T)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / T));
            float tx = (x1 - x0) / nx, tz = (z1 - z0) / nz;
            int placed = 0;
            for (int a = 0; a < nx; a++)
                for (int b = 0; b < nz; b++)
                {
                    if (r.NextDouble() < missing) continue;
                    var n = r.Next(4) == 0 ? "SM_Ceiling_Grid_NN_01a4" : "SM_Ceiling_Grid_NN_01a5";
                    var t = Lib.PropAt(c, n, new Vector3(x0 + (a + 0.5f) * tx, H - 0.03f, z0 + (b + 0.5f) * tz), 0f, true, "ceiling grid");
                    if (t == null) return;
                    // play2 4：板の実寸は 3.84 m より大きく、隣どうしが 8〜10 cm 重なって天井がちらついた → 測った大きさで割る
                    var lb0 = LocalBounds(t.transform, c.transform); float sx0 = Mathf.Max(0.5f, lb0.size.x), sz0 = Mathf.Max(0.5f, lb0.size.z);
                    t.transform.localScale = new Vector3(tx / sx0 * 0.998f, 1f, tz / sz0 * 0.998f);
                    var lb1 = LocalBounds(t.transform, c.transform); t.transform.localPosition += new Vector3(x0 + (a + 0.5f) * tx - lb1.center.x, 0f, z0 + (b + 0.5f) * tz - lb1.center.z); placed++;
                    if (!col) foreach (var cc in t.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(cc);
                    // 格子天井に組み込まれた照明板は光る素材のまま → 停電なのに天井が白い四角だらけ（m1 3/3）。ほとんどを消えた板に、残りもたまに
                    foreach (var rr in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var ms = rr.sharedMaterials; bool ch = false;
                        for (int q = 0; q < ms.Length; q++)
                        {
                            var mm = ms[q]; if (mm == null) continue;
                            // 格子天井の素材（M_Ceiling_Grid、Shader Graph S_Base）は照明の升目が発光する。発光だけを消した複製に替える（格子の模様は残す）
                            if (mm.name.StartsWith("M_Ceiling_Grid") && r.NextDouble() < 0.88) { ms[q] = DarkGrid(mm); ch = true; }
                        }
                        if (ch) rr.sharedMaterials = ms;
                    }
                    _ceilLogged = true;
                }
            CeilDrop = placed > 0 ? 0.165f : 0f;   // play2 4：板を 2.5 cm 下げた分
            // 壁・垂れ壁との取り合い：壁ぎわの受け材（L 形の縁）。格子の端が切りっぱなしに見えないように
            if (Patterns && placed > 0)
            {
                var em = Lib.Plain("ceiling edge", new Color(0.42f, 0.42f, 0.41f), 0.35f, 0.2f); float ey = H - CeilDrop - 0.004f, mx = (x0 + x1) / 2f, mz = (z0 + z1) / 2f;
                foreach (var ex in new[] { x0, x1 }) B(c, "ceiling edge", new Vector3(ex, ey, mz), new Vector3(0.07f, 0.03f, z1 - z0), em, col: false);
                foreach (var ez in new[] { z0, z1 }) B(c, "ceiling edge", new Vector3(mx, ey, ez), new Vector3(x1 - x0, 0.03f, 0.07f), em, col: false);
            }
        }
        // 1 つの部屋の中の一部だけに吊り天井を張る（CeilDrop は変えない）。下面の高さを返す
        static float CeilPart(GameObject g, float H, float x0, float x1, float z0, float z1, int seed)
        {
            float keep = CeilDrop; GameCeiling(g, H, x0, x1, z0, z1, seed, 0f, false); float y = H - CeilDrop; CeilDrop = keep; return y;
        }
        static void CeilingRuin(GameObject g, float H, float x0, float x1, float z0, float z1, int n, int seed)
        {
            // 天井の格子が外れた所（PLACEMENT_REQUEST 2-2）：穴＝出どころ、穴の縁に蝶番のように下がった板、真下に落ちた板（物理）と埃。
            //   穴の下に什器・仕切りがある所は避ける（下がった板が個室の仕切りを突き抜けていた：w_Back_Toilet）
            if (Patterns) return;   // 穴の板は無くしたのに、上のダクトの箱・宙の配線・床の板だけが残っていた
            var r = new System.Random(seed); var i = I(g); var occ = BuildOcc(g, i);
            var gridM = Lib.M("gen_ceiling_grid", new Color(0.6f, 0.6f, 0.58f));
            var c = Child(g, "ceiling ruin");
            for (int k = 0; k < n; k++)
            {
                float x = 0f, z = 0f; bool ok = false;
                for (int t = 0; t < 30 && !ok; t++)
                {
                    x = Mathf.Lerp(x0, x1, (k + 0.2f + (float)r.NextDouble() * 0.6f) / n); z = Mathf.Lerp(z0, z1, (float)r.NextDouble());
                    ok = true;
                    for (float dx = -0.9f; dx <= 0.9f && ok; dx += 0.1f) for (float dz = -1.1f; dz <= 1.1f && ok; dz += 0.1f) if (occ.At(x + dx, z + dz) == 1) ok = false;
                }
                if (!ok) continue;
                var s = Child(c, "set:ceiling_collapse");
                Settle.Tag(B(s, "ceiling gap", new Vector3(x, H - 0.002f, z), new Vector3(0.62f, 0.01f, 1.22f), Patterns ? Plenum : Black, col: false), "c");
                B(s, "duct above gap", new Vector3(x, H + 0.25f, z), new Vector3(1.4f, 0.35f, 0.45f), Galv, col: false);
                // 下がった板：穴の西の縁（x - 0.31）を軸に a 度だけ下へ
                float a = 50f + r.Next(25), ar = a * Mathf.Deg2Rad;
                var ht = Settle.Tag(B(s, "hanging tile", new Vector3(x - 0.31f + 0.3f * Mathf.Cos(ar), H - 0.02f - 0.3f * Mathf.Sin(ar), z), new Vector3(0.6f, 0.02f, 1.2f), gridM, col: false), "c");
                ht.transform.localRotation = Quaternion.Euler(0f, 0f, -a);
                Lib.Tube(s, "hanging wire", new Vector3(x + 0.2f, H - 0.45f, z - 0.4f), 0.9f, 0.012f, 1, DarkSteel);
                DBox(s, "fallen ceiling tile", new Vector3(x + 0.2f, 0f, z + 0.2f), new Vector3(0.6f, 0.02f, 0.6f), Lib.M("gen_ceiling_grid", new Color(0.32f, 0.31f, 0.29f)), r, 0.3f);
                Lib.Decal(s, "gen_d_dust", new Vector3(x, 0f, z), Vector3.up, new Vector2(2f, 2f), r.Next(360), null, 0f, "d:ceiling dust");
                for (float dx = -0.8f; dx <= 0.8f; dx += 0.1f) for (float dz = -1f; dz <= 1f; dz += 0.1f) occ.Mark(x + dx, z + dz, x + dx, z + dz, 1);
            }
        }
        // 作業灯（三脚の投光器）
        static void WorkLamp(GameObject g, Vector3 p, float yaw, bool shadows, float power = 4f)
        {
            P(g, "Service_Lamp", p.x, p.z, yaw);
            var dir = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, -0.35f, 1f);
            Lib.Lamp(g, p + new Vector3(0f, 1.75f, 0f), new Color(1f, 0.86f, 0.64f), 12f, power, shadows, 95f, dir);
            // 投光器のもう一方の頭は天井へ向ける：工事区画の上半分が真っ黒だった（r34 3/3）
            if (Patterns) Lib.Lamp(g, p + new Vector3(0f, 1.85f, 0f), new Color(1f, 0.86f, 0.64f), 11f, 2.4f, false, 140f, Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 1f, 0.25f));
        }
        // 裸電球の列（a → b、たるんだ線と電球）
        static Mesh _sphere;
        static Mesh SphereMesh()
        {
            if (_sphere == null) { var o = GameObject.CreatePrimitive(PrimitiveType.Sphere); _sphere = o.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(o); }
            return _sphere;
        }
        static void StringLights(GameObject g, Vector3 a, Vector3 b, int bulbs, float power = 0.5f, float top = 0f)
        {
            var bulbM = Lib.Glow("bulb", new Color(1f, 0.78f, 0.5f), 4f);
            for (int i = 0; i <= bulbs; i++)
            {
                float t = i / (float)bulbs; var p = Vector3.Lerp(a, b, t) + Vector3.down * (0.35f * Mathf.Sin(t * Mathf.PI));
                if (i < bulbs)
                {
                    float t2 = (i + 1) / (float)bulbs; var q = Vector3.Lerp(a, b, t2) + Vector3.down * (0.35f * Mathf.Sin(t2 * Mathf.PI));
                    var wire = B(g, "string wire", (p + q) / 2f, new Vector3(0.012f, 0.012f, (q - p).magnitude), Lib.Plain("wire", new Color(0.03f, 0.03f, 0.03f), 0.3f), col: false);
                    wire.transform.localRotation = Quaternion.LookRotation(q - p);
                }
                // 両端と途中を天井から針金で吊る（端がどこにも留まっていなかった：天井の検査 2026-12-11）
                if (Patterns && top > p.y && (i == 0 || i == bulbs || i % 3 == 0)) B(g, "string hanger", new Vector3(p.x, (p.y + top) / 2f, p.z), new Vector3(0.012f, top - p.y, 0.012f), DarkSteel, col: false);
                var bu = B(g, "bulb", p + Vector3.down * 0.08f, new Vector3(0.075f, 0.1f, 0.075f), bulbM, col: false); bu.GetComponent<MeshFilter>().sharedMesh = SphereMesh(); bu.transform.localScale = new Vector3(0.075f, 0.1f, 0.075f);   // 箱は大きさをメッシュに焼くので、球は拡大率で合わせる   // 白い立方体に見えた（r35）
                if (i % 3 == 1) Lib.Lamp(g, p + Vector3.down * 0.2f, new Color(1f, 0.78f, 0.52f), 5f, power);
            }
        }
        // 光の筋（天窓・窓から差し込む光）：交差した 2 枚の光る板
        static void Beam(GameObject g, Vector3 top, Vector3 bottom, float width, float glow = 0.55f)
        {
            // 交差した光る板は空中で交差した細い棒に見えた（f_Atrium_Skylight、PLACEMENT_REQUEST 1）→ 床の光だまりだけ残す
            // 光の筋が床に当たる所の光だまり（筋が何にも当たらずに消えて見えないように）
            Lib.Decal(g, "gen_d_pool", new Vector3(bottom.x, 0.012f, bottom.z), Vector3.up, Vector2.one * width * 2.2f, 0f, new Color(1f, 0.93f, 0.8f, 1f), 0f, "beam pool")   /* 発光は透明度が効かず、四角い形がそのまま見えていた */;
        }

        // 照明の状態の組（v:light:...）。emergency = 停電で非常灯だけ、partial = 一部のダウンライトが生きている、temp = 仮設照明
        static GameObject LightOpt(GameObject g, string opt, float w) => Child(g, $"v:light:{opt}@{w.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

        // ---------- 荒れ（8 分類） ----------
        public class DecayOpt
        {
            public float Amount = 1f; public bool Camp = true, CeilingHoles = true, Glass = true; public Side[] Walls = { Side.N, Side.S, Side.E, Side.W };
            public List<(Vector3 p, Vector3 n, Vector2 size)> GlassPanes = new();   // 割れたガラスの貼り物を置く所
            public float CeilY = -1f;
        }
        static System.Random R(string name) => new System.Random(StableHash(name) ^ 0x2B3C);
        static float U(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        // 空いた床の点（壁際に寄せる：wall = 0..1）
        static bool FloorSpot(Info i, System.Random r, out Vector3 p, float rad = 0.6f, float wall = 0.6f)
        {
            for (int k = 0; k < 40; k++)
            {
                float x = U(r, -i.SX / 2f + 0.4f, i.SX / 2f - 0.4f), z = U(r, -i.SZ / 2f + 0.4f, i.SZ / 2f - 0.4f);
                if (r.NextDouble() < wall) { if (r.Next(2) == 0) x = Mathf.Sign(x) * (i.SX / 2f - 0.5f - rad * 0.5f); else z = Mathf.Sign(z) * (i.SZ / 2f - 0.5f - rad * 0.5f); }
                if (Free(i, x, z, rad)) { p = new Vector3(x, 0f, z); return true; }
            }
            p = Vector3.zero; return false;
        }
        static bool WallSpot(Info i, System.Random r, Side[] sides, float y0, float y1, out Vector3 p, out Vector3 n, float w = 1f)
        {
            for (int k = 0; k < 30; k++)
            {
                var s = sides[r.Next(sides.Length)];
                float len = s == Side.N || s == Side.S ? i.SX : i.SZ;
                float along = U(r, -len / 2f + w, len / 2f - w);
                if (i.Cons.Any(c => c.side == s && Mathf.Abs(c.off - along) < DoorW / 2f + w * 0.5f)) continue;
                (p, n) = WallPoint(i, s, along, U(r, y0, y1));
                return true;
            }
            p = n = Vector3.zero; return false;
        }

        // 瓦礫の山が部屋ごとに同じ形（surface review s2 3/3）：縦横の比を変えて低く潰し、裾に粉じんを敷く
        static void Vary(GameObject m, GameObject parent, Vector3 p, System.Random r)
        {
            if (m == null) return;
            m.transform.localScale = Vector3.Scale(m.transform.localScale, new Vector3(U(r, 0.7f, 1.3f), U(r, 0.5f, 1.0f), U(r, 0.7f, 1.3f)));
            Lib.Decal(parent, "gen_d_dust", p + new Vector3(0f, 0.01f, 0f), Vector3.up, new Vector2(U(r, 3.2f, 4.5f), U(r, 2.6f, 3.6f)), U(r, 0f, 360f), new Color(0.35f, 0.33f, 0.3f));
        }

        static bool HasTag(GameObject g, string n) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(n)) return true; return false; }
        static void Decay(GameObject g, DecayOpt o = null)
        {
            o ??= new DecayOpt();
            var i = I(g); var r = R(g.name);
            float area = i.SX * i.SZ, a = o.Amount;
            float ceil = o.CeilY > 0f ? o.CeilY : i.H;
            int N(float per100) => Mathf.Max(1, Mathf.RoundToInt(area / 100f * per100 * a));

            // BeginRoom は Room() で（店の散らかしと合わせて 1 部屋 3 個まで）
            // 1-4 と 7（天井の崩落・ガラス・倒れた物・瓦礫・占拠の跡）は 1 個ずつ散らさず、意味のあるまとまり（Sets.cs）で置く（PLACEMENT_REQUEST 2-3）
            var dg = Tag(g, "d:glass");
            foreach (var (gp, gn, gs) in o.GlassPanes) if (r.NextDouble() < 0.7) Lib.Decal(dg, "gen_d_cracked_glass", gp, gn, new Vector2(Mathf.Min(gs.x, 2.2f), Mathf.Min(gs.y, 2.2f)), U(r, 0f, 360f));
            var dr = Tag(g, "d:rubble");
            if (i.Z == Zone.Mall && FloorSpot(i, r, out var tp, 1.2f, 0.3f))
            {
                B(dr, "torn floor", new Vector3(tp.x, 0.002f, tp.z), new Vector3(U(r, 1.2f, 2.4f), 0.004f, U(r, 1.0f, 2.0f)), Lib.M("concrete_floor_damaged_01", new Color(0.55f, 0.53f, 0.5f)), "concrete_floor_damaged_01", false, U(r, 0f, 90f));
                Lib.Decal(dr, "gen_d_cracks", tp, Vector3.up, Vector2.one * 2.6f, U(r, 0f, 360f));
            }
            if (WallSpot(i, r, o.Walls, 0.5f, 1.6f, out var wp, out var wn, 1.2f)) Lib.Decal(dr, "gen_d_cracks", wp, wn, new Vector2(2.2f, 2.2f), U(r, 0f, 360f));

            // 5 水：水たまり・天井からの水染み・カビ・さび
            var dw = Tag(g, "d:water");
            for (int k = 0; k < N(0.8f) + 1; k++) if (FloorSpot(i, r, out var p, 0.8f, 0.4f)) Lib.Decal(dw, "gen_d_puddle", p, Vector3.up, new Vector2(U(r, 1.4f, 3f), U(r, 1.2f, 2.4f)), U(r, 0f, 360f));
            for (int k = 0; k < N(1.2f) + 1; k++) if (WallSpot(i, r, o.Walls, ceil - 1.2f, ceil - 0.6f, out var p, out var n, 0.8f)) Lib.Decal(dw, Lib.AltDecal("ms_decal_leak_02", "gen_d_water_stain", r), p, n, new Vector2(U(r, 1.0f, 2.0f), U(r, 1.5f, 2.6f)), 0f);
            for (int k = 0; k < N(0.6f) + 1; k++) if (WallSpot(i, r, o.Walls, 0.3f, 0.9f, out var p, out var n, 0.6f)) Lib.Decal(dw, "gen_d_mold", p, n, Vector2.one * U(r, 0.8f, 1.6f), U(r, 0f, 360f));
            if (WallSpot(i, r, o.Walls, ceil - 1.5f, ceil - 1.0f, out var rp, out var rn, 0.5f)) Lib.Decal(dw, "gen_d_rust_streak", rp, rn, new Vector2(0.6f, 1.6f), 0f);
            // 床の黒ずみ：壁ぎわ・人の通った筋に沿った大きな汚れ（m1：床がきれいすぎる 3/3）
            for (int k = 0; k < N(1.6f) + 2; k++) if (FloorSpot(i, r, out var p, 0.6f, 0.2f)) Lib.Decal(dw, "gen_d_dust", p, Vector3.up, new Vector2(U(r, 2.5f, 5f), U(r, 1.5f, 3f)), U(r, 0f, 360f), new Color(0.22f, 0.2f, 0.17f));

            // 1 天井：吊り天井の無い部屋（裏方・工事）のコンクリートの天井の水染みとひび。物は落とさない・ぶら下げない（play1、2026-12-11 のユーザー指摘）
            if (Patterns && (i.Z != Zone.Mall || g.name.StartsWith("Start_") || g.name.StartsWith("Shop_")) && !HasTag(g, "d:ceiling"))
            {
                var dq = Tag(g, "d:ceiling"); var rc = new System.Random(StableHash(g.name) ^ 0x7c);   // ほかの物の乱数の順番を変えない
                for (int k = 0; k < N(2f) + 1; k++) if (FloorSpot(i, rc, out var p, 0.8f, 0f)) Lib.Decal(dq, k % 3 == 1 ? "gen_d_cracks" : k % 3 == 2 ? "gen_d_mold" : "gen_d_water_stain", new Vector3(p.x, i.H - (CeilDrop > 0f ? CeilDrop + 0.02f : 0.012f), p.z), Vector3.down, Vector2.one * U(rc, 2f, 3.4f), U(rc, 0f, 360f), new Color(0.3f, 0.27f, 0.24f));
            }

            // 6 戦闘の跡：弾痕・焦げ・落書き（架空）
            var dx = Tag(g, "d:combat");
            for (int k = 0; k < N(1.5f) + 2; k++) if (WallSpot(i, r, o.Walls, 0.6f, 2.0f, out var p, out var n, 0.6f)) Lib.Decal(dx, "gen_d_bullet_holes", p, n, Vector2.one * U(r, 0.6f, 1.1f), U(r, 0f, 360f));
            if (FloorSpot(i, r, out var sp, 0.8f, 0.4f)) Lib.Decal(dx, Patterns ? "gen_d_water_stain" : "gen_d_scorch", sp, Vector3.up, Vector2.one * U(r, 1.6f, 2.8f), U(r, 0f, 360f));
            // 落書きは裏方・工事・境界の部屋だけ（店・銀行の壁の「NO EXIT」は不自然：PLACEMENT_REQUEST 1）
            if (i.Z != Zone.Mall && WallSpot(i, r, o.Walls, 0.9f, 1.5f, out var gp2, out var gn2, 1.4f)) Lib.Decal(dx, "gen_d_graffiti" + r.Next(3), gp2, gn2, new Vector2(2.4f, 1.2f), U(r, -4f, 4f));

            // 非常灯（バックヤード・工事・境界の部屋にも 1 つ。停電の基本の明かり）
            if (i.Z != Zone.Mall && WallSpot(i, r, o.Walls, KindOf(g.name) is RK.Works or RK.Border or RK.SiteOffice ? ceil - 0.8f : ceil - 1.35f, KindOf(g.name) is RK.Works or RK.Border or RK.SiteOffice ? ceil - 0.5f : ceil - 1.15f, out var ep, out var en, 0.6f)) Emergency(g, ep, en, 8f, 0.7f);   // 2.3〜2.5 m（天井の近くだと天井設備に数えられ、本編の部屋より多くなる）

            // 8 埃・ごみ
            var dd = Tag(g, "d:dust");
            for (int k = 0; k < N(5f) + 2; k++) if (FloorSpot(i, r, out var p, 0.3f, 0.2f)) Lib.Decal(dd, "gen_d_dust", p, Vector3.up, Vector2.one * U(r, 2.5f, 4.5f), U(r, 0f, 360f), new Color(0.46f, 0.44f, 0.41f));
            for (int k = 0; k < N(3f) + 1; k++) if (FloorSpot(i, r, out var p, 0.3f, 0.6f)) Lib.Decal(dd, "gen_d_wear", p, Vector3.up, Vector2.one * U(r, 1.5f, 3f), U(r, 0f, 360f));
            // 壁の貼り紙（閉店・立入禁止の告知、はがれかけ）。壁の覆いを増やす
            string[] notes = { "gen_notice_closed", "gen_notice_keepout" };
            for (int k = 0; k < N(1.2f) + 1; k++)
                if (WallSpot(i, r, o.Walls, 1.2f, 1.8f, out var p, out var n, 0.5f))
                {
                    var q = Wl(B(dd, "poster", p + n * 0.012f, new Vector3(0.42f, 0.6f, 0.01f), Lib.M(notes[r.Next(2)], new Color(0.8f, 0.78f, 0.72f)), col: false, fit: true));
                    q.transform.localRotation = Quaternion.LookRotation(-n) * Quaternion.Euler(0f, 0f, U(r, -6f, 6f));
                }
            // Base grime, always on (not a decay category): the clean tile floors and plain walls read as new (surface review s1)
            var bg = Child(g, "base grime");
            for (int k = 0; k < N(2.5f) + 2; k++) if (FloorSpot(i, r, out var p, 0.2f, 0.1f)) Lib.Decal(bg, "gen_d_dust", p, Vector3.up, new Vector2(U(r, 3f, 6f), U(r, 2f, 4f)), U(r, 0f, 360f), new Color(0.3f, 0.28f, 0.25f));
            for (int k = 0; k < N(1.5f) + 1; k++) if (FloorSpot(i, r, out var p, 0.3f, 0.3f)) Lib.Decal(bg, "gen_d_wear", p, Vector3.up, Vector2.one * U(r, 2f, 3.5f), U(r, 0f, 360f));
            // コンクリートの床の大きなむら（s2：裏方・工事の床が平ら 3/3）：油じみ・乾いた水たまりの跡
            if (i.Z != Zone.Mall)
            {
                for (int k = 0; k < N(2f) + 1; k++) if (FloorSpot(i, r, out var p, 0.3f, 0.2f)) Lib.Decal(bg, "gen_d_water_stain", p, Vector3.up, new Vector2(U(r, 1.6f, 3.2f), U(r, 1.2f, 2.4f)), U(r, 0f, 360f), new Color(0.32f, 0.3f, 0.28f));
                for (int k = 0; k < N(1.2f); k++) if (FloorSpot(i, r, out var p, 0.3f, 0.4f)) Lib.Decal(bg, Patterns ? "gen_d_wear" : "gen_d_scorch", p, Vector3.up, Vector2.one * U(r, 0.8f, 1.6f), U(r, 0f, 360f), new Color(0.5f, 0.48f, 0.45f));
            }
            // 壁の足元の汚れの帯（どの壁も 2.5 m ごと。掃除されなくなった建物の一番目立つ印）
            dd = bg;
            foreach (var side in o.Walls)
            {
                float len = side == Side.N || side == Side.S ? i.SX : i.SZ;
                for (float t = -len / 2f + 1.2f; t < len / 2f - 1f; t += 2.5f)
                {
                    var (wp2, wn2) = WallPoint(i, side, t + U(r, -0.4f, 0.4f), U(r, 0.25f, 0.45f));
                    if (!WallFree(i, side, t, 1.4f)) continue;
                    Lib.Decal(dd, r.Next(3) == 0 ? "gen_d_mold" : "gen_d_dust", wp2, wn2, new Vector2(U(r, 2.4f, 3.2f), U(r, 0.6f, 1.0f)), r.Next(2) * 180f);
                }
            }

            // 天井から垂れた汚れの筋（白い壁が新品に見えた：surface review s2）。壁 1 面に 6 m ごと
            foreach (var side in o.Walls)
            {
                float len = side == Side.N || side == Side.S ? i.SX : i.SZ;
                for (float t = -len / 2f + U(r, 1.5f, 4f); t < len / 2f - 1.2f; t += U(r, 4.5f, 8f))
                {
                    if (!WallFree(i, side, t, 1.4f)) continue;
                    float top = Mathf.Min(ceil, 5f), hh = U(r, 1.6f, 2.8f);
                    var (wp3, wn3) = WallPoint(i, side, t, top - hh / 2f - 0.02f);
                    Lib.Decal(bg, "gen_d_wall_drip", wp3, wn3, new Vector2(U(r, 0.9f, 1.6f), hh), 0f);
                }
            }

            // 荒れ 3（重め）の組：天井の崩落・瓦礫の山・焼けた跡
            var v3 = Child(g, "v:decay:3@0.35"); Child(g, "v:decay:2@0.65");
            // セット（荒れ 2 の基本）と、荒れ 3 の組にもう 1 つ（天井の崩落か壁の欠け：瓦礫は必ず出どころと一緒）
            PlaceSets(g, o, ceil, r);
            PlaceSets(g, o, ceil, r, v3, 1, o.CeilingHoles ? "ceiling_collapse" : Catalog.First(d => d.Name == "wall_breach").Allow.Contains(KindOf(g.name)) ? "wall_breach" : "firefight");
        }
        // バリケード：倒した机・合板・パレット（腰〜胸の高さ、片側は通れる）
        static void Barricade(GameObject g, Vector3 p, float yaw, System.Random r)
        {
            var b = Child(g, "barricade"); b.transform.localPosition = p; b.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            P(b, "Pallet", 0f, 0f, 90f);
            var bd = B(b, "board", new Vector3(0f, 0.6f, 0.15f), new Vector3(1.8f, 1.1f, 0.03f), Ply, "plywood"); bd.transform.localRotation = Quaternion.Euler(-12f, 0f, 3f);
            B(b, "board 2", new Vector3(0.6f, 0.45f, 0.25f), new Vector3(1.2f, 0.8f, 0.03f), Ply, "plywood").transform.localRotation = Quaternion.Euler(-8f, 20f, -6f);
            P(b, "BoxPortable_D", -0.7f, -0.4f, 20f);
            Lib.Decal(b, "gen_d_bullet_holes", new Vector3(0f, 0.7f, 0.12f), Vector3.back, Vector2.one * 0.8f);
        }
    }
}
