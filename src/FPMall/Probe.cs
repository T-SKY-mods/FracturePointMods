using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppDungeonArchitect;
using Il2CppDungeonArchitect.Builders.Snap;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // Phase 0 の調査（autotest -Dev -Scenario mallprobe、FP_MALL_LOC=0..3 で階の種類）：
    //   エンドレスの階の作り方（Dungeon Architect の Snap の部品・つなぎ目）、出口のエレベーター、
    //   描画の量（メッシュ・三角形・マテリアル・テクスチャ・ライト）、明るさの設定、敵・戦利品の仕組みを記録し、部屋を撮影する
    public static class Probe
    {
        public static void Register() { TestMode.ExternalScenarios["mallprobe"] = Steps; TestMode.ExternalScenarios["mallprops"] = PropSteps; }

        // ゲームの部屋の部品にある小物の一覧（名前・メッシュ・大きさ・マテリアル・三角形）を UserData/FPMall/props.tsv に書く
        static List<(string, Action)> PropSteps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4, "wait hub");
            s.Add(("start run", () => { if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }));
            Wait(s, 16, "wait lobby");
            s.Add(("props", () => { try { DumpProps(); } catch (Exception e) { Log("props failed: " + e); } }));
            Wait(s, 2);
            return s;
        }
        static void DumpProps()
        {
            var seen = new Dictionary<string, string>();
            foreach (var c in Resources.FindObjectsOfTypeAll<SnapConfig>())
            {
                if (c?.Modules == null) continue;
                foreach (var m in c.Modules)
                {
                    if (m?.module == null) continue;
                    foreach (var mf in m.module.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf == null || mf.sharedMesh == null) continue;
                        var mesh = mf.sharedMesh; var key = mesh.name;
                        if (seen.ContainsKey(key)) continue;
                        var sz = Vector3.Scale(mesh.bounds.size, mf.transform.lossyScale);
                        long tris = 0; try { for (int i = 0; i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(i) / 3; } catch { }
                        var mr = mf.GetComponent<MeshRenderer>();
                        var mats = mr != null ? string.Join(",", mr.sharedMaterials.Where(x => x != null).Select(x => x.name)) : "";
                        string path = mf.name; var tr = mf.transform.parent; for (int k = 0; k < 3 && tr != null && tr != m.module.transform; k++) { path = tr.name + "/" + path; tr = tr.parent; }
                        seen[key] = $"{c.gameObject.name}	{m.module.name}	{path}	{key}	{sz.x:0.00}x{sz.y:0.00}x{sz.z:0.00}	{tris}	{mats}	{(mf.GetComponent<Collider>() != null ? "col" : "")}	{(mf.GetComponent<LODGroup>() != null || mf.GetComponentInParent<LODGroup>() != null ? "lod" : "")}";
                    }
                }
            }
            var p = System.IO.Path.Combine(Config.Dir, "props.tsv");
            System.IO.File.WriteAllLines(p, new[] { "config	module	path	mesh	size	tris	materials	collider	lod" }.Concat(seen.Values));
            Log($"props: {seen.Count} unique meshes -> {p}");
        }
        static void Log(string m) => Main.Log("[probe] " + m);
        static void Wait(List<(string, Action)> s, int n, string name = "wait") { for (int i = 0; i < n; i++) s.Add((name, () => { })); }
        static string ShotDir => Path.Combine(Core.Dir, "mall_shots");
        static int Loc => int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_LOC"), out var l) ? l : 0;
        static void Shot(string name) { Directory.CreateDirectory(ShotDir); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"probe_loc{Loc}_{name}.png")); }

        static bool _patched;
        static void ForceLoc(ref int forcedLocation) { forcedLocation = Loc; Log($"forcing location {Loc}"); }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4, "wait hub");
            s.Add(("start run", () =>
            {
                if (!_patched)
                {
                    _patched = true;
                    var h = new HarmonyLib.Harmony("fpmall.probe");
                    h.Patch(HarmonyLib.AccessTools.Method(typeof(LevelElevator), "SetupEndlessFloor"), new HarmonyLib.HarmonyMethod(typeof(Probe), nameof(ForceLoc)));
                }
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18, "wait load");
            s.Add(("swap modules", () => { if (Swap) try { SwapModules(); } catch (Exception e) { Log("swap failed: " + e); } }));
            s.Add(("ride up", () => MoveUp()));
            Wait(s, 20, "wait floor");
            s.Add(("restore modules", () => { try { Restore(); } catch (Exception e) { Log("restore failed: " + e); } }));
            s.Add(("invincible", () => { try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            s.Add(("configs", () => { try { DumpConfigs(); } catch (Exception e) { Log("configs failed: " + e); } }));
            s.Add(("dungeon", () => { try { DumpDungeon(); } catch (Exception e) { Log("dungeon failed: " + e); } }));
            s.Add(("render", () => { try { DumpRender(); } catch (Exception e) { Log("render failed: " + e); } }));
            s.Add(("gameplay", () => { try { DumpGameplay(); } catch (Exception e) { Log("gameplay failed: " + e); } }));
            s.Add(("frames", () => MelonLoader.MelonCoroutines.Start(Frames(300))));
            Wait(s, 6, "measuring");
            // 撮影：部屋の真ん中 3 か所（大きい順）と見下ろし
            for (int i = 0; i < 3; i++) { int k = i; s.Add(("go room " + k, () => GoRoom(k))); Wait(s, 2, "settle"); s.Add(("shot room " + k, () => Shot("room" + k))); }
            s.Add(("go exit", () => GoExit())); Wait(s, 2, "settle"); s.Add(("shot exit", () => Shot("exit")));
            s.Add(("top", () => TopCam(true))); Wait(s, 2, "settle"); s.Add(("shot top", () => Shot("top"))); s.Add(("top off", () => TopCam(false)));
            Wait(s, 2);
            return s;
        }

        // ---------- 階の作り方 ----------
        static void DumpConfigs()
        {
            foreach (var c in Resources.FindObjectsOfTypeAll<SnapConfig>())
            {
                if (c == null) continue;
                var mods = c.Modules;
                Log($"SnapConfig '{c.gameObject.name}' modules {mods?.Length ?? 0}, flow '{(c.snapFlow != null ? c.snapFlow.name : "none")}', rotate {c.RotateModulesToFit}, contraction {c.CollisionTestContraction}, hideDup {c.hideDuplicateDoors}, power {c.MaxProcessingPower}, seed {c.Seed}");
                if (mods == null) continue;
                foreach (var m in mods)
                {
                    if (m == null || m.module == null) { Log("  module null"); continue; }
                    var cons = m.module.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true);
                    var size = PrefabSize(m.module);
                    Log($"  [{m.category}] '{m.module.name}' size {size.x:0.0}x{size.y:0.0}x{size.z:0.0} connections {cons.Length}: " +
                        string.Join("; ", cons.Select(x => $"{x.category}@{m.module.transform.InverseTransformPoint(x.transform.position):F1} fwd {m.module.transform.InverseTransformDirection(x.transform.forward):F0} door '{x.doorObject?.name}' wall '{x.wallObject?.name}'")));
                }
            }
            foreach (var d in Resources.FindObjectsOfTypeAll<Dungeon>())
                if (d != null) Log($"Dungeon '{d.gameObject.name}' scene '{d.gameObject.scene.name}' config {d.Config?.GetIl2CppType().Name} '{d.Config?.gameObject.name}' builder {d.GetComponent<DungeonBuilder>()?.GetIl2CppType().Name}");
        }

        // プレハブの大きさ（メッシュの範囲を合わせる。プレハブの Renderer.bounds は空のため）
        static Vector3 PrefabSize(GameObject go)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                foreach (var corner in new[] { new Vector3(-1, -1, -1), new Vector3(1, 1, 1), new Vector3(-1, 1, -1), new Vector3(1, -1, 1) })
                {
                    var w = go.transform.InverseTransformPoint(mf.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, corner)));
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
                }
            }
            return b.size;
        }

        static readonly List<(string name, Bounds b)> _rooms = new();
        static void DumpDungeon()
        {
            foreach (var el in Core.FindAll<LevelElevator>())
                Log($"LevelElevator '{el.name}' at {el.transform.position:F1} floor {el.CurrentFloor} builder '{el.LevelBuilder?.gameObject.name}' config '{el.LevelBuilder?.Config?.gameObject.name}' enter {el.EnterCollider?.bounds.center:F1} size {el.EnterCollider?.bounds.size:F1} levelParent '{el.levelParent?.name}' orientations {el.levelOrientations?.Length}");
            _rooms.Clear();
            var fps = Refs.Fps;
            foreach (var d in Core.FindAll<Dungeon>())
            {
                if (d == null || !d.gameObject.activeInHierarchy) continue;
                Log($"active Dungeon '{d.name}' children {d.transform.childCount}");
            }
            // 作られた部品：GeneratedLevel（levelParent）の子と孫
            foreach (var el in Core.FindAll<LevelElevator>())
            {
                var lp = el.levelParent; if (lp == null) continue;
                Log($"levelParent '{lp.name}' children {lp.childCount}");
                for (int i = 0; i < lp.childCount; i++)
                {
                    var c = lp.GetChild(i);
                    Log($"  child '{c.name}' active {c.gameObject.activeSelf} children {c.childCount} pos {c.position:F1}");
                    for (int j = 0; j < 0; j++)
                    {
                        var g = c.GetChild(j);
                        var rs = g.GetComponentsInChildren<Renderer>(false);
                        if (rs.Length == 0) { Log($"    '{g.name}' (no renderers) children {g.childCount}"); continue; }
                        var b = rs[0].bounds; foreach (var x in rs) b.Encapsulate(x.bounds);
                        _rooms.Add((g.name, b));
                        int cons = g.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true).Length;
                        Log($"    '{g.name}' center {b.center:F1} size {b.size:F1} renderers {rs.Length} connections {cons} lights {g.GetComponentsInChildren<Light>(false).Length}");
                    }
                }
            }
            // シーンの根の物（どこに階が作られたか）
            var names = new HashSet<string>();
            foreach (var c in Resources.FindObjectsOfTypeAll<SnapConfig>()) if (c?.Modules != null) foreach (var m in c.Modules) if (m?.module != null) names.Add(m.module.name);
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach (var root in sc.GetRootGameObjects())
            {
                if (root == null || !root.activeInHierarchy) continue;
                int rc = root.GetComponentsInChildren<Renderer>(false).Length;
                if (rc > 30) Log($"scene root '{root.name}' renderers {rc} children {root.transform.childCount}");
            }
            // 部品の名前の物（Clone を含む）を探して、その親ごとに数える
            var hits = new Dictionary<string, int>();
            foreach (var tr in Core.FindAll<Transform>())
            {
                if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                var n = tr.name.Replace("(Clone)", "").Trim();
                if (!names.Contains(n)) continue;
                var key = (tr.parent != null ? tr.parent.name : "-") + " / " + (tr.parent?.parent != null ? tr.parent.parent.name : "-");
                hits[key] = hits.TryGetValue(key, out var q) ? q + 1 : 1;
                var rs = tr.GetComponentsInChildren<Renderer>(false);
                if (rs.Length == 0) continue;
                var bb = rs[0].bounds; foreach (var x in rs) bb.Encapsulate(x.bounds);
                if (bb.size.y > 40f) continue;
                _rooms.Add((tr.name, bb));
                Log($"module instance '{tr.name}' parent '{tr.parent?.name}' center {bb.center:F1} size {bb.size:F1} renderers {rs.Length} lights {tr.GetComponentsInChildren<Light>(false).Length} loot points {tr.GetComponentsInChildren<LootSpawnPoint>(false).Length} chance {tr.GetComponentsInChildren<LootableChanceItems>(false).Length}");
            }
            Log("module parents: " + string.Join(", ", hits.Select(kv => $"{kv.Key} x{kv.Value}")));
            // 作られた部品：SnapConnection の親（部品の根）ごとに範囲を出す
            var roots = new Dictionary<IntPtr, Transform>();
            foreach (var c in Core.FindAll<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>())
            {
                var t = c.transform; while (t.parent != null && t.parent.GetComponent<Dungeon>() == null && t.parent.parent != null && !t.parent.name.Contains("Dungeon")) t = t.parent;
                roots[t.Pointer] = t;
            }
            foreach (var r in roots.Values)
            {
                var rs = r.GetComponentsInChildren<Renderer>(false);
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var x in rs) b.Encapsulate(x.bounds);
                int cons = r.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true).Length;
                Log($"module '{r.name}' parent '{r.parent?.name}' center {b.center:F1} size {b.size:F1} connections {cons} renderers {rs.Length}");
            }
            _rooms.RemoveAll(r => r.b.size.x > 40f || r.b.size.z > 40f);
            _rooms.Sort((a, c) => (c.name.StartsWith("Mall") ? 1 : 0) != (a.name.StartsWith("Mall") ? 1 : 0) ? (c.name.StartsWith("Mall") ? 1 : 0) - (a.name.StartsWith("Mall") ? 1 : 0) : (c.b.size.x * c.b.size.z).CompareTo(a.b.size.x * a.b.size.z));
            if (fps != null) Log($"player at {fps.transform.position:F1}");
        }

        // ---------- 描画の量 ----------
        static void DumpRender()
        {
            var fps = Refs.Fps;
            var rs = Core.FindAll<Renderer>().Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy && (fps == null || !r.transform.IsChildOf(fps.transform))).ToList();
            long tris = 0; int skinned = 0, lodGroups = Core.FindAll<LODGroup>().Count();
            var mats = new HashSet<IntPtr>(); var shaders = new Dictionary<string, int>(); var texSizes = new Dictionary<string, int>(); var texSeen = new HashSet<IntPtr>();
            long texBytes = 0;
            foreach (var r in rs)
            {
                Mesh m = null;
                if (r is SkinnedMeshRenderer sm) { m = sm.sharedMesh; skinned++; }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf != null) m = mf.sharedMesh; }
                if (m != null) { try { for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3; } catch { } }
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null || !mats.Add(mat.Pointer)) continue;
                    var sn = mat.shader != null ? mat.shader.name : "?"; shaders[sn] = shaders.TryGetValue(sn, out var n) ? n + 1 : 1;
                    foreach (var prop in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap" })
                    {
                        if (!mat.HasProperty(prop)) continue;
                        var tx = mat.GetTexture(prop); if (tx == null || !texSeen.Add(tx.Pointer)) continue;
                        string k = $"{prop}:{Math.Max(tx.width, tx.height)}"; texSizes[k] = texSizes.TryGetValue(k, out var q) ? q + 1 : 1;
                        texBytes += (long)tx.width * tx.height;   // 目安（1 画素 1 バイト換算、圧縮は無視）
                    }
                }
            }
            Log($"renderers {rs.Count} (skinned {skinned}), triangles {tris}, materials {mats.Count}, LODGroups {lodGroups}, unique textures {texSeen.Count} (~{texBytes / 1048576} M texels)");
            Log("shaders: " + string.Join(", ", shaders.OrderByDescending(x => x.Value).Select(x => $"{x.Key} x{x.Value}")));
            Log("textures: " + string.Join(", ", texSizes.OrderBy(x => x.Key).Select(x => $"{x.Key} x{x.Value}")));
            // 代表的な素材：床・壁らしい大きなメッシュのマテリアル（テクセル密度の見積もり用に UV と大きさ）
            foreach (var r in rs.Where(r => r is MeshRenderer).OrderByDescending(r => r.bounds.size.x * r.bounds.size.z + r.bounds.size.y * Math.Max(r.bounds.size.x, r.bounds.size.z)).Take(12))
            {
                var mf = r.GetComponent<MeshFilter>(); var m = mf?.sharedMesh; var mat = r.sharedMaterial;
                var tx = mat != null && mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                string uv = "";
                try
                {
                    if (m != null && m.isReadable && m.uv.Length > 0)
                    {
                        // 三角形 1 つ目の世界の長さと UV の長さ → 1 m あたりの画素
                        var v = m.vertices; var u = m.uv; var ix = m.triangles;
                        double ws = 0, us = 0; for (int i = 0; i + 2 < Math.Min(ix.Length, 300); i += 3) { ws += (r.transform.TransformPoint(v[ix[i]]) - r.transform.TransformPoint(v[ix[i + 1]])).magnitude; us += (u[ix[i]] - u[ix[i + 1]]).magnitude; }
                        var st = mat != null && mat.HasProperty("_BaseMap") ? mat.GetTextureScale("_BaseMap") : Vector2.one;
                        if (ws > 0 && tx != null) uv = $" texel density ~{us * st.x * tx.width / ws:0} px/m";
                    }
                    else uv = " (mesh not readable)";
                }
                catch { }
                Log($"big mesh '{r.name}' size {r.bounds.size:F1} tris {(m != null ? m.triangles.Length / 3 : 0)} mat '{mat?.name}' shader '{mat?.shader?.name}' base {tx?.width}x{tx?.height}{uv}");
            }
            // 物の大きさ別の三角形の目安
            var buckets = new Dictionary<string, List<long>> { ["small <0.5m"] = new(), ["mid 0.5-2.5m"] = new(), ["large >2.5m"] = new() };
            foreach (var r in rs.OfType<MeshRenderer>())
            {
                var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null) continue;
                float sz = r.bounds.size.magnitude; long t = 0; try { for (int i = 0; i < m.subMeshCount; i++) t += m.GetIndexCount(i) / 3; } catch { }
                buckets[sz < 0.5f ? "small <0.5m" : sz < 2.5f ? "mid 0.5-2.5m" : "large >2.5m"].Add(t);
            }
            foreach (var kv in buckets) if (kv.Value.Count > 0) { var l = kv.Value.OrderBy(x => x).ToList(); Log($"tris {kv.Key}: n {l.Count}, median {l[l.Count / 2]}, p90 {l[(int)(l.Count * 0.9)]}, max {l.Last()}"); }

            // ライト・反射・ライトマップ・環境光・フォグ・ポストプロセス
            var lights = Core.FindAll<Light>().Where(l => l != null && l.enabled && l.gameObject.activeInHierarchy).ToList();
            Log($"lights {lights.Count}: " + string.Join(", ", lights.GroupBy(l => $"{l.type}/{l.shadows}").Select(g => $"{g.Key} x{g.Count()}")));
            foreach (var l in lights.Take(6)) Log($"  light '{l.name}' {l.type} color {l.color} intensity {l.intensity:0.##} range {l.range:0.#} shadows {l.shadows}");
            Log($"reflection probes {Core.FindAll<ReflectionProbe>().Count()}, light probes {(LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0)}");
            Log($"ambient mode {RenderSettings.ambientMode} sky {RenderSettings.ambientSkyColor} equator {RenderSettings.ambientEquatorColor} ground {RenderSettings.ambientGroundColor} intensity {RenderSettings.ambientIntensity}; fog {RenderSettings.fog} {RenderSettings.fogMode} color {RenderSettings.fogColor} density {RenderSettings.fogDensity} start {RenderSettings.fogStartDistance} end {RenderSettings.fogEndDistance}");
            foreach (var v in Core.FindAll<UnityEngine.Rendering.Volume>())
            {
                var p = v.sharedProfile;
                Log($"volume '{v.name}' global {v.isGlobal} weight {v.weight} priority {v.priority} profile '{p?.name}': " + (p != null ? string.Join(", ", p.components.ToArray().Select(c => c.GetIl2CppType().Name + (c.active ? "" : "(off)"))) : ""));
            }
            var cam = Camera.main;
            if (cam != null) Log($"camera fov {cam.fieldOfView:0} near {cam.nearClipPlane} far {cam.farClipPlane} hdr {cam.allowHDR} occlusion culling {cam.useOcclusionCulling}; screen {Screen.width}x{Screen.height}; quality '{QualitySettings.names[QualitySettings.GetQualityLevel()]}' shadows dist {QualitySettings.shadowDistance}; gpu '{SystemInfo.graphicsDeviceName}' cpu '{SystemInfo.processorType}' ram {SystemInfo.systemMemorySize}MB vram {SystemInfo.graphicsMemorySize}MB");
            Log($"colliders {Core.FindAll<Collider>().Count()}, physics materials? navmesh surfaces {Core.FindAll<Unity.AI.Navigation.NavMeshSurface>().Count()}");
        }

        // ---------- 敵・戦利品の仕組み ----------
        static void DumpGameplay()
        {
            Log($"enemy spawners {Core.FindAll<EnemySpawner>().Count()}, enemies {Core.FindAll<Il2CppEnemyAI.EnemyHealth>().Count()}, difficulty stopwatch {Core.FindAll<DifficultyStopwatch>().Count()}");
            foreach (var sp in Core.FindAll<EnemySpawner>().Take(5)) Log($"  spawner '{sp.name}' at {sp.transform.position:F1} parent '{sp.transform.parent?.name}'");
            var lsp = Core.FindAll<LootSpawnPoint>().ToList();
            Log($"loot spawn points {lsp.Count}: " + string.Join(", ", lsp.GroupBy(p => p.transform.parent?.name ?? "-").Select(g => $"{g.Key} x{g.Count()}").Take(15)));
            var li = Core.FindAll<LootableItem>().ToList();
            Log($"lootable items (containers) {li.Count}: " + string.Join(", ", li.GroupBy(p => p.name).Select(g => $"{g.Key} x{g.Count()}").Take(25)));
            var lc = Core.FindAll<LootableChanceItems>().ToList();
            Log($"chance items {lc.Count}: " + string.Join(", ", lc.GroupBy(p => p.name).Select(g => $"{g.Key} x{g.Count()}").Take(15)));
            Log($"vending {Core.FindAll<VendingMachine>().Count()}, ATM {Core.FindAll<ATM>().Count()}, exchanger {Core.FindAll<Exchanger>().Count()}, doors {Core.FindAll<DoorInteraction>().Count()}");
        }

        static System.Collections.IEnumerator Frames(int n)
        {
            var dts = new List<float>();
            for (int i = 0; i < n; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
            dts.Sort();
            float avg = dts.Average(), p99 = dts[(int)(dts.Count * 0.99f)];
            Log($"frames {n}: avg {avg:0.0} ms ({1000f / avg:0} fps), 1% low {p99:0.0} ms ({1000f / p99:0} fps), max {dts.Last():0.0} ms");
        }

        // ---------- 実験：自作の部品をゲームの生成器に入れる（FP_MALL_SWAP=1） ----------
        static bool Swap => Environment.GetEnvironmentVariable("FP_MALL_SWAP") == "1";
        static SnapConfig _cfg; static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SnapModuleEntry> _orig;
        static void SwapModules()
        {
            _cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
            if (_cfg == null) { Log("office config not found"); return; }
            _orig = _cfg.Modules;
            var holder = new GameObject("FPMall templates"); holder.SetActive(false); Object.DontDestroyOnLoad(holder);
            var med = _orig.First(m => m.category == "Office_Medium").module;
            var thin = _orig.First(m => m.module != null && m.module.name == "Room_Clean").module;
            // 1) ゲームの部屋の複製（名前を変え、赤い箱を置く）
            var clone = Object.Instantiate(med, holder.transform); clone.name = "MallClone_Medium";
            var mk = GameObject.CreatePrimitive(PrimitiveType.Cube); mk.name = "MallMarker"; mk.transform.SetParent(clone.transform, false); mk.transform.localPosition = new Vector3(3f, 1f, 0f); mk.transform.localScale = new Vector3(0.6f, 2f, 0.6f);
            Object.Destroy(mk.GetComponent<Collider>());
            // 2) 箱だけで作った部屋（Room_Clean と同じつなぎ目を複製）
            var box = new GameObject("MallBox_Thin"); box.transform.SetParent(holder.transform, false);
            var mat = thin.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
            var tb = new Bounds(); bool any = false;
            foreach (var mf in thin.GetComponentsInChildren<MeshFilter>(true)) { if (mf?.sharedMesh == null) continue; var c = thin.transform.InverseTransformPoint(mf.transform.TransformPoint(mf.sharedMesh.bounds.center)); if (!any) { tb = new Bounds(c, Vector3.zero); any = true; } else tb.Encapsulate(c); }
            void Slab(string n, Vector3 c, Vector3 sz) { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.SetParent(box.transform, false); g.transform.localPosition = c; g.transform.localScale = sz; if (mat != null) g.GetComponent<MeshRenderer>().sharedMaterial = mat; }
            var con = thin.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true).First();
            var cp = thin.transform.InverseTransformPoint(con.transform.position);
            float floorY = cp.y - 0f;
            // つなぎ目（扉）は部屋の +Z 側の壁の上。部屋は扉から -Z へ 5 m、幅 4 m
            Slab("floor", new Vector3(cp.x, floorY - 0.05f, cp.z - 2.5f), new Vector3(4f, 0.1f, 5f));
            Slab("ceiling", new Vector3(cp.x, floorY + 3.0f, cp.z - 2.5f), new Vector3(4f, 0.1f, 5f));
            Slab("wall back", new Vector3(cp.x, floorY + 1.5f, cp.z - 5f), new Vector3(4f, 3f, 0.1f));
            Slab("wall left", new Vector3(cp.x - 2f, floorY + 1.5f, cp.z - 2.5f), new Vector3(0.1f, 3f, 5f));
            Slab("wall right", new Vector3(cp.x + 2f, floorY + 1.5f, cp.z - 2.5f), new Vector3(0.1f, 3f, 5f));
            var lamp = new GameObject("lamp"); lamp.transform.SetParent(box.transform, false); lamp.transform.localPosition = new Vector3(cp.x, floorY + 2.7f, cp.z - 2.5f);
            var li = lamp.AddComponent<Light>(); li.type = LightType.Point; li.range = 7f; li.intensity = 3f; li.color = new Color(1f, 0.4f, 0.3f);
            var conCopy = Object.Instantiate(con.gameObject, box.transform); conCopy.transform.localPosition = cp; conCopy.transform.localRotation = Quaternion.Inverse(thin.transform.rotation) * con.transform.rotation;
            Log($"thin connection local {cp:F2} (room bounds of Room_Clean centers {tb.center:F1} {tb.size:F1})");
            foreach (var (n, g) in new[] { ("prefab Office_Medium", med), ("clone", clone), ("prefab Room_Clean", thin), ("box", box) })
            {
                try { var bb = Il2CppDungeonArchitect.Frameworks.Snap.SnapUtils.GetSnapModuleBounds(g); Log($"snap bounds {n}: center {bb.center:F1} size {bb.size:F1}"); } catch (Exception e) { Log($"snap bounds {n} failed: {e.Message}"); }
            }
            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SnapModuleEntry>(_orig.Length);
            int nm = 0, nt = 0;
            for (int i = 0; i < _orig.Length; i++)
            {
                var o = _orig[i]; var e = new SnapModuleEntry { category = o.category, module = o.module };
                if (o.category == "Office_Medium") { e.module = clone; nm++; }
                else if (o.category == "Office_Thin") { e.module = box; nt++; }
                arr[i] = e;
            }
            _cfg.Modules = arr;
            Log($"swapped: Office_Medium x{nm} -> clone, Office_Thin x{nt} -> box");
        }
        static void Restore()
        {
            int clones = 0, boxes = 0;
            foreach (var el in Core.FindAll<LevelElevator>())
            {
                var lp = el.levelParent; if (lp == null) continue;
                for (int i = 0; i < lp.childCount; i++) { var n = lp.GetChild(i).name; if (n.StartsWith("MallClone")) clones++; if (n.StartsWith("MallBox")) boxes++; }
            }
            if (Swap) Log($"built floor has clones {clones}, boxes {boxes}");
            if (_cfg != null && _orig != null) { _cfg.Modules = _orig; Log("modules restored"); }
        }

        static void MoveUp()
        {
            var fps = Refs.Fps; var el = Core.FindAll<LevelElevator>().FirstOrDefault();
            if (el == null || fps == null) { Log("no elevator"); return; }
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            fps.transform.position = el.EnterCollider != null ? el.EnterCollider.bounds.center : el.transform.position;
            if (cc != null) cc.enabled = true;
            var b = Core.FindAll<ElevatorButton>().FirstOrDefault(x => x.type == ElevatorButton.ButtonType.Up && x.elevator != null && x.elevator.Pointer == el.Pointer && !x.activated);
            Log($"riding up with '{el.name}' (button {b?.name ?? "none"})");
            if (b != null) b.Interact(); else el.MoveToNextFloor();
        }

        // ---------- 撮影 ----------
        static void Teleport(Vector3 p, Vector3 look)
        {
            var fps = Refs.Fps; if (fps == null) return;
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            fps.transform.position = p; look.y = 0f; if (look.sqrMagnitude > 0.01f) fps.transform.rotation = Quaternion.LookRotation(look);
            if (cc != null) cc.enabled = true;
        }
        static void GoRoom(int k)
        {
            if (k >= _rooms.Count) return;
            var b = _rooms[k].b;
            // 部屋の端から中央を見る（床の高さを下に向けて探す）
            var from = new Vector3(b.min.x + b.size.x * 0.15f, b.max.y, b.min.z + b.size.z * 0.15f);
            if (Physics.Raycast(from, Vector3.down, out var h, b.size.y + 2f)) from = h.point + Vector3.up * 0.1f;
            Teleport(from, b.center - from);
            Log($"shot room {k} '{_rooms[k].name}' from {from:F1}");
        }
        static void GoExit()
        {
            var fps = Refs.Fps; var els = Core.FindAll<LevelElevator>().ToList();
            if (fps == null || els.Count == 0) return;
            var el = els.OrderByDescending(e => Vector3.Distance(fps.transform.position, e.transform.position)).First();
            var c = el.EnterCollider != null ? el.EnterCollider.bounds.center : el.transform.position;
            var from = c - el.transform.forward * 4f;
            if (Physics.Raycast(from + Vector3.up, Vector3.down, out var h, 4f)) from = h.point + Vector3.up * 0.1f;
            Teleport(from, c - from);
            Log($"exit elevator '{el.name}' at {c:F1}");
        }
        static GameObject _top;
        static void TopCam(bool on)
        {
            if (!on) { if (_top != null) Object.Destroy(_top); return; }
            if (_rooms.Count == 0) return;
            var b = _rooms[0].b; foreach (var r in _rooms) b.Encapsulate(r.b);
            _top = new GameObject("FPMall top camera");
            var cam = _top.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = Math.Max(b.size.x, b.size.z) * 0.55f;
            cam.transform.position = b.center + Vector3.up * (b.extents.y + 30f); cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 1f; cam.farClipPlane = b.size.y + 80f; cam.depth = 100f;
            Log($"floor bounds center {b.center:F1} size {b.size:F1}");
        }
    }
}
