using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FPMall
{
    // 見えない部屋の描画と照明を止める（2026-12-24：他マップより CPU の描画の準備が重かった。見えない部屋の照明だけで 1〜2 ms）。
    //   部屋どうしは決まった大きさの出入口（DoorW）だけでつながる → 立っている位置から出入口を順にのぞける部屋だけを描く。向きは見ない（振り向いても遅れない）。
    //   照明は、描く部屋のどこかに光が届くなら消さない（明るさを変えない）。止めるのは描画だけ：敵・拾える物・動く物・当たり判定・音・つなぎの部屋（本編の部品）は触らない
    // カメラの描く距離：本編はマップごとに 30〜60 m。モールの広い部屋・長い通路では端に届かず空（星空）が見えた（2026-12-24 ユーザー報告）→ モールにいる間だけ伸ばし、出たら戻す
    //   一律に伸ばすと壁の向こうまで描いて重い → 立っている位置から見える部屋の端まで（RoomCull.See が決める）。上限 Max
    public static class ViewFar
    {
        public static float Max = float.TryParse(Environment.GetEnvironmentVariable("FP_MALL_FAR"), out var f) ? f : 130f;
        public static float Fixed;   // テスト：0 以外ならこの距離に固定
        sealed class Cam { public Camera c; public float was, wrote; }
        static readonly Dictionary<IntPtr, Cam> _cams = new();
        public static void Tick(Camera cam, float want)
        {
            if (cam == null || Max <= 0f) return; float now = cam.farClipPlane;
            if (!_cams.TryGetValue(cam.Pointer, out var e)) { _cams[cam.Pointer] = e = new Cam { c = cam, was = now, wrote = now }; Main.Log($"[view] camera {cam.name} far {now:0}, in the mall up to {Max:0}"); }
            else if (Mathf.Abs(now - e.wrote) > 0.01f) e.was = now;   // ゲームが新しい値を入れた
            if (Fixed > 0f) want = Fixed; float to = Mathf.Max(e.was, Mathf.Min(want, Max));
            if (Mathf.Abs(now - to) > 0.01f) cam.farClipPlane = to; e.wrote = to;
        }
        // モールを出た：変えたままなら戻す（ゲームが新しい値を入れていたら触らない）
        public static void Restore()
        {
            if (_cams.Count == 0) return;
            foreach (var e in _cams.Values) if (e.c != null && Mathf.Abs(e.c.farClipPlane - e.wrote) < 0.01f) { e.c.farClipPlane = e.was; Main.Log($"[view] camera {e.c.name} far back to {e.was:0}"); }
            _cams.Clear();
        }
    }

    // 奥の部屋は、出入口越しに見える向きの範囲にかかる物だけを描く（Cone）。出入口を左右に DoorPad 広げて見るので、目が 1 フレームで動く分は隠れない
    public sealed class RoomCull
    {
        const float DoorPad = 0.3f; public static bool NoCone; public static int HiddenObjs;   // NoCone：テスト用
        sealed class Obj { public Renderer r; public float x, z, rad; public bool keep, off; }
        struct Cone { public float ax, az, bx, bz; }   // 範囲の両端の内向きの法線
        public static bool Off, Instant;   // テスト：全部描く／待たずに止める
        public static int Swaps; public static int HiddenRooms, HiddenLights;
        sealed class Door { public Vector2 a, b; public int room, other = -1, grp = -1; public Vector3 pos; }
        sealed class Room
        {
            public Transform t; public Bounds box, full; public List<Obj> rs = new(); public List<Cone> cones = new(); public bool full360; public List<Lamp> lamps = new(); public List<Door> doors = new();
            public bool shown = true; public float last;
        }
        sealed class Lamp { public Light l; public Vector3 p; public float r; public bool shadow, hid; }
        readonly List<Room> _rooms = new(); readonly List<Door> _out = new(); readonly List<Bounds> _outBoxes = new(); bool[] _vis; bool _outVis; Vector3 _pos = new(1e9f, 0f, 0f);
        static int Outside => -1;

        public static void Build(Transform lp, IEnumerable<Transform> mall)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_CULL") == "0") return;
            var c = new RoomCull(); var ptr = new HashSet<IntPtr>();
            foreach (var t in mall)
            {
                var i = Kit.InfoOf(t.name.Replace("(Clone)", "").Trim()); if (i == null) { Main.Log($"[cull] {t.name}: no size, always drawn"); continue; }
                var r = new Room { t = t }; ptr.Add(t.Pointer); r.box = Box(t, i); r.full = r.box; c._rooms.Add(r);
                foreach (Renderer x in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (x == null || Moves(x.transform, t)) continue; var ob = new Obj { r = x, keep = true }; r.rs.Add(ob);
                    if (x.enabled && x.gameObject.activeInHierarchy) { var b = x.bounds; if (b.size.sqrMagnitude < 3600f) r.full.Encapsulate(b); ob.x = b.center.x; ob.z = b.center.z; ob.rad = new Vector2(b.extents.x, b.extents.z).magnitude; ob.keep = Slides(x.transform, t); }
                }
                foreach (var l in t.GetComponentsInChildren<Light>(true))
                    if (l != null && (l.type == LightType.Point || l.type == LightType.Spot) && !Moves(l.transform, t)) r.lamps.Add(new Lamp { l = l, p = l.transform.position, r = l.range, shadow = l.shadows != LightShadows.None });
            }
            if (c._rooms.Count == 0) return;
            // 影を落とす明かりが届く物は、影のもとになるので部屋ごとでしか止めない
            foreach (var q in c._rooms) foreach (var l in q.lamps) if (l.shadow) foreach (var r in c._rooms) foreach (var ob in r.rs) if (!ob.keep) { float dx = ob.x - l.p.x, dz = ob.z - l.p.z, m = l.r + ob.rad; if (dx * dx + dz * dz < m * m) ob.keep = true; }
            for (int k = 0; k < c._rooms.Count; k++)
            {
                var t = c._rooms[k].t;
                for (int i = 0; i < t.childCount; i++)
                {
                    var d = t.GetChild(i); bool el = d.name.StartsWith("FPMall elevator door"); if (!el && !d.name.StartsWith("FPMall door")) continue;
                    var plug = d.Find("plug"); if (plug != null && plug.gameObject.activeInHierarchy) continue;
                    var p = d.position; var s = d.right * (Kit.DoorW / 2f + DoorPad); var o = new Door { a = new Vector2(p.x - s.x, p.z - s.z), b = new Vector2(p.x + s.x, p.z + s.z), room = k, pos = p }; c._rooms[k].doors.Add(o);
                }
            }
            var all = new List<Door>(); foreach (var r in c._rooms) all.AddRange(r.doors); int pairs = 0;
            foreach (var d in all) { Door m = null; foreach (var x in all) if (x.room != d.room && (x.pos - d.pos).sqrMagnitude < 0.25f) { m = x; break; } if (m != null) { d.other = m.room; pairs++; } else c._out.Add(d); }
            for (int i = 0; i < lp.childCount; i++)
            {
                var o = lp.GetChild(i); if (ptr.Contains(o.Pointer)) continue; bool any = false; var b = new Bounds();
                foreach (var x in o.GetComponentsInChildren<Renderer>(false)) { if (!x.enabled || Moves(x.transform, o)) continue; if (!any) { any = true; b = x.bounds; } else b.Encapsulate(x.bounds); }
                if (any) c._outBoxes.Add(b);
            }
            c.Groups(); c._vis = new bool[c._rooms.Count]; if (Environment.GetEnvironmentVariable("FP_MALL_CULLTRACE") == "1") { Trace = true; foreach (var r in c._rooms) Main.Log($"[cull] {r.t.name} box {r.box.min:F1}..{r.box.max:F1} drawn {r.full.min:F1}..{r.full.max:F1} doors {string.Join(" ", r.doors.Select(d => $"({d.pos.x:0.0},{d.pos.z:0.0})>{(d.other < 0 ? "other" : c._rooms[d.other].t.name.Replace("(Clone)", ""))}"))}"); }
            Main.Log($"[cull] rooms {c._rooms.Count}, openings {all.Count} (between rooms {pairs}, to other parts {c._out.Count}), drawn objects {c._rooms.Sum(r => r.rs.Count)}, lights {c._rooms.Sum(r => r.lamps.Count)}");
            MelonLoader.MelonCoroutines.Start(c.Run());
        }
        // 本編の部品は、つながっているかたまりごとに番号を付ける（入口側と出口側は別）。外から見える出入口は同じかたまりの物だけ
        int[] _grp = new int[0];
        void Groups()
        {
            int n = _outBoxes.Count; _grp = new int[n]; for (int i = 0; i < n; i++) _grp[i] = i;
            for (bool ch = true; ch;) { ch = false; for (int i = 0; i < n; i++) { var b = _outBoxes[i]; b.Expand(2f); for (int j = 0; j < n; j++) if (_grp[j] != _grp[i] && b.Intersects(_outBoxes[j])) { int m = Mathf.Min(_grp[i], _grp[j]); _grp[i] = _grp[j] = m; ch = true; } } }
            foreach (var d in _out) d.grp = GroupAt(d.pos);
        }
        // 一番近い部品のかたまり（8 m より遠ければ -1）
        int GroupAt(Vector3 p) { int g = -1; float best = 64f; for (int i = 0; i < _outBoxes.Count; i++) { float d = _outBoxes[i].SqrDistance(p); if (d < best) { best = d; g = _grp[i]; } } return g; }
        // 動く物・後で消える物は止めない
        static bool Moves(Transform t, Transform room)
        {
            for (var p = t; p != null && p != room; p = p.parent)
            {
                var rb = p.GetComponent<Rigidbody>(); if (rb != null && !rb.isKinematic) return true;
                if (p.GetComponent<UnityEngine.AI.NavMeshAgent>() != null || p.GetComponent<Il2Cpp.LootableItem>() != null || p.GetComponent<Animator>() != null) return true;
            }
            return false;
        }
        // 扉のように位置が変わる物
        static bool Slides(Transform t, Transform room) { for (var p = t; p != null && p != room; p = p.parent) { var n = p.name.ToLowerInvariant(); if (n.Contains("door") || n.Contains("gate") || n.Contains("shutter")) return true; } return false; }
        static Bounds Box(Transform t, Kit.Info i)
        {
            var b = new Bounds(t.TransformPoint(new Vector3(0f, i.H / 2f, 0f)), Vector3.zero);
            foreach (var sx in new[] { -0.5f, 0.5f }) foreach (var sz in new[] { -0.5f, 0.5f }) { b.Encapsulate(t.TransformPoint(new Vector3(i.SX * sx, 0f, i.SZ * sz))); b.Encapsulate(t.TransformPoint(new Vector3(i.SX * sx, i.H, i.SZ * sz))); }
            return b;
        }

        IEnumerator Run()
        {
            int fails = 0;
            while (true)
            {
                yield return null;
                if (_rooms.TrueForAll(r => r.t == null)) { if (!Air.On) ViewFar.Restore(); yield break; }
                try { Tick(); } catch (Exception e) { if (++fails == 1) Main.Log("[cull] " + e); if (fails > 5) { try { ShowAll(); } catch { } Main.Log("[cull] stopped, everything is drawn"); yield break; } }
            }
        }
        Camera _cam;
        void Tick()
        {
            if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main; if (_cam == null) return;
            bool here = Air.On; if (!here) { var cp = _cam.transform.position; foreach (var r in _rooms) if (r.t != null && r.full.Contains(cp)) { here = true; break; } }
            if (!here) ViewFar.Restore();
            if (Off) { if (here) ViewFar.Tick(_cam, ViewFar.Max); ShowAll(); _pos = new Vector3(1e9f, 0f, 0f); return; }
            var p = _cam.transform.position; float now = Time.unscaledTime; bool moved = (p - _pos).sqrMagnitude > 0.0004f;
            if (moved) { _pos = p; See(p); _far = Far(p); }
            if (here) ViewFar.Tick(_cam, _far);
            bool change = false;
            for (int k = 0; k < _rooms.Count; k++)
            {
                var r = _rooms[k]; if (r.t == null) continue;
                if (_vis[k]) { r.last = now; if (!r.shown) { Draw(r, true); change = true; } else if (moved) Apply(r); }
                else if (r.shown && (Instant || now - r.last > 1f)) { Draw(r, false); change = true; if (!Instant) break; }   // 止めるのは 1 フレームに 1 部屋
            }
            if (change || moved) Lights();
        }
        void Draw(Room r, bool on) { r.shown = on; Swaps++; Apply(r); int n = 0; foreach (var q in _rooms) if (!q.shown) n++; HiddenRooms = n; }
        // 部屋の物の描画を、今の見え方に合わせる（変わった物だけ書く）
        void Apply(Room r)
        {
            bool all = Off || NoCone || r.full360 || r.cones.Count == 0; float px = _pos.x, pz = _pos.z;
            foreach (var o in r.rs)
            {
                bool off = !r.shown;
                if (!off && !all && !o.keep)
                {
                    float dx = o.x - px, dz = o.z - pz, m = -(o.rad + (o.off ? 0.1f : 0.4f)); off = true;
                    foreach (var c in r.cones) if (dx * c.ax + dz * c.az > m && dx * c.bx + dz * c.bz > m) { off = false; break; }
                }
                if (off == o.off) continue; o.off = off; HiddenObjs += off ? 1 : -1; if (o.r != null) o.r.forceRenderingOff = off;
            }
        }
        void Lights()
        {
            bool outside = _outVis; int n = 0;
            foreach (var r in _rooms) foreach (var l in r.lamps)
            {
                if (l.l == null) continue; bool need = false;
                foreach (var q in _rooms) if (q.shown && Touch(q.full, l) && Lit(q, l)) { need = true; break; }
                if (!need) foreach (var b in _outBoxes) if (Touch(b, l)) { need = true; break; }
                if (need && l.hid) { l.hid = false; l.l.enabled = true; } else if (!need && !l.hid && l.l.enabled) { l.hid = true; l.l.enabled = false; }
                if (l.hid) n++;
            }
            HiddenLights = n;
        }
        float _far = 130f; readonly HashSet<Door> _outSeen = new(); bool[] _outNear;
        // 見える部屋と、その先に見える本編の部屋（出入口に接する物と、その隣）の一番遠い角まで
        float Far(Vector3 p)
        {
            float d = 0f; for (int k = 0; k < _rooms.Count; k++) if (_vis[k]) d = Mathf.Max(d, Corner(_rooms[k].full, p));
            if (_outVis)
            {
                int n = _outBoxes.Count; if (_outNear == null || _outNear.Length != n) _outNear = new bool[n];
                for (int i = 0; i < n; i++) { var b = _outBoxes[i]; b.Expand(2f); bool on = b.Contains(p); if (!on) foreach (var o in _outSeen) if (b.Contains(o.pos)) { on = true; break; } _outNear[i] = on; }
                for (int i = 0; i < n; i++) if (_outNear[i]) { d = Mathf.Max(d, Corner(_outBoxes[i], p)); var b = _outBoxes[i]; b.Expand(1f); for (int j = 0; j < n; j++) if (!_outNear[j] && b.Intersects(_outBoxes[j])) d = Mathf.Max(d, Corner(_outBoxes[j], p)); }
            }
            return Mathf.Ceil((d + 2f) / 5f) * 5f;
        }
        static float Corner(Bounds b, Vector3 p) { var a = b.min - p; var c = b.max - p; return new Vector3(Mathf.Max(Mathf.Abs(a.x), Mathf.Abs(c.x)), Mathf.Max(Mathf.Abs(a.y), Mathf.Abs(c.y)), Mathf.Max(Mathf.Abs(a.z), Mathf.Abs(c.z))).magnitude; }
        // 部屋 q の、出入口越しに見える範囲に光が届くか
        bool Lit(Room q, Lamp l)
        {
            if (Off || NoCone || q.full360 || q.cones.Count == 0) return true;
            float dx = l.p.x - _pos.x, dz = l.p.z - _pos.z, m = -(l.r + (l.hid ? 0.1f : 0.4f));
            foreach (var c in q.cones) if (dx * c.ax + dz * c.az > m && dx * c.bx + dz * c.bz > m) return true;
            return false;
        }
        static bool Touch(Bounds b, Lamp l) => b.SqrDistance(l.p) < l.r * l.r;
        void ShowAll() { foreach (var r in _rooms) if (r.t != null) { if (!r.shown) Draw(r, true); else Apply(r); r.last = Time.unscaledTime; } Lights(); }

        // 立っている位置 p から見える部屋（_vis）
        void See(Vector3 p)
        {
            Array.Clear(_vis, 0, _vis.Length); _outVis = false; _outSeen.Clear(); foreach (var r in _rooms) { r.cones.Clear(); r.full360 = false; } var c = new Vector2(p.x, p.z); bool strict = false;
            for (int k = 0; k < _rooms.Count; k++)
            {
                var r = _rooms[k]; if (r.box.Contains(p)) strict = true;
                var f = r.full; f.Expand(1f); if (f.Contains(p)) Walk(k, null, c, 0f, 7f, 0);
            }
            bool part = false; if (!strict) foreach (var b in _outBoxes) { var q = b; q.Expand(1f); if (q.Contains(p)) { part = true; break; } }
            // エレベーターの中など、本編の部品のすぐそばで、モールの部屋の上でも下でもない所
            if (!strict && !part) { bool over = false; foreach (var r in _rooms) if (p.x > r.full.min.x && p.x < r.full.max.x && p.z > r.full.min.z && p.z < r.full.max.z) { over = true; break; } if (!over) foreach (var b in _outBoxes) if (b.SqrDistance(p) < 64f) { part = true; break; } }
            // どの部屋の中でもない（すり抜け・観戦・エレベーターの移動中など）：何も止めない
            bool lost = !strict && !part; _outGrp = GroupAt(p); if (!strict) Walk(Outside, null, c, 0f, 7f, 0); if (lost) for (int k = 0; k < _vis.Length; k++) { _vis[k] = true; _rooms[k].full360 = true; }
            // 影を落とす明かりが届く部屋は、影のもとになるので描く
            for (int k = 0; k < _rooms.Count; k++) if (_vis[k]) foreach (var l in _rooms[k].lamps) if (l.shadow) for (int q = 0; q < _rooms.Count; q++) if (!_vis[q] && Touch(_rooms[q].full, l)) _near.Add(q);
            foreach (var q in _near) { _vis[q] = true; _rooms[q].full360 = true; } _near.Clear();
            if (Trace) { var i = new List<string>(); var v = new List<string>(); for (int k = 0; k < _rooms.Count; k++) { var f = _rooms[k].full; if (f.Contains(p)) i.Add(_rooms[k].t.name.Replace("(Clone)", "") + (_rooms[k].box.Contains(p) ? "*" : "")); if (_vis[k]) v.Add(_rooms[k].t.name.Replace("(Clone)", "")); } State = $"camera {p:F1} inside [{string.Join(",", i)}] sees [{string.Join(",", v)}] other parts {_outVis}{(lost ? " LOST" : "")} objects not drawn {HiddenObjs}"; }
        }
        public static string State = "";
        public static bool Trace;
        readonly List<int> _near = new();
        // 部屋 k が見えている。mid ± half（ラジアン）の向きの範囲で、その先の出入口をのぞく
        int _outGrp = -1;
        void Walk(int k, Door from, Vector2 c, float mid, float half, int depth)
        {
            int grp = from != null ? from.grp : _outGrp;
            List<Door> doors; if (k == Outside) { _outVis = true; doors = _out; } else
            {
                var r = _rooms[k]; _vis[k] = true; doors = r.doors;
                if (half > 1.5f) r.full360 = true;   // ほぼ真横まで見える＝全部
                else { float a = mid - half, b = mid + half; r.cones.Add(new Cone { ax = -Mathf.Sin(a), az = Mathf.Cos(a), bx = Mathf.Sin(b), bz = -Mathf.Cos(b) }); }
            }
            if (depth > 12) return;
            foreach (var d in doors)
            {
                if (from != null && (d == from || (d.pos - from.pos).sqrMagnitude < 0.25f)) continue;
                if (k == Outside && grp >= 0 && d.grp >= 0 && d.grp != grp) continue;
                float m = mid, h = half;
                if (SegDist(c, d.a, d.b) > 0.5f)
                {
                    float a0 = Mathf.Atan2(d.a.y - c.y, d.a.x - c.x), w = Wrap(Mathf.Atan2(d.b.y - c.y, d.b.x - c.x) - a0), dm = a0 + w / 2f, dh = Mathf.Abs(w) / 2f;
                    if (half >= Mathf.PI) { m = dm; h = dh; }
                    else { float x = Wrap(dm - mid), lo = Mathf.Max(-half, x - dh), hi = Mathf.Min(half, x + dh); if (hi <= lo) continue; m = mid + (lo + hi) / 2f; h = (hi - lo) / 2f; }
                }
                if (k != Outside && d.other < 0) _outSeen.Add(d);
                Walk(k == Outside ? d.room : d.other, d, c, m, h, depth + 1);
            }
        }
        static float Wrap(float a) { while (a > Mathf.PI) a -= 2f * Mathf.PI; while (a < -Mathf.PI) a += 2f * Mathf.PI; return a; }
        static float SegDist(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude); return (p - a - d * t).magnitude; }
    }
}
