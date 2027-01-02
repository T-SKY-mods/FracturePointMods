using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 敵を出すときの引っかかりと、出そろう・近づいてくるまでの時間を測る（survspawn）。
    //   FP_SP_WAVES="old,new,…"：1 ウェーブごとの出し方。old＝4 秒ごと（2026-12-28 まで。最初の 3 体同時は再現しない）、all＝全部を 1 コマで、new＝今の設定
    public static class SpawnProbe
    {
        static void L(string s) => Core.Log("[spawnprobe] " + s);
        static bool _on; static readonly List<(float T, float Ms, int N)> Rec = new(); static float _t0, _near, _full, _seen; static string _tag; static int _total, _peak;
        static readonly float[] Now0 = { Arena.SpawnInterval, Arena.BossInterval };
        public static readonly List<(string Tag, float T, double Ms)> Spawns = new();
        public static void Spawned(double ms) { if (_on) Spawns.Add((_tag, Time.realtimeSinceStartup - _t0, ms)); }
        public static void Tick()
        {
            if (!_on) return; float t = Time.realtimeSinceStartup - _t0; var me = Refs.Fps; if (me == null) return; int n = 0; float d = 999f;
            foreach (var e in Arena.AliveForTest()) { n++; d = Mathf.Min(d, Vector3.Distance(e.transform.position, me.transform.position)); }
            Hunt(t);
            Rec.Add((t, Time.unscaledDeltaTime * 1000f, n)); _peak = Math.Max(_peak, n); if (_near < 0 && d < 15f) _near = t; if (_full < 0 && Spawns.Count(x => x.Tag == _tag) >= Math.Min(_total, Waves.MaxAlive)) _full = t;
        }
        // 出会った（15m 以内、または 35m 以内で間に物がない）敵を 1.5 秒後に倒し、1 ウェーブを片付ける時間と「誰にも出会っていない」時間を測る（prev＝1 つ前の出し方）
        static readonly Dictionary<IntPtr, float> Met = new(); static readonly HashSet<IntPtr> Killed = new(); static float _clear = -1f, _idle, _dt; static float _poll; static readonly List<float> Dist = new(), Look = new(); static bool _told;
        static void Hunt(float t)
        {
            if (_tag == "hold")   // 倒さずに見る：役ごとに、見通せる敵の距離と、こちらを見つけているか
            {
                if (t < _poll || t < 12f) return; _poll = t + 1f; var cm = Camera.main; if (cm == null) return;
                foreach (var (h, root, mid, ai) in Arena.RolesForTest()) { var p = h.transform.position + Vector3.up; float d = Vector3.Distance(p, cm.transform.position); bool clear = Arena.ClearTo(cm, root, h.transform.position); Hold.Add((mid, d, clear, ai != null && ai.targetInSight, ai != null && ai.Aiming)); }
                return;
            }
            if (_clear >= 0f) return; if (Arena.Now != Arena.Phase.Wave) { _clear = t; return; }
            _dt = Time.unscaledDeltaTime; if (Met.Count == Killed.Count) _idle += _dt;
            if (t < _poll) return; _poll = t + 0.1f; var cam = Camera.main; if (cam == null) return;
            foreach (var e in Arena.AliveForTest().ToList())
            {
                if (!Met.TryGetValue(e.Pointer, out var m)) { var p = e.transform.position + Vector3.up; float d = Vector3.Distance(p, cam.transform.position); if (d < 15f || (d < 45f && Arena.ClearTo(cam, (e.transform.parent ?? e.transform).gameObject, p - Vector3.up))) { Met[e.Pointer] = t; Dist.Add(d); } }
                if (!_told) { _told = true; var a = (e.transform.parent ?? e.transform).GetComponentInChildren<Il2CppEnemyAI.StateController>(true); if (a != null) L($"sight radius {a.viewRadius:0} near {a.nearRadius:0} perception {a.perceptionRadius:0} angle {a.viewAngle:0}"); }
                if (Met.TryGetValue(e.Pointer, out m) && t > m + 1.5f && Killed.Add(e.Pointer)) { Look.Add(Vector3.Distance(e.transform.position, cam.transform.position)); SurvivalTest.Kill(e); }
            }
        }
        static readonly List<(bool Mid, float D, bool Clear, bool Sight, bool Aim)> Hold = new();
        static void HoldReport()
        {
            foreach (var mid in new[] { true, false })
            {
                var l = Hold.Where(x => x.Mid == mid).ToList(); if (l.Count == 0) continue; var f = l.Where(x => x.Clear && x.Sight).ToList(); string P(int n, int m) => m == 0 ? "-" : (100f * n / m).ToString("0") + "%";
                L($"hold {(mid ? "mid" : "near")}: samples {l.Count}, distance median {l.Select(x => x.D).OrderBy(x => x).ElementAt(l.Count / 2):0}m; clear line {P(l.Count(x => x.Clear), l.Count)}; fighting (sees + clear) {P(f.Count, l.Count)} of them <15m {P(f.Count(x => x.D < 15f), f.Count)}, 15-22m {P(f.Count(x => x.D >= 15f && x.D < 22f), f.Count)}, 22m+ {P(f.Count(x => x.D >= 22f), f.Count)}; aiming at 22m+ {l.Count(x => x.Aim && x.D >= 22f)}");
            }
            var set = Il2CppEnemyAI.EnemyBehaviourSettings.Current; L($"hold: swaps {MidHold.Swaps}, walks arrived {MidHold.Arrived} gave up {MidHold.GaveUp}, holding {MidHold.Holding}, pursuit now {set?.pursuitStart:0}/{set?.pursuitEnd:0}");
            Hold.Clear();
        }
        static void Safe() { var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) { phm.invincible = true; phm.Health = phm.MaxHealth; } }
        static void Mode(string m)
        {
            bool mid0 = m.EndsWith("@c"); if (mid0) m = m[..^2]; Arena.NearForTest = m == "near"; MidHold.Trace = m == "hold"; Dist.Clear(); Look.Clear(); Arena.FarForTest = m is "old" or "prev"; _clear = -1f; Met.Clear(); Killed.Clear(); if (mid0) { var c0 = Arena.SpawnPointsForTest; Arena.Teleport(c0.OrderByDescending(p => c0.Count(q => Vector3.Distance(p, q) < 30f)).First(), Vector3.forward); } if (m == "prev") { Arena.SpawnInterval = 0.8f; Arena.BossInterval = 2f; _tag = m; return; }
            Arena.SpawnInterval = m == "old" ? 4f : m == "all" ? 0f : Now0[0]; Arena.BossInterval = m == "old" ? 6f : m == "all" ? 0f : Now0[1]; _tag = m;
        }
        static void End()
        {
            if (!_on) return; _on = false; if (_tag == "hold") HoldReport(); var o = Rec.Select(x => x.Ms).OrderBy(x => x).ToList(); var sp = Spawns.Where(x => x.Tag == _tag).ToList();
            float Near(float t) => Rec.Where(r => r.T >= t - 0.02f && r.T < t + 0.6f).Select(r => r.Ms).DefaultIfEmpty(0).Max();
            L($"{_tag}: frames {o.Count} median {o[o.Count / 2]:0.0}ms p99 {o[(int)(o.Count * 0.99f)]:0.0} max {o[^1]:0.0} over33 {o.Count(x => x > 33)} over50 {o.Count(x => x > 50)} | spawned {sp.Count}/{_total} all out {_full:0.0}s peak alive {_peak} first within 15m {_near:0.0}s");
            L($"{_tag}: CLEARED in {_clear:0.0}s, nobody met for {_idle:0.0}s, met {Met.Count} at {string.Join(" ", Met.Values.OrderBy(x => x).Select(x => x.ToString("0")))}, moved {Arena.RelocatedForTest}");
            string B(List<float> l) => $"<15m {l.Count(x => x < 15f)}, 15-22m {l.Count(x => x >= 15f && x < 22f)}, 22m+ {l.Count(x => x >= 22f)} [{string.Join(" ", l.Select(x => x.ToString("0")))}]"; L($"{_tag}: DISTANCE met {B(Dist)} | 1.5s later {B(Look)}");
            string F(float a, float b) { var l = Rec.Where(r => r.T >= a && r.T < b).Select(r => r.Ms).OrderBy(x => x).ToList(); return l.Count < 10 ? "-" : $"avg {l.Average():0.0} median {l[l.Count / 2]:0.0} p99 {l[(int)(l.Count * 0.99f)]:0.0} max {l[^1]:0.0}"; }
            L($"{_tag}: LOAD spawning (0-6s) {F(0f, 6f)} | fight (6s-clear) {F(6f, _clear > 0f ? _clear : 99f)} | corpses only {F((_clear > 0f ? _clear : 99f) + 3f, 99f)} corpses {Arena.CorpsesForTest.Count()} managed {GC.GetTotalMemory(false) / 1048576}MB");
            L($"{_tag}: each " + string.Join(" ", sp.Select(x => $"{x.T:0.0}s:{x.Ms:0}ms/frame{Near(x.T):0}"))); L($"{_tag}: slow " + string.Join(" ", Rec.Where(r => r.Ms > 30f).Select(r => $"{r.T:0.00}s={r.Ms:0}")));
            Rec.Clear(); Spawns.Clear();
        }
        // 拠点からサバイバルの屋上に着くまで
        internal static List<(string, Action)> StartSteps()
        {
            var s = new List<(string, Action)>
            {
                ("loadout", () => { var held = Survival.Held(Refs.Inv); foreach (var type in new[] { WeaponItem.SlotType.Big, WeaponItem.SlotType.Small }) foreach (var w in held.Where(h => h.Item.Type == type).Skip(1)) Refs.Bag.MoveWeaponToStash(w.Item); Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0; }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }), ("page 2", () => Tablet.SetPage(1)), ("wait", () => { }), ("wait", () => { }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 22; i++) s.Add(("wait load", Safe));
            return s;
        }
        public static List<(string, Action)> Steps()
        {
            Arena.PrepSeconds = 600f; Arena.BreakSeconds = 600f; var modes = (Environment.GetEnvironmentVariable("FP_SP_WAVES") ?? "old,new").Split(',');
            var s = StartSteps();
            foreach (var m0 in modes)
            {
                string m = m0; int k = m.StartsWith("old") ? 28 : m == "prev" ? 40 : 24;
                s.Add(("calm", Safe)); s.Add(("calm", Safe));
                s.Add(("wave " + m, () => { Safe(); Mode(m); _total = m == "n12" ? 12 : 17; Arena.SpecForTest = new WaveSpec { Special = _total, MaxAlive = Waves.MaxAlive, Damage = 1f }; _peak = 0; _near = _full = -1f; _idle = 0f; _poll = 0f; Rec.Clear(); _t0 = Time.realtimeSinceStartup; _on = true; L($"{m}: phase {Arena.Now}"); Arena.SkipTimerForTest(); }));
                for (int i = 0; i < k; i++) s.Add(("watch", Safe));
                s.Add(("end", End)); for (int i = 0; i < 6; i++) s.Add(("kill", () => { if (Arena.Now == Arena.Phase.Wave) SurvivalTest.KillAll(99); })); s.Add(("cleared", () => L($"after: {Arena.Now}, cleared {Arena.Cleared}")));
            }
            s.Add(("result", () => Core.Log($"[test] CHECK spawn probe ran ({Arena.Cleared} waves): {(Arena.Cleared >= modes.Length ? "PASS" : "FAIL")}")));
            return s;
        }
    }
}
