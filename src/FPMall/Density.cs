using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 配置の密度（PLACEMENT_REQUEST 2-5）。本編のフロアとモールの部屋を同じ決まりで数える。
    //   物の単位：LODGroup ごと、印の付いた物（~f など）・"prop "・"model " ごと、それ以外は描画される物 1 つごと。
    //   分類（大きさと位置で決める。名前は構造物を除くのにだけ使う）
    //     構造：壁・床・天井・扉・窓・柱・梁・階段・幅木など（名前）、または横 4 m 超
    //     天井：下の端が天井から 1.0 m 以内
    //     壁付け：床から 0.3 m 以上浮き、奥行き 0.35 m 未満、壁から 0.3 m 以内
    //     小物：一番長い辺 0.6 m 未満かつ体積 0.08 m³ 未満（手に持てる大きさ）
    //     什器・大物：それ以外（棚・机・カウンター・ベンチ・資材の山など）
    //   値は "density <src> <部屋> key=value ..." の行でログへ。tools/game_density.py が表にする。
    public static class Density
    {
        public static int Vanilla => int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_DENSITY"), out var n) ? Math.Clamp(n, 0, 200) : 0;
        static readonly string[] StructWords = { "wall", "floor", "ceil", "door", "window", "column", "pillar", "beam", "stair", "frame", "skirt", "plug", "glass", "trim", "baseboard", "roof", "facade", "railing", "elevator", "panel_ceiling", "tile", "mullion", "transom", "slab", "shell", "lining", "deck", "pipe", "duct", "conduit", "tube", "wainscot", "kick", "hoarding", "front", "sign band", "inlay", "step", "landing" };
        public enum Cls { Struct, Ceiling, Wall, Small, Big }

        public class Unit { public Bounds B; public Cls C; public string Name; }

        static bool IsStructName(string n)
        {
            n = n.ToLowerInvariant();
            if (n.StartsWith("prop ") || n.StartsWith("model ")) return false;
            foreach (var w in StructWords) if (n.Contains(w)) return true;
            return false;
        }
        // room の中の物を単位に分ける
        // モールの部品は箱の組み合わせ（非常口サイン＝枠・面、非常灯＝箱・頭・LED）。本編の器具は 1 つの物なので、モールも器具 1 つを 1 個に数える
        static readonly string[] MallGroup = { "emergency light", "exit sign", "barricade" };
        static readonly string[] MallPart = { "downlight ring", "lamp glow", "panel hole", "wire", "string wire", "string hanger", "ceiling edge", "cove lip", "bulb", "upper sign box", "missing letter", "ad print", "cross v", "cross box" };
        static readonly string[] MallStruct = { "bracket", "shelf rail", "end cap", "tray hanger", "sky pane", "sky open", "boarded pane", "rail post" };
        public static List<Unit> Units(Transform room, Bounds rb, float floorY, float ceilY, bool mall = false)
        {
            var list = new List<Unit>();
            void Walk(Transform t, bool structural)
            {
                if (!t.gameObject.activeInHierarchy) return;
                var n = t.name;
                if (n.StartsWith("FPMall loot") || n.StartsWith("FPMall spawner") || n.StartsWith("FPMall search") || n.StartsWith("FPMall reflection") || n == Settle.TmpName) return;
                if (mall && t != room && MallPart.Contains(n)) return;
                bool st = structural || (t != room && IsStructName(n) && Settle.TagOf(t) == null) || (mall && t != room && MallStruct.Any(w => n.Contains(w)));
                bool unitRoot = t != room && !st && ((mall && MallGroup.Contains(n)) || t.GetComponent<LODGroup>() != null || Settle.TagOf(t) != null || n.StartsWith("prop ") || n.StartsWith("model "));
                if (unitRoot)
                {
                    var rs = t.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !(r is ParticleSystemRenderer) && !IsDecalR(r)).ToArray();
                    if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); list.Add(new Unit { B = b, Name = n }); }
                    return;
                }
                var own = t.GetComponent<MeshRenderer>();
                if (own != null && own.enabled && t != room && !IsDecalR(own) && !st) list.Add(new Unit { B = own.bounds, Name = n });
                for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), st);
            }
            Walk(room, false);
            foreach (var u in list) u.C = Classify(u.B, rb, floorY, ceilY);
            list.RemoveAll(u => u.C == Cls.Struct);
            return list;
        }
        static bool IsDecalR(Renderer r) { var mf = r.GetComponent<MeshFilter>(); return mf != null && Settle.IsDecal(mf); }
        static Cls Classify(Bounds b, Bounds rb, float fy, float cy)
        {
            var s = b.size; float hmax = Mathf.Max(s.x, s.z);
            if (hmax > 4f || s.y > 3.2f) return Cls.Struct;
            if (b.min.y > cy - 1.0f) return Cls.Ceiling;
            float dWall = Mathf.Min(Mathf.Min(b.min.x - rb.min.x, rb.max.x - b.max.x), Mathf.Min(b.min.z - rb.min.z, rb.max.z - b.max.z));
            float depth = Mathf.Min(s.x, s.z);
            if (b.min.y > fy + 0.3f && depth < 0.35f && dWall < 0.3f) return Cls.Wall;
            if (Mathf.Max(hmax, s.y) < 0.6f && s.x * s.y * s.z < 0.08f) return Cls.Small;
            if (s.y < 0.02f) return Cls.Struct;   // 平らな貼り物
            return Cls.Big;
        }

        // 部屋を測って 1 行に。doors は扉の位置（世界座標）
        public static string Measure(string src, Transform room, Bounds rb, float fy, float cy, List<Vector3> doors)
        {
            var us = Units(room, rb, fy, cy, src == "mall");
            float area = rb.size.x * rb.size.z, per = 2f * (rb.size.x + rb.size.z);
            int big = us.Count(u => u.C == Cls.Big), small = us.Count(u => u.C == Cls.Small), wall = us.Count(u => u.C == Cls.Wall), ceil = us.Count(u => u.C == Cls.Ceiling);
            // 空き床（扉から中心への 1.2 m の帯＝通路を除く）
            const float G = 0.25f; int nx = Mathf.Max(1, Mathf.CeilToInt(rb.size.x / G)), nz = Mathf.Max(1, Mathf.CeilToInt(rb.size.z / G));
            int free = 0, cells = 0; var c0 = rb.center;
            bool Aisle(Vector3 p)
            {
                foreach (var d in doors)
                {
                    var a = new Vector2(d.x, d.z); var bq = new Vector2(c0.x, c0.z); var q = new Vector2(p.x, p.z);
                    var ab = bq - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                    if ((a + ab * t - q).magnitude < 0.6f) return true;
                }
                return false;
            }
            var foot = us.Where(u => (u.C == Cls.Big || u.C == Cls.Small) && u.B.min.y < fy + 1.2f).Select(u => u.B).ToList();
            for (int a = 0; a < nx; a++) for (int b = 0; b < nz; b++)
                {
                    var p = new Vector3(rb.min.x + (a + 0.5f) * G, fy, rb.min.z + (b + 0.5f) * G);
                    if (p.x < rb.min.x + 0.3f || p.x > rb.max.x - 0.3f || p.z < rb.min.z + 0.3f || p.z > rb.max.z - 0.3f) continue;
                    if (Aisle(p)) continue;
                    cells++;
                    if (!foot.Any(f => p.x >= f.min.x && p.x <= f.max.x && p.z >= f.min.z && p.z <= f.max.z)) free++;
                }
            // 壁の覆われ方：外周を 0.25 m ごと、壁から 0.6 m 以内に什器・壁付けがあるか
            int wcells = 0, wcov = 0;
            var cover = us.Where(u => u.C == Cls.Big || u.C == Cls.Wall).Select(u => u.B).ToList();
            void WallLine(Vector3 from, Vector3 to, Vector3 inward)
            {
                float L = (to - from).magnitude; var d = (to - from) / Mathf.Max(L, 1e-4f);
                for (float t = 0.125f; t < L; t += G)
                {
                    var p = from + d * t; bool door = doors.Any(x => (new Vector2(x.x - p.x, x.z - p.z)).magnitude < 1.6f); if (door) continue;
                    wcells++;
                    var q = p + inward * 0.3f;
                    if (cover.Any(f => q.x >= f.min.x - 0.3f && q.x <= f.max.x + 0.3f && q.z >= f.min.z - 0.3f && q.z <= f.max.z + 0.3f && (f.min.x - rb.min.x < 0.9f || rb.max.x - f.max.x < 0.9f || f.min.z - rb.min.z < 0.9f || rb.max.z - f.max.z < 0.9f))) wcov++;
                }
            }
            WallLine(new Vector3(rb.min.x, fy, rb.min.z), new Vector3(rb.max.x, fy, rb.min.z), Vector3.forward);
            WallLine(new Vector3(rb.min.x, fy, rb.max.z), new Vector3(rb.max.x, fy, rb.max.z), Vector3.back);
            WallLine(new Vector3(rb.min.x, fy, rb.min.z), new Vector3(rb.min.x, fy, rb.max.z), Vector3.right);
            WallLine(new Vector3(rb.max.x, fy, rb.min.z), new Vector3(rb.max.x, fy, rb.max.z), Vector3.left);
            // 小物の偏り：壁・什器から 1 m 以内の割合
            var bigs = us.Where(u => u.C == Cls.Big).Select(u => u.B).ToList();
            int near = 0;
            foreach (var u in us.Where(u => u.C == Cls.Small))
            {
                var p = u.B.center;
                float dw = Mathf.Min(Mathf.Min(p.x - rb.min.x, rb.max.x - p.x), Mathf.Min(p.z - rb.min.z, rb.max.z - p.z));
                if (dw < 1f || bigs.Any(f => Mathf.Max(0f, Mathf.Max(f.min.x - p.x, p.x - f.max.x)) < 1f && Mathf.Max(0f, Mathf.Max(f.min.z - p.z, p.z - f.max.z)) < 1f)) near++;
            }
            // 遮蔽物の間隔：腰〜胸の高さ（0.8〜2.2 m）で床 0.3 m² 以上の什器どうしの、一番近い物までの距離の平均
            var cov = bigs.Where(f => f.size.y >= 0.8f && f.size.y <= 2.2f && f.size.x * f.size.z >= 0.3f).Select(f => new Vector2(f.center.x, f.center.z)).ToList();
            float spacing = -1f;
            if (cov.Count >= 2) spacing = cov.Average(p => cov.Where(q => q != p).Min(q => (q - p).magnitude));
            // 描画の負荷
            long tris = 0; int rend = 0;
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var lod = r.GetComponentInParent<LODGroup>(); if (lod != null) { var lods = lod.GetLODs(); if (lods.Length > 0 && !lods[0].renderers.Contains(r)) continue; }
                rend++; var m = mf.sharedMesh; for (int k = 0; k < m.subMeshCount; k++) tris += m.GetIndexCount(k) / 3;
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string F(float v) => v.ToString("0.###", inv);
            string names = "";
            if (Environment.GetEnvironmentVariable("FP_MALL_DENSNAMES") == "1")
                names = " units=" + string.Join("|", us.Select(u => "BSWCX"[u.C == Cls.Big ? 0 : u.C == Cls.Small ? 1 : u.C == Cls.Wall ? 2 : u.C == Cls.Ceiling ? 3 : 4] + ":" + u.Name.Replace(" ", "_").Replace("|", "/")));
            return $"density {src} {room.name} area={F(area)} wallm={F(per)} big={big} small={small} wallitems={wall} ceil={ceil} free={F(cells > 0 ? (float)free / cells : 0f)} wallcov={F(wcells > 0 ? (float)wcov / wcells : 0f)} near={F(small > 0 ? (float)near / small : 1f)} spacing={F(spacing)} rend={rend} tris={tris} h={F(cy - fy)}" + names;
        }

        // 本編の部屋：Snap の外形から床・天井の高さ、扉はつなぎ目
        public static string MeasureVanilla(Transform room)
        {
            Bounds rb;
            try { rb = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(room.gameObject); } catch { return null; }
            if (rb.size.x < 1f || rb.size.z < 1f) return null;
            var doors = room.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true).Select(c => c.transform.position).ToList();
            // 床の高さ：中心から下へ、天井：上へ
            float fy = rb.min.y, cy = rb.max.y;
            if (Physics.Raycast(rb.center + Vector3.up * 0.5f, Vector3.down, out var h, rb.size.y + 1f, ~0, QueryTriggerInteraction.Ignore)) fy = h.point.y;
            if (Physics.Raycast(new Vector3(rb.center.x, fy + 1.5f, rb.center.z), Vector3.up, out var h2, 12f, ~0, QueryTriggerInteraction.Ignore)) cy = h2.point.y;
            return Measure("vanilla", room, rb, fy, cy, doors);
        }
        public static string MeasureMall(Transform room)
        {
            var i = Kit.InfoOf(room.name); if (i == null) return null;
            var c = room.position; var rb = Kit.RoomBounds(room, i);
            var doors = i.Cons.Select(x => room.TransformPoint(x.side == Kit.Side.N ? new Vector3(x.off, 0f, i.SZ / 2f) : x.side == Kit.Side.S ? new Vector3(x.off, 0f, -i.SZ / 2f) : x.side == Kit.Side.E ? new Vector3(i.SX / 2f, 0f, x.off) : new Vector3(-i.SX / 2f, 0f, x.off))).ToList();
            return Measure("mall", room, rb, c.y, c.y + i.H, doors);
        }

        // 本編のフロアを n 回作り直して測る（FP_MALL_DENSITY=n、FP_MALL_CHANCE=0 で本編の階）
        public static void AddSteps(List<(string, Action)> s, Func<LevelElevator> start, Action<List<(string, Action)>, int> wait)
        {
            int n = Vanilla;
            s.Add(("density first", () => Floor0(start(), "first")));
            for (int i = 0; i < n; i++)
            {
                uint seed = (uint)(500 + i * 104729);
                s.Add(($"density rebuild {i}", () =>
                {
                    var el = start(); var d = el?.LevelBuilder; if (d == null) return;
                    try { Floor.NoReseedForTest = true; d.SetSeed((int)seed); d.Build(); } catch (Exception e) { Main.Log("density rebuild: " + e.Message); }
                }));
                wait(s, 3);
                s.Add(($"density measure {i}", () => Floor0(start(), seed.ToString())));
            }
            s.Add(("density done", () => { Floor.NoReseedForTest = false; Main.Log($"density summary: vanilla floors {_floors}"); }));
        }
        static int _floors;
        // 描画の負荷だけ（MeasureVanilla と同じ数え方：有効な MeshRenderer、LOD は一番細かい段だけ）
        static (int, long) Load(Transform room)
        {
            long tris = 0; int rend = 0;
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var lod = r.GetComponentInParent<LODGroup>(); if (lod != null) { var lods = lod.GetLODs(); if (lods.Length > 0 && !lods[0].renderers.Contains(r)) continue; }
                rend++; var m = mf.sharedMesh; for (int k = 0; k < m.subMeshCount; k++) tris += m.GetIndexCount(k) / 3;
            }
            return (rend, tris);
        }
        public static void LootFloor(Transform lp, string tag)
        {
            if (lp == null) return;
            for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (Floor.OldRooms.Contains(c.gameObject.Pointer) || !c.gameObject.activeInHierarchy) continue; LootLine(Floor.IsMall(c.name) ? "mall" : "vanilla", c, tag); }
        }
        // 戦利品の数（追加依頼 1-1）：部屋の面積、探せる物、湧き位置、実際に湧いた床の物。tools/loot_density.py が表にする
        public static void LootLine(string src, Transform room, string tag)
        {
            try
            {
                float area, sx, sz; var mod = room.name.Replace("(Clone)", "").Trim(); var inf = Kit.InfoOf(mod);
                if (inf != null) { sx = inf.SX; sz = inf.SZ; }
                else { var b = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(room.gameObject); sx = b.size.x; sz = b.size.z; }
                area = sx * sz; if (area < 1f) return;
                // 店の奥・2 階の回廊など、歩ける階が重なる部屋は床の面積に足す
                float floorArea = mod == "Atrium_Skylight" && inf != null ? area + inf.SX * 10f : area;
                var its = room.GetComponentsInChildren<LootableItem>(false);
                int chance = room.GetComponentsInChildren<LootableChanceItems>(false).Length, pts = room.GetComponentsInChildren<LootSpawnPoint>(false).Length;
                int weap = its.Count(x => (int)x.ItemType == 1), ammo = its.Count(x => (int)x.ItemType == 7 || (int)x.ItemType == 4);
                Main.Log(System.FormattableString.Invariant($"lootcount {src} {mod.Replace(' ', '_')} area={area:0.0} walk={floorArea:0.0} search={chance} points={pts} items={its.Length} weapons={weap} ammo={ammo} zone={(src == "mall" ? Compose.ZoneOf(mod) : "vanilla")} floor={tag}"));
            }
            catch (Exception e) { Main.Log("lootcount " + room.name + ": " + e.Message); }
        }
        static void Floor0(LevelElevator el, string tag)
        {
            var lp = el?.levelParent; if (lp == null) return;
            Physics.SyncTransforms();
            long tris = 0, mTris = 0; int rend = 0, rooms = 0, mRend = 0, mRooms = 0;
            for (int i = 0; i < lp.childCount; i++)
            {
                var c = lp.GetChild(i); if (Floor.OldRooms.Contains(c.gameObject.Pointer) || !c.gameObject.activeInHierarchy) continue;
                if (Floor.IsMall(c.name)) { LootLine("mall", c, tag); var (mr, mt) = Load(c); mRend += mr; mTris += mt; mRooms++; continue; }
                LootLine("vanilla", c, tag);
                try
                {
                    var line = MeasureVanilla(c); if (line == null) continue;
                    Main.Log(line + " floor=" + tag); rooms++;
                    var m = System.Text.RegularExpressions.Regex.Match(line, @"rend=(\d+) tris=(\d+)"); rend += int.Parse(m.Groups[1].Value); tris += long.Parse(m.Groups[2].Value);
                }
                catch (Exception e) { Main.Log("density " + c.name + ": " + e.Message); }
            }
            _floors++;
            string cfgName = "?"; try { cfgName = el.LevelBuilder != null ? el.LevelBuilder.gameObject.name : "?"; } catch { }
            Main.Log($"density floor vanilla {tag}: rooms {rooms}, renderers {rend}, tris {tris}, location {lp.name}, config {cfgName}");
            if (mRooms > 0) Main.Log($"density floor mall {tag}: rooms {mRooms}, renderers {mRend}, tris {mTris}");
        }
    }
}
