using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 物をまとまり（セット）で置く（PLACEMENT_REQUEST 2-3）。
    //   ・セットは "set:<種類>" の子にまとめ、部屋の種類ごとに使える種類を決める（Allow）
    //   ・置く場所は、すでにある什器・壁の物の外形（メッシュの範囲）と、通り道（Keep・扉から部屋の中心への 1.3 m の帯）を避ける
    //   ・倒れた物・落ちた物は PDown/Drop（印 ~d）。Settle が物理で落として位置を決める
    //   ・瓦礫は ceiling_collapse と wall_breach の中だけ（出どころ＝天井の穴・壁の欠けと一緒に置く）
    public static partial class Kit
    {
        public enum RK { Start, Mall, Atrium, FoodHall, Apparel, Electronics, Grocery, Pharmacy, Bank, Outdoor, FoodCourt, BackHall, Dock, Storage, Machine, Security, Toilet, Stairs, Locker, Works, SiteOffice, Border }
        public static RK KindOf(string name)
        {
            if (name.StartsWith("Start_")) return RK.Start;
            if (name.StartsWith("Atrium_")) return RK.Atrium;
            if (name == "Mall_FoodHall") return RK.FoodHall;
            if (name.StartsWith("Mall_")) return RK.Mall;
            if (name.StartsWith("Shop_"))
            {
                var t = name.Split('_')[1];
                return t switch { "Apparel" => RK.Apparel, "Electronics" => RK.Electronics, "Grocery" => RK.Grocery, "Pharmacy" => RK.Pharmacy, "Bank" => RK.Bank, "Outdoor" => RK.Outdoor, _ => RK.FoodCourt };
            }
            if (name == "Works_SiteOffice") return RK.SiteOffice;
            if (name.StartsWith("Works_")) return RK.Works;
            if (name.StartsWith("Border_")) return RK.Border;
            return name switch { "Back_Dock" => RK.Dock, "Back_Storage" => RK.Storage, "Back_Machine" => RK.Machine, "Back_Security" => RK.Security, "Back_Toilet" => RK.Toilet, "Back_Stairs" => RK.Stairs, "Back_Locker" => RK.Locker, _ => RK.BackHall };
        }
        static readonly RK[] Shops = { RK.Apparel, RK.Electronics, RK.Grocery, RK.Pharmacy, RK.Bank, RK.Outdoor, RK.FoodCourt };
        static readonly RK[] Backs = { RK.BackHall, RK.Dock, RK.Storage, RK.Machine, RK.Security, RK.Toilet, RK.Stairs, RK.Locker };
        static RK[] Ks(params object[] a) { var l = new List<RK>(); foreach (var o in a) { if (o is RK k) l.Add(k); else if (o is RK[] ks) l.AddRange(ks); } return l.ToArray(); }

        // ---------- 置ける所（0.1 m の升目。1 = 物がある、2 = 通り道＝背の高い物は置かない） ----------
        static bool FreeAt(Occ o, float x, float z, float r) => o.At(x, z) == 0 && o.At(x + r, z) == 0 && o.At(x - r, z) == 0 && o.At(x, z + r) == 0 && o.At(x, z - r) == 0 && o.At(x + r, z + r) == 0 && o.At(x - r, z - r) == 0 && o.At(x + r, z - r) == 0 && o.At(x - r, z + r) == 0;
        static bool Spot(Occ occ, List<Vector2> cs, float r, out Vector2 at) { foreach (var c in cs) if (FreeAt(occ, c.x, c.y, r)) { occ.Mark(c.x - r, c.y - r, c.x + r, c.y + r, 1); at = c; return true; } at = Vector2.zero; return false; }
        public class Occ
        {
            public const float C = 0.1f; public readonly int NX, NZ; public readonly float SX, SZ; public readonly byte[] G;
            public Occ(float sx, float sz) { SX = sx; SZ = sz; NX = Mathf.CeilToInt(sx / C); NZ = Mathf.CeilToInt(sz / C); G = new byte[NX * NZ]; }
            public int Ix(float x) => Mathf.FloorToInt((x + SX / 2f) / C); public int Iz(float z) => Mathf.FloorToInt((z + SZ / 2f) / C);
            public byte At(float x, float z) { int a = Ix(x), b = Iz(z); return a < 0 || b < 0 || a >= NX || b >= NZ ? (byte)1 : G[b * NX + a]; }
            public void Mark(float x0, float z0, float x1, float z1, byte v)
            {
                int a0 = Mathf.Max(0, Ix(Mathf.Min(x0, x1))), a1 = Mathf.Min(NX - 1, Ix(Mathf.Max(x0, x1))), b0 = Mathf.Max(0, Iz(Mathf.Min(z0, z1))), b1 = Mathf.Min(NZ - 1, Iz(Mathf.Max(z0, z1)));
                for (int b = b0; b <= b1; b++) for (int a = a0; a <= a1; a++) { ref byte c = ref G[b * NX + a]; if (v == 1) c = 1; else if (c == 0) c = v; }
            }
        }
        // メッシュの外形を space の座標で（親が非表示でも使える＝Renderer.bounds は使わない）
        public static Bounds LocalBounds(GameObject root, Transform space)
        {
            bool any = false; var bb = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null) continue;
                var b = mf.sharedMesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    var w = space.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z)));
                    if (!any) { bb = new Bounds(w, Vector3.zero); any = true; } else bb.Encapsulate(w);
                }
            }
            return any ? bb : new Bounds(space.InverseTransformPoint(root.transform.position), Vector3.zero);
        }
        static Occ BuildOcc(GameObject g, Info i)
        {
            var o = new Occ(i.SX, i.SZ); var w2l = g.transform.worldToLocalMatrix;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null) continue;
                // まずおおよその外形。升目の境目や条件の境目に近い物だけ、元の式できっちり計算する（結果は元と同じ）
                var mt = mf.transform; var b = mf.sharedMesh.bounds; var q8 = new Rough(Box8.Mul(w2l, mt.localToWorldMatrix), b); float x0 = q8.X0, x1 = q8.X1, y0 = q8.Y0, y1 = q8.Y1, z0 = q8.Z0, z1 = q8.Z1;
                bool Near(float v, float s) { float f = (v + s / 2f) / Occ.C; f -= (float)Math.Floor(f); return f < 0.01f || f > 0.99f; }
                if (Math.Abs(y1 - y0 - 0.04f) >= 0.0005f && y1 - y0 < 0.04f || Math.Abs(y0 - 1.6f) >= 0.0005f && y0 > 1.6f) continue;
                float ar = (x1 - x0) * (z1 - z0), lim = i.SX * i.SZ * 0.4f;
                if (Math.Abs(y1 - y0 - 0.04f) < 0.0005f || Math.Abs(y0 - 1.6f) < 0.0005f || Math.Abs(ar - lim) < 0.05f || Near(x0 - 0.05f, i.SX) || Near(x1 + 0.05f, i.SX) || Near(z0 - 0.05f, i.SZ) || Near(z1 + 0.05f, i.SZ))
                {
                    x0 = y0 = z0 = 1e9f; x1 = y1 = z1 = -1e9f; var gt = g.transform; Vector3 lo = b.min, hi = b.max, p = default;
                    for (int k = 0; k < 8; k++)
                    {
                        p.x = (k & 1) == 0 ? lo.x : hi.x; p.y = (k & 2) == 0 ? lo.y : hi.y; p.z = (k & 4) == 0 ? lo.z : hi.z; var w = gt.InverseTransformPoint(mt.TransformPoint(p));
                        x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); y0 = Mathf.Min(y0, w.y); y1 = Mathf.Max(y1, w.y); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
                    }
                }
                if (y1 - y0 < 0.04f) continue;                                  // 床の貼り物・薄い板
                if (y0 > 1.6f) continue;                                         // 天井・壁の高い所の物
                if ((x1 - x0) * (z1 - z0) > i.SX * i.SZ * 0.4f) continue;        // 床・天井そのもの
                o.Mark(x0 - 0.05f, z0 - 0.05f, x1 + 0.05f, z1 + 0.05f, 1);
            }
            foreach (var k in i.Keep) o.Mark(k.xMin, k.yMin, k.xMax, k.yMax, 2);
            // 探せる物の前 0.9 m は空けておく（r43：あとの什器が前をふさいだ）
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
            {
                if (!(t.name.StartsWith("prop loot") || t.name.StartsWith("model ") && (IsSeek(t.name) || t.name.Contains("file cabinets")))) continue;
                var b = LocalBounds(t.gameObject, g.transform); if (b.size.sqrMagnitude < 1e-4f) continue;
                bool ax = Mathf.Abs(b.center.x) / Mathf.Max(0.1f, i.SX / 2f) > Mathf.Abs(b.center.z) / Mathf.Max(0.1f, i.SZ / 2f);
                if (ax) { float f = b.center.x > 0 ? b.min.x : b.max.x, e = f - Mathf.Sign(b.center.x) * 0.9f; o.Mark(Mathf.Min(f, e), b.min.z, Mathf.Max(f, e), b.max.z, 2); }
                else { float f = b.center.z > 0 ? b.min.z : b.max.z, e = f - Mathf.Sign(b.center.z) * 0.9f; o.Mark(b.min.x, Mathf.Min(f, e), b.max.x, Mathf.Max(f, e), 2); }
            }
            // 扉から部屋の中心への通り道（メイン通路 1.2 m 以上：幅 1.3 m の帯）
            foreach (var (s, off) in i.Cons)
            {
                // 扉からまっすぐ奥へ 4 m（幅 1.8 m）：通り抜けの口（角の部屋・店の通路）を塞がない
                { var (dp0, dn0) = WallPoint(i, s, off, 0f); for (float t = 0f; t <= (i.Z == Zone.Mall ? 6.5f : 4f); t += 0.1f) { var p = dp0 + dn0 * t; o.Mark(p.x - 0.9f, p.z - 0.9f, p.x + 0.9f, p.z + 0.9f, 2); } }
                var (dp, _) = WallPoint(i, s, off, 0f);
                var d = new Vector3(-dp.x, 0f, -dp.z); float L = d.magnitude; if (L < 0.1f) continue; d /= L;
                for (float t = 0f; t <= L; t += 0.1f) { var p = dp + d * t; o.Mark(p.x - 0.65f, p.z - 0.65f, p.x + 0.65f, p.z + 0.65f, 2); }
            }
            return o;
        }

        // ---------- 繰り返しの上限（PLACEMENT_REQUEST 3：同じ小物は 1 部屋 3 個まで、マップ全体にも上限） ----------
        public static readonly Dictionary<string, int> GlobalCap = new() { { "BottleEmpty", 8 }, { "PaperCup", 14 }, { "CrumpledPaper", 30 }, { "Folder_Open", 18 }, { "Newspaper", 24 } };
        public static readonly Dictionary<string, int> GlobalUse = new();
        static readonly Dictionary<string, int> _roomUse = new();
        public const int RoomCap = 3;
        public static readonly string[] SmallItems = { "BottleEmpty", "PaperCup", "CrumpledPaper", "Folder_Open", "Newspaper", "Paper_On_Floor", "Papers", "PaperStack_A", "SM_Bucket_01", "WetFloorSign_Open", "Cone", "GarbageBag_A" };
        static bool Take(string item)
        {
            if (!SmallItems.Contains(item)) return true;
            _roomUse.TryGetValue(item, out var n); if (n >= RoomCap) return false;
            GlobalUse.TryGetValue(item, out var gn); if (GlobalCap.TryGetValue(item, out var cap) && gn >= cap) return false;
            _roomUse[item] = n + 1; GlobalUse[item] = gn + 1; return true;
        }
        static void BeginRoom() => _roomUse.Clear();

        // ---------- 落とす物 ----------
        // g を倒して（自分の向きのまま roll/pitch）、底を lift の高さへ上げ、印を ~d に（Settle が床・家具の上へ落とす）
        static GameObject Drop(GameObject g, float roll, float pitch = 0f, float lift = 0.15f)
        {
            if (g == null) return null;
            int k = g.name.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) g.name = g.name.Substring(0, k); Settle.Tag(g, "d");
            var e = g.transform.localRotation; var y = Quaternion.Euler(0f, e.eulerAngles.y, 0f);
            g.transform.localRotation = y * Quaternion.Euler(pitch, 0f, roll) * Quaternion.Inverse(y) * e;
            var b = LocalBounds(g, g.transform.parent);
            g.transform.localPosition += new Vector3(0f, lift - b.min.y, 0f);
            return g;
        }
        // 小物（上限つき）を床に／落として置く
        static GameObject Small(GameObject s, string n, float x, float z, float yaw, bool drop, System.Random r, float lift = 0.12f)
        {
            if (!Take(n)) return null;
            var g = P(s, n, x, z, yaw);
            return drop ? Drop(g, U(r, -25f, 25f), U(r, -15f, 15f), lift) : g;
        }
        static GameObject DBox(GameObject s, string n, Vector3 c, Vector3 size, Material m, System.Random r, float lift = 0.15f, bool tumble = true)
        {
            var g = B(s, n, new Vector3(c.x, 0f, c.z), size, m, col: false, yaw: U(r, 0f, 360f));
            return Drop(g, tumble ? U(r, -40f, 40f) : 0f, tumble ? U(r, -30f, 30f) : 0f, lift + c.y + s.transform.childCount * 0.04f);   // 少しずつ高く（重なって生まれない）
        }
        // 立てかけた板：下の辺は床、上の辺は壁（z = 0）に接する。傾き a 度
        static GameObject Lean(GameObject s, string n, float x, float w, float h, float t, float a, Material m, string slug)
        {
            float ar = a * Mathf.Deg2Rad;
            var g = B(s, n, new Vector3(x, h / 2f * Mathf.Cos(ar) + t / 2f * Mathf.Sin(ar), h / 2f * Mathf.Sin(ar) + t / 2f * Mathf.Cos(ar)), new Vector3(w, h, t), m, slug, col: true);
            g.transform.localRotation = Quaternion.Euler(-a, 0f, 0f);
            return Settle.Tag(g, "f");
        }

        // ---------- セットの一覧 ----------
        enum Anchor { Wall, Corner, Free, Trail }
        class SetDef
        {
            public string Name; public Anchor At; public float W, D; public bool Flat; public RK[] Allow; public float Weight = 1f; public Func<Ctx, bool> When;
            public Action<GameObject, Ctx> Build;
        }
        class Ctx { public Info I; public RK K; public System.Random R; public float Ceil; public DecayOpt O; public Vector3 Dir; public GameObject Room; }

        static readonly List<SetDef> Catalog = new()
        {
            // 1 倒れた棚と、倒れた側に散らばった商品
            new SetDef { Name = "fallen_shelf", At = Anchor.Wall, W = 2.4f, D = 2.8f, Allow = Ks(RK.Grocery, RK.Pharmacy, RK.Electronics, RK.Outdoor, RK.Storage, RK.Dock, RK.Locker), Weight = 1.4f, Build = (s, c) =>
            {
                var r = c.R; string shelf = r.Next(2) == 0 ? "Metal_Shelf" : "Shelf_09";
                var sh = P(s, shelf, 0f, 0.5f, 0f); Drop(sh, 0f, 80f + U(r, 0f, 6f), 0.05f);   // 前へ（部屋の側へ）倒れる
                if (sh != null) { var b = LocalBounds(sh, s.transform); sh.transform.localPosition += new Vector3(0f, 0f, 0.15f - b.min.z); }
                string[] goods = c.K == RK.Pharmacy ? new[] { "gen_products_rx" } : new[] { "gen_products" };
                for (int k = 0; k < 7; k++) DBox(s, "spilled goods", new Vector3(U(r, -1.1f, 1.1f), 0f, U(r, 2.0f, 2.7f)), new Vector3(U(r, 0.12f, 0.22f), U(r, 0.06f, 0.14f), U(r, 0.09f, 0.16f)), Lib.M(goods[0]), r, 0.1f);
                var bx = new[] { "BoxPortable_B", "BoxPortable_D", "Cardboard_Box_A" };
                for (int k = 0; k < 2; k++) Drop(P(s, bx[r.Next(bx.Length)], U(r, -0.9f, 0.9f), U(r, 2.1f, 2.5f), U(r, 0f, 360f)), U(r, -30f, 30f), 0f, 0.2f);
                Lib.Decal(s, "gen_d_dust", new Vector3(0f, 0.01f, 1.6f), Vector3.up, new Vector2(3f, 2.4f), 0f, new Color(0.3f, 0.28f, 0.25f));
            } },
            // 2 荒らされたレジまわり（入口の近く）：床に落ちたレジ、引き出しの紙、倒れた椅子
            new SetDef { Name = "looted_checkout", At = Anchor.Free, W = 2.2f, D = 2.0f, Allow = Ks(RK.Grocery, RK.Pharmacy, RK.Electronics, RK.Apparel, RK.Outdoor, RK.Bank, RK.FoodCourt), Weight = 1.2f, Build = (s, c) =>
            {
                var r = c.R;
                Drop(Cc(s, "ph_CashRegister_01", 0f, 0f, U(r, 0f, 360f)), U(r, 70f, 100f), 0f, 0.1f);
                for (int k = 0; k < 3; k++) Small(s, k == 0 ? "Papers" : "Paper_On_Floor", U(r, -0.8f, 0.8f) + c.Dir.x * 0.4f, U(r, -0.7f, 0.7f) + c.Dir.z * 0.4f, U(r, 0f, 360f), false, r);
                DBox(s, "cash drawer", new Vector3(0.5f, 0f, -0.4f), new Vector3(0.4f, 0.09f, 0.36f), DarkSteel, r, 0.1f);
                if (Kit.Patterns) Ex(P(s, "ChairOffice02_black", -0.7f, 0.5f, 90f)); else Drop(P(s, "ChairOffice02_black", -0.7f, 0.5f, U(r, 0f, 360f)), 85f, 0f, 0.1f);   // 倒れた椅子は傾いて立って見えた（2026-12-11）
            } },
            // 3 棚と土嚢（セメント袋）のバリケード：壁ぎわ、片側は通れる
            new SetDef { Name = "barricade", At = Anchor.Wall, W = 2.8f, D = 1.4f, Allow = Ks(RK.Mall, RK.Atrium, RK.BackHall, RK.Border, RK.Security, RK.Stairs, RK.Dock, RK.Works, RK.Start), Build = (s, c) =>
            {
                var r = c.R;
                var sh = P(s, "Metal_Shelf", 0f, 0.4f, 90f); Drop(sh, 88f, 0f, 0.05f);   // 横倒しの棚が壁
                for (int row = 0; row < 2; row++) for (int k = 0; k < 4 - row; k++)
                        Drop(Cc(s, "ph_cement_bag", -0.95f + k * 0.62f + row * 0.31f, 1.0f, U(r, -8f, 8f)), U(r, -4f, 4f), 0f, 0.05f + row * 0.22f);
                Lib.Decal(s, "gen_d_bullet_holes", new Vector3(U(r, -0.6f, 0.6f), 1.4f, 0.11f), Vector3.forward, Vector2.one * 0.9f, U(r, 0f, 360f));
            } },
            // 4 占拠者の寝床：寝袋、空き缶、点いたままのランタン、箱の机
            new SetDef { Name = "squatter_bed", At = Anchor.Corner, W = 2.4f, D = 2.2f, Allow = Ks(Backs, RK.Works, RK.Border, RK.Outdoor, RK.Electronics, RK.Apparel, RK.Mall), When = c => c.O.Camp && c.K != RK.Toilet, Build = (s, c) =>
            {
                var r = c.R;
                Mdl(s, "bedroll", new Vector3(0f, 0f, 0.7f), 90f + U(r, -6f, 6f), false);
                P(s, "BoxPortable_B", 1.0f, 1.5f, U(r, 0f, 30f));
                Settle.Tag(B(s, "lantern", new Vector3(1.0f, 0.12f, 0.45f), new Vector3(0.12f, 0.24f, 0.12f), Lib.Glow("lantern", new Color(1f, 0.7f, 0.35f), 2.2f), col: true), "f");
                Lib.Lamp(s, new Vector3(1.0f, 0.5f, 0.45f), new Color(1f, 0.62f, 0.3f), 4f, 0.3f);
                var tin = Lib.Plain("tin can", new Color(0.45f, 0.44f, 0.4f), 0.5f, 0.6f);
                for (int k = 0; k < 3; k++) DBox(s, "empty can", new Vector3(U(r, 0.4f, 1.3f), 0f, U(r, 1.0f, 1.9f)), new Vector3(0.07f, 0.11f, 0.07f), tin, r, 0.05f, k > 0);
                P(s, "GarbageBag_A", -0.9f, 0.35f, U(r, 0f, 360f));
                Small(s, "BottleEmpty", 0.6f, 1.8f, U(r, 0f, 360f), true, r);
            } },
            // 5 天井の崩落：穴（出どころ）、垂れたケーブルと板、落ちた天井板、瓦礫、埃
            new SetDef { Name = "ceiling_collapse", At = Anchor.Free, W = 2.8f, D = 2.8f, Allow = Ks(RK.Mall, RK.Atrium, RK.FoodHall, Shops, Backs, RK.Works, RK.SiteOffice, RK.Border, RK.Start), Weight = 1.1f, When = c => c.O.CeilingHoles && !(Patterns && (c.K == RK.Machine || c.K == RK.Dock)), Build = (s, c) =>
            {
                var r = c.R; float ceil = c.Ceil;
                Settle.Tag(B(s, "ceiling hole", new Vector3(0f, ceil - 0.004f, 0f), new Vector3(1.6f, 0.01f, 2.0f), Patterns ? Plenum : Black, col: false), "c");
                Lib.Tint(Mdl(s, "ceiling_hang", new Vector3(0f, ceil - 0.01f, 0.5f), U(r, 0f, 360f), false), 0.55f);
                Mdl(s, "cables_b", new Vector3(-0.3f, ceil - 0.05f, -0.2f), U(r, 0f, 180f), false);
                Vary(Mdl(s, "rubble_b", new Vector3(U(r, -0.3f, 0.3f), 0f, U(r, -0.3f, 0.3f)), U(r, 0f, 360f), false), s, Vector3.zero, r);
                var grid = Lib.M("gen_ceiling_grid", new Color(0.36f, 0.35f, 0.33f));
                for (int k = 0; k < 3; k++) DBox(s, "fallen ceiling tile", new Vector3(U(r, -1f, 1f), 0.3f, U(r, -1f, 1f)), new Vector3(0.6f, 0.02f, 0.6f), grid, r, 0.2f);
            } },
            // 6 作業途中の工事：脚立、工具の台車、資材、コーン、立てかけた合板
            new SetDef { Name = "work_in_progress", At = Anchor.Wall, W = 3.0f, D = 1.6f, Allow = Ks(RK.Works, RK.Machine, RK.Storage, RK.Dock, RK.Stairs, RK.Border, RK.BackHall), Weight = 1.3f, Build = (s, c) =>
            {
                var r = c.R;
                Drop(Cc(s, "ph_ladder_sectioned_01", -0.6f, 0.4f, 90f), 90f, 0f, 0.05f);   // 壁ぎわに寝かせた脚立
                Cc(s, "ph_tool_cart", 0.9f, 0.7f, U(r, -10f, 10f));
                if (!Patterns) Lean(s, "leaning plywood", -0.2f, 1.22f, 2.2f, 0.018f, 9f, Ply, "plywood");   // play1 13：板はなくす
                for (int k = 0; k < 2; k++) Drop(Cc(s, "ph_cement_bag", 0.2f + k * 0.5f, 1.2f, U(r, 0f, 40f)), 0f, 0f, 0.05f + k * 0.2f);
                if (Take("Cone")) P(s, "Cone", 1.3f, 1.3f, 0f);
            } },
            // 7 避難で放置されたフードコート：テーブル、倒れた椅子、トレーと食べ残し
            new SetDef { Name = "abandoned_foodcourt", At = Anchor.Free, W = 3.0f, D = 3.0f, Allow = Ks(RK.FoodHall, RK.FoodCourt), Weight = 2f, Build = (s, c) =>
            {
                var r = c.R;
                Mdl(s, "food_table", Vector3.zero, U(r, 0f, 90f), true);
                Drop(P(s, "Chair_02_B", 0.9f, -0.6f, U(r, 0f, 360f)), 90f, 0f, 0.1f);
                Drop(P(s, "ChairA", -1.0f, 0.5f, U(r, 0f, 360f)), U(r, 70f, 95f), 0f, 0.1f);
                var tray = Lib.Plain("tray", new Color(0.45f, 0.18f, 0.08f), 0.5f);
                DBox(s, "tray", new Vector3(0.1f, 1.0f, 0.1f), new Vector3(0.42f, 0.02f, 0.3f), tray, r, 0.05f, false);   // テーブルの上へ落とす
                DBox(s, "tray", new Vector3(0.9f + c.Dir.x * 0.5f, 0f, -0.2f + c.Dir.z * 0.5f), new Vector3(0.42f, 0.02f, 0.3f), tray, r, 0.2f);
                DBox(s, "food scraps", new Vector3(-0.15f, 1.0f, -0.2f), new Vector3(0.18f, 0.05f, 0.14f), Lib.Plain("scraps", new Color(0.3f, 0.22f, 0.12f), 0.2f), r, 0.05f, false);
                Small(s, "PaperCup", 0.25f, 0.2f, 0f, true, r, 0.9f);
                Small(s, "PaperCup", 0.7f + c.Dir.x, -0.5f + c.Dir.z, 0f, true, r);
            } },
            // 8 壁の欠け（出どころ）と、その前に落ちたコンクリート片、壁から出た鉄筋（登録した例外）
            new SetDef { Name = "wall_breach", At = Anchor.Wall, W = 2.4f, D = 1.6f, Allow = Ks(RK.Works, RK.Machine, RK.Storage, RK.Dock, RK.Stairs, RK.BackHall, RK.Border, RK.Atrium, RK.Mall), Build = (s, c) =>
            {
                var r = c.R; float bw = U(r, 1.1f, 1.5f), bh = U(r, 0.8f, 1.2f), by = U(r, 0.2f, 0.6f);
                Settle.Tag(B(s, "wall breach", new Vector3(0f, by + bh / 2f, 0.012f), new Vector3(bw, bh, 0.02f), Lib.DecalMat("gen_d_scorch", new Color(0.05f, 0.05f, 0.05f)), col: false, fit: true), "w");
                Lib.Decal(s, "gen_d_cracks", new Vector3(0f, by + bh / 2f, 0.03f), Vector3.forward, new Vector2(bw + 1.2f, bh + 1.0f), U(r, 0f, 360f));
                for (int k = 0; k < 3; k++) Ex(Lib.Tube(s, "rebar (in wall)", new Vector3(U(r, -bw / 2.5f, bw / 2.5f), by + U(r, 0.1f, bh - 0.1f), 0.06f), 0.35f, 0.014f, 2, DarkSteel));
                Vary(Mdl(s, "rubble_a", new Vector3(0f, 0f, 0.6f), U(r, 0f, 360f), false), s, new Vector3(0f, 0f, 0.7f), r);
                var conc = Lib.M("concrete_floor_damaged_01", new Color(0.5f, 0.49f, 0.46f));
                for (int k = 0; k < 4; k++) DBox(s, "concrete chunk", new Vector3(U(r, -0.9f, 0.9f), 0.2f, U(r, 0.6f, 1.4f)), new Vector3(U(r, 0.12f, 0.3f), U(r, 0.08f, 0.16f), U(r, 0.1f, 0.25f)), conc, r, 0.25f);
            } },
            // 9 隅のごみ：ごみ箱、ごみ袋、丸めた紙
            new SetDef { Name = "trash_corner", At = Anchor.Corner, W = 1.6f, D = 1.4f, Allow = Ks(RK.Mall, RK.Atrium, RK.FoodHall, Shops, Backs, RK.Works, RK.SiteOffice, RK.Border, RK.Start), Weight = 1.2f, Build = (s, c) =>
            {
                var r = c.R;
                P(s, r.Next(2) == 0 ? "TrashBin" : "TrashCanB", -0.4f, 0.35f, U(r, 0f, 360f));
                if (Take("GarbageBag_A")) P(s, "GarbageBag_A", 0.3f, 0.4f, U(r, 0f, 360f));
                Drop(P(s, "GarbageBag_A", 0.2f, 0.95f, U(r, 0f, 360f)), U(r, 50f, 80f), 0f, 0.1f);
                P(s, "Garbage_Set_" + "ABCDE"[r.Next(5)], 0.1f, 0.8f, U(r, 0f, 360f));
                for (int k = 0; k < 2; k++) Small(s, "CrumpledPaper", U(r, -0.4f, 0.6f), U(r, 0.8f, 1.2f), U(r, 0f, 360f), true, r);
            } },
            // 10 積んだ箱：パレットの上に段ボール（物理で積む）、手前に崩れた 1 つ
            new SetDef { Name = "stacked_boxes", At = Anchor.Wall, W = 2.0f, D = 1.6f, Allow = Ks(RK.Dock, RK.Storage, RK.BackHall, RK.Grocery, RK.Electronics, RK.Outdoor, RK.Works, RK.Border), Weight = 1.2f, Build = (s, c) =>
            {
                var r = c.R;
                P(s, "Pallet", 0f, 0.65f, U(r, -4f, 4f));
                var bx = Patterns ? new[] { "BoxPortable_B", "BoxPortable_D", "BoxPortableA", "Cardboard_Box" } : new[] { "BoxPortable_B", "BoxPortable_D", "BoxPortableA", "Cardboard_Box_A", "Cardboard_Box_C" };   // play1 10：積むのは閉じた箱
                for (int k = 0; k < 5; k++) Drop(P(s, bx[r.Next(bx.Length)], -0.3f + (k % 2) * 0.55f + U(r, -0.05f, 0.05f), 0.5f + (k / 2 % 2) * 0.4f, U(r, -6f, 6f)), 0f, 0f, 0.2f + (k / 2) * 0.45f);
                Drop(P(s, Patterns ? "Cardboard_Box" : "Cardboard_Box_C", 0.6f, 1.35f, U(r, 0f, 360f)), U(r, 60f, 90f), 0f, 0.2f);
            } },
            // 11 逃げた跡：扉へ向かう通り道に沿って落ちた紙・書類・カップ（部屋全体には散らさない）
            new SetDef { Name = "evac_trail", At = Anchor.Trail, W = 1.2f, D = 3.0f, Flat = true, Allow = Ks(RK.Mall, RK.Atrium, RK.FoodHall, Shops, RK.BackHall, RK.Start, RK.Security, RK.SiteOffice), Weight = 1.3f, Build = (s, c) =>
            {
                var r = c.R; string[] it = { "Paper_On_Floor", "Newspaper", "Papers", "Folder_Open", "PaperCup", "CrumpledPaper" };
                for (int k = 0; k < 6; k++) { float z = k * 0.5f + U(r, 0f, 0.3f); Small(s, it[r.Next(it.Length)], U(r, -0.45f, 0.45f) * (1f + k * 0.1f), z, U(r, 0f, 360f), false, r); }
                Lib.Decal(s, "gen_d_wear", new Vector3(0f, 0.01f, 1.5f), Vector3.up, new Vector2(1.4f, 3.2f), 0f);
            } },
            // 12 事務の片付けかけ：机、書類棚、床に広がった書類、倒れた事務椅子
            new SetDef { Name = "office_dump", At = Anchor.Wall, W = 2.4f, D = 2.0f, Allow = Ks(RK.Security, RK.SiteOffice, RK.Bank, RK.BackHall, RK.Start), Weight = 1.5f, Build = (s, c) =>
            {
                var r = c.R;
                Cc(s, "ph_metal_office_desk", -0.3f, 0.45f, 180f);
                P(s, "FileCabinet_01", 0.85f, 0.3f, 180f);
                Small(s, "PaperStack_A", -0.5f, 0.45f, U(r, 0f, 360f), true, r, 1.0f);   // 机の上へ
                for (int k = 0; k < 3; k++) Small(s, k == 0 ? "Folder_Open" : "Papers", 0.85f + U(r, -0.4f, 0.4f), U(r, 0.9f, 1.6f), U(r, 0f, 360f), false, r);
                Drop(P(s, "ChairOffice02_black", -0.4f, 1.3f, U(r, 0f, 360f)), U(r, 80f, 95f), 0f, 0.1f);
            } },
            // 13 雨漏り：天井の染み、水たまり、受けのバケツ、濡れ床の看板
            new SetDef { Name = "water_leak", At = Anchor.Free, W = 1.8f, D = 1.8f, Allow = Ks(RK.Mall, RK.Atrium, RK.FoodHall, Shops, Backs, RK.Works, RK.Start, RK.Border), Build = (s, c) =>
            {
                var r = c.R;
                Lib.Decal(s, "gen_d_water_stain", new Vector3(0f, c.Ceil - 0.02f, 0f), Vector3.down, new Vector2(1.6f, 1.4f), U(r, 0f, 360f));
                Lib.Decal(s, "gen_d_puddle", new Vector3(0f, 0.01f, 0f), Vector3.up, new Vector2(U(r, 1.4f, 1.9f), U(r, 1.1f, 1.5f)), U(r, 0f, 360f));
                if (Take("SM_Bucket_01")) P(s, "SM_Bucket_01", U(r, -0.15f, 0.15f), U(r, -0.15f, 0.15f), 0f);
                if (Take("WetFloorSign_Open")) P(s, "WetFloorSign_Open", 0.7f, 0.5f, U(r, 0f, 360f));
            } },
            // 14 割れたガラス：ショーケース・窓の前の破片（平ら）
            new SetDef { Name = "glass_break", At = Anchor.Wall, W = 1.8f, D = 1.2f, Flat = true, Allow = Ks(RK.Mall, RK.Atrium, Shops, RK.Security), Build = (s, c) =>
            {
                var r = c.R;
                Lib.Decal(s, "gen_d_glass_shards", new Vector3(0f, 0.01f, 0.5f), Vector3.up, new Vector2(1.6f, 1.0f), U(r, 0f, 360f));
                Lib.Shards(s, new Vector3(0f, 0f, 0.5f), 0.6f, 6, r.Next());
            } },
            // 15 撃ち合いの跡：盾にした横倒しの机、壁の弾痕、焦げ
            new SetDef { Name = "firefight", At = Anchor.Wall, W = 2.4f, D = 2.4f, Allow = Ks(RK.Mall, RK.Atrium, RK.BackHall, RK.Security, RK.Border, RK.Dock, RK.Works, RK.Stairs, RK.Bank, RK.Electronics, RK.Start), Build = (s, c) =>
            {
                var r = c.R;
                for (int k = 0; k < 3; k++) Lib.Decal(s, "gen_d_bullet_holes", new Vector3(U(r, -1f, 1f), U(r, 0.7f, 1.9f), 0.11f), Vector3.forward, Vector2.one * U(r, 0.6f, 1.0f), U(r, 0f, 360f));
                Drop(Cc(s, "ph_metal_office_desk", 0f, 1.5f, U(r, -10f, 10f)), 0f, -88f, 0.05f);   // 壁と反対へ倒した机（向こう側から撃たれた）
                Lib.Decal(s, "gen_d_scorch", new Vector3(U(r, -0.5f, 0.5f), 0.01f, 0.8f), Vector3.up, Vector2.one * U(r, 1.2f, 1.8f), U(r, 0f, 360f));
                var brass = Lib.Plain("brass", new Color(0.55f, 0.42f, 0.18f), 0.6f, 0.8f);
                for (int k = 0; k < 6; k++) DBox(s, "spent case", new Vector3(U(r, -0.7f, 0.7f), 0f, U(r, 0.4f, 1.1f)), new Vector3(0.012f, 0.012f, 0.04f), brass, r, 0.03f);
            } },
            // 16 置き去りの清掃道具：バケツ、濡れ床の看板、ごみ袋
            new SetDef { Name = "cleaning_cart", At = Anchor.Wall, W = 1.6f, D = 1.0f, Allow = Ks(RK.Toilet, RK.BackHall, RK.Mall, RK.FoodHall, RK.Locker, RK.Start), Build = (s, c) =>
            {
                var r = c.R;
                if (Take("SM_Bucket_01")) P(s, "SM_Bucket_01", -0.3f, 0.3f, 0f);
                if (Take("WetFloorSign_Open")) P(s, "WetFloorSign_Open", 0.4f, 0.4f, U(r, -20f, 20f));
                Cc(s, "ms_plastic_crate|ph_plastic_crate_03", -0.1f, 0.75f, U(r, 0f, 30f));
                if (Take("GarbageBag_A")) P(s, "GarbageBag_A", 0.55f, 0.85f, U(r, 0f, 360f));
            } },
            // 17 落とした買い物：転がったかご、こぼれた商品（扉の方へ）
            new SetDef { Name = "dropped_shopping", At = Anchor.Trail, W = 1.4f, D = 1.6f, Allow = Ks(RK.Grocery, RK.Pharmacy, RK.Mall, RK.Atrium, RK.FoodHall), Build = (s, c) =>
            {
                var r = c.R;
                Drop(Cc(s, "ms_plastic_crate|ph_plastic_crate_03", 0f, 0.3f, U(r, 0f, 360f)), 90f, 0f, 0.05f);
                for (int k = 0; k < 5; k++) DBox(s, "spilled goods", new Vector3(U(r, -0.4f, 0.4f), 0f, 0.6f + k * 0.18f), new Vector3(U(r, 0.12f, 0.2f), U(r, 0.06f, 0.12f), U(r, 0.08f, 0.14f)), Lib.M(c.K == RK.Pharmacy ? "gen_products_rx" : "gen_products"), r, 0.1f);
            } },
        };
        public static int SetTypes => Catalog.Count;
        public static readonly Dictionary<string, int> SetsPlaced = new();
        public static IEnumerable<(string set, RK[] allow)> SetAllowList => Catalog.Select(d => (d.Name, d.Allow));

        // 部屋 g にセットを n 個置く（荒れの Amount と広さから）
        static void PlaceSets(GameObject g, DecayOpt o, float ceil, System.Random r, GameObject parent = null, int count = -1, string only = null, Info info = null)
        {
            var i = info ?? I(g); var k = KindOf(g.name.Replace("(Clone)", "").Trim()); var occ = BuildOcc(g, i);
            float area = i.SX * i.SZ;
            int n = count >= 0 ? count : Mathf.Clamp(Mathf.RoundToInt(area / 45f * o.Amount), 2, 7);
            var ctx = new Ctx { I = i, K = k, R = r, Ceil = ceil, O = o, Room = g };
            var used = new Dictionary<string, int>();
            parent ??= Child(g, "sets");
            for (int t = 0; t < n; t++)
            {
                var pool = Catalog.Where(d => (only == null || d.Name == only) && d.Allow.Contains(k) && (d.When == null || d.When(ctx)) && (!used.TryGetValue(d.Name, out var u) || u < 2)).ToList();
                if (pool.Count == 0) break;
                // 重みで選ぶ（同じ種類は 2 つまで、2 つ目は重みを下げる）
                float tw = pool.Sum(d => d.Weight / (used.ContainsKey(d.Name) ? 3f : 1f)), x = (float)r.NextDouble() * tw; SetDef def = pool[0];
                foreach (var d in pool) { x -= d.Weight / (used.ContainsKey(d.Name) ? 3f : 1f); if (x <= 0f) { def = d; break; } }
                if (!FindAnchor(i, occ, def, o, r, out var pos, out var yaw, out var dir)) { used[def.Name] = 2; t--; n--; continue; }
                var s = Child(parent, "set:" + def.Name); s.transform.localPosition = pos; s.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                ctx.Dir = Quaternion.Euler(0f, -yaw, 0f) * dir;   // セットの中での「逃げた方向」
                try { def.Build(s, ctx); } catch (Exception e) { Main.Log($"set {def.Name} in {g.name}: {e.Message}"); }
                used[def.Name] = used.TryGetValue(def.Name, out var u2) ? u2 + 1 : 1;
                SetsPlaced[def.Name] = SetsPlaced.TryGetValue(def.Name, out var sp) ? sp + 1 : 1;
                Footprint(def, pos, yaw, (x2, z2) => occ.Mark(x2 - 0.05f, z2 - 0.05f, x2 + 0.05f, z2 + 0.05f, 1));
            }
        }
        static void Footprint(SetDef d, Vector3 pos, float yaw, Action<float, float> f)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            float z0 = d.At == Anchor.Free ? -d.D / 2f : 0.02f, z1 = d.At == Anchor.Free ? d.D / 2f : d.D;
            float m00 = 1f - (q.y * (q.y * 2f) + q.z * (q.z * 2f)), m02 = q.x * (q.z * 2f) + q.w * (q.y * 2f), m20 = q.x * (q.z * 2f) - q.w * (q.y * 2f), m22 = 1f - (q.x * (q.x * 2f) + q.y * (q.y * 2f));   // q * (x, 0, z) と同じ式
            for (float x = -d.W / 2f; x <= d.W / 2f + 0.001f; x += 0.1f) for (float z = z0; z <= z1 + 0.001f; z += 0.1f) f(pos.x + (m00 * x + m02 * z), pos.z + (m20 * x + m22 * z));
        }
        static bool Fits(Info i, Occ occ, SetDef d, Vector3 pos, float yaw)
        {
            bool ok = true;
            Footprint(d, pos, yaw, (x, z) =>
            {
                if (!ok) return;
                if (Mathf.Abs(x) > i.SX / 2f - 0.12f || Mathf.Abs(z) > i.SZ / 2f - 0.12f) { ok = false; return; }
                var v = occ.At(x, z); if (v == 1 || (v == 2 && !d.Flat)) ok = false;
            });
            return ok;
        }
        // 扉の方向（逃げた方向）：一番近い扉へ
        static Vector3 ExitDir(Info i, Vector3 p)
        {
            Vector3 best = Vector3.zero; float bd = 1e9f;
            foreach (var (s, off) in i.Cons) { var (dp, _) = WallPoint(i, s, off, 0f); dp.y = 0f; float d = (dp - p).sqrMagnitude; if (d < bd) { bd = d; best = dp - p; } }
            return best.sqrMagnitude > 0.01f ? best.normalized : Vector3.right;
        }
        static bool FindAnchor(Info i, Occ occ, SetDef d, DecayOpt o, System.Random r, out Vector3 pos, out float yaw, out Vector3 dir)
        {
            pos = Vector3.zero; yaw = 0f; dir = Vector3.right;
            for (int k = 0; k < 60; k++)
            {
                switch (d.At)
                {
                    case Anchor.Wall:
                    case Anchor.Corner:
                    {
                        var s = o.Walls[r.Next(o.Walls.Length)]; float len = s == Side.N || s == Side.S ? i.SX : i.SZ;
                        float along = d.At == Anchor.Corner ? (r.Next(2) == 0 ? -1f : 1f) * (len / 2f - WallT / 2f - d.W / 2f - 0.05f) : U(r, -len / 2f + d.W / 2f + 0.3f, len / 2f - d.W / 2f - 0.3f);
                        if (!WallFree(i, s, along, d.W / 2f)) continue;
                        var (wp, wn) = WallPoint(i, s, along, 0f); wp.y = 0f;
                        pos = wp; yaw = Mathf.Atan2(wn.x, wn.z) * Mathf.Rad2Deg;
                        break;
                    }
                    case Anchor.Free:
                        pos = new Vector3(U(r, -i.SX / 2f + d.W / 2f + 0.3f, i.SX / 2f - d.W / 2f - 0.3f), 0f, U(r, -i.SZ / 2f + d.D / 2f + 0.3f, i.SZ / 2f - d.D / 2f - 0.3f));
                        yaw = r.Next(4) * 90f + U(r, -12f, 12f);
                        break;
                    default:   // Trail：扉と部屋の中心を結ぶ線の上、扉へ向かって
                    {
                        if (i.Cons.Count == 0) return false;
                        var (s, off) = i.Cons[r.Next(i.Cons.Count)]; var (dp, _) = WallPoint(i, s, off, 0f); dp.y = 0f;
                        float t = U(r, 0.25f, 0.7f); var c = Vector3.Lerp(Vector3.zero, dp, t) + new Vector3(U(r, -0.8f, 0.8f), 0f, U(r, -0.8f, 0.8f));
                        var to = dp - c; if (to.sqrMagnitude < 1f) continue; to.Normalize();
                        pos = c; yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                        break;
                    }
                }
                if (!Fits(i, occ, d, pos, yaw)) continue;
                dir = ExitDir(i, pos);
                return true;
            }
            return false;
        }
    }
}
