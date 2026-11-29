using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // チームデスマッチ用の地図づくりの調査（autotest -Dev -Scenario mapsurvey）：
    // エンドレスの階（0 オフィス、1 刑務所、2・3 ギャラリー／駐車場）を順に作らせて、床の広さ（ナビメッシュ）・高さの段・
    // 部屋の区切り（壁）・敵の出現地点・エレベーターの位置を記録し、天井の下から真上の写真を撮る
    public static class MapSurvey
    {
        public static void Register() { TestMode.ExternalScenarios["mapsurvey"] = Steps; }
        static void Log(string m) => Core.Log("[mapsurvey] " + m);
        public static int ForceLocation { get => BotMaps.ForceLocation; set => BotMaps.ForceLocation = value; }
        public static string Seed { set => BotMaps.ForceSeed = uint.TryParse(value, out var s) ? s : 0u; }
        static void Patch() => BotMaps.Patch(new HarmonyLib.Harmony("FPSurvival.MapSurvey"));

        static readonly List<GameObject> _tmp = new();
        public static void ClearMarks() { foreach (var g in _tmp) if (g != null) Object.Destroy(g); _tmp.Clear(); }

        // 真上からの写真用のカメラ（天井の下から）。画面の上 = +z、右 = +x
        public static void TopCamera(float minX, float maxX, float minZ, float maxZ, float y)
        {
            var go = new GameObject("mapsurvey cam"); _tmp.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.depth = 100f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.orthographicSize = Mathf.Max((maxZ - minZ) / 2f, (maxX - minX) / 2f / cam.aspect) + 2f;
            go.transform.position = new Vector3((minX + maxX) / 2f, y + 1.85f, (minZ + maxZ) / 2f);
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var lg = new GameObject("mapsurvey light"); _tmp.Add(lg);
            var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.2f; lg.transform.rotation = Quaternion.Euler(80f, 20f, 0f);
            Log($"top camera at {go.transform.position:F1} size {cam.orthographicSize:0.0} x {minX:0.0}..{maxX:0.0} z {minZ:0.0}..{maxZ:0.0}");
        }

        static void Survey(int loc)
        {
            var fps = Refs.Fps;
            var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true;
            var p0 = fps != null ? fps.transform.position : Vector3.zero;
            Log($"=== location {loc}: player at {p0:F1}, scene {Main.Scene}");
            try
            {
                foreach (var d in Object.FindObjectsOfType<Il2CppDungeonArchitect.Dungeon>()) Log($"  dungeon '{d.name}' seed {d.Config?.Seed} builder {d.GetComponent<Il2CppDungeonArchitect.DungeonBuilder>()?.GetIl2CppType().FullName} active {d.gameObject.activeInHierarchy}");
            }
            catch (Exception e) { Log("dungeon probe " + e.Message); }
            // ナビメッシュ：プレイヤーの高さ ±12m を 3m おき、横 ±90m を 2m おき
            var levels = new SortedDictionary<int, List<Vector3>>();
            var path = new NavMeshPath();
            var start = NavMesh.SamplePosition(p0, out var sh0, 3f, NavMesh.AllAreas) ? sh0.position : p0;
            for (float dy = -12f; dy <= 12f; dy += 3f)
                for (float x = -110f; x <= 110f; x += 2f)
                    for (float z = -110f; z <= 110f; z += 2f)
                    {
                        var q = p0 + new Vector3(x, dy, z);
                        if (!NavMesh.SamplePosition(q, out var h, 1.0f, NavMesh.AllAreas)) continue;
                        if (Mathf.Abs(h.position.y - q.y) > 1.4f) continue;
                        // プレイヤーから歩いて行ける所だけ
                        if (Mathf.Abs(h.position.y - start.y) > 1.2f) continue;   // プレイヤーの階だけ（扉が閉じていても数える）
                        int key = Mathf.RoundToInt(h.position.y * 2f);   // 0.5m ごとの段
                        if (!levels.TryGetValue(key, out var l)) levels[key] = l = new List<Vector3>();
                        l.Add(h.position);
                    }
            foreach (var kv in levels.Where(k => k.Value.Count >= 20))
            {
                var vs = kv.Value.Distinct().ToList();
                Log($"  level y {kv.Key / 2f:0.0}: {vs.Count} pts, x {vs.Min(v => v.x):0.0}..{vs.Max(v => v.x):0.0} z {vs.Min(v => v.z):0.0}..{vs.Max(v => v.z):0.0}");
                // 行ごとの広がり（x を 6m ごと）
                for (float x = Mathf.Floor(vs.Min(v => v.x) / 6f) * 6f; x <= vs.Max(v => v.x); x += 6f)
                {
                    var row = vs.Where(v => v.x >= x && v.x < x + 6f).Select(v => v.z).OrderBy(z => z).ToList();
                    if (row.Count == 0) continue;
                    // 連続した区間
                    var runs = new List<string>(); float a = row[0], b = row[0];
                    foreach (var z in row.Skip(1)) { if (z - b > 2.5f) { runs.Add($"{a:0}..{b:0}"); a = z; } b = z; }
                    runs.Add($"{a:0}..{b:0}");
                    Log($"    x {x,4:0}: z {string.Join(" ", runs)}");
                }
            }
            // 敵の出現地点・エレベーター
            var sp = Object.FindObjectsOfType<EnemySpawner>().Select(s => s.transform.position).ToList();
            Log($"  enemy spawners {sp.Count}: {string.Join(" ", sp.Take(30).Select(v => v.ToString("F0")))}");
            foreach (var el in Object.FindObjectsOfType<LevelElevator>()) Log($"  elevator '{el.name}' at {el.transform.position:F1}");
            // 部屋の作り：床に立つ大きな物（壁・柱・家具）の数と種類（名前の頭ごと）
            var kinds = new Dictionary<string, int>();
            foreach (var c in Object.FindObjectsOfType<Collider>())
            {
                if (c == null || c.isTrigger || !c.enabled) continue;
                var b = c.bounds;
                if (Mathf.Abs(b.center.y - p0.y) > 6f || b.size.y < 0.6f || Vector3.Distance(new Vector3(b.center.x, p0.y, b.center.z), p0) > 90f) continue;
                string n = c.gameObject.name; int sp2 = n.IndexOfAny(new[] { ' ', '(', '_' }); if (sp2 > 2) n = n.Substring(0, sp2);
                kinds[n] = kinds.TryGetValue(n, out var k) ? k + 1 : 1;
            }
            Log("  colliders by name: " + string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key}:{k.Value}")));
            // 真上の写真：いちばん広い段の上、天井の下から
            var main = levels.OrderByDescending(k => k.Value.Count).First().Value;
            float minX = main.Min(v => v.x), maxX = main.Max(v => v.x), minZ = main.Min(v => v.z), maxZ = main.Max(v => v.z), y = main.Average(v => v.y);
            var go = new GameObject("mapsurvey cam"); _tmp.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.depth = 100f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.orthographicSize = Mathf.Max((maxZ - minZ) / 2f, (maxX - minX) / 2f / cam.aspect) + 3f;
            go.transform.position = new Vector3((minX + maxX) / 2f, y + 1.85f, (minZ + maxZ) / 2f);
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);   // 画面の上 = +z、右 = +x
            // 明るく：上からの光
            var lg = new GameObject("mapsurvey light"); _tmp.Add(lg);
            var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.2f; lg.transform.rotation = Quaternion.Euler(80f, 20f, 0f);
            // 10m の目盛り（白い点）とプレイヤー（緑）
            for (float gx = Mathf.Ceil(minX / 10f) * 10f; gx <= maxX; gx += 10f)
                for (float gz = Mathf.Ceil(minZ / 10f) * 10f; gz <= maxZ; gz += 10f) Mark(new Vector3(gx, y + 1.6f, gz), Color.white, 0.5f);
            Mark(p0 + Vector3.up * 1.6f, Color.green, 1.5f);
            foreach (var s in sp) Mark(new Vector3(s.x, y + 1.6f, s.z), Color.red, 0.8f);
            Log($"  top camera at {go.transform.position:F1} size {cam.orthographicSize:0.0} (x {minX:0}..{maxX:0} z {minZ:0}..{maxZ:0})");
            try { Openings(main, y); } catch (Exception e) { Log("openings failed " + e); }
            if (Environment.GetEnvironmentVariable("FP_SURVEY_MODULES") == "1") { try { Modules(); } catch (Exception e) { Log("modules failed " + e); } }
            if (Environment.GetEnvironmentVariable("FP_SURVEY_PIECES") == "1") { try { Pieces(); } catch (Exception e) { Log("pieces failed " + e); } }
            if (Environment.GetEnvironmentVariable("FP_SURVEY_PROPS") == "1") { try { Props(y); } catch (Exception e) { Log("props failed " + e); } }
            if (Environment.GetEnvironmentVariable("FP_SURVEY_LIGHT") == "1") { try { Lighting("floor", B0()); } catch (Exception e) { Log("lighting failed " + e); } }
            if (Environment.GetEnvironmentVariable("FP_SURVEY_DENSITY") == "1") { try { Density(y); } catch (Exception e) { Log("density failed " + e); } }
        }

        // 扉と、薄い壁をはさんで隣り合う所（壁を抜けば近道＝回り道ができる所）を探す
        static void Openings(List<Vector3> floorPts, float y)
        {
            foreach (var c in Object.FindObjectsOfType<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                var n = c.gameObject.name;
                if (!n.Contains("Door") && !n.Contains("door")) continue;
                var b = c.bounds;
                if (Mathf.Abs(b.center.y - y) > 3f) continue;
                Log($"  door '{n}' at {b.center:F1} size {b.size:F1} parent '{c.transform.parent?.name}'");
                Mark(new Vector3(b.center.x, y + 1.7f, b.center.z), Color.cyan, 0.9f);
            }
            int mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
            var path = new NavMeshPath();
            var cands = new List<(Vector3 a, Vector3 b, float gain, string col, Vector3 size, Vector3 center)>();
            float minX = floorPts.Min(v => v.x), maxX = floorPts.Max(v => v.x), minZ = floorPts.Min(v => v.z), maxZ = floorPts.Max(v => v.z);
            for (float x = minX; x <= maxX; x += 1f)
                for (float z = minZ; z <= maxZ; z += 1f)
                {
                    if (!NavMesh.SamplePosition(new Vector3(x, y, z), out var ha, 0.3f, NavMesh.AllAreas) || Mathf.Abs(ha.position.y - y) > 0.6f) continue;
                    var a = ha.position;
                    foreach (var d in new[] { Vector3.right, Vector3.forward })
                    {
                        if (!Physics.Raycast(a + Vector3.up * 1.2f, d, out var hit, 1.6f, mask, QueryTriggerInteraction.Ignore)) continue;
                        // 壁の向こう側（壁の厚さ＋少し）に床があるか
                        for (float g = hit.distance + 0.3f; g <= hit.distance + 1.0f; g += 0.35f)
                        {
                            var q = a + d * g;
                            if (!NavMesh.SamplePosition(q, out var hb, 0.25f, NavMesh.AllAreas) || Mathf.Abs(hb.position.y - y) > 0.6f) continue;
                            float pd = 999f;
                            if (NavMesh.CalculatePath(a, hb.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                            { pd = 0f; var cs = path.corners; for (int i = 1; i < cs.Length; i++) pd += Vector3.Distance(cs[i - 1], cs[i]); }
                            if (pd - g > 12f) cands.Add((a, hb.position, pd - g, hit.collider.gameObject.name, hit.collider.bounds.size, hit.collider.bounds.center));
                            break;
                        }
                    }
                }
            // 近い候補はまとめる（いちばん近道になる所を残す）
            var kept = new List<(Vector3 a, Vector3 b, float gain, string col, Vector3 size, Vector3 center)>();
            foreach (var c in cands.OrderByDescending(c => c.gain))
                if (!kept.Any(k => Vector3.Distance(k.a, c.a) < 4f)) kept.Add(c);
            Log($"  wall opening candidates {cands.Count}, groups {kept.Count}");
            int r = 0;
            foreach (var c in kept.Take(25))
            {
                Log($"    #{r} at {(c.a + c.b) / 2f:F1} {(Mathf.Abs(c.b.x - c.a.x) > 0.3f ? "x" : "z")} gain {(c.gain > 900 ? "unreached" : c.gain.ToString("0"))}m wall '{c.col}' size {c.size:F1} center {c.center:F1}");
                Mark(new Vector3((c.a.x + c.b.x) / 2f, y + 1.75f, (c.a.z + c.b.z) / 2f), r < 6 ? Color.yellow : new Color(1f, 0.5f, 0f), r < 6 ? 1.1f : 0.7f);
                r++;
            }
        }

        // 階の部品（部屋・廊下）：GeneratedLevel の子と、その中のつなぎ目（扉・ふさぎ）
        // 階を組む部品（床・壁・天井・明かり）の一覧：名前ごとの数・大きさ・当たり・材質
        static void Pieces()
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return;
            string Base(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
            var groups = gl.GetComponentsInChildren<MeshRenderer>(true).Where(r => r != null).GroupBy(r => Base(r.name)).OrderByDescending(g => g.Count()).ToList();
            Log($"piece kinds {groups.Count}");
            foreach (var g in groups.Take(140))
            {
                var r = g.First();
                var mf = r.GetComponent<MeshFilter>();
                var ms = mf != null && mf.sharedMesh != null ? Vector3.Scale(mf.sharedMesh.bounds.size, r.transform.lossyScale) : Vector3.zero;
                var col = r.GetComponent<Collider>();
                var mats = string.Join("+", r.sharedMaterials.Where(m => m != null).Select(m => m.name).Take(3));
                Log($"  piece '{g.Key}' x{g.Count()} mesh {ms:F2} world {r.bounds.size:F2} col {(col != null ? col.GetIl2CppType().Name : "-")} layer {r.gameObject.layer} static {r.gameObject.isStatic} mats [{mats}] path {PathOf(r.transform, gl.transform)}");
            }
            foreach (var g in gl.GetComponentsInChildren<Light>(true).GroupBy(l => $"{Base(l.name)} {l.type} i{l.intensity:0.0} r{l.range:0} c{l.color} sh{l.shadows}").OrderByDescending(g => g.Count()).Take(20))
                Log($"  light {g.Key} x{g.Count()}");
            Log($"ambient {RenderSettings.ambientMode} {RenderSettings.ambientLight} sky {RenderSettings.ambientSkyColor} fog {RenderSettings.fog} {RenderSettings.fogColor} {RenderSettings.fogDensity} probes {Object.FindObjectsOfType<ReflectionProbe>().Length} dirlights {Object.FindObjectsOfType<Light>().Count(l => l.type == LightType.Directional && l.isActiveAndEnabled)}");
            var surf = Object.FindObjectOfType<Unity.AI.Navigation.NavMeshSurface>();
            if (surf != null) Log($"navmesh surface '{surf.name}' collect {surf.collectObjects} geometry {surf.useGeometry} layers {surf.layerMask.value} agent {surf.agentTypeID} parent {(surf.transform.parent != null ? surf.transform.parent.name : "-")}");
        }
        static string PathOf(Transform t, Transform stop) { var s = t.name; while (t.parent != null && t.parent != stop) { t = t.parent; s = t.name + "/" + s; } return s; }

        // 部屋の家具・飾りの一覧：部屋（モジュール）ごとに、まとまった物の名前・大きさ・床からの高さ・壁までの距離
        static void Props(float fy)
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return;
            string Base(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
            Bounds B(Transform t) { var rs = t.GetComponentsInChildren<Renderer>(); var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero); foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
            var all = new Dictionary<string, (int n, Vector3 size, float lift, string where, float wall, bool col)>();
            for (int i = 0; i < gl.transform.childCount; i++)
            {
                var m = gl.transform.GetChild(i);
                var q = new Queue<(Transform, int)>();
                for (int j = 0; j < m.childCount; j++) q.Enqueue((m.GetChild(j), 1));
                while (q.Count > 0)
                {
                    var (t, d) = q.Dequeue();
                    var rs = t.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    var b = B(t);
                    float w = Mathf.Max(b.size.x, b.size.z);
                    bool prop = b.size.y >= 0.1f && b.size.y <= 3.2f && w >= 0.15f && w <= 5.5f && rs.Length <= 120;
                    if (!prop) { if (d < 4) for (int j = 0; j < t.childCount; j++) q.Enqueue((t.GetChild(j), d + 1)); continue; }
                    var name = Base(t.name);
                    // 壁までの距離（4 方向で一番近い当たり、この物以外）
                    float wall = 9f;
                    foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                        foreach (var h in Physics.RaycastAll(new Vector3(b.center.x, fy + 1.0f, b.center.z), dir, 6f))
                            if (h.collider != null && !h.transform.IsChildOf(t) && h.collider.bounds.size.y > 2.2f) wall = Mathf.Min(wall, h.distance - (Mathf.Abs(dir.x) > 0 ? b.extents.x : b.extents.z));
                    var key = name;
                    if (all.TryGetValue(key, out var v)) all[key] = (v.n + 1, v.size, v.lift, v.where.Contains(Base(m.name)) ? v.where : v.where + "," + Base(m.name), Mathf.Min(v.wall, wall), v.col);
                    else all[key] = (1, b.size, b.min.y - fy, Base(m.name), wall, t.GetComponentInChildren<Collider>() != null);
                    // 中の小物（机の上の物など）も見る
                    if (d < 4 && rs.Length > 1) for (int j = 0; j < t.childCount; j++) q.Enqueue((t.GetChild(j), d + 1));
                }
            }
            Log($"props {all.Count}");
            foreach (var kv in all.OrderBy(k => k.Value.lift > 1.5f ? 2 : k.Value.lift > 0.3f ? 1 : 0).ThenByDescending(k => k.Value.n))
                Log($"  prop '{kv.Key}' x{kv.Value.n} size {kv.Value.size:F2} lift {kv.Value.lift:F2} wall {kv.Value.wall:F1} col {kv.Value.col} in [{kv.Value.where}]");
        }

        // 物の密度：部屋（モジュール）ごとの床の広さと、床置き（壁際・部屋の中）・壁の飾り・机の上・天井の物の数
        static void Density(float fy)
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return;
            string Base(string n) => System.Text.RegularExpressions.Regex.Replace(n.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
            Bounds B(Transform t) { var rs = t.GetComponentsInChildren<Renderer>(); var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero); foreach (var r in rs) b.Encapsulate(r.bounds); return b; }
            var mods = new List<(Transform m, Bounds b)>();
            for (int i = 0; i < gl.transform.childCount; i++) { var m = gl.transform.GetChild(i); if (m.GetComponentInChildren<Renderer>() != null) mods.Add((m, B(m))); }
            var area = new Dictionary<Transform, float>();
            float total = 0f;
            var all = B(gl.transform);
            // 0.5m 毎にナビメッシュがあるかを見る（家具の下は数えない）
            for (float x = all.min.x; x <= all.max.x; x += 0.5f)
                for (float z = all.min.z; z <= all.max.z; z += 0.5f)
                {
                    if (!NavMesh.SamplePosition(new Vector3(x, fy, z), out var hit, 0.3f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - fy) > 0.6f) continue;
                    total += 0.25f;
                    foreach (var (m, mb) in mods) if (x >= mb.min.x && x <= mb.max.x && z >= mb.min.z && z <= mb.max.z) { area[m] = (area.TryGetValue(m, out var v) ? v : 0f) + 0.25f; break; }
                }
            int tw = 0, tf = 0, th = 0, tt = 0, tc = 0;
            var freeNames = new Dictionary<string, int>(); var wallNames = new Dictionary<string, int>(); var hangNames = new Dictionary<string, int>();
            var perType = new Dictionary<string, (float a, int w, int f, int h, int t, int c, int n)>();
            foreach (var (m, mb) in mods)
            {
                int w = 0, f = 0, h = 0, tp = 0, c = 0;
                var q = new Queue<(Transform, int, float)>();
                for (int j = 0; j < m.childCount; j++) q.Enqueue((m.GetChild(j), 1, -1f));
                while (q.Count > 0)
                {
                    var (t, d, parentTop) = q.Dequeue();
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    var rs = t.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    var b = B(t);
                    float wd = Mathf.Max(b.size.x, b.size.z);
                    bool prop = b.size.y >= 0.08f && b.size.y <= 3.2f && wd >= 0.12f && wd <= 5.5f && rs.Length <= 120;
                    if (!prop) { if (d < 5) for (int j = 0; j < t.childCount; j++) q.Enqueue((t.GetChild(j), d + 1, parentTop)); continue; }
                    float lift = b.min.y - fy;
                    string name = Base(t.name);
                    if (parentTop >= 0f) { if (b.min.y >= parentTop - 0.15f && wd < 1.0f) tp++; continue; }
                    float wall = 9f;
                    foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                        foreach (var hh in Physics.RaycastAll(new Vector3(b.center.x, Mathf.Clamp(b.center.y, fy + 0.5f, fy + 2.2f), b.center.z), dir, 6f))
                            if (hh.collider != null && !hh.transform.IsChildOf(t) && hh.collider.bounds.size.y > 2.2f) wall = Mathf.Min(wall, hh.distance - (Mathf.Abs(dir.x) > 0 ? b.extents.x : b.extents.z));
                    if (lift > 2.0f) c++;
                    else if (lift > 0.25f) { if (wall < 0.3f) { h++; hangNames[name] = hangNames.GetValueOrDefault(name) + 1; } else tp++; }
                    else if (wall < 0.4f) { w++; wallNames[name] = wallNames.GetValueOrDefault(name) + 1; }
                    else { f++; freeNames[name] = freeNames.GetValueOrDefault(name) + 1; }
                    // 机・テーブルの上の物
                    if (lift <= 0.25f && b.size.y < 1.3f && rs.Length > 1) for (int j = 0; j < t.childCount; j++) q.Enqueue((t.GetChild(j), d + 1, b.max.y));
                }
                float ar = area.TryGetValue(m, out var av) ? av : 0f;
                if (ar < 4f) continue;
                tw += w; tf += f; th += h; tt += tp; tc += c;
                var key = Base(m.name);
                var o = perType.TryGetValue(key, out var pv) ? pv : (0f, 0, 0, 0, 0, 0, 0);
                perType[key] = (o.Item1 + ar, o.Item2 + w, o.Item3 + f, o.Item4 + h, o.Item5 + tp, o.Item6 + c, o.Item7 + 1);
            }
            float per(int n, float a) => a > 0 ? n / a * 100f : 0f;
            Log($"density total floor {total:0}m2: per 100m2 wall-side {per(tw, total):0.0}, free {per(tf, total):0.0}, hung {per(th, total):0.0}, on top {per(tt, total):0.0}, ceiling {per(tc, total):0.0}");
            foreach (var kv in perType.OrderByDescending(k => k.Value.a))
                Log($"  room '{kv.Key}' x{kv.Value.n} {kv.Value.a:0}m2: wall-side {per(kv.Value.w, kv.Value.a):0.0} free {per(kv.Value.f, kv.Value.a):0.0} hung {per(kv.Value.h, kv.Value.a):0.0} top {per(kv.Value.t, kv.Value.a):0.0} ceil {per(kv.Value.c, kv.Value.a):0.0}");
            Log("  free-standing: " + string.Join(", ", freeNames.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key} {k.Value}")));
            Log("  wall-side: " + string.Join(", ", wallNames.OrderByDescending(k => k.Value).Take(40).Select(k => $"{k.Key} {k.Value}")));
            Log("  hung: " + string.Join(", ", hangNames.OrderByDescending(k => k.Value).Take(30).Select(k => $"{k.Key} {k.Value}")));
        }

        static Bounds B0()
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) return new Bounds(Vector3.zero, Vector3.one * 1000f);
            var rs = gl.GetComponentsInChildren<Renderer>(); var b = rs.Length > 0 ? rs[0].bounds : new Bounds(gl.transform.position, Vector3.zero); foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        // 明かりの調べ：光の種類・強さ・届く距離・影・ベイクの別、環境光、反射プローブ、ポストエフェクトの Volume、物のライトマップ
        public static void Lighting(string tag, Bounds area)
        {
            void L(string m) => Core.Log($"[light] {tag}: {m}");
            var lights = Object.FindObjectsOfType<Light>().Where(l => l != null && l.enabled && l.gameObject.activeInHierarchy && area.Contains(l.transform.position)).ToList();
            L($"lights {lights.Count}: " + string.Join(", ", lights.GroupBy(l => $"{l.type}/{l.shadows}/{l.bakingOutput.lightmapBakeType}").Select(g => $"{g.Key} x{g.Count()}")));
            foreach (var g in lights.GroupBy(l => l.type))
            {
                var ls = g.ToList();
                L($"  {g.Key}: intensity {ls.Min(l => l.intensity):0.0}-{ls.Max(l => l.intensity):0.0} avg {ls.Average(l => l.intensity):0.0}, range {ls.Min(l => l.range):0.0}-{ls.Max(l => l.range):0.0}, shadows {string.Join("/", ls.Select(l => l.shadows.ToString()).Distinct())}, strength {ls.Average(l => l.shadowStrength):0.00}, cull {string.Join("/", ls.Select(l => l.cullingMask).Distinct())}, color {ls[0].color}, temp {ls[0].colorTemperature:0}, spot {ls.Average(l => l.spotAngle):0}");
                foreach (var l in ls.Take(4)) L($"    {l.name} at {l.transform.position:F1} rot {l.transform.eulerAngles:F0} i {l.intensity:0.0} r {l.range:0.0} sh {l.shadows} res {l.shadowResolution} bias {l.shadowBias:0.00} render {l.renderMode} parent {(l.transform.parent != null ? l.transform.parent.name : "-")}");
            }
            L($"ambient mode {RenderSettings.ambientMode} light {RenderSettings.ambientLight} sky {RenderSettings.ambientSkyColor} eq {RenderSettings.ambientEquatorColor} ground {RenderSettings.ambientGroundColor} intensity {RenderSettings.ambientIntensity:0.00} refl {RenderSettings.reflectionIntensity:0.00} fog {RenderSettings.fog} {RenderSettings.fogColor} {RenderSettings.fogDensity:0.000}");
            var probes = Object.FindObjectsOfType<ReflectionProbe>().Where(p => p != null && p.enabled && area.Contains(p.transform.position)).ToList();
            L($"reflection probes {probes.Count}" + (probes.Count > 0 ? $" mode {probes[0].mode} size {probes[0].size:F1} intensity {probes[0].intensity:0.00}" : ""));
            var rends = Object.FindObjectsOfType<MeshRenderer>().Where(r => r != null && r.enabled && area.Contains(r.bounds.center)).ToList();
            L($"renderers {rends.Count}: lightmapped {rends.Count(r => r.lightmapIndex >= 0 && r.lightmapIndex < 65534)}, cast shadows {rends.Count(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)}, receive {rends.Count(r => r.receiveShadows)}, probes {rends.Count(r => r.lightProbeUsage != UnityEngine.Rendering.LightProbeUsage.Off)}");
            foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null) continue;
                var tn = mb.GetIl2CppType().Name;
                if (tn != "Volume") continue;
                var v = mb.TryCast<UnityEngine.Rendering.Volume>();
                if (v == null) continue;
                var prof = v.sharedProfile ?? v.profile;
                string comps = prof == null ? "-" : string.Join(", ", prof.components.ToArray().Where(c => c != null).Select(c => $"{c.GetIl2CppType().Name}{(c.active ? "" : "(off)")}"));
                L($"volume '{mb.name}' global {v.isGlobal} weight {v.weight:0.0} prio {v.priority:0} : {comps}");
            }
            var cam = Camera.main;
            if (cam != null)
            {
                var data = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                L($"camera post {(data != null ? data.renderPostProcessing.ToString() : "?")} hdr {cam.allowHDR} aa {(data != null ? data.antialiasing.ToString() : "?")} far {cam.farClipPlane:0}");
            }
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var ua = urp != null ? urp.TryCast<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>() : null;
            if (ua != null) L($"urp: main shadows {ua.supportsMainLightShadows}, additional shadows {ua.supportsAdditionalLightShadows}, shadow distance {ua.shadowDistance:0}, additional lights {ua.maxAdditionalLightsCount}, per-object {ua.additionalLightsRenderingMode}, soft {ua.supportsSoftShadows}");
        }

        static void Modules()
        {
            var gl = GameObject.Find("GeneratedLevel");
            if (gl == null) { Log("no GeneratedLevel"); return; }
            Log($"GeneratedLevel children {gl.transform.childCount}");
            for (int i = 0; i < gl.transform.childCount; i++)
            {
                var c = gl.transform.GetChild(i);
                var rs = c.GetComponentsInChildren<Renderer>(true);
                Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(c.position, Vector3.zero);
                foreach (var r in rs) b.Encapsulate(r.bounds);
                var comps = string.Join(",", c.GetComponents<Component>().Select(k => k.GetIl2CppType().Name).Where(n => n != "Transform"));
                var kids = string.Join(",", Enumerable.Range(0, Math.Min(c.childCount, 12)).Select(k => c.GetChild(k).name));
                Log($"  module {i} '{c.name}' pos {c.position:F1} rot {c.eulerAngles.y:0} bounds {b.center:F1} size {b.size:F1} comps [{comps}] lights {c.GetComponentsInChildren<Light>(true).Length} kids [{kids}]");
            }
            // 部品の型（プレハブ）：シーンに無い GameObject で、名前が部屋・廊下らしい物
            var assets = Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g != null && !g.scene.IsValid() && g.transform.parent == null).Select(g => g.name).Distinct().OrderBy(n => n).ToList();
            Log($"prefab roots {assets.Count}: " + string.Join(", ", assets.Where(n => System.Text.RegularExpressions.Regex.IsMatch(n, "(?i)room|corridor|hall|module|snap|office|prison|gallery|parking|cell|lobby|stair|connect|door"))));
            // つなぎ目らしい部品の型
            var types = Object.FindObjectsOfType<MonoBehaviour>().Select(m => m.GetIl2CppType().FullName).Where(n => n.Contains("DungeonArchitect")).GroupBy(n => n).Select(g => $"{g.Key}:{g.Count()}");
            Log("DA components in scene: " + string.Join(", ", types));
        }

        public static void Mark(Vector3 p, Color c, float size)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.position = p; g.transform.localScale = new Vector3(size, 0.1f, size);
            var r = g.GetComponent<Renderer>();
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (sh != null) r.material = new Material(sh);
            r.material.color = c; try { r.material.SetColor("_BaseColor", c); } catch { }
            _tmp.Add(g);
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            void W(int n, string name) { for (int i = 0; i < n; i++) s.Add((name, () => { })); }
            W(3, "wait hub");
            s.Add(("patch", Patch));
            var locs = (Environment.GetEnvironmentVariable("FP_SURVEY_LOCS") ?? "0").Split(',').Select(int.Parse).ToArray();
            var seeds = (Environment.GetEnvironmentVariable("FP_SURVEY_SEEDS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToArray();
            if (seeds.Length == 0) seeds = new[] { "" };
            int loc0 = locs[0];
            s.Add(("start", () =>
            {
                ForceLocation = loc0; Seed = seeds[0];
                try { Refs.Inv.DollarsCount = 1000000f; } catch { }
                Object.FindObjectsOfType<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            W(16, "wait load");
            int n = 0;
            foreach (int loc in locs)
                foreach (var seed in seeds)
                {
                    int l = loc; string sd = seed; int k = n++;
                    s.Add(($"ride {l}/{sd}", () =>
                    {
                        foreach (var g in _tmp) if (g != null) Object.Destroy(g);
                        _tmp.Clear();
                        ForceLocation = l; Seed = sd;
                        var el = GameObject.Find("LevelElevator_0")?.GetComponent<LevelElevator>(); var fps = Refs.Fps;
                        if (el == null || fps == null) { Log("no elevator"); return; }
                        var col = el.EnterCollider; var cc = fps.GetComponent<CharacterController>();
                        if (cc != null) cc.enabled = false; fps.transform.position = col != null ? col.bounds.center : el.transform.position; if (cc != null) cc.enabled = true;
                        try { el.MoveToNextFloor(); Log($"riding to location {l} seed {sd}"); } catch (Exception e) { Log("ride failed " + e.Message); }
                    }));
                    W(20, "wait floor");
                    s.Add(($"survey {l}", () => { try { Survey(l); } catch (Exception e) { Log("survey failed " + e); } }));
                    s.Add(($"shot {l}", () => { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", $"map_{l}_{(sd == "" ? "rnd" + k : sd)}.png")); }));
                    s.Add(("wait", () => { }));
                    if (Environment.GetEnvironmentVariable("FP_SURVEY_LIGHT") == "1")
                        for (int v = 0; v < 6; v++)
                        {
                            int vi = v;
                            s.Add(($"view {vi}", () =>
                            {
                                foreach (var g in _tmp) if (g != null) Object.Destroy(g);
                                _tmp.Clear();
                                var b = B0(); var rnd = new System.Random(vi * 7919 + 3);
                                for (int k = 0; k < 60; k++)
                                {
                                    var q = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (float)rnd.NextDouble()), Refs.Fps.transform.position.y, Mathf.Lerp(b.min.z, b.max.z, (float)rnd.NextDouble()));
                                    if (!NavMesh.SamplePosition(q, out var hit, 1.0f, NavMesh.AllAreas)) continue;
                                    float ang = (float)rnd.NextDouble() * 360f;
                                    Arena.Teleport(hit.position, Quaternion.Euler(0f, ang, 0f) * Vector3.forward);
                                    break;
                                }
                            }));
                            s.Add(($"view {vi} wait", () => { }));
                            s.Add(($"view {vi} shot", () => ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", $"ref_{l}_{vi}.png"))));
                        }
                }
            s.Add(("end", () => ForceLocation = -1));
            return s;
        }
    }
}
