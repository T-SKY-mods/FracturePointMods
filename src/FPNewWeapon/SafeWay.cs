using System;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // 骨組みを借りた新武器（G63・SKAR-H・STN・G4・SR-3V）の、持ち手を離す・持ち手へ戻る左手の道。
    //   元の武器の動きのままだと、形の違う銃とグリップの中を手が 10〜13mm 通り抜けていた（ユーザー指摘 2027-01-01）
    //   銃 × グリップの種類 × 場面ごとに、当たらない道を計算して使う（表は SafeWays.cs。research/n5/ways.py と waysout.py が作る）
    //   弾倉を抜いてから差し込むまでは、手を弾倉に付けたままにする（Hold）
    internal static partial class SafeWay
    {
        // 場面の時刻（リロードの動きの中の秒）：Grab 弾倉をつかむ・Tac0〜1 弾ありの戻り・Emp0〜1 撃ち切りの戻り・Stay ここまでは構えのまま（元の動きがもう一度手を動かす銃）
        sealed class Times { public float Grab, Tac0, Tac1, Emp0, Emp1, Stay; public bool ToMag; }
        static readonly Times Ak = new() { Grab = 0.25f, Tac0 = 2.15f, Tac1 = 2.85f, Emp0 = 2.20f, Emp1 = 2.62f, Stay = 3.95f, ToMag = true }, M4 = new() { Grab = 0.15f, Tac0 = 1.47f, Tac1 = 1.95f, Emp0 = 2.08f, Emp1 = 2.62f }, Mp = new() { Grab = 0.30f, Tac0 = 2.15f, Tac1 = 2.75f, Emp0 = 3.55f, Emp1 = 4.35f, ToMag = true };
        static Times Of(int id) => id switch { 90007 or 90011 => Ak, 90008 or 90009 => M4, 90010 => Mp, _ => null };
        static bool HoldsMag(int id) => id is 90002 or 90004 or 90007 or 90011;   // AKSU の動きを借りた銃

        const float Leave = 1.52f, Hit = 1.90f;
        static DemoWeapon _w; static Gun _g; static Times _k; static float _t = -1f, _fade; static bool _first, _tac, _back; static int _kind; static HandPath.Pose _from, _idle, _leave;
        static IntPtr _seenW; static int _seenKind; static HandPath.Pose _seen; static Vector3 _at; static float _still;
        public static float Hold = -1f /* 弾倉を握る重み（-1 は手の近さで決める） */; public static float TimeForTest => _t; static bool _offEnv = Environment.GetEnvironmentVariable("FP_WAY_OFF") == "1"; static bool OffForTest => _offEnv || Grips.WayOffForTest;

        // グリップの種類：0 なし・1 縦・2 短い縦・3 アングル。縦と短い縦は、構えの手の高さが近い方
        static int KindOf(Transform root, int id, HandPath.Pose hand)
        {
            // 4・5（BCM・RK-6）：専用の道がある銃だけ。手の形は短い縦グリップと同じなので、付いている物の目印で見分ける
            int e = root.Find("FPC_vgrip/kind_g_bcm") != null ? 4 : root.Find("FPC_vgrip/kind_g_rk6") != null ? 5 : 0;
            return e != 0 && IdleOf(id, e) != null ? e : BaseKind(root, id, hand);
        }
        static int BaseKind(Transform root, int id, HandPath.Pose hand)
        {
            if (root.Find("FPC_agrip") != null) return 3; if (root.Find("FPC_vgrip") == null) return 0; if (hand == null) return 1;
            var a = IdleOf(id, 1); var b = IdleOf(id, 2); if (a == null || b == null) return 1; float d = Far(a, hand) - Far(b, hand); if (Mathf.Abs(d) > 3f) return d < 0f ? 1 : 2;
            // SKAR-H・STN は 2 つのグリップで手の形も長さも同じ → 両方に当たらない道を 1 つ使う
            return 1;
        }
        // 2 つの手の形の差（手首の位置と、指の骨の向き。手首が同じで指だけ違うグリップがある）
        static float Far(HandPath.Pose a, HandPath.Pose b) { float d = (a.P - b.P).magnitude * 1000f + Quaternion.Angle(a.R, b.R); for (int i = 0; i < 15; i++) d += 0.2f * Quaternion.Angle(a.F[i], b.F[i]); return d; }
        // この場面の道（なければ null）。場面：'s' 離し始め・'p' G4 のハンドルへ・'t' 弾ありの戻り・'e' 撃ち切りの戻り
        internal static HandPath.Way? Find(int id, int kind, char part) { foreach (var x in Ways) if (x.id == id && x.kind == kind && x.part == part) return x.way; return null; }
        internal static HandPath.Way Or(DemoWeapon w, char part, HandPath.Way own) => OffForTest ? own : Find(Weapons.IdOf(w), Kind(w), part) ?? own;
        // いまの構えの種類（覚えた構えの手から）
        internal static int Kind(DemoWeapon w) { int id = Weapons.IdOf(w); return KindOf(w.transform, id, _seenW == w.Pointer ? _seen : null); }
        static HandPath.Pose IdleOf(int id, int kind) { foreach (var x in Idles) if (x.id == id && x.kind == kind) return x.pose; return null; }

        public static void Start(DemoWeapon w, Gun g)
        {
            _t = -1f; Hold = -1f; if (OffForTest || Of(g.Id) == null && !HoldsMag(g.Id) || !ReloadShape.Same(g.Id) || Hands.Left?.Hand == null || !UnpHand.Bones(Hands.Left.Hand)) return;
            _w = w; _g = g; _k = Of(g.Id); _t = 0f; _first = true; _back = false; _fade = 0f; _leave = null; if (_k == null) return;
            var root = w.transform; _from = HandPath.Get(root); bool known = _seenW == w.Pointer && _seenKind == Raw(root);
            _kind = KindOf(root, g.Id, known ? _seen : _from); _idle = known ? _seen : IdleOf(g.Id, _kind);
        }
        static int Raw(Transform root) => root.Find("FPC_agrip") is { } a ? a.GetInstanceID() : root.Find("FPC_vgrip") is { } v ? v.GetInstanceID() : 0;

        // 手を直す前：時刻を進める
        internal static void Clock(DemoWeapon w, Gun g)
        {
            Hold = -1f; if (_t < 0f) return; if (_w == null || _w.Pointer != w.Pointer) { _t = -1f; return; }
            if (_first) { _first = false; _tac = ReloadSpeed.TacticalRunning; bool empty = Hands.EmptyState(w); if (_k != Ak && !_tac && !empty) _k = null; if (TestMode.Active) Core.Log($"[nw] hand way {g.Name} kind {_kind} {(_tac ? "tactical" : empty ? "empty" : "full")}{(_k == null ? " own" : "")}"); } else _t += Time.deltaTime * ReloadSpeed.CurrentSpeed;
            // 弾倉を持っている時刻：つかむまでと離した後はなめらかに
            float Up(float a, float b) => Mathf.SmoothStep(0f, 1f, (_t - a) / (b - a)); float off = _k == null ? 0f : _tac ? (_back ? 1f : 0f) : _k == Ak ? Up(2.10f, 2.24f) : _k == M4 ? Up(1.52f, 1.72f) : Up(2.97f, 3.12f);
            if (_k == null) { if (HoldsMag(g.Id) && _t > 0.28f && _t < 2.10f) Hold = 1f; else if (_t > 4f) _t = -1f; }
            else if (_k == Ak) Hold = _t < _k.Grab ? -1f : 1f - off; else if (_k == M4) Hold = Up(0.36f, 0.48f) * (1f - off); else Hold = (_tac ? 1f : Up(0.86f, 1.02f)) * (1f - off);
        }

        // 手を直した後
        internal static void Apply(DemoWeapon w)
        {
            if (Grips.RawLeftForTest || OffForTest) return; var root = w.transform; if (_t < 0f) { Remember(w, root); return; }
            if (_k == null || _idle == null) return; float t = _t;
            if (t < _k.Grab)
            {
                if (_g.Id == 90010 && !_tac) return;   // G4 の空のリロードの初めは G4Pull
                if (Find(_g.Id, _kind, 's') is not { } s) return; var to = _k.ToMag ? Grips.OnMag(w, _g.Id) : HandPath.Get(root); if (to != null) Put(root, HandPath.At(_from, to, s, Mathf.SmoothStep(0f, 1f, t / _k.Grab)), 1f); return;
            }
            // SKAR-H・STN の撃ち切り：弾倉から外側を回ってボルトの留め具を叩き、そこから戻る
            if (_k == M4 && !_tac && t >= Leave && t < _k.Emp0)
            {
                HandPath.Pose slap = null; foreach (var x in Slaps) if (x.id == _g.Id) slap = x.pose; if (slap == null || Find(_g.Id, 0, 'c') is not { } c) return;
                var m = t < Hit ? Grips.OnMag(w, _g.Id) : null; Put(root, m == null ? slap : HandPath.At(m, slap, c, Mathf.SmoothStep(0f, 1f, (t - Leave) / (Hit - Leave))), 1f); return;
            }
            float t0 = _tac ? _k.Tac0 : _k.Emp0, t1 = _tac ? _k.Tac1 : _k.Emp1, stay = _tac ? t1 : Mathf.Max(t1, _k.Stay); if (t < t0) return;
            if (Find(_g.Id, _kind, _tac ? 't' : 'e') is not { } b) { _t = -1f; return; }
            if (!_back)
            {
                _back = true; _leave = HandPath.Get(root);
                // STN の撃ち切り：留め具を叩いた手の形から戻る（元の動きの位置へ飛んで、弾倉の口を通り抜けていた）
                if (_g.Id == 90009 && !_tac) foreach (var x in Slaps) if (x.id == _g.Id) _leave = x.pose;
            }
            // 着いたら構えのまま。元の動きの手も構えに着いてから、なめらかに渡す
            if (t >= stay && ((root.InverseTransformPoint(Hands.Left.Hand.position) - _idle.P).sqrMagnitude < 1.6e-5f || t > stay + 1.2f)) _fade += Time.deltaTime / 0.15f;
            if (_fade >= 1f) { _t = -1f; return; }
            Put(root, t >= t1 ? _idle : HandPath.At(_leave, _idle, b, Mathf.SmoothStep(0f, 1f, (t - t0) / (t1 - t0))), 1f - Mathf.SmoothStep(0f, 1f, _fade));
        }
        // 腕が伸びきって届かない分は、肩（画面の外）を送る
        static Transform _up; static Vector3 _up0; public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } }
        static void Put(Transform root, HandPath.Pose p, float n)
        {
            var ls = Hands.Left; var to = root.TransformPoint(p.P) - ls.Up.position; float arm = (ls.Low.position - ls.Up.position).magnitude + (ls.Hand.position - ls.Low.position).magnitude, over = to.magnitude - arm * 0.985f;
            if (over > 0f && n > 0f) { if (_up == null) { _up = ls.Up; _up0 = _up.localPosition; } _up.position += to.normalized * (over * n); }
            HandPath.Put(root, p, n);
        }

        // 構えて止まっている手の形を覚える（戻る先）。1 度止まるごとに 1 回だけ
        static void Remember(DemoWeapon w, Transform root)
        {
            var p = root.InverseTransformPoint(Hands.Left.Hand.position); bool same = (p - _at).sqrMagnitude < 9e-8f; _at = p; if (!same) { _still = 0f; return; }
            if (_still < 0f) { if (Time.frameCount % 20 != 0 || _seenKind == Raw(root) && _seenW == w.Pointer) return; _still = 0f; } _still += Time.deltaTime; if (_still < 0.2f) return; _still = -1f; int id = Weapons.IdOf(w); if (Of(id) == null && id != 90012 && id != 90013 || !UnpHand.Bones(Hands.Left.Hand)) return;
            var now = HandPath.Get(root); int kind = KindOf(root, id, now); if (IdleOf(id, kind) is { } i && (i.P - p).magnitude < 0.045f) { _seen = now; _seenW = w.Pointer; _seenKind = Raw(root); }
        }
    }
}
