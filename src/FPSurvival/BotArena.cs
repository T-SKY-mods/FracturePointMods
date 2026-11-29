using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の屋上：遊べる範囲を中央に絞り（端はコンクリート塀と見えない壁）、遮蔽物を足し、ボットが隠れられる場所を調べておく。
    // 屋上の建物は世界の軸に沿っているので、範囲は世界の x・z で持つ（非常口の位置から決める）
    public static class BotArena
    {
        public static bool Active;
        public static float MinX, MaxX, MinZ, MaxZ;
        static readonly List<GameObject> _made = new();
        public static int FencesPlaced, PropsPlaced, WallsMade, ModPropsPlaced;
        public static readonly HashSet<string> ModPropKinds = new();

        public static bool Inside(Vector3 p, float margin = 1f) =>
            !Active || (p.x > MinX + margin && p.x < MaxX - margin && p.z > MinZ + margin && p.z < MaxZ - margin);

        public static void Clear()
        {
            foreach (var g in _made) if (g != null) Object.Destroy(g);
            _made.Clear(); Spots.Clear(); Active = false;
            FencesPlaced = PropsPlaced = WallsMade = ModPropsPlaced = GamePropsCarved = 0; ModPropKinds.Clear();
        }

        public static void Build(Transform room, Vector3 door)
        {
            Clear();
            _skipLogs = 0;
            float y = door.y;
            // 非常口の前から外向き（+x）に 42m、横（z）は 44m（中央の木の壁の並びのまわりだけ。ヘリポート・空調の列・端の物置は外）。
            // 非常口の部屋の正面（z が非常口の -6.7〜+2.5）は部屋の壁があるので空ける
            MinX = door.x + 0.3f; MaxX = door.x + 42f; MinZ = door.z - 24f; MaxZ = door.z + 20f;
            Active = true;
            var fence = Template(room, @"^BetonFence( \(\d+\))?$", b => Mathf.Max(b.size.x, b.size.z) is > 4f and < 4.7f && Mathf.Min(b.size.x, b.size.z) < 0.6f);
            var crate = Template(room, @"^PlasticCover( \(\d+\))?$", b => b.size.y is > 0.5f and < 1.2f);
            var barrel = Template(null, @"^Barrel_(Green|Blue|Red)( \(\d+\))?$", b => b.size.y is > 0.6f and < 1.3f);
            BotMatch.Log($"arena x {MinX:0.0}..{MaxX:0.0} z {MinZ:0.0}..{MaxZ:0.0}; templates fence {fence?.name} crate {crate?.name} barrel {barrel?.name}");

            // 端の線：見える塀（置ける所だけ）と、その外側の見えない壁（切れ目なし）
            var lines = new List<(Vector3 a, Vector3 b)>
            {
                (new Vector3(MaxX, y, MinZ), new Vector3(MaxX, y, MaxZ)),
                (new Vector3(MinX, y, MinZ), new Vector3(MaxX, y, MinZ)),
                (new Vector3(MinX, y, MaxZ), new Vector3(MaxX, y, MaxZ)),
                (new Vector3(MinX, y, MinZ), new Vector3(MinX, y, door.z - 5.8f)),
                (new Vector3(MinX, y, door.z + 1.9f), new Vector3(MinX, y, MaxZ)),
            };
            if (fence != null)
                foreach (var (a, b) in lines)
                {
                    var dir = (b - a); float len = dir.magnitude; dir /= len;
                    int n = Mathf.CeilToInt(len / 4.3f);
                    for (int i = 0; i < n; i++)
                    {
                        float t = Mathf.Min((i + 0.5f) * 4.3f, len - 2.15f);
                        // 塀は線の少し内側（見えない壁と重ならないように）
                        var inward = Vector3.Cross(Vector3.up, dir); if (Vector3.Dot(inward, new Vector3((MinX + MaxX) / 2f, y, (MinZ + MaxZ) / 2f) - a) < 0f) inward = -inward;
                        if (Put(fence, a + dir * t + inward * 0.35f, Mathf.Abs(dir.z) > 0.5f, y, "edge", room, 0.3f)) FencesPlaced++;
                    }
                }
            foreach (var (a, b) in lines) Wall(a, b, y);

            // 低い遮蔽物（しゃがんで隠れる。ゲームの屋上の木箱・ドラム缶・土嚢）。木の壁（Cover.BotPlan）の間を埋めて、撃ち合いの場所ごとに隠れる所を作る。
            //   世界の x・z（Cover.DoorRef の非常口のとき）。alongZ：長い辺を z に
            var sandbags = ByMesh("SM_SBFlat");
            BotMatch.Log($"low cover templates: crate {crate?.name} barrel {barrel?.name} sandbags {sandbags?.name}");
            var props = new List<(Transform t, float x, float z, bool alongZ)>();
            void C(float x, float z) { if (crate != null) props.Add((crate, x, z, false)); }
            void B(float x, float z) { if (barrel != null) { props.Add((barrel, x, z, false)); props.Add((barrel, x + 0.65f, z + 0.35f, false)); } }
            void S(float x, float z, bool alongZ) { if (sandbags != null) props.Add((sandbags, x, z, alongZ)); }
            // 味方の側の半分（敵の側は x 16, z 0 を中心に点対称）
            C(2f, 4f); C(2f, -4f);                 // 出現地点の中
            C(10.5f, -1.6f);                       // 手前の部屋の中
            // 通路・ドアの前には置かない（通り道をふさがない）。通路では壁ぎわか、広い所の角に置く
            B(7f, 7f);                             // 北の通路の入口の角（ゲームの壁の前）
            C(13.5f, 6f);                          // 北の通路の壁ぎわ
            B(17f, 11.5f);                         // 北の物置の東の庭
            S(9.5f, -13.5f, false);                // 南の部屋の中
            C(8.5f, -15.5f);
            int half = props.Count;
            for (int i = 0; i < half; i++) { var p = props[i]; props.Add((p.t, 2f * Cover.MidX - p.x, -p.z, p.alongZ)); }
            // 外側の建物の中と、すき間をふさぐ物
            C(14f, 17.5f); C(4.5f, -13.5f); C(29.5f, -17.5f);
            C(12.58f, -9.1f);                      // 南の通路の曲がり角とゲームの壁の間
            B(20.5f, -16.8f);
            if (Cover.Bare) props.Clear();
            var shift = door - Cover.DoorRef; shift.y = 0f;
            foreach (var (t, x, z, along) in props)
                if (Put(t, new Vector3(x, y, z) + shift, along, y, "prop", room, 0.05f)) PropsPlaced++;
            Physics.SyncTransforms();
            CarveGameProps(door.y);
            BotMatch.Log($"arena built: {FencesPlaced} edge fences, {WallsMade} invisible walls, {PropsPlaced}/{props.Count} props");
            FindSpots(y);
        }

        // メッシュ名で、当たりの付いたまとまりを探す（メッシュの物か、その親）
        static Transform ByMesh(string mesh)
        {
            foreach (var mf in Object.FindObjectsOfType<MeshFilter>())
            {
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != mesh || !mf.gameObject.activeInHierarchy) continue;
                var tr = mf.transform;
                if (tr.GetComponentInChildren<Collider>() == null && tr.parent != null && tr.parent.GetComponentInChildren<Collider>() != null && tr.parent.childCount <= 3) tr = tr.parent;
                if (tr.GetComponentInChildren<Collider>() == null) continue;
                return tr;
            }
            return null;
        }

        // エンドレスの階：範囲は床の広さ（壁が端になる）。遮蔽物はその階にある家具を複製して、設計の位置に置く
        public static void BuildDungeon(BotLayouts.Layout lay, List<Vector3> pts, float y, bool keepProps = false)
        {
            if (keepProps) Spots.Clear();   // 組み立てた地図：家具は置いてある
            else Clear();
            _skipLogs = 0;
            if (pts.Count == 0) return;
            MinX = pts.Min(p => p.x) - 2f; MaxX = pts.Max(p => p.x) + 2f; MinZ = pts.Min(p => p.z) - 2f; MaxZ = pts.Max(p => p.z) + 2f;
            Active = true;
            if (lay != null)
            {
                var templates = new Dictionary<char, Transform>();
                foreach (var (key, pattern, lo, hi) in lay.Props)
                {
                    var t = Template(null, pattern, b => b.size.y >= lo && b.size.y <= hi && Mathf.Max(b.size.x, b.size.z) < 3.2f && Mathf.Abs(b.min.y - y) < 0.5f);
                    if (t != null) templates[key] = t;
                    BotMatch.Log($"dungeon prop '{key}' {pattern}: {t?.name ?? "none"}{(t != null ? $" size {BoundsOf(t).size:F1}" : "")}");
                }
                foreach (var c in lay.Cover)
                {
                    if (!templates.TryGetValue(c.Kind, out var t)) { Skip("cover", c.At, "no template " + c.Kind); continue; }
                    // 決めた位置に置けなければ、近く（2.5m 以内）の空いている床を探す
                    bool placed = false;
                    for (float r = 0f; r <= 2.5f && !placed; r += 0.5f)
                        for (int k = 0; k < (r == 0f ? 1 : 8) && !placed; k++)
                        {
                            var q = new Vector3(c.At.x, y, c.At.z) + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * r;
                            if (!NavMesh.SamplePosition(q, out var qh, 0.3f, NavMesh.AllAreas) || Mathf.Abs(qh.position.y - y) > 0.4f) continue;
                            _quietSkip = r < 2.5f;
                            placed = Put(t, new Vector3(q.x, y, q.z), c.AlongZ, y, "prop", null, 0.05f);
                        }
                    _quietSkip = false;
                    if (placed) PropsPlaced++; else Skip("cover", c.At, "no free floor nearby");
                }
                // ふさいだ所の見た目：設計の線に沿って、背の高い物を並べる
                if (templates.TryGetValue('T', out var tall))
                    foreach (var (a, b) in lay.Blocks)
                    {
                        var dir = b - a; dir.y = 0f; float len = dir.magnitude; if (len < 0.5f) continue; dir /= len;
                        float w = Mathf.Max(0.8f, Mathf.Max(BoundsOf(tall).size.x, BoundsOf(tall).size.z));
                        for (float s = w / 2f; s < len; s += w) if (Put(tall, new Vector3(a.x, y, a.z) + dir * s, Mathf.Abs(dir.z) > 0.5f, y, "edge", null, 0.3f)) FencesPlaced++;
                    }
            }
            Physics.SyncTransforms();
            BotMatch.Log($"dungeon arena x {MinX:0.0}..{MaxX:0.0} z {MinZ:0.0}..{MaxZ:0.0}: {PropsPlaced}/{lay?.Cover.Count} cover, {FencesPlaced} block props");
            FindSpots(y);
        }

        // 組み立てた地図（BotKit）に家具を置く：その階に元からある家具をいろいろ複製する（同じ物ばかりにしない）。
        // 低い物（L）・高い物（T）の候補は、その階の部屋の中で床に立っている、まとまった 1 つの物（机・棚・ソファ・植木など）
        public static int PlaceKitProps(List<(char key, string pattern, float lo, float hi)> kinds, List<(Vector3 at, char key, bool alongZ)> spots, float templateY, float y)
        {
            Clear();
            _skipLogs = 0;
            var pools = new Dictionary<char, List<Transform>>
            {
                ['L'] = Pool(0.5f, 1.35f, 0.3f, 2.8f, templateY),
                ['T'] = Pool(1.45f, 2.6f, 0.3f, 2.4f, templateY),
            };
            foreach (var kv in pools) BotMatch.Log($"kit pool '{kv.Key}' {kv.Value.Count}: " + string.Join(", ", kv.Value.Select(p => $"{p.name} {BoundsOf(p).size:F1}")));
            int i = 0;
            foreach (var (at, key, alongZ) in spots)
            {
                if (!pools.TryGetValue(key, out var pool) || pool.Count == 0) { Skip("kit prop", at, "no pool " + key); continue; }
                bool placed = false;
                // 置けなければ別の物を試す（大きすぎて入らないことがある）
                for (int k = 0; k < Math.Min(4, pool.Count) && !placed; k++)
                {
                    var t = pool[(Hash(at) + k) % pool.Count];
                    for (float r = 0f; r <= 1.0f && !placed; r += 0.5f)
                        for (int a = 0; a < (r == 0f ? 1 : 8) && !placed; a++)
                        {
                            _quietSkip = true;
                            placed = Put(t, at + Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward * r, alongZ, y, "prop", null, 0.05f);
                        }
                }
                _quietSkip = false;
                if (placed) PropsPlaced++; else Skip("kit prop", at, "nothing fits");
                i++;
            }
            Physics.SyncTransforms();
            return PropsPlaced;
        }

        // 飾り（壁際の小物）を置く。置けなければ置かない
        public static bool PlaceDressing(Transform t, Vector3 at, bool alongZ, float y) { _quietSkip = true; var ok = Put(t, at, alongZ, y, "dressing", null, 0.02f); _quietSkip = false; return ok; }

        public static int Hash(Vector3 p) => Math.Abs(Mathf.RoundToInt(p.x * 7.3f) * 73856093 ^ Mathf.RoundToInt(p.z * 7.3f) * 19349663);

        // その階に元からある物で、床（floorY）に立っていて、高さ lo〜hi、床の広さ minW〜maxW の、まとまった 1 つの物（部屋の上から順に見て、合えばその下は見ない）
        static readonly Regex PoolSkip = new(@"(?i)wall|floor|ceiling|door|lamp|light|spawn|trigger|pipe|wire|^cube|plane|column|pillar|window|blind|vent|elevator|stair|glass|decal|culling|volume|explosion|beam|frame|fence|railing|stopwatch|button|atm|exchanger|terminal|shop|cash|loot|chest|search|safe|ladder|support|sign|cable|tube|rail|baking|reflection|probe|audio|collider|nav|trash ?bag|garbage_set|garbagebag|toilet|bed|mattress|metaldetector|beltbarrier|bollard|^d+$|relaybox|handsink|recliner|stool");
        public static List<Transform> Pool(float lo, float hi, float minW, float maxW, float floorY)
        {
            var gl = GameObject.Find("GeneratedLevel");
            var res = new List<Transform>(); var names = new HashSet<string>();
            if (gl == null) return res;
            var queue = new Queue<(Transform t, int d)>();
            for (int i = 0; i < gl.transform.childCount; i++) { var m = gl.transform.GetChild(i); for (int j = 0; j < m.childCount; j++) queue.Enqueue((m.GetChild(j), 1)); }
            while (queue.Count > 0 && res.Count < 40)
            {
                var (t, d) = queue.Dequeue();
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                var name = Regex.Replace(t.name.Replace("(Clone)", ""), @"\s*\(\d+\)$", "").Trim();
                if (PoolSkip.IsMatch(name)) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0 || rs.Length > 60) { if (d < 3) for (int j = 0; j < t.childCount; j++) queue.Enqueue((t.GetChild(j), d + 1)); continue; }
                var b = BoundsOf(t);
                float w = Mathf.Max(b.size.x, b.size.z), n = Mathf.Min(b.size.x, b.size.z);
                bool ok = b.size.y >= lo && b.size.y <= hi && w <= maxW && n >= minW && Mathf.Abs(b.min.y - floorY) < 0.25f && t.GetComponentInChildren<Collider>() != null;
                if (ok) { if (names.Add(name)) res.Add(t); continue; }
                // 大きすぎる物（部屋の一部・家具のまとまり）は中を見る
                if (d < 3 && (b.size.y > hi || w > maxW)) for (int j = 0; j < t.childCount; j++) queue.Enqueue((t.GetChild(j), d + 1));
            }
            return res;
        }

        static Transform Template(Transform room, string pattern, Func<Bounds, bool> ok)
        {
            var re = new Regex(pattern);
            IEnumerable<Transform> all = room != null ? room.GetComponentsInChildren<Transform>(true) : Object.FindObjectsOfType<Transform>();
            foreach (var t in all)
            {
                if (t == null || !re.IsMatch(t.name) || t.GetComponentInChildren<Collider>() == null) continue;
                var b = BoundsOf(t);
                if (b.size == Vector3.zero || !ok(b)) continue;
                return t;
            }
            return null;
        }

        // 複製して置く：長い方を alongZ の向きに、床に立てる。ほかの物と重なる所・非常口の前には置かない
        static bool Put(Transform t, Vector3 at, bool alongZ, float floorY, string kind, Transform room, float shrink)
        {
            try
            {
                // 床：低い所から下へ（天井の上から測らない）。当たりの無い床はナビメッシュの高さ
                RaycastHit hit = default;
                if (!Physics.Raycast(new Vector3(at.x, floorY + 1.2f, at.z), Vector3.down, out hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (!NavMesh.SamplePosition(new Vector3(at.x, floorY, at.z), out var nh, 0.5f, NavMesh.AllAreas)) { Skip(kind, at, "no floor"); return false; }
                    hit.point = nh.position;
                }
                else if (Mathf.Abs(hit.point.y - floorY) > 0.6f) { Skip(kind, at, $"floor {hit.point.y:0.0} on '{hit.collider.name}'"); return false; }
                var tb = BoundsOf(t);
                bool tAlongZ = tb.size.z > tb.size.x;
                var rot = Quaternion.Euler(0f, tAlongZ == alongZ ? 0f : 90f, 0f) * t.rotation;
                var size = alongZ == tAlongZ ? tb.size : new Vector3(tb.size.z, tb.size.y, tb.size.x);
                var center = new Vector3(at.x, hit.point.y + size.y / 2f + 0.02f, at.z);
                var half = new Vector3(size.x / 2f - shrink, size.y / 2f - 0.2f, size.z / 2f - shrink);
                // 端の塀は、ほかの物と少し重なってもよい（隙間なく並べる）。中の物は重ならない所だけ
                if (kind != "edge")
                {
                    var hits = Physics.OverlapBox(center + Vector3.up * 0.15f, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    if (hits.Length > 0) { Skip(kind, at, $"overlaps '{hits[0].name}'"); return false; }
                }
                if (Arena.DoorPosForTest != Vector3.zero && Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(Arena.DoorPosForTest.x, 0f, Arena.DoorPosForTest.z)) < 3.5f) { Skip(kind, at, "door"); return false; }
                var go = Object.Instantiate(t.gameObject, t.position, rot);
                go.name = $"FPSurvival arena {kind} {_made.Count}";
                if (room != null) go.transform.SetParent(room, true);
                // 複製した家具の仕掛け（調べる・戦利品など）は外す。見た目と当たりだけ残す
                if (room == null) foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb != null) Object.Destroy(mb);
                go.SetActive(true);
                var b = BoundsOf(go.transform);
                go.transform.position += new Vector3(at.x - b.center.x, hit.point.y - b.min.y, at.z - b.center.z);
                foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; }
                _made.Add(go);
                b = BoundsOf(go.transform);
                Obstacle(b.center, b.size, go.name + " nav");
                Physics.SyncTransforms();
                return true;
            }
            catch (Exception e) { BotMatch.Log($"arena put {t?.name} failed: {e.Message}"); return false; }
        }

        static int _skipLogs;
        static bool _quietSkip;
        static void Skip(string kind, Vector3 at, string why) { if (!_quietSkip && _skipLogs++ < 30) BotMatch.Log($"arena {kind} skipped at {at:F1}: {why}"); }

        // ボットの道から外す（ナビメッシュに穴をあける）
        // ゲームの屋上の低い物（土嚢・セメント袋・木箱・パレットなど）にもナビメッシュの穴をあける。
        // 穴が無いと、ボットが物の中を歩いて、上半身だけ出て下半身がめり込んで見えた
        public static int GamePropsCarved;
        static void CarveGameProps(float floorY)
        {
            var seen = new HashSet<IntPtr>();
            foreach (var c in Object.FindObjectsOfType<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                var g = c.gameObject;
                if (g.name.StartsWith("FPSurvival") || (c.transform.parent != null && c.transform.parent.name.StartsWith("FPSurvival"))) continue;
                int layer = g.layer;
                if (layer == LayerMask.NameToLayer("Player") || layer == LayerMask.NameToLayer("Enemy")) continue;
                var b = c.bounds;
                // 高い物（給水塔の脚と梁など）も、床から立っていて広さ 8m 以内なら穴をあける（給水塔の下に入ったボットは梁に隠れて弾が当たらず、無敵のようだった）
                if (b.min.y > floorY + 0.6f || b.max.y < floorY + 0.25f || b.size.x > 8f || b.size.z > 8f) continue;
                if (b.max.y - floorY < 0.25f) continue;
                if (!Inside(b.center, -1f)) continue;
                if (!seen.Add(c.Pointer)) continue;
                // ナビメッシュがその物の上（中）を通っているときだけ
                if (!NavMesh.SamplePosition(new Vector3(b.center.x, floorY, b.center.z), out var nh, 0.3f, NavMesh.AllAreas)) continue;
                Obstacle(new Vector3(b.center.x, floorY + 0.5f, b.center.z), new Vector3(b.size.x + 0.1f, 1f, b.size.z + 0.1f), "FPSurvival game prop nav");
                if (b.size.y > 4f) BotMatch.Log($"tall object kept out of the bot paths: '{g.name}' {b.size:F1} at {b.center:F1}");
                GamePropsCarved++;
            }
            BotMatch.Log($"game props carved into the navmesh: {GamePropsCarved}");
        }

        static void Obstacle(Vector3 center, Vector3 size, string name)
        {
            var g = new GameObject(name);
            g.transform.position = center;
            var o = g.AddComponent<NavMeshObstacle>();
            o.shape = NavMeshObstacleShape.Box; o.size = size; o.carving = true; o.carveOnlyStationary = false;
            _made.Add(g);
        }

        // 見えない壁：人も弾も通さない高い壁（弾は塀が止める。塀が無い所も外へは出られない）
        static void Wall(Vector3 a, Vector3 b, float y)
        {
            var dir = b - a; float len = dir.magnitude;
            if (len < 0.5f) return;
            bool alongZ = Mathf.Abs(dir.z) > Mathf.Abs(dir.x);
            var inward = Vector3.Cross(Vector3.up, dir / len);
            var mid = new Vector3((MinX + MaxX) / 2f, y, (MinZ + MaxZ) / 2f);
            if (Vector3.Dot(inward, mid - a) < 0f) inward = -inward;
            var c = (a + b) / 2f - inward * 0.5f + Vector3.up * 3f;
            var size = alongZ ? new Vector3(1f, 8f, len + 1f) : new Vector3(len + 1f, 8f, 1f);
            var g = new GameObject("FPSurvival arena wall " + WallsMade);
            g.transform.position = c;
            g.layer = 0;
            var bc = g.AddComponent<BoxCollider>(); bc.size = size;
            _made.Add(g);
            Obstacle(c, size, g.name + " nav");
            WallsMade++;
        }

        // ---------- 隠れ場所 ----------
        // 物のすぐ横の、立てる場所。Low = 腰の高さの物（しゃがむと隠れる）、そうでなければ立っても隠れる
        public sealed class Spot { public Vector3 Pos; public bool Tall; public Bot TakenBy; public float TakenUntil; }
        public static readonly List<Spot> Spots = new();
        static int _mask;

        static void FindSpots(float y)
        {
            Spots.Clear();
            int ignore = LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
            _mask = Physics.DefaultRaycastLayers & ~ignore;
            int tall = 0;
            for (float x = MinX + 1.2f; x < MaxX - 1f; x += 1.1f)
                for (float z = MinZ + 1.2f; z < MaxZ - 1f; z += 1.1f)
                {
                    var p = new Vector3(x, y, z);
                    if (!NavMesh.SamplePosition(p, out var nh, 0.45f, NavMesh.AllAreas) || Mathf.Abs(nh.position.y - y) > 0.4f) continue;
                    p = nh.position;
                    if (Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.3f, _mask, QueryTriggerInteraction.Ignore)) continue;
                    bool low = false, high = false;
                    for (int k = 0; k < 8; k++)
                    {
                        var d = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                        if (Physics.Raycast(p + Vector3.up * 0.85f, d, out var h1, 1.0f, _mask, QueryTriggerInteraction.Ignore) && !h1.collider.name.StartsWith("FPSurvival arena wall"))
                        {
                            low = true;
                            if (Physics.Raycast(p + Vector3.up * 1.6f, d, 1.0f, _mask, QueryTriggerInteraction.Ignore)) high = true;
                        }
                    }
                    if (!low) continue;
                    Spots.Add(new Spot { Pos = p, Tall = high });
                    if (high) tall++;
                }
            BotMatch.Log($"cover spots {Spots.Count} (tall {tall})");
        }

        // 脅威（threatEye）から隠れられる、近くの場所。peek：顔を出して撃てる位置（立つ・横へずれる）と、傾ける向き
        public static Spot FindCover(Bot self, Vector3 threatEye, float maxDist, out Vector3 peek, out float lean)
        {
            peek = Vector3.zero; lean = 0f;
            var from = self.Pos;
            float max2 = maxDist * maxDist;
            var near = new List<(Spot s, float d)>();
            foreach (var s in Spots)
            {
                float d2 = (s.Pos - from).sqrMagnitude;
                if (d2 > max2) continue;
                if (s.TakenBy != null && s.TakenBy != self && Time.time < s.TakenUntil) continue;
                near.Add((s, d2));
            }
            Spot best = null; float bestScore = float.MaxValue; Vector3 bestPeek = Vector3.zero; float bestLean = 0f;
            int tested = 0;
            foreach (var (s, d2) in near.OrderBy(n => n.d).Take(36))
            {
                float toThreat = Vector3.Distance(s.Pos, threatEye);
                if (toThreat < 5f) continue;
                // 隠れる：しゃがんだ胸（低い物）・立った胸（高い物）が脅威から見えない
                float hideH = s.Tall ? 1.35f : 0.75f;
                tested++;
                if (!Physics.Linecast(threatEye, s.Pos + Vector3.up * hideH, _mask, QueryTriggerInteraction.Ignore)) continue;
                // 他の味方の近くは避ける（固まらない）
                bool crowded = false;
                foreach (var o in Spots) if (o != s && o.TakenBy != null && o.TakenBy != self && o.TakenBy.Team == self.Team && Time.time < o.TakenUntil && (o.Pos - s.Pos).sqrMagnitude < 9f) { crowded = true; break; }
                // 顔を出す位置：低い物は立ち上がる、高い物は横へ 0.8m（どちらか見える方）
                Vector3 pk = Vector3.zero; float ln = 0f; bool canPeek = false;
                if (!s.Tall)
                {
                    canPeek = !Physics.Linecast(s.Pos + Vector3.up * 1.55f, threatEye, _mask, QueryTriggerInteraction.Ignore);
                    pk = s.Pos;
                }
                if (!canPeek)
                {
                    var to = threatEye - s.Pos; to.y = 0f; to.Normalize();
                    var side = Vector3.Cross(Vector3.up, to);
                    foreach (var sign in new[] { 1f, -1f })
                    {
                        var q = s.Pos + side * sign * 0.85f;
                        if (!NavMesh.SamplePosition(q, out var qh, 0.4f, NavMesh.AllAreas)) continue;
                        if (Physics.Linecast(qh.position + Vector3.up * 1.5f, threatEye, _mask, QueryTriggerInteraction.Ignore)) continue;
                        pk = qh.position; canPeek = true;
                        // side は脅威を前にして右。右へずれて顔を出すときは右へ傾ける
                        ln = sign;
                        break;
                    }
                }
                float score = Mathf.Sqrt(d2) + (canPeek ? 0f : 6f) + (crowded ? 8f : 0f) + Mathf.Abs(toThreat - 16f) * 0.25f;
                if (score < bestScore) { bestScore = score; best = s; bestPeek = canPeek ? pk : Vector3.zero; bestLean = ln; }
            }
            if (best != null) { peek = bestPeek; lean = bestLean; }
            return best;
        }

        public static bool Hidden(Spot s, Vector3 threatEye) =>
            Physics.Linecast(threatEye, s.Pos + Vector3.up * (s.Tall ? 1.35f : 0.75f), _mask, QueryTriggerInteraction.Ignore);

        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { var cs = t.GetComponentsInChildren<Collider>(); if (cs.Length == 0) return new Bounds(t.position, Vector3.zero); var cb = cs[0].bounds; foreach (var c in cs) cb.Encapsulate(c.bounds); return cb; }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
