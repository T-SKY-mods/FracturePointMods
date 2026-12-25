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
        sealed class Cam { public Camera c; public float was, wrote; public float limit = -1f; }
        // Camera.layerCullDistances は変換の部品が壊れていて使えない（配列を作れず例外）ので、エンジンの関数を直接呼ぶ。ゲームはこの設定を使わない（全部 0）
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Span { public IntPtr p; public int n; }
        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)] delegate void SetCall(IntPtr cam, ref Span v);
        static SetCall _set; static bool _noSet; static readonly float[] _dist = new float[32]; public static bool LayersOk => _set != null;
        static void SetLayers(Camera cam)
        {
            if (_noSet) return;
            try
            {
                _set ??= Il2CppInterop.Runtime.IL2CPP.ResolveICall<SetCall>("UnityEngine.Camera::SetLayerCullDistances_Injected"); var h = System.Runtime.InteropServices.GCHandle.Alloc(_dist, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { var v = new Span { p = h.AddrOfPinnedObject(), n = 32 }; _set(cam.m_CachedPtr, ref v); } finally { h.Free(); }
            }
            catch (Exception ex) { _noSet = true; Main.Log("[view] layer distances not available: " + ex.Message); }
        }
        public static int Shell = -1; public static float Base = 1000f;   // Shell：遠くまで描くレイヤー（部屋の壁・床・天井と本編の部品が使う物）。ほかのレイヤー（敵・武器・落とし物）はゲームの描画距離で止める。Base：ゲームの描画距離
        static readonly Dictionary<IntPtr, Cam> _cams = new();
        public static void Tick(Camera cam, float want, bool limit = false)
        {
            if (cam == null || Max <= 0f) return; float now = cam.farClipPlane;
            if (!_cams.TryGetValue(cam.Pointer, out var e)) { _cams[cam.Pointer] = e = new Cam { c = cam, was = now, wrote = now }; Main.Log($"[view] camera {cam.name} far {now:0}, in the mall up to {Max:0}"); }
            else if (Mathf.Abs(now - e.wrote) > 0.01f) e.was = now;   // ゲームが新しい値を入れた
            if (Fixed > 0f) want = Fixed; float to = Mathf.Max(e.was, Mathf.Min(want, Max));
            if (Mathf.Abs(now - to) > 0.01f) cam.farClipPlane = to; e.wrote = to; Base = e.was;
            float lim = limit && to > e.was + 0.01f ? e.was : 0f; if (lim == e.limit) return; if (e.limit < 0f && lim == 0f) { e.limit = 0f; return; }
for (int i = 0; i < 32; i++) _dist[i] = lim > 0f && (Shell & (1 << i)) == 0 ? lim : 0f; SetLayers(cam); e.limit = lim;
        }
        // モールを出た：変えたままなら戻す（ゲームが新しい値を入れていたら触らない）
        public static void Restore()
        {
            if (_cams.Count == 0) return;
            foreach (var e in _cams.Values) if (e.c != null && e.limit > 0f) { Array.Clear(_dist, 0, 32); SetLayers(e.c); }
            foreach (var e in _cams.Values) if (e.c != null && Mathf.Abs(e.c.farClipPlane - e.wrote) < 0.01f) { e.c.farClipPlane = e.was; Main.Log($"[view] camera {e.c.name} far back to {e.was:0}"); }
            _cams.Clear();
        }
    }

    // 奥の部屋は、出入口越しに見える向きの範囲にかかる物だけを描く（Cone）。出入口を左右に DoorPad 広げて見るので、目が 1 フレームで動く分は隠れない
    public sealed class RoomCull
    {
        const float DoorPad = 0.3f, ShellSize = 3f; public static bool NoCone; public static int HiddenObjs;   // NoCone：テスト用
        sealed class Obj { public Renderer r; public float x, z, rad; public bool keep, off, small; public Bounds b; public int[] near; }   // near：境目に接する部屋（その部屋が見える間は、自分の部屋を止めていても描く）
        struct Cone { public float ax, az, bx, bz; }   // 範囲の両端の内向きの法線
        public static bool Off, Instant;   // テスト：全部描く／待たずに止める
        public static int Swaps; public static int HiddenRooms, HiddenLights;
        sealed class Door { public Vector2 a, b; public int room, other = -1, grp = -1; public Vector3 pos; }
        sealed class Room
        {
            public Transform t; public Vector3 p0; public Quaternion q0; public Bounds box, full; public List<Obj> rs = new(); public List<Cone> cones = new(); public bool full360; public List<Lamp> lamps = new(); public List<Door> doors = new();
            public bool shown = true; public float last;
        }
        sealed class Lamp { public Light l; public Vector3 p; public float r; public bool shadow, hid, outside; public bool[] touch; }
        readonly List<Room> _rooms = new(); readonly List<Door> _out = new(); readonly List<Bounds> _outBoxes = new(); bool[] _vis; bool _outVis; Vector3 _pos = new(1e9f, 0f, 0f);
        static int Outside => -1;

        public static void Build(Transform lp, IEnumerable<Transform> mall)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_CULL") == "0") return;
            var c = new RoomCull(); var ptr = new HashSet<IntPtr>(); int shell = 0, small = 0;
            foreach (var t in mall)
            {
                var i = Kit.InfoOf(t.name.Replace("(Clone)", "").Trim()); if (i == null) { Main.Log($"[cull] {t.name}: no size, always drawn"); continue; }
                var r = new Room { t = t, p0 = t.position, q0 = t.rotation }; ptr.Add(t.Pointer); r.box = Box(t, i); r.full = r.box; c._rooms.Add(r);
                foreach (Renderer x in t.GetComponentsInChildren<Renderer>(true))
                {
                    if (x == null || Moves(x.transform, t)) continue; var ob = new Obj { r = x, keep = true }; r.rs.Add(ob);
                    if (x.enabled && x.gameObject.activeInHierarchy) { var b = x.bounds; if (b.size.sqrMagnitude < 3600f) r.full.Encapsulate(b); ob.x = b.center.x; ob.z = b.center.z; ob.rad = new Vector2(b.extents.x, b.extents.z).magnitude; ob.keep = Slides(x.transform, t); var z = b.size; ob.b = b; float big = Mathf.Max(z.x, Mathf.Max(z.y, z.z)); ob.small = big < ShellSize && !(big >= 0.9f && Edge(b, r.box)); if (!ob.small) shell |= 1 << x.gameObject.layer; else small++; }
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
                foreach (var x in o.GetComponentsInChildren<Renderer>(false)) { if (!x.enabled || Moves(x.transform, o)) continue; shell |= 1 << x.gameObject.layer; if (!any) { any = true; b = x.bounds; } else b.Encapsulate(x.bounds); }
                if (any) c._outBoxes.Add(b);
            }
            int edge = 0;
            for (int i = 0; i < c._rooms.Count; i++) foreach (var ob in c._rooms[i].rs)
            {
                if (ob.small || ob.b.size.sqrMagnitude < 0.01f) continue; List<int> nb = null; Vector3 a0 = ob.b.min, a1 = ob.b.max;
                for (int k = 0; k < c._rooms.Count; k++) { if (k == i) continue; Vector3 u = c._rooms[k].box.min, v = c._rooms[k].box.max; const float m = 0.4f; if (a0.x < v.x + m && a1.x > u.x - m && a0.z < v.z + m && a1.z > u.z - m && a0.y < v.y + m && a1.y > u.y - m) (nb ??= new()).Add(k); }
                if (nb != null) { ob.near = nb.ToArray(); edge++; }
            }
            Main.Log($"[cull] {edge} wall parts on the border of another room stay with that room");
            ViewFar.Shell = shell; Main.Log($"[cull] far things: {small} small objects stop at the game's distance, layers drawn far: {string.Join(", ", Enumerable.Range(0, 32).Where(i => (shell & (1 << i)) != 0).Select(i => i + " " + LayerMask.LayerToName(i)))}");
            c.Groups(); c._vis = new bool[c._rooms.Count];
            foreach (var q in c._rooms) foreach (var l in q.lamps) { l.touch = new bool[c._rooms.Count]; for (int k = 0; k < l.touch.Length; k++) l.touch[k] = Touch(c._rooms[k].full, l); foreach (var b in c._outBoxes) if (Touch(b, l)) { l.outside = true; break; } }
            if (Environment.GetEnvironmentVariable("FP_MALL_CULLTRACE") == "1") { Trace = true; foreach (var r in c._rooms) Main.Log($"[cull] {r.t.name} box {r.box.min:F1}..{r.box.max:F1} drawn {r.full.min:F1}..{r.full.max:F1} doors {string.Join(" ", r.doors.Select(d => $"({d.pos.x:0.0},{d.pos.z:0.0})>{(d.other < 0 ? "other" : c._rooms[d.other].t.name.Replace("(Clone)", ""))}"))}"); }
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
        // 部屋の外側の壁・天井に接する物（消すと、その向こうの空が見える）
        static bool Edge(Bounds b, Bounds q)
        {
            const float m = 0.45f; Vector3 a = b.min, c = b.max, u = q.min, v = q.max;
            return a.x < u.x + m || c.x > v.x - m || a.z < u.z + m || c.z > v.z - m || c.y > v.y - m;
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
                try { Follow(); Tick(); } catch (Exception e) { if (++fails == 1) Main.Log("[cull] " + e); if (fails > 5) { try { ShowAll(); } catch { } Main.Log("[cull] stopped, everything is drawn"); yield break; } }
            }
        }
        // 組み立ての後、ゲームは階全体をエレベーターの所へ動かす（2 階目からは 1000 m 以上）。覚えた場所も同じだけ動かす（2026-12-26：動かしていなかったので、2 階目からは近くの物が消えた。前の版では部屋の判定が外れて、何も止まらず 130 m 先まで描いていた）
        int _movesHere; Transform _ref; Vector3 _refPos; Quaternion _refRot; public static bool NoFollow; public static int Moves_; public static float MovedBy;
        void Follow()
        {
            if (NoFollow) return;   // テスト：直す前の動き
            if (_ref == null) { foreach (var r in _rooms) if (r.t != null) { _ref = r.t; _refPos = r.p0; _refRot = r.q0; break; } if (_ref == null) return; }
            Vector3 at = _ref.position; float dx = at.x - _refPos.x, dy = at.y - _refPos.y, dz = at.z - _refPos.z; if (dx * dx + dy * dy + dz * dz < 0.0001f) return;
            var turn = _ref.rotation * Quaternion.Inverse(_refRot); Vector3 from = _refPos; Vector3 P(Vector3 v) => at + turn * (v - from);
            Bounds B(Bounds b) { Vector3 e = b.extents, x = turn * new Vector3(e.x, 0f, 0f), y = turn * new Vector3(0f, e.y, 0f), z = turn * new Vector3(0f, 0f, e.z); return new Bounds(P(b.center), new Vector3(Math.Abs(x.x) + Math.Abs(y.x) + Math.Abs(z.x), Math.Abs(x.y) + Math.Abs(y.y) + Math.Abs(z.y), Math.Abs(x.z) + Math.Abs(y.z) + Math.Abs(z.z)) * 2f); }
            Vector3 ex = turn * new Vector3(1f, 0f, 0f), ez = turn * new Vector3(0f, 0f, 1f); int off = 0;
            foreach (var r in _rooms)
            {
                var want = P(r.p0); if (r.t != null && (r.t.position - want).sqrMagnitude > 0.01f) off++; r.p0 = want; r.q0 = turn * r.q0;
                r.box = B(r.box); r.full = B(r.full);
                foreach (var o in r.rs) { float ox = o.x - from.x, oz = o.z - from.z; o.x = at.x + ox * ex.x + oz * ez.x; o.z = at.z + ox * ex.z + oz * ez.z; }
                foreach (var l in r.lamps) l.p = P(l.p);
                foreach (var d in r.doors) { d.pos = P(d.pos); var a = P(new Vector3(d.a.x, from.y, d.a.y)); var b = P(new Vector3(d.b.x, from.y, d.b.y)); d.a = new Vector2(a.x, a.z); d.b = new Vector2(b.x, b.z); }
            }
            for (int i = 0; i < _outBoxes.Count; i++) _outBoxes[i] = B(_outBoxes[i]);
            _refPos = at; _refRot = turn * _refRot; _cells.Clear(); _cell = null; _key = long.MinValue; _pos = new Vector3(1e9f, 0f, 0f); Moves_++; MovedBy = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (++_movesHere <= 3) Main.Log($"[cull] the floor was moved {MovedBy:0.0} m after it was built: places follow (rooms out of line {off})");
        }
        Camera _cam;
        // ---------- 1 m のマスごとに覚える（2026-12-25：歩いている間、毎フレーム計算していて重かった） ----------
        public static int Mode; int _modeWas; public static long TTick, TNew; public static int NNew, NTick;   // テスト：0 マスごと／1 前の版（毎フレーム）／2 何もしない
        sealed class Cell { public bool[] vis; public float far; }
        readonly Dictionary<long, Cell> _cells = new(); long _key = long.MinValue; Cell _cell; bool _pending; int _frame; bool _here;
        static int Fl(float v) => (int)Math.Floor(v);
        Cell CellAt(Vector3 p, long key)
        {
            if (_cells.TryGetValue(key, out var c)) return c;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); c = new Cell { vis = new bool[_rooms.Count] }; float cx = Fl(p.x) + 0.5f, cz = Fl(p.z) + 0.5f;
            for (int i = 0; i < 5; i++)
            {
                var q = new Vector3(cx + (i == 0 ? 0f : i < 3 ? -0.5f : 0.5f), p.y, cz + (i == 0 ? 0f : i % 2 == 0 ? -0.5f : 0.5f)); See(q);
                for (int k = 0; k < _vis.Length; k++) c.vis[k] |= _vis[k]; c.far = Math.Max(c.far, Far(q));
            }
            _cells[key] = c; NNew++; TNew += System.Diagnostics.Stopwatch.GetTimestamp() - t0; return c;
        }
        void Tick()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (Mode != _modeWas) { _modeWas = Mode; _key = long.MinValue; _pos = new Vector3(1e9f, 0f, 0f); foreach (var r in _rooms) { r.cones.Clear(); r.full360 = true; } ShowAll(); if (Mode == 2) ViewFar.Restore(); }
            if (Mode == 1) TickOld(); else if (Mode == 0 || Mode == 4) TickCells(); else if (Mode == 3) { if (_cam == null) _cam = Camera.main; ViewFar.Tick(_cam, 130f); }
            TTick += System.Diagnostics.Stopwatch.GetTimestamp() - t0; NTick++;
        }
        void TickCells()
        {
            if (_cam == null || !_cam.isActiveAndEnabled) { _cam = Camera.main; _key = long.MinValue; } if (_cam == null) return;
            var p = _cam.transform.position; float now = Time.unscaledTime;
            long key = ((long)(Fl(p.x) + 100000) << 40) | ((long)(Fl(p.z) + 100000) << 16) | (long)(Fl(p.y) + 1000); bool moved = key != _key;
            if (moved || (++_frame & 31) == 0)
            {
                _here = Air.On; if (!_here) foreach (var r in _rooms) if (r.t != null && r.full.Contains(p)) { _here = true; break; }
                if (!_here) ViewFar.Restore();
            }
            if (Off) { if (_here) ViewFar.Tick(_cam, ViewFar.Max); if (moved || _pending) ShowAll(); _key = key; _pending = true; _cell = null; return; }
            if (moved || _cell == null) { _key = key; _cell = CellAt(p, key); _pending = true; }
            if (_here) ViewFar.Tick(_cam, Mode == 4 ? 0f : _cell.far, true);
            if (moved || _lim != ViewFar.Base || _nn != NoNear) Near(p);
            if (!_pending) return;
            bool change = false, wait = false;
            for (int k = 0; k < _rooms.Count; k++)
            {
                var r = _rooms[k];
                if (_cell.vis[k]) { r.last = now; if (!r.shown) { Show(r, true); change = true; } }
                else if (r.shown) { if (!change && (Instant || now - r.last > 1f)) { Show(r, false); change = !Instant; if (Instant) _lampsDirty = true; } else wait = true; }   // 止めるのは 1 フレームに 1 部屋
            }
            if (_border) { _border = false; foreach (var r in _rooms) if (!r.shown) foreach (var o in r.rs) if (o.near != null) Set(o, !Border(o)); }
            if (change || _lampsDirty) { _lampsDirty = false; LightsNew(); } _pending = wait;
        }
        public static bool NoNear; bool _nn;   // テスト：小さい物も遠くまで描く
        bool _lampsDirty; float _lim;
        // 描いている部屋の小さい物のうち、ゲームの描画距離より遠い物を止める（カメラの距離は壁・床・天井のために伸ばしてある）
        void Near(Vector3 p)
        {
            _lim = ViewFar.Base; _nn = NoNear; float cx = Fl(p.x) + 0.5f, cz = Fl(p.z) + 0.5f;
            foreach (var r in _rooms) if (r.shown) foreach (var o in r.rs) if (o.small) Set(o, Far2(o, cx, cz));
        }
        bool Far2(Obj o, float cx, float cz) { float dx = o.x - cx, dz = o.z - cz, m = _lim + o.rad + 0.8f; return !NoNear && dx * dx + dz * dz > m * m; }
        bool _border; bool Border(Obj o) { if (o.near != null) foreach (int k in o.near) if (_rooms[k].shown) return true; return false; }
        static void Set(Obj o, bool off) { if (o.off == off) return; o.off = off; HiddenObjs += off ? 1 : -1; if (o.r != null) o.r.forceRenderingOff = off; }
        void Show(Room r, bool on)
        {
            r.shown = on; Swaps++; int n = 0; foreach (var q in _rooms) if (!q.shown) n++; HiddenRooms = n;
            var p = _cam.transform.position; float cx = Fl(p.x) + 0.5f, cz = Fl(p.z) + 0.5f; foreach (var o in r.rs) Set(o, on ? o.small && Far2(o, cx, cz) : !Border(o)); _border = true;
        }
        // 描いている部屋のどこかに届く明かりだけを残す（どの部屋に届くかは最初に調べてある）
        void LightsNew()
        {
            int n = 0;
            foreach (var r in _rooms) foreach (var l in r.lamps)
            {
                bool need = l.outside; for (int k = 0; !need && k < _rooms.Count; k++) need = l.touch[k] && _rooms[k].shown;
                if (need == l.hid && l.l != null) { if (need) { l.hid = false; l.l.enabled = true; } else if (l.l.enabled) { l.hid = true; l.l.enabled = false; } }
                else if (!need && !l.hid && l.l != null && l.l.enabled) { l.hid = true; l.l.enabled = false; }
                if (l.hid) n++;
            }
            HiddenLights = n;
        }
        void TickOld()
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
