using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using EnemyHealth = Il2CppEnemyAI.EnemyHealth;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦をエンドレスの階（オフィス・刑務所など）で：敵・戦利品を片づけ、扉を開けたままにし、
    // BotLayouts の設計どおりに壁を抜いて回り道を作り、遠い行き止まりをふさぎ、遮蔽物を置く。
    // 出現地点は設計の 2 か所（味方・敵）のまわり
    public static class BotDungeon
    {
        public static float FloorY;
        public static string PathStatus = "";
        public static Vector3 AllySpawn, EnemySpawn;
        public static int OpeningsMade, BlocksMade, CoverMade, DoorsOpened, EnemiesRemoved;
        static readonly List<GameObject> _made = new();
        static LevelElevator _start;
        static int _lastCount = -1; static float _stableSince;

        public static void Clear()
        {
            foreach (var g in _made) if (g != null) Object.Destroy(g);
            _made.Clear(); _openings.Clear();
            OpeningsMade = BlocksMade = CoverMade = DoorsOpened = EnemiesRemoved = 0;
            _start = null; _lastCount = -1;
            BotKit.Clear();
        }

        // 階ができたか（乗ってきたエレベーターの他にエレベーターがあり、床のナビメッシュがある）
        public static bool FloorReady(BotLayouts.Layout lay)
        {
            if (BotMaps.SeedAppliedAt < 0f || Time.realtimeSinceStartup - BotMaps.SeedAppliedAt < 2f) return false;
            // 設計の両方の出現地点に床ができている
            if (lay != null)
                foreach (var sp in new[] { lay.Ally, lay.Enemy })
                    if (!NavMesh.SamplePosition(new Vector3(sp.x, 1f, sp.z), out _, 3f, NavMesh.AllAreas)) return false;
            // 出口のエレベーター（乗ってきた物以外）ができて、そのまわりにナビメッシュがある
            var exit = Object.FindObjectsOfType<LevelElevator>().FirstOrDefault(e => e != null && e.name != "LevelElevator_0");
            if (exit == null || Refs.Fps == null) return false;
            var p = exit.EnterCollider != null ? exit.EnterCollider.bounds.center : exit.transform.position;
            if (!NavMesh.SamplePosition(p, out _, 4f, NavMesh.AllAreas)) return false;
            // 階は何フレームかかけて組み立てられるので、物の数が 1.5 秒変わらなくなるまで待つ
            var gl = GameObject.Find("GeneratedLevel");
            int n = gl != null ? gl.GetComponentsInChildren<Collider>(true).Length : 0;
            float now = Time.realtimeSinceStartup;
            if (n != _lastCount) { _lastCount = n; _stableSince = now; return false; }
            return n > 0 && now - _stableSince >= 1.5f;
        }

        public static void Setup(BotLayouts.Layout lay)
        {
            Clear();
            var fps = Refs.Fps;
            _start = GameObject.Find("LevelElevator_0")?.GetComponent<LevelElevator>();
            FloorY = fps != null ? fps.transform.position.y : 1f;
            if (NavMesh.SamplePosition(fps.transform.position, out var nh, 3f, NavMesh.AllAreas)) FloorY = nh.position.y;
            RemoveEnemies();
            OpenDoors();
            foreach (var ds in Object.FindObjectsOfType<DifficultyStopwatch>()) { try { ds.DisableTimer(); } catch { } }
            if (lay != null)
            {
                foreach (var o in lay.Openings) Open(o);
                foreach (var b in lay.Blocks) Block(b.a, b.b);
                AllySpawn = OnFloor(lay.Ally) ?? lay.Ally;
                EnemySpawn = OnFloor(lay.Enemy) ?? lay.Enemy;
            }
            Physics.SyncTransforms();
            // 壁を抜いたら、階のナビメッシュを作り直す（抜いた所をボットが通れるように）
            if (OpeningsMade > 0) Rebake();
            BotMatch.Log($"dungeon setup: floor y {FloorY:0.0}, enemies removed {EnemiesRemoved}, doors opened {DoorsOpened}, openings {OpeningsMade}, blocks {BlocksMade}");
        }

        // 設計図から組み立てる地図（BotKit）：ゲームの階の敵を片づけて、離れた所に地図を作る
        public static void SetupKit(string id, BotLayouts.Layout lay)
        {
            Clear();
            var fps = Refs.Fps;
            _start = GameObject.Find("LevelElevator_0")?.GetComponent<LevelElevator>();
            FloorY = fps != null ? fps.transform.position.y : 1f;
            if (fps != null && NavMesh.SamplePosition(fps.transform.position, out var nh, 3f, NavMesh.AllAreas)) FloorY = nh.position.y;
            RemoveEnemies();
            foreach (var ds in Object.FindObjectsOfType<DifficultyStopwatch>()) { try { ds.DisableTimer(); } catch { } }
            BotKit.Build(id, FloorY, lay);
            AllySpawn = OnFloor(BotKit.AllySpawn) ?? BotKit.AllySpawn;
            EnemySpawn = OnFloor(BotKit.EnemySpawn) ?? BotKit.EnemySpawn;
            BotMatch.Log($"kit setup: floor y {FloorY:0.0}, enemies removed {EnemiesRemoved}, ally {AllySpawn:F1}, enemy {EnemySpawn:F1}");
        }

        // 両方の出現地点がつながっているか
        public static void CheckPath()
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(AllySpawn, EnemySpawn, NavMesh.AllAreas, path);
            float len = 0f; var cs = path.corners; for (int i = 1; i < cs.Length; i++) len += Vector3.Distance(cs[i - 1], cs[i]);
            PathStatus = $"{path.status} {len:0}m";
            BotMatch.Log($"spawn to spawn path: {(ok ? "" : "no path, ")}{path.status}, {len:0}m, ends at {(cs.Length > 0 ? cs[cs.Length - 1].ToString("F1") : "-")}");
            // どこで切れているか：抜いた所の両側から、それぞれの出現地点へ
            foreach (var o in _openings)
            {
                var d = o.AlongX ? Vector3.right : Vector3.forward;
                var c = new Vector3(o.At.x, FloorY, o.At.z);
                foreach (var (side, sp) in new[] { (-1f, "a"), (1f, "b") })
                {
                    var q = OnFloor(c + d * side * 1.5f, 1.2f);
                    if (!q.HasValue) { BotMatch.Log($"  opening {o.Name} side {sp}: no floor"); continue; }
                    NavMesh.CalculatePath(AllySpawn, q.Value, NavMesh.AllAreas, path); var s1 = path.status;
                    NavMesh.CalculatePath(q.Value, EnemySpawn, NavMesh.AllAreas, path); var s2 = path.status;
                    var e2 = path.corners.Length > 0 ? path.corners[path.corners.Length - 1].ToString("F1") : "-";
                    BotMatch.Log($"  opening {o.Name} side {sp} {q.Value:F1}: from ally {s1}, to enemy {s2} (ends {e2})");
                }
            }
        }

        static void Rebake()
        {
            var surfaces = Object.FindObjectsOfType<Unity.AI.Navigation.NavMeshSurface>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int n = 0;
            foreach (var s in surfaces)
            {
                if (s == null || !s.isActiveAndEnabled) continue;
                try { s.BuildNavMesh(); n++; }
                catch (Exception e) { BotMatch.Log($"navmesh rebuild '{s.name}' failed: {e.Message}"); }
            }
            BotMatch.Log($"navmesh surfaces {surfaces.Length}, rebuilt {n} in {sw.ElapsedMilliseconds} ms ");
            _rebakeAt = Time.realtimeSinceStartup;
        }
        static float _rebakeAt = -1f;

        public static Vector3? OnFloor(Vector3 p, float r = 2f) =>
            NavMesh.SamplePosition(new Vector3(p.x, FloorY, p.z), out var h, r, NavMesh.AllAreas) && Mathf.Abs(h.position.y - FloorY) < 0.8f ? h.position : null;

        // 階にいる敵と、敵を出す仕掛けを消す
        static void RemoveEnemies()
        {
            foreach (var s in Object.FindObjectsOfType<EnemySpawner>()) { if (s != null) { s.StopAllCoroutines(); Object.Destroy(s.gameObject); } }
            foreach (var h in Object.FindObjectsOfType<EnemyHealth>())
            {
                if (h == null || !h.gameObject.scene.IsValid()) continue;
                // 敵の体のいちばん上（NavMeshAgent を持つ物、無ければ一番近い親）
                var root = h.GetComponentInParent<NavMeshAgent>()?.gameObject ?? h.transform.root.gameObject;
                if (root.name == "GeneratedLevel") root = h.gameObject;
                Object.Destroy(root);
                EnemiesRemoved++;
            }
        }

        // 扉は開けたままにする（ボットも人も通れる）。乗ってきたエレベーターの扉は触らない
        static void OpenDoors()
        {
            foreach (var d in Object.FindObjectsOfType<Door>())
            {
                if (d == null) continue;
                if (Mathf.Abs(d.transform.position.y - FloorY) > 3f) continue;
                try { if (!d.isOpen) d.OpenDoorFast(1, true, true); } catch { }
                foreach (var t in Object.FindObjectsOfType<DoorTrigger>()) if (t != null && t.Door != null && t.Door.Pointer == d.Pointer) { foreach (var c in t.GetComponents<Collider>()) c.enabled = false; Object.Destroy(t); }
                foreach (var di in Object.FindObjectsOfType<DoorInteraction>()) if (di != null && di.door != null && di.door.Pointer == d.Pointer) Object.Destroy(di);
                // 開いた扉の板は通り道をふさがないように当たりを消す
                if (d.door != null) foreach (var c in d.door.GetComponentsInChildren<Collider>()) c.enabled = false;
                foreach (var ob in d.GetComponentsInChildren<NavMeshObstacle>()) ob.enabled = false;
                DoorsOpened++;
            }
        }

        // 壁を抜く：その位置の、薄い壁の当たりと見た目を消し、両側をナビメッシュのリンクでつなぐ
        static readonly List<BotLayouts.Opening> _openings = new();
        static void Open(BotLayouts.Opening o)
        {
            _openings.Add(o);
            int mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
            var c = new Vector3(o.At.x, FloorY, o.At.z);
            var d = o.AlongX ? Vector3.right : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, d);
            int removed = 0;
            // 幅 o.Width の範囲にある、壁（高さ 2m 以上、厚さ 0.6m 以下）を消す
            var hits = Physics.OverlapBox(c + Vector3.up * 1.3f, new Vector3(o.AlongX ? 0.6f : o.Width / 2f, 0.9f, o.AlongX ? o.Width / 2f : 0.6f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h == null || h.name.StartsWith("FPSurvival")) continue;
                var b = h.bounds;
                float thick = o.AlongX ? b.size.x : b.size.z, len = o.AlongX ? b.size.z : b.size.x;
                if (b.size.y < o.MinHeight || thick > 1.2f || len > o.MaxLen) { BotMatch.Log($"opening {o.Name}: kept '{h.name}' size {b.size:F1}"); continue; }
                foreach (var r in h.GetComponentsInChildren<Renderer>()) r.enabled = false;
                foreach (var ob in h.GetComponentsInChildren<NavMeshObstacle>()) ob.enabled = false;
                foreach (var ob in h.GetComponentsInParent<NavMeshObstacle>()) ob.enabled = false;
                var mr = h.GetComponent<Renderer>(); if (mr != null) mr.enabled = false;
                h.enabled = false;
                removed++;
                BotMatch.Log($"opening {o.Name}: removed '{h.name}' size {b.size:F1} at {b.center:F1}");
            }
            if (removed == 0) { BotMatch.Log($"opening {o.Name}: no wall found at {c:F1}"); return; }
            // ナビメッシュをつなぐ
            var a = OnFloor(c - d * 1.2f, 1f); var e = OnFloor(c + d * 1.2f, 1f);
            if (a.HasValue && e.HasValue)
            {
                var g = new GameObject("FPSurvival opening link " + o.Name);
                g.transform.position = c;
                var link = g.AddComponent<Unity.AI.Navigation.NavMeshLink>();
                link.startPoint = a.Value - c; link.endPoint = e.Value - c; link.width = Math.Min(o.Width - 0.4f, 1.6f); link.bidirectional = true;
                link.UpdateLink();
                _made.Add(g);
            }
            else BotMatch.Log($"opening {o.Name}: no floor on one side");
            OpeningsMade++;
        }

        // ふさぐ：a から b まで、人も弾も通さない壁（見た目は箱や棚を並べる BotLayouts 側）
        static void Block(Vector3 a, Vector3 b)
        {
            a.y = b.y = FloorY;
            var dir = b - a; float len = dir.magnitude;
            if (len < 0.3f) return;
            var g = new GameObject("FPSurvival dungeon block " + BlocksMade);
            g.transform.position = (a + b) / 2f + Vector3.up * 2f;
            g.transform.rotation = Quaternion.LookRotation(dir / len);
            var bc = g.AddComponent<BoxCollider>(); bc.size = new Vector3(0.4f, 4f, len);
            var o = g.AddComponent<NavMeshObstacle>(); o.shape = NavMeshObstacleShape.Box; o.size = new Vector3(1.0f, 4f, len + 0.4f); o.carving = true;
            _made.Add(g);
            BlocksMade++;
        }

        // 乗ってきたエレベーターの中か（出現地点から外す）
        public static bool InStartElevator(Vector3 p)
        {
            if (_start == null || _start.EnterCollider == null) return false;
            var b = _start.EnterCollider.bounds; b.Expand(new Vector3(1.5f, 4f, 1.5f));
            return b.Contains(p);
        }

        // 遊べる床の地点（乗ってきたエレベーターの中・ふさいだ先は除く）
        public static List<Vector3> FloorPoints(Vector3 from)
        {
            var pts = new List<Vector3>();
            var path = new NavMeshPath();
            var c0 = from != Vector3.zero ? from : (Refs.Fps?.transform.position ?? Vector3.zero);
            for (float x = -110f; x <= 110f; x += 2f)
                for (float z = -110f; z <= 110f; z += 2f)
                {
                    var q = new Vector3(c0.x + x, FloorY, c0.z + z);
                    if (!NavMesh.SamplePosition(q, out var h, 0.9f, NavMesh.AllAreas) || Mathf.Abs(h.position.y - FloorY) > 0.6f) continue;
                    if (InStartElevator(h.position)) continue;
                    if (from != Vector3.zero && (!NavMesh.CalculatePath(from, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)) continue;
                    pts.Add(h.position);
                }
            return pts.Distinct().ToList();
        }
    }
}
