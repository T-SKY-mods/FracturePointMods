using System;
using System.Collections.Generic;
using Il2CppEnemyAI;

namespace FPSurvival
{
    // 中距離役の敵が、撃ち合いの途中で詰めてこないようにする（サバイバルの敵だけ。2026-12-29 ユーザー：挙動も変えて良い）
    //   本編の敵は、離れすぎると追いかけて一定の距離まで詰める。その距離は全員共通の設定なので、
    //   距離を保たせたい敵の番の間だけ値を差し替えて、終わったら必ず戻す。
    //   保つのはプレイヤーを見通せている間（と見失ってから KeepSeconds）だけ。見通せていないときは、
    //   仲間の知らせで詰めてくる代わりに、見通せる中距離の場所まで歩かせる（1 回 WalkSeconds まで、WalkTries 回まで）。
    //   それでも見通せない・近い・残りが少ないときは本編どおり詰めてくるので、探し回らなくて済む。撃ち方・隠れ方は本編のまま
    internal static class MidHold
    {
        public const float Start = 30f, Stop = 23f, KeepSeconds = 4f, WalkSeconds = 10f, WalkMin = 15f;   // 2027-01-02：45/32 は遠い、18/14 は近い → その間
        public const int WalkTries = 3;
        internal static bool Off;   // テスト用
        static readonly HashSet<IntPtr> _hold = new();
        static readonly Dictionary<IntPtr, float> _seen = new();
        sealed class Walk { public float Until, NextSend; public int Tries; public bool On, Sent; public UnityEngine.Vector3 To, SentTo; }
        static readonly Dictionary<IntPtr, Walk> _walk = new();
        internal static int Arrived, GaveUp;
        internal static bool Walking(StateController ai) { var b = ai?.TacticalBrain; return b != null && _walk.TryGetValue(b.Pointer, out var w) && w.On; }
        static EnemyBehaviourSettings _set; static float _start, _stop; static bool _dirty;
        internal static int Swaps;
        internal static bool Trace;   // テスト用
        public static int Holding => _hold.Count;

        public static void Patch(HarmonyLib.Harmony h) => FPModOption.SafePatcher.Patch(h, typeof(TacticalEnemyBrain), "TickCombat", null, nameof(Tick_Pre), nameof(Tick_Post), typeof(MidHold));

        public static void Clear() { Restore(); _hold.Clear(); _seen.Clear(); _walk.Clear(); _set = null; }

        // 数百ミリ秒ごとに呼ぶ
        public static void Update(StateController ai, bool clear, float now, float dist, bool few, List<UnityEngine.GameObject> spots)
        {
            var b = ai?.TacticalBrain; if (b == null) return;
            if (clear) _seen[b.Pointer] = now;
            if (!Off && _seen.TryGetValue(b.Pointer, out var at) && now - at < KeepSeconds) _hold.Add(b.Pointer); else _hold.Remove(b.Pointer);
            if (!_walk.TryGetValue(b.Pointer, out var w)) _walk[b.Pointer] = w = new Walk();
            bool want = !Off && !few && !clear && dist > WalkMin && !_hold.Contains(b.Pointer);
            if (!w.On)
            {
                if (!want || w.Tries >= WalkTries || spots == null || spots.Count == 0) return;
                w.On = true; w.Sent = false; w.Tries++; w.Until = now + WalkSeconds; w.NextSend = 0f;
                ai.Aiming = false; ai.Strafing = false;
            }
            else if (!want || now > w.Until) { w.On = false; if (clear) Arrived++; else GaveUp++; return; }
            if (now < w.NextSend) return;
            w.NextSend = now + 1f;
            var n = ai.nav; if (n == null || !n.enabled || !n.isOnNavMesh) { w.On = false; return; }
            // 近い撃ち場所へ（ほかの敵が向かっている所は後回し）
            var me = ai.transform.position; float best = float.MaxValue;
            foreach (var g in spots)
            {
                if (g == null) continue; var q = g.transform.position; float cost = UnityEngine.Vector3.Distance(q, me);
                foreach (var o in _walk.Values) if (o != w && o.On && UnityEngine.Vector3.Distance(o.To, q) < 2f) cost += 12f;
                if (cost < best) { best = cost; w.To = q; }
            }
            if (best == float.MaxValue) { w.On = false; return; }
            // 本編が詰めてくるときと同じ走りの速さ。行き先は変わったときだけ送る（送り直すたびに減速する）
            n.isStopped = false; n.stoppingDistance = 0.15f; n.speed = b.Profile != null ? b.Profile.sprintSpeed : 3.5f;
            if (!w.Sent || UnityEngine.Vector3.Distance(w.SentTo, w.To) > 0.5f || (!n.hasPath && !n.pathPending && UnityEngine.Vector3.Distance(me, w.To) > 0.6f)) { n.SetDestination(w.To); w.Sent = true; w.SentTo = w.To; }
            if (Trace) Main.Log($"[midtrace] {b.Pointer.ToInt64() & 0xfffff:x} try {w.Tries} left {w.Until - now:0.0} pos {me:F1} to {w.To:F1} gap {UnityEngine.Vector3.Distance(me, w.To):0.0} player {dist:0} speed {n.speed:0.0} v {n.velocity.magnitude:0.0} path {n.hasPath}/{n.pathPending}/{n.pathStatus} rem {n.remainingDistance:0.0} phase {b.CurrentPhase} sight {ai.targetInSight} aim {ai.Aiming} updPos {n.updatePosition}");
        }

        static void Restore()
        {
            if (!_dirty) return;
            _dirty = false;
            try { if (_set != null) { _set.pursuitStart = _start; _set.pursuitEnd = _stop; } } catch { }
        }

        static bool Tick_Pre(TacticalEnemyBrain __instance)
        {
            if (_dirty) Restore();   // 前の番が途中で止まっていたとき
            if (_hold.Count == 0 && _walk.Count == 0) return true;
            var p = __instance.Pointer;
            if (_walk.TryGetValue(p, out var w) && w.On) return false;   // 撃ち場所へ歩いている間は、詰める判断だけ止める（見る・聞くは本編のまま動く）
            if (!_hold.Contains(p)) return true;
            if (_set == null) { _set = EnemyBehaviourSettings.Current; if (_set == null) return true; _start = _set.pursuitStart; _stop = _set.pursuitEnd; Main.Log($"[arena] mid hold: pursuit {_start:0}/{_stop:0} -> {Start:0}/{Stop:0}, mode {_set.mode}"); }
            _dirty = true; Swaps++;
            _set.pursuitStart = Start; _set.pursuitEnd = Stop;
            return true;
        }

        static void Tick_Post() { if (_dirty) Restore(); }
    }
}
