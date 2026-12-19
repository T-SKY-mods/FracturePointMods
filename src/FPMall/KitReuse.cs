using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 本編のまだ使っていなかった物で、部屋の役目を見せる（r34 の採点：機械室に配管がない、警備室に画面が少ない、通路の奥が空の闇）
    public static partial class Kit
    {
        // 壁に付ける物：薄い向きを壁に合わせ、背中を壁の面に寄せる。ほかの物と重なるなら置かない（記録に出す）
        static GameObject OnWall(GameObject g, string n, Side side, float off, float y, bool flip = false, float scale = 1f)
        {
            var i = I(g); var p = P(g, n, 0f, 0f, 0f, y, scale); if (p == null) { Main.Log($"reuse: {n} missing"); return null; }
            var t = p.transform; var b = LocalBounds(t, g.transform); bool ns = side == Side.N || side == Side.S, thinZ = b.size.z <= b.size.x;
            float yaw = (ns == thinZ ? 0f : 90f) + (side == Side.N || side == Side.E ? 180f : 0f) + (flip ? 180f : 0f);
            t.localRotation = Quaternion.Euler(0f, yaw, 0f) * t.localRotation; b = LocalBounds(t, g.transform);
            float sg = side == Side.N || side == Side.E ? 1f : -1f, w = Mathf.Abs(Edge(i, side)) - WallT / 2f - 0.005f;
            var c = ns ? new Vector3(off, 0f, sg * (w - b.extents.z)) : new Vector3(sg * (w - b.extents.x), 0f, off);
            t.localPosition += new Vector3(c.x - b.center.x, y - b.min.y, c.z - b.center.z); b = LocalBounds(t, g.transform);
            foreach (var s in Placed(g)) if (s != t) { var sb = LocalBounds(s, g.transform); if (sb.min.y < b.max.y && sb.max.y > b.min.y && HitXZ(sb, b, 0.02f)) { Main.Log($"reuse: {n} on {side} {off:0.0} in {g.name} hits {s.name}, not placed"); Object.DestroyImmediate(p); return null; } }
            return Wl(p);
        }
        // 天井のダクト：本編の角ダクト（3.45 m）を壁から壁までつなぎ、壁の口金と吊り金具を付ける（端が切れて見えた：r34 3/3）
        static void DuctRun(GameObject g, bool alongX, float at, float y, float len, float top)
        {
            if (!Patterns) { Lib.Tube(g, "duct", alongX ? new Vector3(0f, y + 0.3f, at) : new Vector3(at, y + 0.3f, 0f), len, 0.6f, alongX ? 0 : 2, Galv); return; }
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 3.45f)); float step = len / n; var run = Child(g, "duct run"); var steel = Lib.Plain("duct band", new Color(0.2f, 0.2f, 0.2f), 0.35f, 0.4f);
            for (int k = 0; k < n; k++)
            {
                var d = P(run, "Airduct_2x", 0f, 0f, alongX ? 0f : 90f, y); if (d == null) { Lib.Tube(run, "duct", alongX ? new Vector3(0f, y + 0.3f, at) : new Vector3(at, y + 0.3f, 0f), len, 0.6f, alongX ? 0 : 2, Galv); return; }
                int ti = d.name.IndexOf(" ~", System.StringComparison.Ordinal); if (ti >= 0) d.name = d.name.Substring(0, ti); Settle.Tag(d, "c");
                var b = LocalBounds(d.transform, g.transform); float L = alongX ? b.size.x : b.size.z; float f = (step + 0.01f) / L;
                var hold = new GameObject("duct piece"); hold.transform.SetParent(run.transform, false); hold.transform.localPosition = b.center; d.transform.SetParent(hold.transform, true);
                hold.transform.localScale = alongX ? new Vector3(f, 1f, 1f) : new Vector3(1f, 1f, f);
                float a = -len / 2f + (k + 0.5f) * step; hold.transform.localPosition = alongX ? new Vector3(a, y + b.extents.y, at) : new Vector3(at, y + b.extents.y, a);
                float h = b.size.y, wd = alongX ? b.size.z : b.size.x;
                // 吊り：つなぎ目ごとに下の受けと両側の棒
                float e = -len / 2f + k * step; if (k == 0) continue;
                B(run, "duct strap", alongX ? new Vector3(e, y - 0.015f, at) : new Vector3(at, y - 0.015f, e), alongX ? new Vector3(0.05f, 0.03f, wd + 0.12f) : new Vector3(wd + 0.12f, 0.03f, 0.05f), steel, col: false);
                foreach (var s in new[] { -1f, 1f }) B(run, "duct rod", alongX ? new Vector3(e, (y + top) / 2f, at + s * (wd / 2f + 0.04f)) : new Vector3(at + s * (wd / 2f + 0.04f), (y + top) / 2f, e), new Vector3(0.015f, top - y, 0.015f), steel, col: false);
            }
            foreach (var s in new[] { -1f, 1f }) B(run, "duct collar", alongX ? new Vector3(s * (len / 2f - 0.02f), y + 0.39f, at) : new Vector3(at, y + 0.39f, s * (len / 2f - 0.02f)), alongX ? new Vector3(0.05f, 0.98f, 0.98f) : new Vector3(0.98f, 0.98f, 0.05f), steel, col: false);
        }
        // 従業員の扉（+x を向く）：のぞき窓、取っ手と受け座、蝶番。さびた鉄板 1 枚では扉に見えなかった（r35 3/3）
        static void ServiceDoor(GameObject g, Vector3 p)
        {
            void Q(float y, float z, float h, float w, float t, Material m) => B(g, "door part", p + new Vector3(t / 2f, y, z), new Vector3(t, h, w), m, col: false);
            Q(1.55f, 0.2f, 0.52f, 0.24f, 0.006f, DarkSteel); Q(1.55f, 0.2f, 0.46f, 0.18f, 0.009f, Lib.Plain("door pane", new Color(0.05f, 0.06f, 0.065f), 0.85f));
            Q(1.02f, 0.38f, 0.22f, 0.06f, 0.008f, Steel); Q(1.04f, 0.34f, 0.022f, 0.13f, 0.05f, Steel);
            foreach (var y in new[] { 0.3f, 1.05f, 1.8f }) Q(y, -0.49f, 0.11f, 0.025f, 0.016f, Steel);
            foreach (var y in new[] { 0.62f, 2.06f }) Q(y, 0f, 0.006f, 0.96f, 0.004f, DarkSteel);
        }
        // 工事の部屋でふさいだ口：合板 1 枚の茶色い面 → 板の継ぎ目、桟木、ねじの列
        static void BoardedUp(GameObject plug, float t)
        {
            var wood = Lib.M("oak_wood_planks", new Color(0.62f, 0.55f, 0.46f)); float f = -t / 2f;
            foreach (var x in new[] { -DoorW / 6f, DoorW / 6f }) B(plug, "board joint", new Vector3(x, DoorH / 2f, f - 0.002f), new Vector3(0.008f, DoorH, 0.004f), Lib.Plain("joint", new Color(0.05f, 0.04f, 0.03f), 0.1f), col: false);
            foreach (var y in new[] { 0.3f, DoorH * 0.5f, DoorH - 0.3f }) B(plug, "board batten", new Vector3(0f, y, f - 0.02f), new Vector3(DoorW - 0.04f, 0.095f, 0.04f), wood, "oak_wood_planks", false);
            foreach (var y in new[] { 0.3f, DoorH * 0.5f, DoorH - 0.3f }) for (int k = 0; k < 7; k++) B(plug, "board screw", new Vector3(-DoorW / 2f + 0.15f + k * (DoorW - 0.3f) / 6f, y, f - 0.041f), new Vector3(0.014f, 0.014f, 0.004f), DarkSteel, col: false);
        }
        static void ServiceWalls(GameObject g, Info i, float H)
        {
            OnWall(g, "Pipeset_02", Side.S, 2.2f, 0.25f); OnWall(g, "Pipe_Set_A", Side.E, 4.9f, 0.6f); OnWall(g, "Pipe_Set_C", Side.N, 3.4f, 0.9f); OnWall(g, "Pipe_Set_B", Side.N, 4.6f, 0.05f);
            OnWall(g, "Electric_Panel", Side.E, -3.2f, 1.2f); OnWall(g, "ElectricBox", Side.E, -4.4f, 0.5f); OnWall(g, "StandpipeCover_LG", Side.N, 1.6f, 0.7f);
            DuctRun(g, false, 2.6f, H - 0.95f, i.SZ - 0.2f, H);
            foreach (var y in new[] { 3.0f, 3.12f, 3.24f }) Lib.Tube(g, "conduit", new Vector3(-i.SX / 2f + 0.16f, y, 0f), i.SZ - 0.2f, 0.05f, 2, Galv);
        }
        static void MachineWalls(GameObject g, Info i, float H, float SZ)
        {
            OnWall(g, "Pipe_Set_A", Side.W, -3.6f, 0.5f); OnWall(g, "Pipe_Set_B", Side.W, 3.4f, 0.05f); OnWall(g, "Pipeset_03", Side.W, 4.4f, 0.1f); OnWall(g, "Pipeset_02", Side.E, -0.2f, 0.3f); OnWall(g, "Pipe_Set_C", Side.E, -4.9f, 0.7f);
            DuctRun(g, false, -1.6f, H - 0.95f, SZ - 0.2f, H);
            foreach (var x in new[] { 2.7f, 2.95f, 3.2f }) Lib.Tube(g, "pipe", new Vector3(x, H - 0.3f, 0f), SZ - 0.2f, x < 2.8f ? 0.14f : 0.09f, 2, x < 2.8f ? Lib.M("rusty_painted_metal", null) : Galv);
            for (int k = 0; k < 4; k++) { float z = -SZ / 2f + 1.5f + k * 3f; B(g, "pipe rack", new Vector3(2.95f, H - 0.39f, z), new Vector3(0.8f, 0.04f, 0.05f), DarkSteel, col: false); foreach (var s in new[] { -1f, 1f }) B(g, "pipe rack rod", new Vector3(2.95f + s * 0.38f, H - 0.2f, z), new Vector3(0.02f, 0.4f, 0.02f), DarkSteel, col: false); }
        }
        // 警備室の真ん中：操作卓と背中合わせの机、積んだ監視画面、サーバーの棚、警備の立ち台
        static void SecurityDesk(GameObject g, float SX, float SZ)
        {
            var c = Group(g, "security desk", new Vector3(0.3f, 0f, 1.2f), 0f);
            Ex(P(c, "SteelTankerDesk_C", 0f, 0.45f, 0f)); Ex(P(c, "Table_ControlPanel_01", 0f, -0.45f, 0f));
            foreach (var x in new[] { -0.45f, 0.05f, 0.55f }) Ex(P(c, "CCTVMonitor_01", x, 0.42f, 180f, 0.77f)); Ex(P(c, "CCTVMonitor_01", 0.05f, 0.42f, 180f, 1.18f));
            Ex(P(c, "Armchair", 0.1f, 1.45f, 350f)); Ex(c);
            foreach (var z in new[] { -3.6f, -2.95f }) Ex(P(g, "SM_Server_Case_001", SX / 2f - 0.5f, z, 270f));   // play2 10：探す書類棚（z -2）とめり込んでいた → 奥へ
            Ex(P(g, "Podium", -1.4f, 4.6f, 180f)); Ex(P(g, "PrinterPro", 1.9f, 5.4f, 180f));
        }
        // 飲み物の自販機：2 台ひと組（背中を壁に）／背中合わせの 4 台（通路の中ほど）
        static bool _vwLogged;
        static GameObject Vend(GameObject g, Vector3 p, float yaw, bool island)
        {
            var c = Group(g, island ? "vending island" : "vending pair", p, yaw);
            // play2 4・10：2 台を 1 m 間隔に置くと、自販機の幅（測る）より狭く前面が重なってちらついた → 測った幅 + 2 cm 間隔
            float vw = 1.0f, vd = 0.9f; { var pr2 = P(c, "VendingMachine2", 0f, 0f, 0f); float w2 = pr2 != null ? LocalBounds(pr2.transform, c.transform).size.x + 0.02f : 0f; if (pr2 != null) Object.DestroyImmediate(pr2); var pr = P(c, "VendingMachine1", 0f, 0f, 0f); if (pr != null) { var vb = LocalBounds(pr.transform, c.transform); vd = Mathf.Clamp(vb.size.z + 0.02f, 0.9f, 2.0f); vw = Mathf.Max(Mathf.Clamp(vb.size.x + 0.02f, 1.0f, 2.0f), Mathf.Min(w2, 2.0f)); if (!_vwLogged) { _vwLogged = true; Main.Log($"[play2] vending width {vw:0.00}"); } Object.DestroyImmediate(pr); } }
            for (int s = 0; s < (island ? 2 : 1); s++) for (int k = 0; k < 2; k++) Ex(P(c, (k + s) % 2 == 0 ? "VendingMachine1" : "VendingMachine2", (k - 0.5f) * vw, island ? (s == 0 ? -vd / 2f : vd / 2f) : 0f, s * 180f));   // 背中合わせも測った奥行きで（重なってちらついた）
            if (!island)
            {   // 光る前面なのに床へ光が落ちていなかった／裏の広告を隠していた（r36 3/3）
                foreach (var t in g.GetComponentsInChildren<Transform>(true).Where(t => t != null && (t.name == "ad lightbox" || t.name == "ad print" && t.parent == g.transform)).ToList()) { var d = t.localPosition - p; d.y = 0f; if (d.magnitude < 1.5f) Object.DestroyImmediate(t.gameObject); }
                var q = Quaternion.Euler(0f, yaw, 0f); Lib.Lamp(c, new Vector3(0f, 1.1f, VendFront(c) * 0.7f), new Color(1f, 0.62f, 0.4f), 2.6f, 0.22f);
            }
            return Fixed(c);
        }
        // 自販機の正面の向き（部屋の中央側）
        static float VendFront(GameObject c) { var to = c.transform.parent.position - c.transform.position; return Vector3.Dot(c.transform.forward, to) >= 0f ? 1f : -1f; }
        static void BankLounge(GameObject o, Vector3 p, float yaw)
        {
            var c = Group(o, "waiting lounge", p, yaw);
            Ex(P(c, "SM_Sofa_NN_01a", 0f, 0f, 0f)); Ex(P(c, "SM_Sofa_NN_01b", -0.2f, 1.35f, 0f)); Ex(P(c, "Plant01", 1.65f, 0f, 30f)); Ex(P(c, "Folder_Open", -0.2f, 1.35f, 20f, 0.415f)); Fixed(c);
        }
        static GameObject LockerIsland(GameObject g, Vector3 p, float yaw)
        {
            var c = Group(g, "locker island", p, yaw);
            foreach (var x in new[] { -0.5f, 0.5f }) { Ex(P(c, "LockerRooms", x, 0.18f, 0f)); Ex(P(c, "LockerRooms", x, -0.18f, 180f)); }
            return Fixed(c);
        }
        // 大通路の脇の通り道：奥が空の闇に見えた → 壁の広告、行き先の案内、弱い灯り
        static void Passage(GameObject g, float o, float s, float bz, float bd, int v)
        {
            var frame = Lib.Plain("poster frame", new Color(0.16f, 0.16f, 0.17f), 0.4f, 0.3f); int h = Mathf.Abs((int)(o * 7f + s * 3f)) + v;
            foreach (var e in new[] { -1f, 1f })
            {
                float x = o + e * 1.79f, z = s * (bz + bd * 0.5f);
                B(g, "d:print", new Vector3(x, 1.55f, z), new Vector3(0.02f, 1.62f, 1.12f), frame, col: false);
                B(g, "d:print", new Vector3(x - e * 0.014f, 1.55f, z), new Vector3(0.006f, 1.52f, 1.02f), Lib.M("gen_poster_" + ((h + (e > 0 ? 3 : 0)) % 8), new Color(0.7f, 0.7f, 0.7f)), col: false, fit: true, yaw: e > 0 ? 0f : 180f);
            }
            Downlight(g, new Vector3(o, DoorH + 0.41f, s * (bz + bd * 0.5f)), (h & 1) == 0, 5f, 0.6f);
        }
    }
}
