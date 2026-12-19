using System.Collections.Generic;
using UnityEngine;

namespace FPMall
{
    // FIX_REQUEST 5・6：モールに一般的にある大型オブジェクト（形は自作。Interchange の名前・ロゴ・配置はまねない）。
    //   どれも「1 つの物」として数える（まとめた親に Settle の印 x）。大物の判定：高さ ≥ 身長、または 幅・奥行き ≥ 身長で高さ ≥ 1 m
    public static partial class Kit
    {
        static GameObject Group(GameObject o, string name, Vector3 p, float yaw)
        {
            var k = Child(o, name); k.transform.localPosition = p; k.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); return k;
        }
        static GameObject Fixed(GameObject k) => Settle.Tag(k, "x");

        // 自立の広告板（両面の電飾看板、高さ 2.25 m）。印刷は架空の広告
        // 手直しの表（config/room_fixes.json）の add：広告板か、本編の物を床に置く
        public static bool FixAdd(GameObject g, string n, float x, float z, float yaw, int print) => (n == "ad_board" ? AdBoard(g, new Vector3(x, 0f, z), yaw, print) : n == "pallet_stack" ? PalletStack(g, new Vector3(x, 0f, z), yaw) : n == "pallet_full" ? PalletStack(g, new Vector3(x, 0f, z), yaw, true) : n == "vending_pair" ? Vend(g, new Vector3(x, 0f, z), yaw, false) : n == "vending_island" ? Vend(g, new Vector3(x, 0f, z), yaw, true) : n == "locker_island" ? LockerIsland(g, new Vector3(x, 0f, z), yaw) : n == "roll_cage" ? RollCage(g, new Vector3(x, 0f, z), yaw) : n == "desk_set" ? DeskSet(g, new Vector3(x, 0f, z), yaw) : n == "kiosk" ? KioskFix(g, new Vector3(x, 0f, z), yaw) : n == "cage_pair" ? CagePair(g, new Vector3(x, 0f, z), yaw) : n.StartsWith("mdl:") ? Ex(Mdl(g, n.Substring(4), new Vector3(x, 0f, z), yaw)) : n.StartsWith("cc:") ? Ex(Cc(g, n.Substring(3), x, z, yaw)) : Ex(P(g, n, x, z, yaw))) != null;
        // 相談の机：本編の会議机の上に端末、職員と客の椅子（銀行の空いた床。前は薬局の広告板が 1 枚立っていた：r31）
        static GameObject DeskSet(GameObject o, Vector3 p, float yaw)
        {
            var c = Group(o, "consult desk", p, yaw); var d = Ex(Cc(c, "ph_metal_office_desk", 0f, 0f, 0f)); if (d == null) { Lib.Later(c); return null; }
            var b = LocalBounds(d.transform, c.transform); float top = b.max.y;
            Ex(P(c, "Monitor_", -0.35f, 0.02f, 90f, top)); Ex(P(c, "Keyboard", -0.35f, -0.24f, 180f, top)); Ex(P(c, "PaperStack_A", 0.42f, 0.05f, 12f, top)); Ex(P(c, "PaperTray", 0.62f, -0.2f, 4f, top)); Ex(P(c, "RingBinderB", 0.12f, 0.18f, 80f, top));
            Ex(P(c, "ChairOffice02_black", -0.2f, b.min.z - 0.45f, 12f)); return Ex(c);
        }
        static string RoomOf(GameObject o) { for (var t = o.transform; t != null; t = t.parent) if (_info.ContainsKey(t.gameObject)) return t.name; return ""; }
        static GameObject KioskFix(GameObject g, Vector3 p, float yaw) { int n = g.transform.childCount; Kiosk(g, p, yaw); return g.transform.childCount > n ? g.transform.GetChild(g.transform.childCount - 1).gameObject : null; }
        static GameObject AdBoard(GameObject o, Vector3 p, float yaw, int k)
        {
            var m = Mdl(o, "ad_board", p, yaw, true); if (m == null) return null;
            foreach (var s in new[] { -1f, 1f })
                B(m, "ad print", new Vector3(0f, 1.25f, s * 0.099f), new Vector3(1.1f, 1.78f, 0.004f), Lib.M("gen_poster_" + (RoomOf(o).StartsWith("Shop_") ? PosterOf(RoomOf(o).Split('_')[1]) : ((k + (int)(Mathf.Abs(p.x) * 3f + Mathf.Abs(p.z) * 5f)) % 4 * 2 + (s > 0 ? 0 : 1)) % 8), new Color(0.72f, 0.72f, 0.72f)), col: false, fit: true, yaw: s > 0 ? 180f : 0f);
            return Ex(m);   // 決めて置いた大物（通路の軸）
        }

        // ベンチと植え込みの島（3.6 × 2.5 m）：長い植え込み（高さ 0.6 m）に背の高い植木、両側に背中合わせのベンチ。通路の中央の遮蔽物
        static GameObject Island(GameObject o, Vector3 p, float yaw, int v)
        {
            var k = Group(o, "island", p, yaw);
            float h = 1.0f;   // 腰の高さの遮蔽物（0.6 m では監査の遮蔽物に数えられず、通路の見通しが切れなかった：audit_v5）
            if (Patterns && Lib.PartAvailable("bl2_planter"))
            {   // 黒い箱に小さい鉢を置いた形は採点 4 → 石張りと木の縁の植え込み（heroes2.py、自作）。本編の植木は鉢を土に埋め、葉だけを出す
                Mdl(k, "planter", Vector3.zero, 0f, true);
                string[] pn = { "Plant02", "Plant01", "Plant03", "Plant01", "Plant02" }; float[] pot = { 0.63f, 0.56f, 0.36f, 0.56f, 0.63f };
                for (int i = 0; i < 5; i++) if ((v + i) % 4 != 3) Ex(P(k, pn[i], -1.35f + i * 0.675f, ((i + v) % 2 == 0 ? 0.14f : -0.14f), v * 40f + i * 70f, 0.97f - pot[i]));
                return Fixed(k);
            }
            B(k, "island planter", new Vector3(0f, h / 2f, 0f), new Vector3(3.6f, h, 1.1f), Granite(0.5f), "granite_tile");
            B(k, "island cap", new Vector3(0f, h + 0.02f, 0f), new Vector3(3.7f, 0.04f, 1.2f), Granite(0.42f), "granite_tile", false);
            B(k, "island soil", new Vector3(0f, h + 0.045f, 0f), new Vector3(3.4f, 0.02f, 0.9f), Lib.Plain("soil", new Color(0.12f, 0.1f, 0.08f), 0.1f), col: false);
            // 植木：枯れ方を場所ごとに（同じ植木の繰り返しを避ける）
            string[] pl = { "Plant02", "Plant03" };
            for (int i = 0; i < 3; i++) { if ((v + i) % 4 == 3) continue; var t = P(k, i == 1 ? "Plant01" : pl[(v + i) % 2], -1.15f + i * 1.15f, ((i + v) % 2 == 0 ? 0.12f : -0.12f), v * 40f + i * 70f, Patterns ? h - 0.3f : h + 0.05f); if (Patterns) Ex(t); }   // play1 2：鉢が植え込みの上に浮いて重なって見えた → 鉢を土に埋める（固定）
            foreach (var s in new[] { -1f, 1f }) Mdl(k, "bench", new Vector3(0f, 0f, s * 1.0f), s > 0 ? 0f : 180f);
            Lib.Decal(k, "gen_d_graffiti" + (v % 3), new Vector3(1.0f, h * 0.5f, 0.56f), Vector3.forward, new Vector2(1.4f, 0.5f), 0f, null, 0f, "d:combat island tag");
            return Fixed(k);
        }

        // 自販機の列（壁ぎわ、n 台）。1 台は少し前に出て傾く（荒れ）
        static void VendingRow(GameObject o, Vector3 p, float yaw, int n)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            float vw = 1.0f; { var pr2 = P(o, "VendingMachine2", 0f, 0f, 0f); float w2 = pr2 != null ? LocalBounds(pr2.transform, o.transform).size.x + 0.02f : 0f; if (pr2 != null) Object.DestroyImmediate(pr2); var pr = P(o, "VendingMachine1", 0f, 0f, 0f); if (pr != null) { vw = Mathf.Clamp(LocalBounds(pr.transform, o.transform).size.x + 0.02f, 1.0f, 2.0f); vw = Mathf.Max(vw, Mathf.Min(w2, 2.0f)); Object.DestroyImmediate(pr); } }   // play2：測った幅で並べる（重なってちらついた）
            for (int i = 0; i < n; i++)
            {
                var at = p + q * new Vector3((i - (n - 1) / 2f) * vw, 0f, i == n - 1 ? 0.15f : 0f);
                P(o, i % 2 == 0 ? "VendingMachine1" : "VendingMachine2", at.x, at.z, yaw + (i == n - 1 ? 6f : 0f));   // 本編の自販機 2 種を交互に
            }
        }

        // レジの列（腰高の遮蔽物）：n 台のレジ台と、間の仕切り棒
        static void CheckoutRow(GameObject o, Vector3 p, float yaw, int n, float pitch = 2.2f)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < n; i++) Mdl(o, "checkout", p + q * new Vector3((i - (n - 1) / 2f) * pitch, 0f, 0f), yaw);
        }

        // 搬入口の大物
        static GameObject Container(GameObject o, Vector3 p, float yaw) => Mdl(o, "container", p, yaw, true);
        // カゴ台車 2 台ひと組（1 台だけ床の真ん中に立たせない：監査 lone）
        static GameObject CagePair(GameObject o, Vector3 p, float yaw) { var q = Quaternion.Euler(0f, yaw, 0f); var a = RollCage(o, p + q * new Vector3(-0.43f, 0f, 0f), yaw); RollCage(o, p + q * new Vector3(0.43f, 0f, 0f), yaw); return a; }
        static GameObject RollCage(GameObject o, Vector3 p, float yaw) => Mdl(o, "roll_cage", p, yaw, true);
        // パレット積み：本編のパレットに本編の段ボール（0.8 倍、2×2 を 4 段、最上段は 2 個）＝高さ約 1.9 m の大物
        static GameObject PalletStack(GameObject o, Vector3 p, float yaw, bool full = false)
        {
            var c = Group(o, "pallet stack", p, yaw);
            if (Ex(P(c, "Pallet", 0f, 0f, 0f)) == null) { Lib.Later(c); return Mdl(o, "pallet_stack", p, yaw, true); }
            int h = StableHash(o.name) ^ (int)(p.x * 31f) ^ (int)(p.z * 17f);
            // play1 10：開いた段ボール（Cardboard_Box_A）が積まれていた → 閉じた段ボール（Cardboard_Box）を、測った大きさで 2×2 に積む
            string bx = Patterns ? "Cardboard_Box" : "Cardboard_Box_A"; float sc = 0.8f, step = 0.43f, bw = 0f, bd = 0f;
            if (Patterns)
            {
                var pr = P(c, bx, 0f, 0f, 0f, 0.14f, 1f);
                if (pr != null) { var bb = LocalBounds(pr, c.transform); Object.DestroyImmediate(pr); if (bb.size.x > 0.05f && bb.size.z > 0.05f) { sc = Mathf.Min(1.3f, 1.06f / (2f * bb.size.x)); step = bb.size.y * sc + 0.004f; bw = bb.size.x * sc + 0.006f; bd = bb.size.z * sc + 0.006f; } }
                else { bx = "Cardboard_Box_A"; }
            }
            int lv = Mathf.Clamp(Mathf.FloorToInt(1.75f / step), 2, 6);
            if (full) lv = Mathf.Clamp(Mathf.CeilToInt(1.70f / step), 2, 8);   // 目の高さまで隠す山（欠けなし）
            // 横長の箱（0.51×0.31 m）：1 段 2×3 を段ごとに 90 度回して積む（れんが積み）。前は 2×2 で列の間が空き、細い塔が並んで見えた（r31）
            if (bw > 0f && bd > 0f && bw / bd > 1.35f && bw / bd < 1.9f)
            {
                for (int l = 0; l < lv; l++) for (int i = 0; i < 6; i++)
                {
                    if (l == lv - 1 && (full ? i == (h & 3) || i == 5 : i >= 3)) continue;   // 最上段は半分。隠す山も 2 箱欠け（完璧な立方体に見えた r36 3/3）
                    float u = (i / 3 == 0 ? -0.5f : 0.5f) * bw, w = (i % 3 - 1) * bd; bool turn = ((l + h) & 1) == 1;
                    Ex(P(c, bx, turn ? w : u, turn ? u : w, (turn ? 90f : 0f) + ((h >> ((l * 3 + i) % 12)) & 3) * 1.1f - 1.6f, 0.14f + l * step, sc)); if (Patterns && c.transform.childCount > 0) { float tv = 0.56f + ((h >> ((l * 5 + i * 2) % 13)) & 3) * 0.07f; Lib.Tint(c.transform.GetChild(c.transform.childCount - 1).gameObject, new Color(tv, tv * 0.97f, tv * 0.92f)); }
                }
            }
            else for (int l = 0; l < lv; l++) for (int i = 0; i < 4; i++)
            {
                if (!full && l == lv - 1 && ((i + h) & 3) >= 2) continue;
                float x = (i % 2 == 0 ? -0.25f : 0.25f), z = (i < 2 ? -0.27f : 0.27f);
                Ex(P(c, bx, x + ((h >> (i + l)) & 1) * 0.01f, z, ((h >> (l * 2 + i)) & 1) * 3f - 1.5f, 0.14f + l * step, sc));   // 物理で落とさない（散らばって通路を塞いでいた：audit_v2）
            }
            float sh = 0.14f + (full && !Patterns ? lv : lv - 1) * step;   // 欠けのある最上段は箱ごとの当たり判定に任せる（見えない壁をなくす）
            B(c, "stack collider", new Vector3(0f, sh / 2f, 0f), new Vector3(1.02f, sh, 1.08f), DarkSteel).GetComponent<Renderer>().enabled = false;
            return Fixed(c);
        }

        // 通路（コンコース）の中央の軸：キオスク・ベンチと植え込みの島・広告板を 5〜8 m ごとに（FIX_REQUEST 6）。
        //   これがそのまま遮蔽物になる。両端のつなぎ目から 4 m は空ける
        static void ConcourseAxis(GameObject g, float L, float bz, int v)
        {
            var xs = new List<float>();
            if (v == 4) { xs.Add(-8.5f); xs.Add(8.5f); }   // 広場：中央はステージ
            else { int n = Mathf.Max(2, Mathf.RoundToInt((L - 8f) / 6.5f) + 1); float step = (L - 8f) / (n - 1); for (int k = 0; k < n; k++) xs.Add(-L / 2f + 4f + k * step); }
            for (int k = 0; k < xs.Count; k++)
            {
                float x = xs[k]; int kind = (k + v) % 3;
                if (v == 2 && x > 0.5f) kind = 2;   // 角：仮囲いの横は細い広告板だけ
                if (kind == 0) Kiosk(g, new Vector3(x, 0f, 0f), (k % 2) * 180f);
                else if (kind == 1) Island(g, new Vector3(x, 0f, 0f), 0f, k + v);
                else AdBoard(g, new Vector3(x, 0f, v == 4 ? 1.3f : (k % 2 == 0 ? -0.95f : 0.95f)), 90f, k + v);   // 通路の真ん中に正面を向いて立っていた（r34・r35 3/3）→ 片側へ寄せる
            }
            if (v == 4) foreach (var sx in new[] { -1f, 1f }) AdBoard(g, new Vector3(sx * 4.6f, 0f, -sx * 3.6f), 0f, (int)(sx + 3));
        }

        // 石膏ボードの束（パレットに 8 枚、高さ 1.2 m・幅 2.4 m の大物）
        static GameObject BoardStack(GameObject o, Vector3 p, float yaw)
        {
            if (Patterns) return PalletStack(o, p, yaw);   // 石膏ボードの束は採点 4：本編のパレット積みに
            var c = Group(o, "board stack", p, yaw);
            B(c, "stack pallet", new Vector3(0f, 0.07f, 0f), new Vector3(2.4f, 0.14f, 1.2f), Ply, "plywood");
            for (int q = 0; q < 8; q++) { var bd = B(c, "stack board", new Vector3(((q * 37) % 5 - 2) * 0.015f, 0.17f + q * 0.13f, ((q * 13) % 3 - 1) * 0.02f), new Vector3(2.4f, 0.12f, 1.2f), Lib.M("plastered_wall_02", new Color(0.78f, 0.77f, 0.74f), 0.3f, 0.6f), "plastered_wall_02", false); bd.transform.localRotation = Quaternion.Euler(0f, ((q * 7) % 5 - 2) * 0.8f, 0f); }
            foreach (var sx in new[] { -0.6f, 0.6f }) B(c, "stack strap", new Vector3(sx, 0.7f, 0f), new Vector3(0.04f, 1.14f, 1.22f), DarkSteel, col: false);
            B(c, "stack collider", new Vector3(0f, 0.65f, 0f), new Vector3(2.4f, 1.3f, 1.2f), DarkSteel).GetComponent<Renderer>().enabled = false;
            return Fixed(c);
        }

        // 家具売り場の展示セット：仕切りの壁（2.4 m、売り場の色）、敷物、ソファと机、飾り棚
        static GameObject DisplaySet(GameObject o, Vector3 p, float yaw, int v)
        {
            var k = Group(o, "display set", p, yaw);
            var wallM = Lib.Plain("display wall " + (v % 3), v % 3 == 0 ? new Color(0.22f, 0.3f, 0.42f) : v % 3 == 1 ? new Color(0.45f, 0.38f, 0.3f) : new Color(0.3f, 0.36f, 0.3f), 0.3f);
            B(k, "display wall", new Vector3(0f, 1.2f, -1.4f), new Vector3(3.2f, 2.4f, 0.1f), wallM);
            B(k, "display rug", new Vector3(0f, 0.006f, 0f), new Vector3(2.8f, 0.012f, 2.0f), Lib.Plain("rug " + (v % 2), v % 2 == 0 ? new Color(0.35f, 0.3f, 0.26f) : new Color(0.25f, 0.27f, 0.3f), 0.05f), col: false);
            P(k, "Sofa", 0f, -0.75f, 0f);
            P(k, "CoffeeTable", 0f, 0.35f, 0f);
            B(k, "display price", new Vector3(1.1f, 1.6f, -1.34f), new Vector3(0.42f, 0.3f, 0.01f), Lib.M("gen_notice_closed", new Color(0.8f, 0.8f, 0.78f)), col: false, fit: true, yaw: 180f);
            return Fixed(k);
        }
    }
}
