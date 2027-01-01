using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppDungeonArchitect;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // G1 のテスト（1 回でまとめて確認。autotest -Dev -Scenario mallg1、FP_MALL_CHANCE=1）：
    //   ランを始めて上がる → モールの階になったか・出口が 1 つか・開始から出口まで歩けるか
    //   → 見下ろし図（戦利品＝黄、探す家具＝緑、敵の出現＝赤）→ 部屋の中の撮影 → 同じ場所で別のシード 4 つを作り直して同じ確認と見下ろし図
    public static class G1Test
    {
        public static void Register() { TestMode.ExternalScenarios["mallg1"] = () => Steps(false); TestMode.ExternalScenarios["mallg2"] = () => Steps(true); TestMode.ExternalScenarios["mallstats"] = Stats; TestMode.ExternalScenarios["mallcomp"] = Stats; }
        // 多数のシードで作り直して、構成（Step 3）と荒れ（Step 4）を数える。作り直し（新しいシード）なしの、そのシードの生の結果
        //   結果は UserData/FPMall/comp.tsv（tools/check_completion.py が読む）
        static List<(string, Action)> Stats()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4, "wait hub");
            s.Add(("start run", () => { if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }));
            Wait(s, 18, "wait lobby");
            s.Add(("ride up", () => MoveUp()));
            Wait(s, 20, "wait floor");
            s.Add(("invincible", () => { try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } Floor.NoReseedForTest = true; }));
            int n = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_STATS"), out var k) ? k : 200;
            var rows = new List<string> { "seed	ok	why	atrium	works	back	elevator	shops	types	path	rooms	decay2	decay3	cats" };
            var typesSeen = new HashSet<string>(); var catCount = new Dictionary<string, int>(); int rooms = 0, d2 = 0, d3 = 0, okN = 0, pathOk = 0; var hist = new int[4];
            var kinds = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                uint seed = (uint)(1000 + i * 7919);
                s.Add(("rebuild " + seed, () => { PickCard(); Rebuild(seed); }));
                Wait(s, 3, "wait");
                s.Add(("count " + seed, () =>
                {
                    PickCard();
                    Density.LootFloor(Start?.levelParent, seed.ToString());
                    var r = Compose.Last; if (r == null) return;
                    bool path = Floor.LastReport.StartsWith($"seed {seed}:") && !Floor.LastReport.Contains("NONE");
                    if (r.Ok) okN++; if (path) pathOk++;
                    foreach (var t in r.Types) typesSeen.Add(t);
                    foreach (var room in r.Rooms) { rooms++; hist[room.Decay]++; if (room.Decay >= 2) d2++; if (room.Decay >= 3) d3++; foreach (var c in room.Cats) catCount[c] = catCount.TryGetValue(c, out var x) ? x + 1 : 1; kinds[room.Name] = kinds.TryGetValue(room.Name, out var y) ? y + 1 : 1; }
                    rows.Add($"{r.Seed}	{(r.Ok ? 1 : 0)}	{r.Why}	{r.Atriums}	{r.Works}	{r.Back}	{r.Elevators}	{r.Shops}	{string.Join(",", r.Types)}	{(path ? 1 : 0)}	{r.Rooms.Count}	{r.Rooms.Count(x => x.Decay >= 2)}	{r.Rooms.Count(x => x.Decay >= 3)}	{string.Join(";", r.Rooms.Select(x => x.Name + ":" + x.Decay + ":" + string.Join("+", x.Cats)))}");
                }));
                Wait(s, 1, "wait");
            }
            s.Add(("stats", () =>
            {
                Floor.NoReseedForTest = false;
                try { File.WriteAllLines(Path.Combine(Config.Dir, "comp.tsv"), rows); } catch (Exception e) { Log("comp.tsv: " + e.Message); }
                Log($"comp: {n} seeds, composition ok {okN}, path ok {pathOk}, types seen [{string.Join(",", typesSeen.OrderBy(x => x))}]");
                Log($"comp decay: rooms {rooms}, level>=2 {d2} ({100f * d2 / Math.Max(1, rooms):0.0}%), level 3 {d3}, levels 0..3 [{string.Join(",", hist)}]");
                Log("comp categories (rooms with it): " + string.Join(", ", Compose.DecayCats.Select(c => $"{c} {(catCount.TryGetValue(c, out var x) ? x : 0)}")));
                Log("comp rooms: " + string.Join(", ", kinds.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
                Check($"step3: every seed meets the floor composition (ok {okN}/{n})", okN == n);
                Check($"step3: all 7 shop types appear ({typesSeen.Count})", typesSeen.Count == 7);
                Check($"5-3: every seed has a path start->exit ({pathOk}/{n})", pathOk == n);
                Check($"step4: >=70% of rooms at decay level 2+ ({100f * d2 / Math.Max(1, rooms):0.0}%)", d2 >= 0.7f * rooms);
                Check($"modules restored (office modules {OfficeModuleCount()})", OfficeModuleCount() == 30);
            }));
            Wait(s, 2);
            return s;
        }
        static void Log(string m) => Main.Log("[g1] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n, string name = "wait") { for (int i = 0; i < n; i++) s.Add((name, () => { })); }
        static string ShotDir => Path.Combine(Config.Dir, "shots");
        static void Shot(string name) { Directory.CreateDirectory(ShotDir); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"g1_{name}.png")); }

        static readonly uint[] Seeds = { 0, 11, 222, 3333, 44444 };
        static List<(string, Action)> Steps(bool g2)
        {
            var s = new List<(string, Action)>();
            Wait(s, 4, "wait hub");
            if (int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_Q0"), out var q0)) { s.Add(("first quality", () => { QualTest.Apply(q0); QualTest.Diag(q0); })); Wait(s, 3); }   // その画質のまま始めたときの見た目
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18, "wait lobby");
            s.Add(("ride up", () => MoveUp()));
            Wait(s, 20, "wait floor");
            s.Add(("pick card", () => PickCard()));
            s.Add(("invincible", () => { try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            s.Add(("check floor", () =>
            {
                Check($"the floor became the mall ({Floor.Built} built)", Floor.Built >= 1);
                Check($"floor check: {Floor.LastReport}", Floor.ValidOk >= 1 && Floor.ValidFail == 0);
                Log("rooms: " + string.Join(", ", Floor.Rooms));
                Census("seed first");
                Density.LootFloor(Start?.levelParent, "first");
            }));
            if (Density.Vanilla > 0) { Density.AddSteps(s, () => Start, (l, n) => Wait(l, n)); Wait(s, 2); return s; }   // 本編の階の密度を測るだけ（FP_MALL_DENSITY）
            s.Add(("frames", () => MelonLoader.MelonCoroutines.Start(Frames(300))));
            Wait(s, 5, "measuring");
            if (g2) G2Show.AddSteps(s, (l, n) => Wait(l, n), Environment.GetEnvironmentVariable("FP_MALL_CONTACT") == "1");
            // 部屋の中（モールの部品のうち大きい順に 3 つ）
            for (int i = 0; i < 3; i++) { int k = i; s.Add(("go room " + k, () => GoRoom(k))); Wait(s, 2, "settle"); s.Add(("shot room " + k, () => Shot("room" + k))); }
            s.Add(("go office", GoOffice)); Wait(s, 2, "settle"); s.Add(("shot office", () => Shot("office_ref")));
            s.Add(("top", () => Top(true))); Wait(s, 1); s.Add(("shot top", () => Shot("top_seed_first"))); s.Add(("top off", () => Top(false)));
            // 別のシードで作り直す（同じ場所の生成器をもう一度動かす）
            int nSeeds = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEEDS"), out var ns) ? Math.Clamp(ns, 1, Seeds.Length) : Seeds.Length;
            for (int i = 1; i < nSeeds; i++)
            {
                uint seed = Seeds[i];
                s.Add(("rebuild " + seed, () => Rebuild(seed)));
                Wait(s, 6, "wait rebuild");
                s.Add(("pick card " + seed, () => PickCard())); Wait(s, 2, "card"); s.Add(("pick card again " + seed, () => PickCard())); Wait(s, 2, "card");
                s.Add(("check " + seed, () => { Log($"after rebuild {seed}: {Floor.LastReport}"); Census("seed " + seed); }));
                s.Add(("top " + seed, () => Top(true))); Wait(s, 1); s.Add(("shot top " + seed, () => Shot("top_seed_" + seed))); s.Add(("top off " + seed, () => Top(false)));
            }
            if (g2)
            {
                // 失敗したときの作り直し：わざと失敗させて、ふつうの階になるか
                s.Add(("force fail", () => { Floor.ForceFailForTest = true; Rebuild(55555); }));
                Wait(s, 12, "wait fallback");
                s.Add(("check fallback", () =>
                {
                    var lp = Start?.levelParent; int mall = 0, ends = 0;
                    if (lp != null) for (int i = 0; i < lp.childCount; i++) { var n = lp.GetChild(i).name; if (Floor.IsMall(n)) mall++; if (n.Contains("EndOfFloor")) ends++; }
                    Check($"a failed mall floor is rebuilt as a normal floor (fallbacks {Floor.Fallbacks}, mall rooms {mall}, exit rooms {ends})", Floor.Fallbacks >= 1 && mall == 0 && ends == 1);
                    Check($"modules restored after the fallback (office modules {OfficeModuleCount()})", OfficeModuleCount() == 30);
                }));
            }
            s.Add(("summary", () =>
            {
                Check($"all rebuilt floors pass the check (ok {Floor.ValidOk}, failed {Floor.ValidFail})", Floor.ValidOk >= nSeeds && Floor.ValidFail == (g2 ? 1 : 0));
                Check($"modules restored after building (office modules {OfficeModuleCount()})", OfficeModuleCount() == 30);
            }));
            Wait(s, 2);
            return s;
        }

        static int OfficeModuleCount() { var c = Resources.FindObjectsOfTypeAll<Il2CppDungeonArchitect.Builders.Snap.SnapConfig>().FirstOrDefault(x => x != null && x.gameObject.name == "DungeonSnapOffice"); return c?.Modules?.Length ?? -1; }

        static LevelElevator Start => Core.FindAll<LevelElevator>().FirstOrDefault(e => e.LevelBuilder != null);
        internal static void MoveUp()
        {
            var fps = Refs.Fps; var el = Start;
            if (el == null || fps == null) { Log("no elevator"); return; }
            Teleport(PlayTest.Cabin(el), el.transform.forward);
            var b = Core.FindAll<ElevatorButton>().FirstOrDefault(x => x.type == ElevatorButton.ButtonType.Up && x.elevator != null && x.elevator.Pointer == el.Pointer && !x.activated);
            if (b != null) b.Interact(); else el.MoveToNextFloor();
        }

        internal static void Rebuild(uint seed)
        {
            var el = Start; var d = el?.LevelBuilder;
            if (d == null) { Log("no dungeon"); return; }
            try
            {
                if (!Floor.Swap()) { Log("swap failed"); return; }
                RideTest.Put(PlayTest.Cabin(el));   // 部屋の中に立ったまま作り直すと、床が消えて落ちる
                Floor.MarkActiveForTest(seed);
                d.SetSeed((int)seed);
                d.Build();
                Log($"rebuilt with seed {seed}");
            }
            catch (Exception e) { Log("rebuild failed: " + e); }
        }

        static void Census(string tag)
        {
            var lp = Start?.levelParent; if (lp == null) return;
            int loot = lp.GetComponentsInChildren<LootSpawnPoint>(false).Length, chance = lp.GetComponentsInChildren<LootableChanceItems>(false).Length;
            int spawners = lp.GetComponentsInChildren<EnemySpawner>(false).Length, lights = lp.GetComponentsInChildren<Light>(false).Length;
            int items = lp.GetComponentsInChildren<LootableItem>(false).Length;
            int enemies = Core.FindAll<Il2CppEnemyAI.EnemyHealth>().Count(e => e != null && e.health > 0f && e.gameObject.activeInHierarchy);
            Log($"census {tag}: loot points {loot}, items on the floor {items}, search furniture {chance}, enemy spawners {spawners}, enemies alive {enemies}, lights {lights}");
            var its = lp.GetComponentsInChildren<LootableItem>(false); int wep = its.Count(x => (int)x.ItemType == 1), ammo = its.Count(x => (int)x.ItemType == 7 || (int)x.ItemType == 4);
            Log($"census {tag}: weapons on the floor {wep}, ammo/mags {ammo}; lootboost +{LootBoost.Points} points, +{LootBoost.Search} search, arms {LootBoost.ArmsOn}/{LootBoost.Arms}");
            foreach (var ap in lp.GetComponentsInChildren<LootSpawnPoint>(true).Where(x => x.name.StartsWith("FPMall loot arms")))
            {
                var near = its.Where(x => (x.transform.position - ap.transform.position).sqrMagnitude < 2.25f).Select(x => $"{x.name}/{(int)x.ItemType}").ToList();
                Log($"census arms {ap.name} active {ap.gameObject.activeInHierarchy} loot '{ap.loot?.name}' children {ap.transform.childCount}: near [{string.Join(", ", near)}]");
            }
            Log("census item types: " + string.Join(", ", its.GroupBy(x => (int)x.ItemType).Select(gr => $"{gr.Key}:{gr.Count()}")));
            if (tag == "seed first" && Kit.Patterns)
            {   // play1：本編の 1 階（拾える物 約 54・探す家具 17〜41）に近い数
                Check($"loot: items on the floor near vanilla ({items}, want >= 40)", items >= 40);
                Check($"loot: search furniture near vanilla ({chance}, want >= 17)", chance >= 17);
            }
        }

        static System.Collections.IEnumerator Frames(int n)
        {
            var dts = new List<float>();
            for (int i = 0; i < n; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
            dts.Sort();
            float avg = dts.Average(), p99 = dts[(int)(dts.Count * 0.99f)];
            Log($"frames {n}: avg {avg:0.0} ms ({1000f / avg:0} fps), 1% low {p99:0.0} ms ({1000f / p99:0} fps)");
        }

        static void Teleport(Vector3 p, Vector3 look)
        {
            var fps = Refs.Fps; if (fps == null) return;
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            fps.transform.position = p; look.y = 0f; if (look.sqrMagnitude > 0.01f) fps.transform.rotation = Quaternion.LookRotation(look);
            if (cc != null) cc.enabled = true;
        }
        // ゲームの「カードを選ぶ」画面が出ていたら 1 枚目を選んで閉じる（撮影の邪魔になる）
        public static void PickCard()
        {
            try
            {
                var c = Object.FindObjectsOfType<CardsManager>().FirstOrDefault();
                if (c == null || c.CanvasGroup == null || c.CanvasGroup.alpha < 0.5f) return;
                var b = c.CardParent.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(x => x.interactable);
                b?.onClick?.Invoke();
                Log($"picked a card ({b != null})");
            }
            catch { }
        }
        static void GoRoom(int k)
        {
            PickCard();
            var lp = Start?.levelParent; if (lp == null) return;
            var rooms = new List<(string n, Bounds b)>();
            for (int i = 0; i < lp.childCount; i++)
            {
                var c = lp.GetChild(i); if (!Floor.IsMall(c.name)) continue;
                Transform f = null; foreach (var x in c.GetComponentsInChildren<Transform>()) if (x.name == "floor") { f = x; break; }
                if (f == null) continue;
                var r = f.GetComponent<Renderer>(); rooms.Add((c.name, r.bounds));
            }
            rooms.Sort((a, b) => (b.b.size.x * b.b.size.z).CompareTo(a.b.size.x * a.b.size.z));
            // 種類が違う部屋を選ぶ
            var pick = rooms.GroupBy(r => r.n.Split('_')[0]).Select(g => g.First()).ToList();
            if (k >= pick.Count) return;
            var bb = pick[k].b;
            var from = new Vector3(bb.min.x + 1.2f, bb.max.y + 0.1f, bb.min.z + 1.2f);
            Teleport(from, bb.center - from);
            Log($"room shot {k}: '{pick[k].n}' size {bb.size.x:0}x{bb.size.z:0}");
        }

        // 比べる用：同じ階にあるゲームのオフィスの部屋（受付）
        static void GoOffice()
        {
            PickCard();
            var lp = Start?.levelParent; if (lp == null) return;
            for (int i = 0; i < lp.childCount; i++)
            {
                var c = lp.GetChild(i); if (!c.name.StartsWith("Office_Reception")) continue;
                var rs = c.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var from = new Vector3(b.min.x + 1.5f, Start.transform.position.y + 0.1f, b.min.z + 1.5f);
                Teleport(from, b.center - from); Log($"office shot: '{c.name}' size {b.size.x:0}x{b.size.z:0}"); return;
            }
        }
        // 見下ろし図：床から 2.6 m の高さの正射影カメラ（天井は写らない）。湧き位置に色の玉
        static GameObject _top; static readonly List<GameObject> _marks = new();
        static void Top(bool on)
        {
            PickCard();
            if (!on) { if (_top != null) Object.Destroy(_top); foreach (var m in _marks) if (m != null) Object.Destroy(m); _marks.Clear(); return; }
            var el = Start; var lp = el?.levelParent; if (lp == null) return;
            var rs = lp.GetComponentsInChildren<Renderer>(false).Where(r => r.bounds.size.magnitude < 60f && (r.bounds.center - el.transform.position).magnitude < 150f).ToList();
            if (rs.Count == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float floorY = el.transform.position.y;
            Material M(Color c) { var m = new Material(rs[0].sharedMaterial); foreach (var p in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(p)) m.SetTexture(p, null); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 3f); } return m; }
            var yel = M(Color.yellow); var grn = M(Color.green); var red = M(Color.red);
            void Mark(Vector3 p, Material m, float size) { var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(g.GetComponent<Collider>()); g.transform.position = new Vector3(p.x, floorY + 2.2f, p.z); g.transform.localScale = Vector3.one * size; g.GetComponent<Renderer>().sharedMaterial = m; _marks.Add(g); }
            foreach (var x in lp.GetComponentsInChildren<LootSpawnPoint>(false)) Mark(x.transform.position, yel, 0.6f);
            foreach (var x in lp.GetComponentsInChildren<LootableChanceItems>(false)) Mark(x.transform.position, grn, 0.8f);
            foreach (var x in lp.GetComponentsInChildren<EnemySpawner>(false)) Mark(x.transform.position, red, 1.2f);
            _top = new GameObject("FPMall top camera");
            var cam = _top.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = Math.Max(b.size.x * 9f / 16f, b.size.z) * 0.52f;
            cam.transform.position = new Vector3(b.center.x, floorY + 2.6f, b.center.z); cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 6f; cam.depth = 100f;
            var lg = new GameObject("FPMall top light"); lg.transform.SetParent(_top.transform, false); lg.transform.rotation = Quaternion.Euler(70f, 30f, 0f);
            var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.2f; li.shadows = LightShadows.None;
            Log($"top view: size {b.size.x:0}x{b.size.z:0} m, marks {_marks.Count}");
        }
    }
}
