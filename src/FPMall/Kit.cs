using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppDungeonArchitect.Builders.Snap;
using Il2CppDungeonArchitect.Frameworks.Snap;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // モールの部品の組（作り直し版、docs/rework）。
    //   部品は実行時に作り、見えない置き場（DontDestroyOnLoad、非表示）に置いておく。ゲームの生成器がこれを複製して階を組む。
    //   部品の根は床の中心（y = 0 が床）。つなぎ目は壁の上、床の高さ、外向き（ゲームの部屋のつなぎ目の複製）。
    //   使われなかったつなぎ目の開口は "plug"（壁・シャッター）で塞ぐ（Compose が、つながったつなぎ目の plug を消す）
    //   オフィスの文法（GraphProbe で確認、毎回 14 部屋）：
    //     Insert・ElevatorSpace（開始のエレベーターの箱）→ Reception（開始部屋）→ Corridor_Straight → Corridor ×3（Office_Medium ×3、Office_Thin ×3 が枝）→ End（出口のエレベーター部屋）
    //   割り当て（5-1）：Reception = 開始 2、Corridor_Straight = 吹き抜け 2（毎回 1 つ出る）、Corridor = 大通路 6 ＋工事 3、
    //     Office_Medium = 店 7 種×2 ＋工事 5 ＋境界 4、Office_Thin = バックヤード 8。Insert・ElevatorSpace・End はゲームの物のまま
    public static partial class Kit
    {
        public enum Zone { Mall, Works, Back }
        public enum Side { N, S, E, W }

        static GameObject _holder;
        static GameObject _conTemplate, _elevatorCon, _lootTemplate, _spawnerTemplate, _doorTemplate;
        static Bounds _doorBounds; static bool _doorAlongZ;
        static readonly List<GameObject> _chanceTemplates = new();
        public static GameObject LootTemplate => _lootTemplate;
        public static IReadOnlyList<GameObject> ChanceTemplates => _chanceTemplates;
        public static readonly Dictionary<string, List<GameObject>> ByCategory = new();
        public static int Builds;   // 部品を実際に作った回数（ラン中に作っていないことの確認用）
        public static bool Ready => _holder != null && ByCategory.Count > 0 && _built; static bool _built; public static bool Failed;
        public static int LootPoints, Spawners, ChanceItems, Lights;

        static readonly System.Diagnostics.Stopwatch _roomWatch = new();
        static readonly Dictionary<string, long> _stageMs = new();
        internal static void Stage(string n, Action a) { var w = System.Diagnostics.Stopwatch.StartNew(); a(); _stageMs[n] = (_stageMs.TryGetValue(n, out var v) ? v : 0) + w.ElapsedMilliseconds; }
        public static bool Build(SnapConfig office) { if (!Ready) try { Slice.Drain(BuildSteps(office)); } finally { Lib.FlushLater(); } return Ready; }
        // 進み具合（0〜1）：部屋ごと・段階ごとの時間の割合（2026-12-17 に測った重み）で数える
        public static float Progress { get; private set; }
        static float _done; public static readonly List<(string k, long ms)> Pieces = new(); static readonly System.Diagnostics.Stopwatch _piece = new();
        static void Tick(string k) { long ms = _piece.ElapsedMilliseconds; _piece.Restart(); Pieces.Add((k, ms)); _done += KitWeights.Of(k); Progress = Mathf.Clamp01(_done / KitWeights.Total); }
        // 2026-12-17：ロード画面のゲージが動くように、区切りながら作る（yield return null ＝ 区切って良い所）
        public static System.Collections.IEnumerator BuildSteps(SnapConfig office)
        {
            if (Ready) yield break;
            Lib.Building = true; _done = 0f; Progress = 0f; Pieces.Clear(); _piece.Restart();
            Builds++;
            var buildWatch = System.Diagnostics.Stopwatch.StartNew();
            var mods = office.Modules.Where(m => m?.module != null).ToList();
            var clean = mods.Select(m => m.module).FirstOrDefault(m => m.name == "Room_Clean");
            var con = clean?.GetComponentsInChildren<SnapConnection>(true).FirstOrDefault();
            SnapConnection elev = null;
            foreach (var m in mods) if (m.category == "Reception" && elev == null) foreach (var c in m.module.GetComponentsInChildren<SnapConnection>(true)) if (c.category == "Elevator") { elev = c; break; }
            if (con == null || elev == null) { Main.Log($"kit: no connection template (generic {con != null}, elevator {elev != null})"); yield break; }
            _holder = new GameObject("FPMall kit"); _holder.SetActive(false); Object.DontDestroyOnLoad(_holder); Lib.KitHolder = _holder;
            _conTemplate = Object.Instantiate(con.gameObject, _holder.transform); _conTemplate.name = "FPMall connection";
            // 事務所のガラス扉・壁の見た目は使わない（店の口は自前の開口とふた）。つなぎ目の情報だけ残す
            {
                var sc = _conTemplate.GetComponent<SnapConnection>();
                var kids = new List<GameObject>(); for (int i = 0; i < _conTemplate.transform.childCount; i++) kids.Add(_conTemplate.transform.GetChild(i).gameObject);
                Main.Log($"kit: connection template children {string.Join(", ", kids.Select(k => k.name))}");
                foreach (var k in kids) Object.DestroyImmediate(k);
                // 生成器は扉・壁のオブジェクトを使うので、空のオブジェクトを差す（null だと階が作れない）
                if (sc != null)
                {
                    var door = new GameObject("door"); door.transform.SetParent(_conTemplate.transform, false);
                    var wall = new GameObject("wall"); wall.transform.SetParent(_conTemplate.transform, false);
                    sc.doorObject = door; sc.wallObject = wall; sc.oneWayDoorObject = door; if (sc.lockedDoors != null && sc.lockedDoors.Length > 0) sc.lockedDoors = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SnapConnectionLockedDoorInfo>(0);
                }
            }
            _elevatorCon = Object.Instantiate(elev.gameObject, _holder.transform); _elevatorCon.name = "FPMall elevator connection";
            var chances = new List<LootableChanceItems>();
            Material glass = null;
            foreach (var m in mods.Select(x => x.module))
            {
                if (_lootTemplate == null) { var l = m.GetComponentInChildren<LootSpawnPoint>(true); if (l != null) _lootTemplate = l.gameObject; }
                if (_spawnerTemplate == null) { var sp = m.GetComponentInChildren<EnemySpawner>(true); if (sp != null) _spawnerTemplate = sp.gameObject; }
                foreach (var c in m.GetComponentsInChildren<LootableChanceItems>(true)) chances.Add(c);
                if (glass == null)
                    foreach (var r in m.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var sm = r.sharedMaterial;
                        if (sm != null && sm.renderQueue >= 2900 && sm.shader != null && sm.shader.name.Contains("Universal Render Pipeline/Lit") && sm.name.ToLower().Contains("glass")) { glass = sm; break; }
                    }
            }
            if (BalProbe.On) { BalProbe.Settings(); BalProbe.Scan("vanilla modules", mods.Select(x => x.module)); }
            if (Play2Probe.On) Play2Probe.Run(mods.Select(x => x.module));
            FindDoor(mods.Select(x => x.module));
            foreach (var n in new[] { "SM_Office_Drawer01", "FileCabinet_01", "SM_Office_Drawer06" })
            {
                LootableChanceItems hit = null;
                foreach (var c in chances) if (c != null && c.gameObject.name.StartsWith(n)) { hit = c; break; }
                if (hit != null) _chanceTemplates.Add(hit.gameObject);
            }
            // play3：本編の部品（階の部屋）を元にしていたため、ハブに戻ると壊れ、2 回目のランから漁る家具・湧き位置・特殊部隊の処理が止まった（調節のラン）
            //   → 自分の入れ物（DontDestroyOnLoad、非表示）に写しを取ってそれを使う
            GameObject Keep(GameObject src, string nm) { if (src == null) return null; var c = Object.Instantiate(src, _holder.transform); c.name = nm; return c; }
            _lootTemplate = Keep(_lootTemplate, "FPMall loot template"); _spawnerTemplate = Keep(_spawnerTemplate, "FPMall spawner template");
            for (int i = 0; i < _chanceTemplates.Count; i++) _chanceTemplates[i] = Keep(_chanceTemplates[i], _chanceTemplates[i].name);
            var matBase = clean.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.shader != null && m.shader.name.Contains("Universal Render Pipeline/Lit"))
                    ?? clean.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
            Lib.Init(matBase, glass);
            if (Environment.GetEnvironmentVariable("FP_MALL_NOPROBE") != "1")
                foreach (var rp in Resources.FindObjectsOfTypeAll<ReflectionProbe>())
                {
                    if (rp == null || rp.name.StartsWith("FPMall")) continue;
                    var tx = rp.bakedTexture ?? rp.customBakedTexture; if (tx != null) { Lib.ProbeTex = tx; break; }
                }
            Main.Log($"kit sources: loot {_lootTemplate != null}, spawner {_spawnerTemplate != null}, chance {_chanceTemplates.Count} ({string.Join(", ", _chanceTemplates.Select(c => c.name + " '" + c.GetComponent<LootableChanceItems>()?.Name + "' layer " + c.layer))}), material '{matBase?.name}', glass '{glass?.name}', probe '{Lib.ProbeTex?.name}'");

            _stageMs["setup"] = buildWatch.ElapsedMilliseconds; _sinceAdd.Restart(); Tick("setup"); yield return null;
            // ---- 部品（5-1） ----
            if (Patterns)
            {
                // 部屋パターン（REBUILD_REQUEST、2026-12-05）：第 7 回の採点で平均 3.67 以上だった部屋を採用（9 種・25 部屋）。docs/rework/pattern_list.md
                yield return Make("Reception", () => StartRoom("Start_Lobby", 0)); yield return Make("Reception", () => StartRoom("Start_Service", 1));
                yield return Make("Corridor_Straight", () => AtriumA("Atrium_Skylight"));
                yield return Make("Corridor", () => MallHall("Mall_Straight", 0)); yield return Make("Corridor", () => MallHall("Mall_Long", 1)); yield return Make("Corridor", () => MallHall("Mall_Corner", 2));
                yield return Make("Corridor", () => MallHall("Mall_Tee", 3)); yield return Make("Corridor", () => MallHall("Mall_Plaza", 4));
                yield return Make("Corridor", () => WorksFloor("Works_StripFloor", 1)); yield return Make("Corridor", () => WorksFloor("Works_ScaffoldVoid", 2));
                foreach (var t in new[] { "Apparel", "Bank", "Outdoor" }) { yield return Make("Office_Medium", () => Shop("Shop_" + t + "_A", t, 0)); yield return Make("Office_Medium", () => Shop("Shop_" + t + "_B", t, 1)); }
                yield return Make("Office_Medium", () => Shop("Shop_Electronics_A", "Electronics", 0));
                yield return Make("Office_Medium", () => WorksRoom("Works_Partition", 0)); yield return Make("Office_Medium", () => WorksRoom("Works_Materials", 1));
                foreach (var (n, k) in new[] { ("Back_Hall", 0), ("Back_Dock", 1), ("Back_Storage", 2), ("Back_Machine", 3), ("Back_Security", 4), ("Back_Locker", 7) }) yield return Make("Office_Thin", () => BackRoom(n, k));
            }
            else
            {
                Add("Reception", StartRoom("Start_Lobby", 0)); Add("Reception", StartRoom("Start_Service", 1));
                Add("Corridor_Straight", AtriumA("Atrium_Skylight")); Add("Corridor_Straight", AtriumB("Atrium_Collapsed"));
                Add("Corridor", MallHall("Mall_Straight", 0)); Add("Corridor", MallHall("Mall_Long", 1)); Add("Corridor", MallHall("Mall_Corner", 2));
                Add("Corridor", MallHall("Mall_Tee", 3)); Add("Corridor", MallHall("Mall_Plaza", 4)); Add("Corridor", MallHall("Mall_FoodHall", 5));
                Add("Corridor", WorksFloor("Works_FrameFloor", 0)); Add("Corridor", WorksFloor("Works_StripFloor", 1)); Add("Corridor", WorksFloor("Works_ScaffoldVoid", 2));
                foreach (var t in Compose.ShopTypes) { Add("Office_Medium", Shop("Shop_" + t + "_A", t, 0)); Add("Office_Medium", Shop("Shop_" + t + "_B", t, 1)); }
                Add("Office_Medium", WorksRoom("Works_Partition", 0)); Add("Office_Medium", WorksRoom("Works_Materials", 1)); Add("Office_Medium", WorksRoom("Works_SiteOffice", 2));
                Add("Office_Medium", WorksRoom("Works_Gutted", 3)); Add("Office_Medium", WorksRoom("Works_Demolition", 4));
                Add("Office_Medium", Border("Border_Hoarding", 0)); Add("Office_Medium", Border("Border_Shutter", 1)); Add("Office_Medium", Border("Border_StaffDoor", 2)); Add("Office_Medium", Border("Border_Sheeting", 3));
                foreach (var (n, k) in new[] { ("Back_Hall", 0), ("Back_Dock", 1), ("Back_Storage", 2), ("Back_Machine", 3), ("Back_Security", 4), ("Back_Toilet", 5), ("Back_Stairs", 6), ("Back_Locker", 7) }) Add("Office_Thin", BackRoom(n, k));
            }
            Main.Log($"kit built: {string.Join(", ", ByCategory.Select(kv => $"{kv.Key} x{kv.Value.Count}"))}; loot points {LootPoints}, spawners {Spawners}, chance {ChanceItems}, lights {Lights}; textures {Lib.Textures}, materials {Lib.Materials}, meshes {Lib.Meshes}, models {Lib.Models}, decals {Lib.Decals}, props {Lib.Props} (missing {Lib.PropMiss}), swapped {Lib.Swapped}, packed parts {Lib.PackedUsed} (pack files {MallPack.Loaded})");
            if (Patterns) Main.Log($"kit patterns: fill baked {FillBaked}, tiles hinged {TilesHinged}, litter cut {LitterCut}, yaw snapped {YawSnapped}, repeats cut {RepeatsCut}, retextured {Retextured}, lone moved {LoneMoved} removed {LoneRemoved}, small moved {SmallMoved} removed {SmallRemoved}, wall lined {WallLined}, far small cut {SmallCut} capped {SmallCapped}, banned {BannedCut}, cover added {CoverAdded} unsolved {CoverUnsolved}");
            if (Lib.Missing.Count > 0) Main.Log("kit missing: " + string.Join(", ", Lib.Missing.Distinct()));
            Main.Log($"[time] kit build {buildWatch.ElapsedMilliseconds} ms: textures {Lib.TexWatch.ElapsedMilliseconds}, meshes {Lib.MeshWatch.ElapsedMilliseconds}, room passes {string.Join(", ", _stageMs.Select(kv => kv.Key + " " + kv.Value))}");
            Lib.FlushLater(); _built = true; Progress = 1f;
        }

        static readonly System.Diagnostics.Stopwatch _sinceAdd = new();
        static void Add(string cat, GameObject g)
        {
            { var k = "create " + (g != null ? g.name.Split('_')[0] : "?"); _stageMs[k] = (_stageMs.TryGetValue(k, out var v0) ? v0 : 0) + _sinceAdd.ElapsedMilliseconds; }
            Stage("add total", () => AddCore(cat, g));
            _sinceAdd.Restart();
        }
        static System.Collections.IEnumerator Make(string cat, Func<GameObject> make)
        {
            _sinceAdd.Restart(); var g = make(); var n = g.name;
            { var k = "create " + n.Split('_')[0]; _stageMs[k] = (_stageMs.TryGetValue(k, out var v0) ? v0 : 0) + _sinceAdd.ElapsedMilliseconds; }
            Tick(n + " create"); yield return null;
            Stage("bake", () => Compose.Bake(g, (uint)StableHash(g.name)));
            Stage("p.BakeFill", () => BakeFill(g)); Tick(n + " fill"); yield return null;
            PatternRest(g); Tick(n + " tidy"); yield return null;
            Stage("roomfix", () => RoomFix.Apply(g)); Stage("loot", () => LootLayout.Apply(g)); Stage("grime", () => GrimePass(g, InfoOf(g.name))); Stage("filllight", () => FillLight.Apply(g, InfoOf(g.name)));
            AddRest(cat, g); Tick(n + " finish"); yield return null;
        }
        static void AddCore(string cat, GameObject g)
        {
            if (Patterns) { Stage("bake", () => Compose.Bake(g, (uint)StableHash(g.name))); Stage("pattern", () => PatternPass(g)); Stage("roomfix", () => RoomFix.Apply(g)); Stage("loot", () => LootLayout.Apply(g)); Stage("grime", () => GrimePass(g, InfoOf(g.name))); Stage("filllight", () => FillLight.Apply(g, InfoOf(g.name))); }
            AddRest(cat, g);
        }
        static void AddRest(string cat, GameObject g)
        {
            Contain(g);
            if (Patterns && g.name == "Atrium_Skylight") Stage("armory", () => BuildArmory(g));   // 武器部屋：飾り・戦利品の自動の処理の後に作る（処理に動かされないように）
            if (!ByCategory.TryGetValue(cat, out var l)) ByCategory[cat] = l = new(); l.Add(g);
            // 生成器が使う外形（描く物の範囲）が部屋の床の範囲を超えていないか
            try
            {
                var b = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(g); var i = _info[g];
                var c = g.transform.InverseTransformPoint(b.center);
                float ox = Mathf.Max(c.x + b.size.x / 2f - i.SX / 2f, i.SX / 2f * -1f - (c.x - b.size.x / 2f)), oz = Mathf.Max(c.z + b.size.z / 2f - i.SZ / 2f, -i.SZ / 2f - (c.z - b.size.z / 2f));
                if (ox > 0.3f || oz > 0.3f)
                {
                    var bad = new List<string>();
                    foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue; var mb = mf.sharedMesh.bounds;
                        for (int k = 0; k < 8; k++)
                        {
                            var w = g.transform.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? mb.min.x : mb.max.x, (k & 2) == 0 ? mb.min.y : mb.max.y, (k & 4) == 0 ? mb.min.z : mb.max.z)));
                            if (Mathf.Abs(w.x) > i.SX / 2f + 0.3f || Mathf.Abs(w.z) > i.SZ / 2f + 0.3f) { var path = mf.name; for (var t = mf.transform.parent; t != null && t != g.transform; t = t.parent) path = t.name + "/" + path; bad.Add(path); break; }
                        }
                    }
                    Main.Log($"kit WARNING {g.name}: bounds {b.size.x:0.0}x{b.size.z:0.0} vs room {i.SX}x{i.SZ} (over x {ox:0.00}, z {oz:0.00}): {string.Join(", ", bad.Distinct().Take(8))}");
                }
            }
            catch (Exception e) { Main.Log("kit bounds: " + e.Message); }
            // 入口（つなぎ目）の内側 1.6 m に、当たり判定のある物が入っていないか（店の区画・小物で塞がると通れない）
            try
            {
                var i = _info[g]; var hit = new List<string>();
                foreach (var (side, off) in i.Cons)
                {
                    var (wp, n) = WallPoint(i, side, off, 0f);
                    var along = new Vector3(Mathf.Abs(n.z), 0f, Mathf.Abs(n.x));
                    foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        var col = mf.GetComponent<Collider>(); if (col == null || col.isTrigger) continue;
                        var nm = mf.name.ToLower(); if (nm == "floor" || nm.StartsWith("wall") || nm.StartsWith("ceiling") || nm.StartsWith("sill") || nm.StartsWith("lintel") || nm.StartsWith("header")) continue;
                        bool plug = false; for (var t = mf.transform; t != null && t != g.transform; t = t.parent) if (t.name.StartsWith("FPMall door") || t.name.StartsWith("FPMall elevator door")) plug = true;
                        if (plug) continue;
                        var mb = mf.sharedMesh.bounds; Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f;
                        for (int k = 0; k < 8; k++) { var w = g.transform.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? mb.min.x : mb.max.x, (k & 2) == 0 ? mb.min.y : mb.max.y, (k & 4) == 0 ? mb.min.z : mb.max.z))); lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w); }
                        if (lo.y > 2.0f || hi.y < 0.15f) continue;
                        // 入口の前の箱：幅 DoorW-0.4、奥行き 0.15〜1.6
                        var a = wp + n * 0.15f - along * (DoorW / 2f - 0.2f); var b2 = wp + n * 1.6f + along * (DoorW / 2f - 0.2f);
                        var rlo = Vector3.Min(a, b2); var rhi = Vector3.Max(a, b2);
                        if (hi.x < rlo.x || lo.x > rhi.x || hi.z < rlo.z || lo.z > rhi.z) continue;
                        var path = mf.name; for (var t = mf.transform.parent; t != null && t != g.transform; t = t.parent) path = t.name + "/" + path;
                        // 動かせる物（小物・モデル・照明）は入口の横へずらす（入口の幅の外へ）。だめなら奥へ
                        Transform root = null;
                        for (var t = mf.transform; t != null && t != g.transform; t = t.parent) if (Movable.Any(m => t.name.StartsWith(m))) root = t;
                        if (root != null)
                        {
                            float lc = Vector3.Dot((lo + hi) / 2f - wp, along), half = Mathf.Abs(Vector3.Dot(hi - lo, along)) / 2f;
                            float need = DoorW / 2f + 0.25f + half;
                            float target = lc >= 0f ? need : -need;
                            var np = wp + along * target; float lim = Mathf.Abs(Vector3.Dot(np, along));
                            float roomHalf = Mathf.Abs(Vector3.Dot(new Vector3(i.SX / 2f, 0f, i.SZ / 2f), along)) - 0.2f - half;
                            if (lim > roomHalf) target = -target;
                            var dv = along * (target - lc);
                            root.position += g.transform.TransformVector(dv);
                            Main.Log($"kit: {g.name}: moved {path} {dv.magnitude:0.0} m away from entrance {side}{off:0.#}");
                            continue;
                        }
                        hit.Add($"{side}{off:0.#}: {path}");
                    }
                }
                if (hit.Count > 0) { Blocked++; Main.Log($"kit WARNING {g.name}: entrance blocked by {string.Join(", ", hit.Distinct().Take(10))}"); }
            }
            catch (Exception e) { Main.Log("kit entrances: " + e.Message); }
        }
        public static int Blocked;
        // 置いた小物・貼り物が壁の外にはみ出していたら内側へ寄せる（生成器は描く物の範囲で部屋のぶつかりを調べる）
        static readonly string[] Movable = { "model ", "prop ", "decal ", "barricade", "materials", "gondola", "kiosk", "emergency light", "ceiling hole", "collapse hole", "torn floor", "sky open" };
        // 部屋パターン方式（REBUILD_REQUEST 1）。FP_MALL_PATTERNS=0 で前の方式（実行時に中身を抽選）
        public static bool Patterns => Environment.GetEnvironmentVariable("FP_MALL_PATTERNS") != "0";
        public static int StableHash(string s) { unchecked { int h = 23; foreach (var ch in s) h = h * 31 + ch; return h & 0x7fffffff; } }
        static void Contain(GameObject g)
        {
            if (!_info.TryGetValue(g, out var info)) return;
            float hx = info.SX / 2f - 0.12f, hz = info.SZ / 2f - 0.12f;
            for (int pass = 0; pass < 2; pass++)
                foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    Transform root = null;
                    for (var t = mf.transform; t != null && t != g.transform; t = t.parent) if (Movable.Any(m => t.name.StartsWith(m))) root = t;
                    if (root == null) continue;
                    var mb = mf.sharedMesh.bounds; float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                    for (int k = 0; k < 8; k++)
                    {
                        var p = new Vector3((k & 1) == 0 ? mb.min.x : mb.max.x, (k & 2) == 0 ? mb.min.y : mb.max.y, (k & 4) == 0 ? mb.min.z : mb.max.z);
                        var w = g.transform.InverseTransformPoint(mf.transform.TransformPoint(p));
                        x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z);
                    }
                    float dx = x1 > hx ? hx - x1 : x0 < -hx ? -hx - x0 : 0f, dz = z1 > hz ? hz - z1 : z0 < -hz ? -hz - z0 : 0f;
                    if (dx == 0f && dz == 0f) continue;
                    var d = g.transform.TransformVector(new Vector3(dx, 0f, dz));
                    root.position += d;
                }
        }
        public static List<GameObject> All { get { var l = new List<GameObject>(); foreach (var v in ByCategory.Values) l.AddRange(v); return l; } }

        // ---------- 素材 ----------
        static Material FloorM(Zone z) => z == Zone.Mall ? Lib.M("gen_mall_tile_worn2", Patterns ? new Color(0.47f, 0.45f, 0.42f) : new Color(0.6f, 0.58f, 0.55f), smooth: 0.7f, bump: 0.8f)   /* s2：靴跡・輪じみ・目地 */   /* 明るくきれいすぎた（m1 3/3） */
                                       : z == Zone.Works ? Lib.M("concrete_floor_damaged_01", new Color(0.8f, 0.78f, 0.75f))
                                       : Lib.M(FloorS(z), new Color(0.72f, 0.72f, 0.7f));
        static string FloorS(Zone z) => z == Zone.Mall ? "gen_mall_tile_worn2" : z == Zone.Works ? "concrete_floor_damaged_01" : Lib.Alt("ms_dusty_concrete_floor|concrete_floor_worn_001");
        static Material WallM(Zone z) => z == Zone.Mall ? Lib.M("painted_plaster_wall", new Color(0.78f, 0.76f, 0.71f), bump: 0.7f)
                                      : z == Zone.Works ? Lib.M("concrete_block_wall", new Color(0.78f, 0.77f, 0.74f), bump: 0.8f)
                                      : Lib.M(WallS(z), new Color(0.66f, 0.68f, 0.67f), bump: 0.6f);
        static string WallS(Zone z) => z == Zone.Mall ? "painted_plaster_wall" : z == Zone.Works ? "concrete_block_wall" : Lib.Alt("ms_damaged_plaster_wall|grey_plaster");
        static Material CeilM(Zone z) => z == Zone.Mall ? Lib.M("gen_ceiling_grid", new Color(0.72f, 0.72f, 0.7f)) : Lib.M("brushed_concrete", new Color(0.5f, 0.5f, 0.5f));
        static string CeilS(Zone z) => z == Zone.Mall ? "gen_ceiling_grid" : "brushed_concrete";
        static Material Steel => Lib.Plain("steel", new Color(0.3f, 0.31f, 0.32f), 0.35f, 0.3f);
        static Material DarkSteel => Lib.Plain("darksteel", new Color(0.11f, 0.115f, 0.12f), 0.35f, 0.5f);
        static Material Galv => Lib.Plain("galv", new Color(0.4f, 0.41f, 0.42f), 0.4f, 0.4f);
        static Material Board => Lib.M("plastered_wall_02", new Color(0.82f, 0.82f, 0.8f));
        static Material Ply => Lib.M("plywood", new Color(0.85f, 0.8f, 0.72f));
        static Material Granite(float t = 0.75f) => Lib.M("granite_tile", new Color(t, t, t), smooth: 1.2f);
        static Material Shutter => Lib.M("painted_metal_shutter", new Color(0.62f, 0.63f, 0.64f));
        static Material Black => Lib.Plain("void", new Color(0.01f, 0.01f, 0.01f), 0.05f);
        // 天井の穴から見える天井裏（上の階の床の裏のコンクリート）。真っ黒にしない（REBUILD_REQUEST 3）
        static Material Plenum => Lib.M("brushed_concrete", new Color(0.3f, 0.3f, 0.29f));
        static Material DeadPanel => Lib.Plain("deadpanel", new Color(0.42f, 0.42f, 0.4f), 0.3f);
        static Material PanelLight => Lib.Glow("panel", new Color(1f, 0.95f, 0.86f), 2.2f);

        static GameObject Root(string name) { var g = new GameObject(name); g.transform.SetParent(_holder.transform, false); return g; }
        static GameObject Child(GameObject p, string name) { var g = new GameObject(name); g.transform.SetParent(p.transform, false); return g; }
        static GameObject B(GameObject p, string n, Vector3 c, Vector3 s, Material m, string slug = null, bool col = true, float yaw = 0f, bool fit = false)
        {
            var g = Lib.Box(p, n, c, s, m, slug, col, yaw, fit);
            if (g != null && WallNames.Any(w => n == w || n.StartsWith(w + " ") && !n.StartsWith("sign "))) Settle.Tag(g, "w");   // 壁付けとして登録（背面が壁に接していること：PLACEMENT_REQUEST 2-1）
            return g;
        }
        static readonly string[] WallNames = { "poster", "notice", "keepout", "schedule board", "door sign", "staff sign", "mirror", "sign", "exit sign" };
        static readonly string[] WallProps = { "TV_for_wall", "CCTVMonitor", "HandDryer", "Clock", "CCTVMonitor_Mounted", "ElectricBox", "ControlPanel", "FireAlarm", "ph_power_box_01", "ph_fire_alarm" };
        static string FloorTag(string n, float y) => CeilingModels.Contains(n) ? "c" : WallProps.Any(w => n.StartsWith(w)) ? "w" : y > 0.05f ? "t" : "f";
        // 台・棚・パレットの上に置く物は、物理で落として支えの上に正しく載せる（浮き・めり込み：audit）
        // 壁付けの部品（ゲームの物）の当たりは見た目の外形の箱にする（元の当たりが背面より奥へ出ていて壁にめり込む：audit）
        static void FitWallCol(GameObject g)
        {
            var cs = g.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToList(); if (cs.Count == 0) return;
            var b = LocalBounds(g, g.transform); if (b.size.sqrMagnitude < 1e-6f) return;
            foreach (var c in cs) Object.DestroyImmediate(c);
            var bc = g.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = Vector3.Max(b.size - Vector3.one * 0.004f, Vector3.one * 0.01f);
        }
        static GameObject OnTop(GameObject g) { if (g != null && Settle.TagOf(g.transform) == "w") FitWallCol(g); if (g == null || Settle.TagOf(g.transform) != "t") return g; int k = g.name.IndexOf(" ~", StringComparison.Ordinal); g.name = g.name.Substring(0, k); g.transform.localPosition += new Vector3(0f, 0.02f, 0f); return Settle.Tag(g, "d"); }
        // ゲームの棚などは正面が -z 向き。ここでは「+z が正面」で向きを書くので 180 度回す
        static readonly string[] BackFront = { "Shelf_", "Rack", "Displayfridge", "Locker", "Metal_Shelf" };
        // play1（2026-12-06 のユーザーのプレイ）で「なくして」と言われた物：Patterns では置かない
        //   ベンチ（本編の待合の椅子：向きが不自然・モールらしくない）
        public static readonly HashSet<string> PlayBan = new HashSet<string> { "Bench_04", "Bench_01", "bench", "bedroll", "BoxPortable_B", "Chair_02_B", "Trolley" };   // r41：Trolley は車輪が見えず床の真ん中に浮いた棚に見えた。r37 3/3：BoxPortable_B は模様のない白い箱、倒した Chair_02_B は線だけの枠に見えた
        static GameObject P(GameObject p, string n, float x, float z, float yaw = 0f, float y = 0f, float scale = 1f)
            => Patterns && PlayBan.Contains(n) ? null : OnTop(Settle.Tag(Lib.PropOnFloor(_holder, p, n, new Vector3(x, y, z), yaw + (n == "LockerRooms" ? 90f : BackFront.Any(b => n.StartsWith(b)) ? 180f : 0f), scale), FloorTag(n, y)));
        // 置き方の印（Settle）：壁付け・天井・例外
        static GameObject Wl(GameObject g) { if (g != null) { int k = g.name.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) g.name = g.name.Substring(0, k); Settle.Tag(g, "w"); } return g; }
        static GameObject Ex(GameObject g) { if (g != null) { int k = g.name.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) g.name = g.name.Substring(0, k); Settle.Tag(g, "x"); } return g; }
        static readonly string[] CeilingModels = { "ceiling_hang", "cables_a", "cables_b", "duct_broken", "ph_caged_hanging_light", "ph_mounted_fluorescent_lights", "Duct_SM", "ph_modular_industrial_pipes_01" };
        // 倒れた小物（横倒し）
        static GameObject PDown(GameObject p, string n, float x, float z, float yaw, float roll = 90f, float y = 0f)
        {
            var g = Settle.Tag(Lib.Prop(_holder, p, n, new Vector3(x, y, z), yaw), "d");
            if (g == null) return null;
            g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, roll) * g.transform.localRotation;
            // 床に沈まないように底を合わせる
            float minY = float.MaxValue;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true)) { var b = r.bounds; minY = Mathf.Min(minY, p.transform.InverseTransformPoint(b.min).y); }
            if (minY != float.MaxValue) g.transform.localPosition += new Vector3(0f, y - minY, 0f);
            return g;
        }
        static GameObject Mdl(GameObject p, string n, Vector3 pos, float yaw = 0f, bool col = true, float scale = 1f)
        {
            if (Patterns && PlayBan.Contains(n)) return null;
            var g = Lib.Model(p, n, pos, yaw, scale, col); if (g == null) return null;
            bool ceil = CeilingModels.Contains(n);
            if (!ceil) { var b = LocalBounds(g, p.transform); if (Mathf.Abs(b.min.y - pos.y) > 0.003f && b.size.y > 0.01f) g.transform.localPosition += new Vector3(0f, pos.y - b.min.y, 0f); }   // 底を床（pos.y）に合わせる（沈んでいた：audit）
            return Settle.Tag(g, ceil ? "c" : pos.y > 0.05f ? "t" : "f");
        }
        // CC0 のモデルを床に置く（変換のとき底が原点）
        static GameObject Cc(GameObject p, string n, float x, float z, float yaw = 0f, float y = 0f, bool col = true)
        {
            n = Lib.Pick(n); if (n == null) return null;   // "ms_x|ph_y"：暗号化した素材があればそちら
            if (Lib.IsPacked(n)) Lib.PackedUsed++;
            var g = Lib.CC0(p, n, col); if (g == null) return null;
            g.transform.localPosition = new Vector3(x, y, z); g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); return OnTop(Settle.Tag(g, FloorTag(n, y)));
        }
        static GameObject Tag(GameObject p, string tag) => Child(p, tag);

        // 四角い部屋：床・天井・4 面の壁（つなぎ目の所は幅 3.1 m・高さ 3.2 m の開口と、それを塞ぐ plug）
        public const float DoorW = 3.1f, DoorH = 3.2f, WallT = 0.2f;
        public class Info { public float SX, SZ, H; public Zone Z; public List<(Side side, float off)> Cons; public List<Rect> Keep = new(); }
        static readonly Dictionary<GameObject, Info> _info = new();
        static Info I(GameObject g) => _info[g];
        public static Info InfoOf(string module) { foreach (var kv in _info) if (kv.Key != null && kv.Key.name == module) return kv.Value; return null; }
        static GameObject Room(string name, float sx, float sz, float h, Zone z, List<(Side side, float off)> cons, bool ceiling = true, bool walls = true, bool floor = true)
        {
            var g = Root(name); CeilDrop = 0f; BeginRoom();   // 小物の 1 部屋の上限は部屋ごと（散らかし・荒れの両方で数える）
            var info = new Info { SX = sx, SZ = sz, H = h, Z = z, Cons = cons }; _info[g] = info;
            var fm = FloorM(z); var wm = WallM(z); var cm = CeilM(z);
            if (floor) B(g, "floor", new Vector3(0f, -0.1f, 0f), new Vector3(sx, 0.2f, sz), fm, FloorS(z));
            if (ceiling) B(g, "ceiling", new Vector3(0f, h + 0.1f, 0f), new Vector3(sx, 0.2f, sz), cm, CeilS(z), col: false);
            if (walls) foreach (Side s in Enum.GetValues(typeof(Side))) Wall(g, info, s, wm, WallS(z), h);
            foreach (var (s, off) in cons) Connection(g, info, s, off);
            Lib.Probe(g, new Vector3(0f, h / 2f, 0f), new Vector3(sx, h, sz));
            return g;
        }
        static void Wall(GameObject g, Info info, Side s, Material wm, string slug, float h)
        {
            float sx = info.SX, sz = info.SZ;
            bool alongX = s == Side.N || s == Side.S; float len = alongX ? sx : sz;
            float edge = Edge(info, s);
            var gaps = info.Cons.Where(c => c.side == s).Select(c => c.off).OrderBy(x => x).ToList();
            float a = -len / 2f;
            void Seg(float from, float to, float y0, float y1)
            {
                if (to - from < 0.05f || y1 - y0 < 0.05f) return;
                // 部屋の角まで届く端は 5 mm 手前で止める（端の面が直交する壁の外面と重ならないように。角は直交する壁が覆う）
                if (from <= -len / 2f + 0.001f) from += 0.005f; if (to >= len / 2f - 0.001f) to -= 0.005f;
                float mid = (from + to) / 2f, w = to - from;
                // play4：隣の部屋の壁と同じ箱（中心が境目）で面が重なり、材質の違う壁がまだらにちらついた
                //   → 内側の面はそのまま、厚みを半分にして自分の部屋の側だけに置く（隣とは背中合わせ）
                float e2 = edge - Mathf.Sign(edge) * WallT / 4f;
                var c = alongX ? new Vector3(mid, (y0 + y1) / 2f, e2) : new Vector3(e2, (y0 + y1) / 2f, mid);
                var sz3 = alongX ? new Vector3(w, y1 - y0, WallT / 2f) : new Vector3(WallT / 2f, y1 - y0, w);
                B(g, "wall " + s, c, sz3, wm, slug);
            }
            foreach (var o in gaps) { Seg(a, o - DoorW / 2f, 0f, h); Seg(o - DoorW / 2f, o + DoorW / 2f, DoorH, h); a = o + DoorW / 2f; }
            Seg(a, len / 2f, 0f, h);
            // 幅木
            if (info.Z != Zone.Works)
            {
                float b0 = -len / 2f;
                foreach (var o in gaps.Concat(new[] { len / 2f + DoorW / 2f }))
                {
                    float from = b0, to = o - DoorW / 2f; b0 = o + DoorW / 2f;
                    if (to - from < 0.05f) continue;
                    float mid = (from + to) / 2f, inset = Math.Sign(edge) * (WallT / 2f + 0.01f);
                    var c = alongX ? new Vector3(mid, 0.06f, edge - inset) : new Vector3(edge - inset, 0.059f, mid);   // play2 4：角で重なる 2 本の上面が同じ高さでちらついた → 片方を 2 mm 低く
                    var sz3 = alongX ? new Vector3(to - from, 0.12f, 0.02f) : new Vector3(0.0215f, 0.118f, to - from);
                    B(g, "skirting", c, sz3, info.Z == Zone.Mall ? DarkSteel : Lib.Plain("skirt back", new Color(0.2f, 0.22f, 0.2f), 0.2f), col: false);
                }
            }
        }
        public static float Edge(Info i, Side s) => s == Side.N ? i.SZ / 2f : s == Side.S ? -i.SZ / 2f : s == Side.E ? i.SX / 2f : -i.SX / 2f;
        // 壁の内側の面の点と内向きの向き（along = 壁に沿った位置）
        static (Vector3 p, Vector3 n) WallPoint(Info i, Side s, float along, float y)
        {
            float e = Edge(i, s), inset = WallT / 2f;
            switch (s)
            {
                case Side.N: return (new Vector3(along, y, e - inset), Vector3.back);
                case Side.S: return (new Vector3(along, y, e + inset), Vector3.forward);
                case Side.E: return (new Vector3(e - inset, y, along), Vector3.left);
                default: return (new Vector3(e + inset, y, along), Vector3.right);
            }
        }
        static void Connection(GameObject g, Info info, Side s, float off, bool elevator = false)
        {
            var c = Object.Instantiate(elevator ? _elevatorCon : _conTemplate, g.transform); c.name = (elevator ? "FPMall elevator door " : "FPMall door ") + s;
            float sx = info.SX, sz = info.SZ;
            Vector3 p; Vector3 fwd;
            switch (s)
            {
                case Side.N: p = new Vector3(off, 0f, sz / 2f); fwd = Vector3.forward; break;
                case Side.S: p = new Vector3(off, 0f, -sz / 2f); fwd = Vector3.back; break;
                case Side.E: p = new Vector3(sx / 2f, 0f, off); fwd = Vector3.right; break;
                default: p = new Vector3(-sx / 2f, 0f, off); fwd = Vector3.left; break;
            }
            c.transform.localPosition = p; c.transform.localRotation = Quaternion.LookRotation(fwd);
            // 入口の前は物を置かない
            info.Keep.Add(s == Side.N || s == Side.S ? new Rect(off - DoorW / 2f - 0.3f, s == Side.N ? sz / 2f - 2.6f : -sz / 2f, DoorW + 0.6f, 2.6f)
                                                    : new Rect(s == Side.E ? sx / 2f - 2.6f : -sx / 2f, off - DoorW / 2f - 0.3f, 2.6f, DoorW + 0.6f));
            if (elevator) return;
            if (_doorTemplate != null && (info.Z == Zone.Back || ((g.name.StartsWith("Shop_") || g.name.StartsWith("Works_")) && s == Side.E && info.Z != Zone.Back && info.SX <= 12.5f))) DoorSet(c, info);
            // 使われなかったときの塞ぎ（つなぎ目の子＝つながったら Compose が消す）
            var plug = Child(c, "plug");
            plug.transform.localPosition = Vector3.zero; plug.transform.localRotation = Quaternion.identity;
            if (info.Z == Zone.Mall)
            {
                B(plug, "plug shutter", new Vector3(0f, DoorH / 2f, -0.05f), new Vector3(DoorW, DoorH, 0.06f), Shutter, "painted_metal_shutter");
                B(plug, "plug box", new Vector3(0f, DoorH - 0.15f, -0.16f), new Vector3(DoorW, 0.3f, 0.25f), DarkSteel, col: false);
                if (!g.name.StartsWith("Shop_")) Lib.Decal(plug, "gen_d_graffiti" + (Mathf.Abs(off.GetHashCode() + (int)s) % 3), new Vector3(0f, 1.3f, -0.085f), Vector3.back, new Vector2(2.2f, 1.1f));   // 店の中から見える落書き「NO EXIT」は不自然（f_Shop_Bank_A）
                else Wl(B(plug, "notice", new Vector3(0.9f, 1.5f, -0.085f), new Vector3(0.42f, 0.6f, 0.01f), Lib.M("gen_notice_keepout"), col: false, fit: true));
            }
            else { B(plug, "plug wall", new Vector3(0f, DoorH / 2f, 0f), new Vector3(DoorW, DoorH, WallT), info.Z == Zone.Works ? Ply : WallM(info.Z), info.Z == Zone.Works ? "plywood" : WallS(info.Z)); if (Patterns && info.Z == Zone.Works) BoardedUp(plug, WallT); }
        }
        // ゲームの開けられる扉（Door と DoorInteraction）を事務所の部品から 1 つ探して型にする
        static void FindDoor(IEnumerable<GameObject> modules)
        {
            foreach (var m in modules)
            {
                if (_doorTemplate != null) break;
                var ints = m.GetComponentsInChildren<DoorInteraction>(true);
                foreach (var d in m.GetComponentsInChildren<Door>(true))
                {
                    var mine = ints.Where(x => x.door != null && x.door.Pointer == d.Pointer).ToList();
                    if (mine.Count == 0) continue;
                    var root = d.transform;
                    while (root.parent != null && root.parent != m.transform && mine.Any(x => !x.transform.IsChildOf(root))) root = root.parent;
                    var b = LocalBounds(root);
                    var leaf = d.door != null ? LocalBounds(d.door, root) : b;   // 扉の板：薄い向きで壁の向きを決める
                    Main.Log($"kit: door candidate {m.name}/{root.name} size {b.size:F2} leaf {leaf.size:F2} interactions {mine.Count}");
                    if (b.size.y < 1.9f || b.size.y > 2.9f || Mathf.Max(b.size.x, b.size.z) > 1.8f) continue;
                    _doorTemplate = Object.Instantiate(root.gameObject, _holder.transform); _doorTemplate.name = "FPMall game door";
                    _doorTemplate.transform.localPosition = Vector3.zero; _doorTemplate.transform.localRotation = Quaternion.identity; _doorTemplate.transform.localScale = root.lossyScale;
                    _doorBounds = LocalBounds(_doorTemplate.transform); _doorAlongZ = leaf.size.z > leaf.size.x;
                    // 扉の外にある参照（開く音など）は複製に付いてこない。音は扉に AudioSource を足して同じ音を入れる
                    var nd = _doorTemplate.GetComponentInChildren<Door>(true);
                    Main.Log($"kit: door refs leaf {(d.door != null ? d.door.IsChildOf(root) : false)}, sound {(d.OpenSound != null ? (d.OpenSound.transform.IsChildOf(root) ? "inside" : "outside " + d.OpenSound.name) : "none")}, particle {(d.ParticleEffect != null ? (d.ParticleEffect.transform.IsChildOf(root) ? "inside" : "outside") : "none")}, exploding {(d.ExplodingObject != null)} breach {d.breakOnBreach}");
                    if (nd != null && d.OpenSound != null && !d.OpenSound.transform.IsChildOf(root))
                    {
                        var a = nd.gameObject.AddComponent<AudioSource>(); var o = d.OpenSound;
                        a.clip = o.clip; a.volume = o.volume; a.pitch = o.pitch; a.spatialBlend = o.spatialBlend; a.outputAudioMixerGroup = o.outputAudioMixerGroup;
                        a.minDistance = o.minDistance; a.maxDistance = o.maxDistance; a.rolloffMode = o.rolloffMode; a.playOnAwake = false; a.loop = false;
                        nd.OpenSound = a;
                    }
                    if (nd != null && d.ParticleEffect != null && !d.ParticleEffect.transform.IsChildOf(root)) nd.ParticleEffect = null;
                    if (nd != null && nd.OpenSound == null) { var a = nd.gameObject.AddComponent<AudioSource>(); a.playOnAwake = false; nd.OpenSound = a; }
                    Main.Log($"kit: door template from {m.name}/{root.name} bounds {_doorBounds.center:F2} {_doorBounds.size:F2} alongZ {_doorAlongZ}");
                    break;
                }
            }
            if (_doorTemplate == null) Main.Log("kit: no game door found (openings stay open)");
        }
        static Bounds LocalBounds(Transform root, Transform space = null)
        {
            var b = new Box8(); var w2l = (space ?? root).worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) { var sm = mf.sharedMesh; if (sm is not null) b.Add(Box8.Mul(w2l, mf.transform.localToWorldMatrix), sm.bounds); }
            return b.Bounds();
        }
        // つなぎ目に扉：開口（3.1 x 3.2）を壁で狭め、真ん中にゲームの扉。両側の部品にあるときは Compose が片方だけ残す。つながらなければ消す
        static void DoorSet(GameObject c, Info info) => DoorIn(Child(c, "doorset"), info, DoorW, DoorH);
        // 幅 openW・高さ openH の開口の真ん中にゲームの扉。残りは壁で埋める（x が壁の向き、z が通る向き）
        public static bool DoorIn(GameObject ds, Info info, float openW, float openH)
        {
            if (_doorTemplate == null) { Object.DestroyImmediate(ds); return false; }
            float DoorW = openW, DoorH = openH;
            float w = _doorAlongZ ? _doorBounds.size.z : _doorBounds.size.x, h = _doorBounds.size.y;
            // play1 6：扉の向きがおかしい（開いた扉の板が口の真ん中に横向きに見えた）→ Patterns では扉を置かず、同じ幅の口だけ残す
            if (Patterns) { w = Mathf.Max(w, 1.4f); h = Mathf.Max(h, 2.3f); }
            else { var d = Object.Instantiate(_doorTemplate, ds.transform); d.name = "game door"; d.SetActive(true);
            d.transform.localRotation = Quaternion.Euler(0f, _doorAlongZ ? 90f : 0f, 0f);
            var cen = d.transform.localRotation * Vector3.Scale(_doorBounds.center, Vector3.one);
            d.transform.localPosition = new Vector3(-cen.x, -_doorBounds.min.y, -cen.z); }
            var wm = info.Z == Zone.Mall ? Lib.M("painted_plaster_wall", new Color(0.62f, 0.61f, 0.58f)) : WallM(info.Z);
            string ws = info.Z == Zone.Mall ? "painted_plaster_wall" : WallS(info.Z);
            float pw = (DoorW - w) / 2f + 0.02f;
            foreach (var sx in new[] { -1f, 1f }) B(ds, "door wall", new Vector3(sx * (w / 2f + pw / 2f), DoorH / 2f, 0f), new Vector3(pw, DoorH, WallT), wm, ws);
            if (DoorH - h > 0.05f) B(ds, "door head", new Vector3(0f, (h + DoorH) / 2f, 0f), new Vector3(w + 0.04f, DoorH - h, WallT), wm, ws);
            return true;
        }
        static bool Free(Info i, float x, float z, float r = 0.5f)
        {
            if (Mathf.Abs(x) > i.SX / 2f - 0.2f || Mathf.Abs(z) > i.SZ / 2f - 0.2f) return false;
            foreach (var k in i.Keep) if (x + r > k.xMin && x - r < k.xMax && z + r > k.yMin && z - r < k.yMax) return false;
            return true;
        }
        // 壁沿いの点（壁の中心からの位置 t）がつなぎ目の口にかからないか
        static bool WallFree(Info i, Side side, float t, float half)
        {
            foreach (var (s2, off) in i.Cons) if (s2 == side && Mathf.Abs(off - t) < DoorW / 2f + half) return false;
            return true;
        }
        static void Keep(GameObject g, float x0, float z0, float x1, float z1) => I(g).Keep.Add(Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(z0, z1), Mathf.Max(x0, x1), Mathf.Max(z0, z1)));

        static void Loot(GameObject g, Vector3 p)
        {
            if (_lootTemplate == null) return;
            // 床の点は床の真ん中に置かない（PLACEMENT_REQUEST 2-4）：一番近い壁ぎわへ寄せ、木箱（入れ物）の上に。
            //   湧く数は変えない（床の点は前と同じく 2 つ）。実際の階では LootPlace が近くの机・棚・台の上へ移す
            var room = g.transform; Info inf = null;
            for (var t = g.transform; t != null; t = t.parent) { foreach (var kv in _info) if (kv.Key != null && kv.Key.Pointer == t.gameObject.Pointer) { inf = kv.Value; room = t; break; } if (inf != null) break; }
            // 高い点（台・棚の上）の下に面が無ければ床の点として扱う（audit：その配置に棚が無いと床へ落ちていた）
            if (p.y >= 0.2f && inf != null)
            {
                bool surf = false;
                foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue; var mb = mf.sharedMesh.bounds;
                    float x0 = 1e9f, x1 = -1e9f, y1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                    for (int k = 0; k < 8; k++) { var w = g.transform.InverseTransformPoint(mf.transform.TransformPoint(new Vector3((k & 1) == 0 ? mb.min.x : mb.max.x, (k & 2) == 0 ? mb.min.y : mb.max.y, (k & 4) == 0 ? mb.min.z : mb.max.z))); x0 = Mathf.Min(x0, w.x); x1 = Mathf.Max(x1, w.x); y1 = Mathf.Max(y1, w.y); z0 = Mathf.Min(z0, w.z); z1 = Mathf.Max(z1, w.z); }
                    if (p.x > x0 && p.x < x1 && p.z > z0 && p.z < z1 && y1 > p.y - 0.3f && y1 < p.y + 0.1f) { surf = true; break; }
                }
                if (!surf) { if (Audit.Seeds > 0) Main.Log($"lootdiag {g.name} no surface under {p}, using a floor crate"); p = new Vector3(p.x, 0.05f, p.z); }
            }
            bool floor = p.y < 0.2f && inf != null;
            Vector3 q = p; float top = 0f; GameObject crate = null;
            if (floor)
            {
                var wp = room.InverseTransformPoint(g.transform.TransformPoint(p));
                float dx = inf.SX / 2f - Mathf.Abs(wp.x), dz = inf.SZ / 2f - Mathf.Abs(wp.z);
                var cands = new List<Vector3>
                {
                    dx < dz ? new Vector3(Mathf.Sign(wp.x) * (inf.SX / 2f - 0.6f), 0f, wp.z) : new Vector3(wp.x, 0f, Mathf.Sign(wp.z) * (inf.SZ / 2f - 0.6f)),
                    dx < dz ? new Vector3(wp.x, 0f, Mathf.Sign(wp.z) * (inf.SZ / 2f - 0.6f)) : new Vector3(Mathf.Sign(wp.x) * (inf.SX / 2f - 0.6f), 0f, wp.z),
                };
                var occ = BuildOcc(room.gameObject, inf); var rej = new int[3];
                // 近い 2 つの壁ぎわが空いていなければ、壁ぎわを一周して近い順に空いた所を探す
                for (float t = -1f; t <= 1f; t += 0.5f / Mathf.Max(inf.SX, inf.SZ))
                {
                    cands.Add(new Vector3(t * (inf.SX / 2f - 0.6f), 0f, inf.SZ / 2f - 0.6f)); cands.Add(new Vector3(t * (inf.SX / 2f - 0.6f), 0f, -inf.SZ / 2f + 0.6f));
                    cands.Add(new Vector3(inf.SX / 2f - 0.6f, 0f, t * (inf.SZ / 2f - 0.6f))); cands.Add(new Vector3(-inf.SX / 2f + 0.6f, 0f, t * (inf.SZ / 2f - 0.6f)));
                }
                var first2 = cands.Take(2).ToList(); var rest = cands.Skip(2).OrderBy(c => (c - new Vector3(wp.x, 0f, wp.z)).sqrMagnitude).ToList(); cands = first2.Concat(rest).ToList();
                foreach (var c in cands)
                {
                    if (!FreeAt(occ, c.x, c.z, 0.3f)) { rej[0]++; continue; }   // 什器にも、扉からの通り道（2）にも重ならない
                    // 木箱と部屋の内側の物との間を 1.1 m より狭くしない（audit：通り道が細くなっていた）
                    {
                        bool onX = Mathf.Abs(Mathf.Abs(c.x) - (inf.SX / 2f - 0.6f)) < 0.02f;
                        var nrm = onX ? new Vector2(-Mathf.Sign(c.x), 0f) : new Vector2(0f, -Mathf.Sign(c.z)); var per = new Vector2(nrm.y, nrm.x);
                        bool pinch = false;
                        for (float d = 0.3f; d <= 1.45f && !pinch; d += 0.1f) for (float s2 = -1.5f; s2 <= 1.51f; s2 += 0.1f) { var q2 = new Vector2(c.x, c.z) + nrm * d + per * s2; if (occ.At(q2.x, q2.y) == 1) { pinch = true; break; } }
                        if (pinch) { rej[0]++; continue; }
                    }
                    bool door = inf.Cons.Any(k => (k.side == Side.N || k.side == Side.S ? Mathf.Abs(c.x - k.off) : Mathf.Abs(c.z - k.off)) < DoorW / 2f + 0.6f && Mathf.Abs((k.side == Side.N || k.side == Side.S ? c.z : c.x) - (k.side == Side.N ? inf.SZ / 2f : k.side == Side.S ? -inf.SZ / 2f : k.side == Side.E ? inf.SX / 2f : -inf.SX / 2f)) < 1.2f);
                    if (door) { rej[1]++; continue; }
                    if (!Free(inf, c.x, c.z, 0.3f)) { rej[2]++; continue; }
                    var lc = g.transform.InverseTransformPoint(room.TransformPoint(c));
                    // 木箱（0.53 × 1.17）は長い辺を壁に沿わせる
                    bool alongZ = Mathf.Abs(Mathf.Abs(c.x) - (inf.SX / 2f - 0.6f)) < 0.02f;
                    if (!FreeAt(occ, c.x + (alongZ ? 0f : 0.45f), c.z + (alongZ ? 0.45f : 0f), 0.15f) || !FreeAt(occ, c.x - (alongZ ? 0f : 0.45f), c.z - (alongZ ? 0.45f : 0f), 0.15f)) { rej[0]++; continue; }
                    crate = Patterns ? SeekProp(g, room, inf, c, alongZ, null) : Cc(g, "ph_wooden_crate_02", lc.x, lc.z, alongZ ? 0f : 90f);
                    if (crate != null) { crate.name = crate.name.Replace("prop ", "prop loot "); var b = LocalBounds(crate, g.transform); top = b.max.y; q = new Vector3(lc.x, top + 0.03f, lc.z); if (Audit.Seeds > 0) Main.Log($"lootdiag {room.name} crate at {c} top {top:0.00} size {b.size}"); }
                    if (crate == null && Patterns) continue;
                    break;
                }
                // 壁ぎわに空きが無い部屋（通路など）：什器・柱のすぐ横（0.7 m 以内）の空いた所。床の真ん中にはしない
                if (crate == null)
                {
                    var spots = new List<Vector2>();
                    for (float gx = -inf.SX / 2f + 0.8f; gx <= inf.SX / 2f - 0.8f; gx += 0.25f) for (float gz = -inf.SZ / 2f + 0.8f; gz <= inf.SZ / 2f - 0.8f; gz += 0.25f) spots.Add(new Vector2(gx, gz));
                    foreach (var c in spots.OrderBy(v => (v - new Vector2(wp.x, wp.z)).sqrMagnitude))
                    {
                        if (!FreeAt(occ, c.x, c.y, 0.35f) || !FreeAt(occ, c.x, c.y + 0.45f, 0.15f) || !FreeAt(occ, c.x, c.y - 0.45f, 0.15f) || !Free(inf, c.x, c.y, 0.3f)) continue;
                        bool next = false; foreach (var d in new[] { new Vector2(0.6f, 0f), new Vector2(-0.6f, 0f), new Vector2(0f, 0.8f), new Vector2(0f, -0.8f) }) if (occ.At(c.x + d.x, c.y + d.y) == 1) next = true;
                        if (!next) continue;
                        // 横に 1.1 m の通り道を残す（反対側）
                        bool pinch = false; foreach (var d in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down }) if (occ.At(c.x + d.x * 0.7f, c.y + d.y * 0.7f) == 1) for (float k = 0.4f; k <= 1.5f; k += 0.1f) if (occ.At(c.x - d.x * k, c.y - d.y * k) == 1) pinch = true;
                        if (pinch) continue;
                        var lc = g.transform.InverseTransformPoint(room.TransformPoint(new Vector3(c.x, 0f, c.y)));
                        crate = Patterns ? SeekProp(g, room, inf, new Vector3(c.x, 0f, c.y), true, occ) : Cc(g, "ph_wooden_crate_02", lc.x, lc.z, 0f);
                        if (crate != null) { var b = LocalBounds(crate, g.transform); top = b.max.y; q = new Vector3(lc.x, top + 0.03f, lc.z); occ.Mark(c.x - 0.35f, c.y - 0.6f, c.x + 0.35f, c.y + 0.6f, 1); }
                        if (crate == null && Patterns) continue;
                        break;
                    }
                }
                if (crate == null && Audit.Seeds > 0) Main.Log($"lootdiag {room.name} no crate spot for {p}: occ {rej[0]} door {rej[1]} keep {rej[2]} of {cands.Count}");
            }
            if (p.y < 0.2f && inf == null && Audit.Seeds > 0) Main.Log($"lootdiag {g.name} no room info");
            // 木箱の上の点は木箱の子にする（置いた後の確かめで木箱がずれても一緒に動く）
            var x = Object.Instantiate(_lootTemplate, g.transform); x.name = "FPMall loot"; x.transform.localPosition = q; x.transform.localRotation = Quaternion.identity; LootPoints++;
            if (crate != null) x.transform.SetParent(crate.transform, true);
            if (floor)
            {
                var y2 = Object.Instantiate(_lootTemplate, g.transform); y2.name = "FPMall loot 2"; LootPoints++;
                y2.transform.localPosition = crate != null ? q + new Vector3(0.18f, 0f, 0.1f) : p + new Vector3(0.7f, 0f, 0f); y2.transform.localRotation = Quaternion.identity;
                if (crate != null) y2.transform.SetParent(crate.transform, true);
            }
        }
        static void Spawner(GameObject g, Vector3 p)
        {
            if (_spawnerTemplate == null) return;
            var x = Object.Instantiate(_spawnerTemplate, g.transform); x.name = "FPMall spawner"; x.transform.localPosition = p; x.transform.localRotation = Quaternion.identity; Spawners++;
        }
        static void Chance(GameObject g, Vector3 p, float yaw, int kind = 0)
        {
            if (_chanceTemplates.Count == 0) return;
            var t = _chanceTemplates[kind % _chanceTemplates.Count];
            var x = Object.Instantiate(t, g.transform); x.name = "FPMall search " + t.name;
            x.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); x.transform.localPosition = p;
            ChanceItems++;
        }
    }
}
