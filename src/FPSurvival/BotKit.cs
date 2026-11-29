using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の地図を設計図（BotPlans、1 マス 1.5m）どおりに組み立てる。
    // その階の床・壁・天井の材質を借りて、離れた所（ゲームの階と重ならない所）に床・壁・天井・明かり・家具を作り、ナビメッシュを焼く。
    // 設計の考え方（CoD の 3 本道）：両端に出現の部屋、北・真ん中・南の 3 本の道、道どうしを横につなぐ部屋と出入口（回り込める輪）、
    // 長い見通しは 36m までに区切る、地図は中心で 180 度回して両チーム同じ条件
    public static class BotKit
    {
        public const float Cell = 1.5f;
        public static readonly Vector3 Offset = new(1000f, 0f, 1000f);   // ゲームの階から離す
        public static bool Built;
        public static Vector3 Origin, AllySpawn, EnemySpawn, ExitPos, ExitDir;
        public static string[] Plan;
        internal static string Id;
        internal static Material Trim;
        public static float Height;
        public static int Walls, Lights, PropsWanted, PropsPlaced;
        public static string MaterialsUsed = "";
        static GameObject _root;
        static readonly List<GameObject> _hidden = new();

        public sealed class Theme { public float Height = 3.4f; public Color Light = new(1f, 0.96f, 0.88f); public float Intensity = 11f, Range = 9f; public string Floor, Wall, Ceiling, CeilingTile; public Color? WallTint, CeilingTint; public float CeilingDim = 1f, WallDim = 1f, FloorGloss = 1f; }

        // 材質の名前は好きな順に ; で区切る（無ければ、その形の部品でいちばん多い材質）
        public static Theme ThemeFor(string id) => id switch
        {
            "office" => new Theme { Height = 4.0f, Intensity = 15f, CeilingTile = "SM_Ceiling_Grid_NN_01a4", Floor = "^Carpet$;(?i)carpet;(?i)floor", Wall = "^Wall_mtl$;(?i)wall", Ceiling = "^M_Ceiling_Grid$;(?i)ceiling" },
            "prison" => new Theme { Height = 3.8f, Intensity = 7.5f, CeilingDim = 0.5f, WallDim = 0.8f, FloorGloss = 0.35f, Light = new Color(0.92f, 0.96f, 1f), Floor = "(?i)concrete;(?i)tile;(?i)floor", Wall = "(?i)brick;(?i)concrete;(?i)wall", Ceiling = "(?i)ceiling;(?i)concrete" },
            "gallery" => new Theme { Height = 5.0f, Range = 12f, Intensity = 9f, WallTint = new Color(0.9f, 0.88f, 0.84f), CeilingTint = new Color(0.86f, 0.85f, 0.82f), Floor = "(?i)parquet;(?i)wood;(?i)marble;(?i)floor", Wall = "^wall$;^Wall_mtl$;(?i)wall", Ceiling = "(?i)ceiling" },
            "parking" => new Theme { Height = 3.6f, Light = new Color(0.88f, 0.95f, 1f), Floor = "(?i)asphalt;(?i)parking;(?i)concrete;(?i)floor", Wall = "^Type3_6m$;^Concrete_Wall$;(?i)concrete;(?i)wall", Ceiling = "(?i)concrete;(?i)ceiling;^Type3$" },
            _ => new Theme(),
        };

        public static void Clear()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null; Built = false; Plan = null;
            foreach (var g in _hidden) if (g != null) g.SetActive(true);
            _hidden.Clear();
            Walls = Lights = PropsWanted = PropsPlaced = 0; MaterialsUsed = "";
        }

        public static bool Has(string id) => BotPlans.For(id) != null;

        // マスの中心（行 0 が北 = z が大きい側）
        public static Vector3 CellPos(int x, int z) => Origin + new Vector3((x + 0.5f) * Cell, 0f, -(z + 0.5f) * Cell);
        static char At(int x, int z) => x < 0 || z < 0 || z >= Plan.Length || x >= Plan[z].Length ? '#' : Plan[z][x];

        // 組み立て（階ができてから 1 回）。templateY はゲームの階の床の高さ（家具の型を探す）
        public static void Build(string id, float floorY, BotLayouts.Layout lay)
        {
            Clear();
            Plan = BotPlans.For(id);
            if (Plan == null) return;
            var th = ThemeFor(id);
            Height = th.Height;
            Origin = new Vector3(Offset.x, floorY, Offset.z + Plan.Length * Cell);
            Id = id;
            _uvBase = new Vector3(0f, floorY, 0f);
            var mats = PickMaterials(th);
            if (th.WallTint.HasValue)
            {
                // 模様を外して色だけの壁にする（凹凸の模様は残す）
                var m = new Material(mats.wall); m.name = "FPSurvival kit wall";
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                m.mainTexture = null; m.color = th.WallTint.Value;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", th.WallTint.Value);
                mats.wall = m;
            }
            if (th.CeilingTint.HasValue && th.WallTint.HasValue)
            {
                // 色だけの壁と同じ材質。高い天井は光が届きにくいので少し自ら光らせる
                var m = new Material(mats.wall) { name = "FPSurvival kit ceiling" };
                if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", th.CeilingTint.Value * 0.35f); }
                mats.ceiling = m;
            }
            else if (th.CeilingTint.HasValue)
            {
                var m = new Material(mats.ceiling); m.name = "FPSurvival kit ceiling";
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                m.mainTexture = null; m.color = th.CeilingTint.Value;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", th.CeilingTint.Value);
                mats.ceiling = m;
            }
            // 模様はそのままで暗くする・床のつやを抑える（刑務所：白い天井と光る床で明るく平らに見えるため）
            Material Dim(Material src, float k, string nm)
            {
                var m = new Material(src) { name = nm };
                foreach (var prop in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(prop)) { var c = m.GetColor(prop); m.SetColor(prop, new Color(c.r * k, c.g * k, c.b * k, c.a)); }
                return m;
            }
            if (th.CeilingDim < 1f && mats.ceiling != null) mats.ceiling = Dim(mats.ceiling, th.CeilingDim, "FPSurvival kit ceiling");
            if (th.WallDim < 1f && mats.wall != null) mats.wall = Dim(mats.wall, th.WallDim, "FPSurvival kit wall");
            if (th.FloorGloss < 1f && mats.floor != null)
            {
                var m = new Material(mats.floor) { name = "FPSurvival kit floor" };
                foreach (var prop in new[] { "_Smoothness", "_Glossiness", "_GlossMapScale" }) if (m.HasProperty(prop)) m.SetFloat(prop, m.GetFloat(prop) * th.FloorGloss);
                mats.floor = m;
            }
            _root = new GameObject("FPSurvival kit " + id);
            int w = Plan[0].Length, h = Plan.Length;

            // 床と天井（6m 四方に分ける：明かりの数の上限が物ごとにあるので大きな 1 枚にしない）
            for (int z0 = 0; z0 < h; z0 += 4)
                for (int x0 = 0; x0 < w; x0 += 4)
                {
                    int x1 = Math.Min(w, x0 + 4), z1 = Math.Min(h, z0 + 4);
                    var a = Corner(x0, z1); var b = Corner(x1, z0);
                    Box("floor", new Vector3(a.x, floorY - 0.3f, a.z), new Vector3(b.x, floorY, b.z), mats.floor, true);
                    Box("ceiling", new Vector3(a.x, floorY + Height, a.z), new Vector3(b.x, floorY + Height + 0.3f, b.z), mats.ceiling, true);
                }
            // 天井板：元の階の天井の板を並べる（当たりなし）

            // 壁：同じ記号が横に続く所をまとめる（長さは 9m まで）
            foreach (var (c, lo, hi) in new[] { ('#', 0f, 1f), ('w', 0f, 0.31f), ('W', 0.69f, 1f), ('=', 0f, 0.33f), ('d', 0.75f, 1f) })
            {
                char src = c == 'W' ? 'w' : c;
                bool[,] used = new bool[w, h];
                for (int z = 0; z < h; z++)
                    for (int x = 0; x < w; x++)
                    {
                        if (At(x, z) != src || used[x, z]) continue;
                        // 1 マスの塊は外から見えない（周りが全部壁）なら作らない
                        if (src == '#' && Enumerable.Range(-1, 3).All(dx => Enumerable.Range(-1, 3).All(dz => At(x + dx, z + dz) == '#'))) { used[x, z] = true; continue; }
                        int x2 = x; while (x2 + 1 < w && At(x2 + 1, z) == src && !used[x2 + 1, z] && x2 + 1 - x < 6) x2++;
                        int z2 = z; while (z2 + 1 < h && z2 + 1 - z < 6 && Enumerable.Range(x, x2 - x + 1).All(xx => At(xx, z2 + 1) == src && !used[xx, z2 + 1])) z2++;
                        for (int zz = z; zz <= z2; zz++) for (int xx = x; xx <= x2; xx++) used[xx, zz] = true;
                        var a = Corner(x, z2 + 1); var b = Corner(x2 + 1, z);
                        float yl = floorY + (c == '=' ? 0f : lo * Height), yh = floorY + (c == '=' ? 1.05f : c == 'w' ? 1.0f : hi * Height);
                        if (c == 'W') yl = floorY + 2.2f;
                        if (c == 'd') yl = floorY + 2.4f;
                        Box(c == '=' ? "low wall" : c == 'd' ? "lintel" : c == '#' ? "wall" : "window", new Vector3(a.x, yl, a.z), new Vector3(b.x, yh, b.z), mats.wall, true);
                        Walls++;
                    }
            }
            // 幅木（壁の足元の濃い帯）と、出入口の枠
            var trim = new Material(mats.wall) { name = "FPSurvival kit trim" };
            trim.mainTexture = null; if (trim.HasProperty("_BaseMap")) trim.SetTexture("_BaseMap", null);
            trim.color = new Color(0.16f, 0.16f, 0.17f); if (trim.HasProperty("_BaseColor")) trim.SetColor("_BaseColor", new Color(0.16f, 0.16f, 0.17f));
            Trim = trim; _exposed = null;
            if (th.CeilingTile != null) CeilingTiles(th.CeilingTile, floorY, w, h);
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, z);
                    if (c == '#' || c == 'w' || c == '=' || c == 'x')
                    {
                        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            if (!Walkable(At(x + dx, z + dz))) continue;
                            var n = new Vector3(dx, 0f, -dz);
                            var face = CellPos(x, z) + n * (Cell / 2f);
                            var along = new Vector3(Mathf.Abs(n.z), 0f, Mathf.Abs(n.x)) * (Cell / 2f);
                            Box("skirting", face - along + Vector3.up * 0f, face + along + n * 0.025f + Vector3.up * 0.12f, trim, false);
                        }
                    }
                    else if (c == 'd')
                    {
                        // 通る向き：横に壁がある向きに直交（2 マス幅の出入口でも）
                        bool passZ = At(x - 1, z) == '#' || At(x + 1, z) == '#';
                        var side = passZ ? Vector3.right : Vector3.forward;
                        var depth = passZ ? Vector3.forward : Vector3.right;
                        foreach (var s in new[] { -1f, 1f })
                        {
                            var edge = CellPos(x, z) + side * s * (Cell / 2f);
                            Box("door frame", edge - side * s * 0.1f - depth * (Cell / 2f + 0.03f), edge + depth * (Cell / 2f + 0.03f) + Vector3.up * 2.4f, trim, false);
                        }
                        var c0 = CellPos(x, z);
                        Box("door frame", c0 - side * (Cell / 2f) - depth * (Cell / 2f + 0.03f) + Vector3.up * 2.3f, c0 + side * (Cell / 2f) + depth * (Cell / 2f + 0.03f) + Vector3.up * 2.4f, trim, false);
                    }
                    if (c == 'w')
                    {
                        // 窓枠：窓台・上枠・両端の柱。刑務所は鉄格子、ほかは真ん中に細い縦枠
                        bool passZ = Walkable(At(x, z - 1)) || Walkable(At(x, z + 1));
                        var side = passZ ? Vector3.right : Vector3.forward;
                        var depth = passZ ? Vector3.forward : Vector3.right;
                        var c0 = CellPos(x, z);
                        float d = Cell / 2f + 0.03f;
                        Box("window frame", c0 - side * (Cell / 2f) - depth * d + Vector3.up * 0.96f, c0 + side * (Cell / 2f) + depth * d + Vector3.up * 1.04f, trim, false);
                        Box("window frame", c0 - side * (Cell / 2f) - depth * d + Vector3.up * 2.16f, c0 + side * (Cell / 2f) + depth * d + Vector3.up * 2.22f, trim, false);
                        foreach (var s in new[] { -1, 1 })
                        {
                            int nx = passZ ? x + s : x, nz = passZ ? z : z - s;
                            if (At(nx, nz) == 'w') continue;
                            var edge = c0 + side * s * (Cell / 2f);
                            Box("window frame", edge - side * s * 0.08f - depth * d + Vector3.up * 1.0f, edge + depth * d + Vector3.up * 2.2f, trim, false);
                        }
                        if (id == "prison")
                            for (float u = -0.6f; u <= 0.61f; u += 0.15f)
                                Box("bars", c0 + side * (u - 0.012f) - depth * 0.02f + Vector3.up * 1.04f, c0 + side * (u + 0.012f) + depth * 0.02f + Vector3.up * 2.16f, trim, false);
                        else
                            Box("window frame", c0 - side * 0.025f - depth * 0.02f + Vector3.up * 1.04f, c0 + side * 0.025f + depth * 0.02f + Vector3.up * 2.16f, trim, false);
                    }
                }

            _lampT = FindLamp(floorY);
            BotMatch.Log($"kit lamp fixture: {(_lampT != null ? _lampT.name + " " + Size(_lampT).ToString("F1") : "none (plain panel)")}");
            // 明かり：4 マスごと（床のマスの上だけ）
            for (int z = 2; z < h; z += 4)
                for (int x = 2; x < w; x += 4)
                {
                    int fx = x, fz = z;
                    bool found = Walkable(At(fx, fz));
                    for (int dx = -1; dx <= 1 && !found; dx++)
                        for (int dz = -1; dz <= 1 && !found; dz++)
                            if (Walkable(At(x + dx, z + dz))) { fx = x + dx; fz = z + dz; found = true; }
                    if (!found) continue;
                    Lamp(CellPos(fx, fz) + Vector3.up * (Height - 0.08f), th);
                }

            // 出現地点と出口
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, z);
                    if (c == 'A') AllySpawn = CellPos(x, z);
                    else if (c == 'E') EnemySpawn = CellPos(x, z);
                    else if (c == 'x')
                    {
                        // 出口の扉：壁のマスの、床に面した側
                        var into = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d => Walkable(At(x + d.Item1, z + d.Item2)));
                        ExitDir = new Vector3(into.Item1, 0f, -into.Item2);
                        ExitPos = CellPos(x, z) + ExitDir * (Cell / 2f + 0.15f);
                        ExitVisual(ExitPos, ExitDir);
                    }
                }

            // 家具（遮蔽物）：設計の l・t の所に、その階の家具を複製
            var spots = new List<(Vector3, char, bool)>();
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    char c = At(x, z);
                    if (c != 'l' && c != 't') continue;
                    // 長い方は、通れる向き（両隣が床の向き）に合わせる
                    bool alongZ = Walkable(At(x, z - 1)) && Walkable(At(x, z + 1)) && !(Walkable(At(x - 1, z)) && Walkable(At(x + 1, z)));
                    spots.Add((CellPos(x, z), c == 'l' ? 'L' : 'T', alongZ));
                }
            PropsWanted = spots.Count;
            Physics.SyncTransforms();
            bool decor = false;
            try { decor = BotDecor.Build(id, _root, Plan, floorY, Height); }
            catch (Exception e) { BotMatch.Log("kit decor failed: " + e); }
            if (decor) { BotArena.Clear(); PropsWanted = BotDecor.CoverWanted; PropsPlaced = BotDecor.CoverPlaced; }
            else if (lay != null) PropsPlaced = BotArena.PlaceKitProps(lay.Props, spots, floorY, floorY);

            if (!decor) try { Dress(floorY); } catch (Exception e) { BotMatch.Log("kit dressing failed: " + e); }

            // ゲームの階は隠す（遠くにあって見えないが、描く手間を省く）
            var gl = GameObject.Find("GeneratedLevel");
            if (gl != null) for (int i = 0; i < gl.transform.childCount; i++) { var c = gl.transform.GetChild(i).gameObject; if (c.activeSelf) { c.SetActive(false); _hidden.Add(c); } }

            Bake(id);
            Built = true;
            BotMatch.Log($"kit '{id}' built at {Origin:F0}: {w}x{h} cells, height {Height}, walls {Walls}, lights {Lights}, props {PropsPlaced}/{PropsWanted}, materials {MaterialsUsed}, ally {AllySpawn:F1}, enemy {EnemySpawn:F1}, exit {ExitPos:F1}");
        }

        static void CeilingTiles(string name, float fy, int w, int h)
        {
            var gl = GameObject.Find("GeneratedLevel");
            Transform tile = null;
            if (gl != null) foreach (var tr in gl.GetComponentsInChildren<Transform>()) if (tr != null && BaseName(tr.name) == name && tr.GetComponentInChildren<Renderer>() != null) { tile = tr; break; }
            if (tile == null) { BotMatch.Log($"kit ceiling tile '{name}' not on this floor"); return; }
            var s = Size(tile);
            float step = Mathf.Max(1f, Mathf.Max(s.x, s.z));
            int n = 0;
            for (float z = 0f; z < h * Cell; z += step)
                for (float x = 0f; x < w * Cell; x += step)
                {
                    // 吊り天井は部屋だけ（受付・執務室・ラウンジ・倉庫は配管の見える天井）
                    var zs = BotPlans.ZonesFor(Id);
                    int cx = Mathf.Clamp((int)((x + step / 2f) / Cell), 0, w - 1), cz = Mathf.Clamp((int)((z + step / 2f) / Cell), 0, h - 1);
                    if (zs != null && "SOLPC".IndexOf(zs[cz][cx]) >= 0)
                    {
                        // 配管の見える天井：濃い灰色に塗った天井板（元の階の吹き抜け天井のように暗く）
                        if (_exposed == null && Trim != null)
                        {
                            _exposed = new Material(Trim) { name = "FPSurvival kit exposed ceiling" };
                            var col = new Color(0.1f, 0.1f, 0.11f); _exposed.color = col; if (_exposed.HasProperty("_BaseColor")) _exposed.SetColor("_BaseColor", col);
                        }
                        if (_exposed != null)
                        {
                            var p0 = Origin + new Vector3(x, Height - 0.02f, -z); var p1 = Origin + new Vector3(Mathf.Min(x + step, w * Cell), Height, -Mathf.Min(z + step, h * Cell));
                            Box("exposed ceiling", p0, p1, _exposed, false);
                        }
                        continue;
                    }
                    var c = Object.Instantiate(tile.gameObject, tile.position, tile.rotation);
                    c.name = "FPSurvival kit ceiling tile";
                    foreach (var mb in c.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) Object.Destroy(mb);
                    foreach (var col in c.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
                    foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    c.SetActive(true);
                    c.transform.SetParent(_root.transform, true);
                    var sz = Size(c.transform, out var cc);
                    var target = Origin + new Vector3(x + step / 2f, Height - sz.y / 2f - 0.01f, -(z + step / 2f));
                    c.transform.position += target - cc;
                    n++;
                }
            BotMatch.Log($"kit ceiling tiles '{name}' x{n} (step {step:0.00})");
        }

        public static bool Walkable(char c) => c == '.' || c == 'd' || c == 'A' || c == 'E' || c == 'l' || c == 't';
        static Vector3 Corner(int x, int z) => Origin + new Vector3(x * Cell, 0f, -z * Cell);

        // 箱（見た目と当たり）。模様は世界の座標で 3m ごとに繰り返す（伸ばしても模様が伸びない）
        internal static void Box(string name, Vector3 a, Vector3 b, Material mat, bool collide)
        {
            var min = Vector3.Min(a, b); var max = Vector3.Max(a, b);
            var size = max - min; if (size.x < 0.01f || size.y < 0.01f || size.z < 0.01f) return;
            var go = new GameObject("FPSurvival kit " + name);
            go.transform.SetParent(_root.transform, false);
            go.transform.position = (min + max) / 2f;
            go.isStatic = false;
            var mesh = BoxMesh(size, go.transform.position, 3f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (collide) { var bc = go.AddComponent<BoxCollider>(); bc.size = size; }
            else mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 _uvBase;
        static Mesh BoxMesh(Vector3 s, Vector3 c, float tile)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var tri = new List<int>();
            var h = s / 2f;
            void Face(Vector3 normal, Vector3 u, Vector3 vv)
            {
                // u・vv は面の向きの半分の長さを持つ
                int i = v.Count;
                var center = Vector3.Scale(normal, h);
                var corners = new[] { center - u - vv, center + u - vv, center + u + vv, center - u + vv };
                foreach (var p in corners)
                {
                    v.Add(p); n.Add(normal);
                    var wp = p + c - _uvBase;   // 模様の高さは床から測る
                    Vector2 t = Mathf.Abs(normal.y) > 0.5f ? new Vector2(wp.x, wp.z) : Mathf.Abs(normal.x) > 0.5f ? new Vector2(wp.z, wp.y) : new Vector2(wp.x, wp.y);
                    uv.Add(t / tile);
                }
                // 外向きが表になる並び
                // Unity は時計回りが表：外積が外向きなら 0-1-2 の順が表
                if (Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), normal) > 0f) tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            Face(Vector3.up, new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z));
            Face(Vector3.down, new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z));
            Face(Vector3.right, new Vector3(0, 0, h.z), new Vector3(0, h.y, 0));
            Face(Vector3.left, new Vector3(0, 0, h.z), new Vector3(0, h.y, 0));
            Face(Vector3.forward, new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0));
            Face(Vector3.back, new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0));
            var m = new Mesh();
            m.vertices = v.ToArray(); m.normals = n.ToArray(); m.uv = uv.ToArray(); m.triangles = tri.ToArray();
            m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        static Transform _lampT;
        static Material _exposed;
        static void Lamp(Vector3 p, Theme th)
        {
            var go = new GameObject("FPSurvival kit lamp");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = p;
            // 元の階と同じく、下向きのスポットライト（柔らかい影あり）で床と壁に光だまりを作る。弱い点光源で隅を真っ暗にしない
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot; l.spotAngle = 135f; l.innerSpotAngle = 70f; l.range = Height + 4f; l.color = th.Light;
            l.intensity = th.Intensity * 1.6f;
            l.shadows = LightShadows.Soft; l.shadowStrength = 0.85f; l.shadowBias = 0.04f; l.shadowNormalBias = 0.3f;
            var fill = new GameObject("FPSurvival kit lamp fill");
            fill.transform.SetParent(go.transform, false);
            fill.transform.localPosition = Vector3.forward * 0.6f;   // 少し下（ライトの向き＝下）
            var fl = fill.AddComponent<Light>();
            fl.type = LightType.Point; fl.range = th.Range; fl.color = th.Light; fl.shadows = LightShadows.None; fl.intensity = th.Intensity * 0.18f;
            if (_lampT != null)
            {
                // 元からある天井の照明器具を複製して、天井に付ける
                var c = Object.Instantiate(_lampT.gameObject, _lampT.position, _lampT.rotation);
                c.name = "FPSurvival kit lamp fixture";
                foreach (var mb in c.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null && !mb.GetIl2CppType().FullName.Contains("VolumetricLight")) Object.Destroy(mb);
                foreach (var cl in c.GetComponentsInChildren<Collider>(true)) Object.Destroy(cl);
                foreach (var ll in c.GetComponentsInChildren<Light>(true)) ll.shadows = LightShadows.None;
                c.SetActive(true);
                c.transform.SetParent(go.transform, true);
                foreach (var ll in c.GetComponentsInChildren<Light>(true)) ll.enabled = false;   // 明かりはこちらのスポットに任せる
                var b = Size(c.transform, out var center);
                c.transform.position += new Vector3(p.x - center.x, Origin.y + Height - (center.y + b.y / 2f) - 0.01f, p.z - center.z);
            }
            else
            {
                var panel = new GameObject("FPSurvival kit lamp panel");
                panel.transform.SetParent(go.transform, false);
                panel.transform.position = p + Vector3.up * 0.03f;
                panel.transform.rotation = Quaternion.identity;
                panel.AddComponent<MeshFilter>().sharedMesh = BoxMesh(new Vector3(1.2f, 0.05f, 0.6f), panel.transform.position, 3f);
                panel.AddComponent<MeshRenderer>().sharedMaterial = LampMaterial(th);
            }
            Lights++;
        }

        static Vector3 Size(Transform t) => Size(t, out _);
        static Vector3 Size(Transform t, out Vector3 center)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => r != null && r.GetIl2CppType().Name != "ParticleSystemRenderer").ToArray();
            if (rs.Length == 0) { center = t.position; return Vector3.zero; }
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            center = b.center; return b.size;
        }

        static string BaseName(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
        static bool Like(string n, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(n, pattern);

        // 元からある天井の照明器具：明かりを持ち、天井近くにある、小さめのまとまり（いちばん多く使われている物）
        static Transform FindLamp(float fy)
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return null;
            var cands = new List<Transform>();
            foreach (var l in gl.GetComponentsInChildren<Light>())
            {
                // 明かりから親へたどって、見た目を持つ一番大きいまとまり（大きすぎない所まで）
                Transform best = null;
                for (var t = l.transform; t != null && t.parent != null && t.parent != gl.transform; t = t.parent)
                {
                    var s = Size(t);
                    if (s == Vector3.zero) continue;
                    if (s.y > 1.2f || Mathf.Max(s.x, s.z) > 2.6f || t.GetComponentsInChildren<Light>().Length > 2) break;
                    best = t;
                }
                if (best == null) continue;
                var bs = Size(best, out var bc);
                if (bc.y + bs.y / 2f < fy + 2.3f) continue;
                if (Like(best.name, "(?i)spawn|enemy|door|elevator|exit|emergency")) continue;
                cands.Add(best);
            }
            return cands.GroupBy(c => BaseName(c.name)).OrderByDescending(g => g.Count()).FirstOrDefault()?.First();
        }

        // 飾り：壁に掛ける物（絵・時計など、元の階にある物）と、壁際の小物（植木・ごみ箱・箱など）
        const string HangNames = "(?i)painting|picture|poster|clock|board|map|calendar";
        static void Dress(float fy)
        {
            int w = Plan[0].Length, h = Plan.Length;
            var gl = GameObject.Find("GeneratedLevel");
            // 壁に掛ける物の候補：薄い物で、壁の高さにあり、元の向き（どちら側が壁か）が分かる物
            var hang = new List<(Transform t, Vector3 back)>(); var names = new HashSet<string>();
            if (gl != null)
                foreach (var r in gl.GetComponentsInChildren<Renderer>())
                {
                    if (hang.Count >= 10) break;
                    var tr = r.transform;
                    if (tr.parent != null && tr.parent.parent != gl.transform && Like(tr.parent.name, HangNames)) tr = tr.parent;
                    if (!Like(tr.name, HangNames)) continue;
                    var s = Size(tr, out var c);
                    float thin = Mathf.Min(s.x, s.z), wide = Mathf.Max(s.x, s.z);
                    if (thin > 0.15f || wide < 0.3f || wide > 2.4f || s.y < 0.25f || s.y > 2.0f || c.y < fy + 0.8f || c.y > fy + 2.6f) continue;
                    if (!names.Add(BaseName(tr.name))) continue;
                    var axis = s.x < s.z ? Vector3.right : Vector3.forward;
                    Vector3? back = null;
                    foreach (var d in new[] { axis, -axis })
                        if (Physics.Raycast(c, d, out var hit, 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(tr)) { back = d; break; }
                    if (back.HasValue) hang.Add((tr, back.Value));
                }
            var small = BotArena.Pool(0.3f, 1.9f, 0.15f, 1.3f, fy);
            BotMatch.Log($"kit dressing: wall items {hang.Count} [{string.Join(", ", hang.Select(x => x.t.name))}], small items {small.Count} [{string.Join(", ", small.Select(x => x.name))}]");
            int hung = 0, put = 0;
            var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    if (At(x, z) != '.') continue;
                    // 出入口・窓・出現地点の隣は空ける
                    bool nearOpening = false;
                    foreach (var (ax, az) in dirs) if ("dwxAE".IndexOf(At(x + ax, z + az)) >= 0) nearOpening = true;
                    if (nearOpening) continue;
                    foreach (var (dx, dz) in dirs)
                    {
                        if (At(x + dx, z + dz) != '#') continue;
                        var wallDir = new Vector3(dx, 0f, -dz);
                        var face = CellPos(x, z) + wallDir * (Cell / 2f);
                        int hsh = BotArena.Hash(face);
                        if (hang.Count > 0 && hsh % 6 == 0)
                        {
                            var (tt, back) = hang[hsh / 6 % hang.Count];
                            var rot = Quaternion.FromToRotation(back, wallDir) * tt.rotation;
                            var cl = Object.Instantiate(tt.gameObject, tt.position, rot);
                            cl.name = "FPSurvival kit wall item";
                            foreach (var mb in cl.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) Object.Destroy(mb);
                            foreach (var col in cl.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
                            cl.SetActive(true);
                            cl.transform.SetParent(_root.transform, true);
                            var s = Size(cl.transform, out var cc);
                            float thick = Mathf.Abs(wallDir.x) > 0.5f ? s.x : s.z;
                            Size(tt, out var oc);
                            var target = face - wallDir * (thick / 2f + 0.01f);
                            target.y = fy + Mathf.Clamp(oc.y - fy, 1.2f, 2.0f);
                            cl.transform.position += target - cc;
                            hung++;
                        }
                        else if (small.Count > 0 && hsh % 9 == 4)
                        {
                            var st = small[hsh / 9 % small.Count];
                            if (BotArena.PlaceDressing(st, face - wallDir * 0.45f, Mathf.Abs(wallDir.x) > 0.5f, fy)) put++;
                        }
                        break;
                    }
                }
            BotMatch.Log($"kit dressing placed: {hung} on walls, {put} small items");
        }

        static Material _lampMat, _exitMat;
        static Material Emissive(Color c, float power)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh);
            m.color = c * power;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            return m;
        }
        static Material LampMaterial(Theme th) => _lampMat != null ? _lampMat : (_lampMat = Emissive(Color.Lerp(th.Light, Color.white, 0.5f), 1f));

        // 出口：壁に扉の形の板と、緑の明かり（調べると終了：Arena の出口と同じ仕組み）
        static void ExitVisual(Vector3 p, Vector3 dir)
        {
            var door = new GameObject("FPSurvival kit exit door");
            door.transform.SetParent(_root.transform, false);
            var side = Vector3.Cross(Vector3.up, dir);
            var c = p + Vector3.up * 1.15f - dir * 0.1f;
            door.transform.position = c;
            var size = new Vector3(Mathf.Abs(side.x) * 1.6f + Mathf.Abs(dir.x) * 0.1f, 2.3f, Mathf.Abs(side.z) * 1.6f + Mathf.Abs(dir.z) * 0.1f);
            door.AddComponent<MeshFilter>().sharedMesh = BoxMesh(size, c, 3f);
            door.AddComponent<MeshRenderer>().sharedMaterial = _exitMat != null ? _exitMat : (_exitMat = Emissive(new Color(0.15f, 0.55f, 0.25f), 1f));
            var lg = new GameObject("FPSurvival kit exit light");
            lg.transform.SetParent(_root.transform, false);
            lg.transform.position = p + Vector3.up * 2.6f + dir * 0.4f;
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 5f; l.intensity = 2f; l.color = new Color(0.3f, 1f, 0.45f); l.shadows = LightShadows.None;
        }

        // 材質：その階の部品のうち、形（平らな床・薄い壁・天井）が合う物の材質から、好きな名前の順に。無ければいちばん多い物
        static (Material floor, Material wall, Material ceiling) PickMaterials(Theme th)
        {
            var gl = GameObject.Find("GeneratedLevel");
            var rs = gl != null ? gl.GetComponentsInChildren<MeshRenderer>(true).Where(r => r != null && r.sharedMaterial != null).ToList() : new List<MeshRenderer>();
            Material Pick(string what, Func<Bounds, bool> shape, string prefs, Color fallback)
            {
                var cands = rs.Where(r => shape(r.bounds)).Select(r => r.sharedMaterial).GroupBy(m => m.name).OrderByDescending(g => g.Count()).ToList();
                BotMatch.Log($"kit {what} materials: " + string.Join(", ", cands.Take(8).Select(g => $"{g.Key} x{g.Count()}")));
                foreach (var pref in prefs.Split(';'))
                {
                    var re = new System.Text.RegularExpressions.Regex(pref);
                    var g = cands.FirstOrDefault(c => re.IsMatch(c.Key));
                    if (g != null) { MaterialsUsed += $"{what}={g.Key} "; return g.First(); }
                }
                if (cands.Count > 0) { MaterialsUsed += $"{what}={cands[0].Key}(most) "; return cands[0].First(); }
                MaterialsUsed += $"{what}=plain ";
                var m2 = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); m2.color = fallback;
                return m2;
            }
            float fy = Refs.Fps != null ? Refs.Fps.transform.position.y : 1f;
            var floor = Pick("floor", b => b.size.y < 0.15f && Mathf.Min(b.size.x, b.size.z) > 1.4f && Mathf.Abs(b.max.y - fy) < 0.3f, th.Floor, new Color(0.45f, 0.45f, 0.45f));
            var wall = Pick("wall", b => b.size.y > 2.3f && Mathf.Min(b.size.x, b.size.z) < 0.4f && Mathf.Max(b.size.x, b.size.z) > 1.4f, th.Wall, new Color(0.7f, 0.7f, 0.68f));
            var ceil = Pick("ceiling", b => b.size.y < 0.4f && Mathf.Min(b.size.x, b.size.z) > 1f && b.min.y > fy + 2.3f, th.Ceiling, new Color(0.8f, 0.8f, 0.8f));
            return (floor, wall, ceil);
        }

        // ナビメッシュ：この地図の範囲の当たりから作る（ゲームの階のナビメッシュの設定を借りる）
        static void Bake(string id)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var src = Object.FindObjectsOfType<Unity.AI.Navigation.NavMeshSurface>().FirstOrDefault();
            var s = _root.AddComponent<Unity.AI.Navigation.NavMeshSurface>();
            if (src != null) { s.agentTypeID = src.agentTypeID; s.layerMask = src.layerMask; }
            s.collectObjects = Unity.AI.Navigation.CollectObjects.Volume;
            s.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            int w = Plan[0].Length, h = Plan.Length;
            var center = Origin + new Vector3(w * Cell / 2f, Height / 2f, -h * Cell / 2f);
            _root.transform.position = Vector3.zero;
            s.center = center; s.size = new Vector3(w * Cell + 2f, Height + 2f, h * Cell + 2f);
            try { s.BuildNavMesh(); }
            catch (Exception e) { BotMatch.Log($"kit navmesh failed: {e.Message}"); }
            BotMatch.Log($"kit navmesh baked in {sw.ElapsedMilliseconds} ms (agent {s.agentTypeID}, layers {s.layerMask.value})");
        }
    }
}
