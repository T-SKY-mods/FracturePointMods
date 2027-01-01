using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 試験用（mallback）：開始エレベーターの裏の開口が塞がっているか。前の決め方と今の決め方で同じ階を作り、裏から写真を撮る
    internal static class BackTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallback"] = Steps; }
        static void Log(string m) => Main.Log("[back] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static Vector3 _at, _out; static bool _have;
        // 塞ぎのない開口で、相手が部屋でも出口でもない物（開始エレベーターの正面は除く）
        static List<Transform> Open()
        {
            var r = new List<Transform>(); var lp = PlayTest.Start?.levelParent; if (lp == null) return r; var all = lp.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(false).Select(x => x.transform).ToList();
            Transform Mod(Transform t) { while (t.parent != null && t.parent != lp) t = t.parent; return t; }
            foreach (var c in all)
            {
                if (!c.name.StartsWith("FPMall door")) continue; var plug = c.Find("plug"); if (plug != null && plug.gameObject.activeInHierarchy) continue; var m = Mod(c);
                if (!all.Any(o => Mod(o) != m && (o.position - c.position).sqrMagnitude < 0.36f && (o.name.StartsWith("FPMall door") || Mod(o).name.Contains("EndOfFloor")))) r.Add(c);
            }
            return r;
        }
        static void Floor1(List<(string, Action)> s, uint seed, bool old, string shot)
        {
            s.Add(($"build {seed} {(old ? "old" : "new")}", () => { if (QualTest._cam != null) Object.Destroy(QualTest._cam); Compose.OldLinkForTest = old; Floor.SeedForTest(seed); G1Test.Rebuild(seed); })); Wait(s, 4);
            for (int i = 0; i < 2; i++) { s.Add(("card", () => G1Test.PickCard())); Wait(s, 2); }
            s.Add(("check", () =>
            {
                var o = Open(); foreach (var c in o) Log($"OPEN {(old ? "old" : "new")} {seed}: {c.parent.name}/{c.name} at {c.position:F1}"); var b = o.Concat(Compose.Backs.Where(x => x != null)).FirstOrDefault(); if (shot != null && b != null) { _have = true; _at = b.position; _out = b.forward; }
                Log($"seed {seed} {(old ? "old" : "new")}: open behind {o.Count}, kept closed {Compose.Backs.Count}; {Floor.LastReport}");
                if (old) Check($"the old rule shows the hole on this floor ({o.Count})", o.Count > 0); else { Check($"no opening leads behind the elevator (seed {seed}, open {o.Count}, kept closed {Compose.Backs.Count})", o.Count == 0); Check($"the floor check passes (seed {seed}, failed {Floor.ValidFail})", Floor.ValidFail == 0); }
            }));
            if (shot == null) return;
            s.Add(("cam", () => { if (!_have) return; QualTest.MakeCam(); var e = _at - _out * 4.6f + Vector3.up * 1.6f; RideTest.Put(_at - _out * 4.2f + Vector3.up * 1.05f); QualTest._cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(_at + Vector3.up * 1.5f - e)); })); Wait(s, 2);
            s.Add(("shot", () => { if (_have) QualTest.Shot(shot); })); Wait(s, 1);
        }
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4); uint seed = uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs) ? fs : 579974720u;
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Compose.OldLinkForTest = true; Floor.SeedForTest(seed);
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18); s.Add(("ride up", () => G1Test.MoveUp())); Wait(s, 14);
            s.Add(("setup", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } foreach (var c in Open()) Log($"first floor OPEN: {c.parent.name}/{c.name} at {c.position:F1}"); }));
            Floor1(s, seed, true, "back_old"); Floor1(s, seed, false, "back_new"); Floor1(s, 1882826496u, false, null);
            s.Add(("end", () => { Compose.OldLinkForTest = false; Floor.SeedForTest(0); if (QualTest._cam != null) Object.Destroy(QualTest._cam); })); Wait(s, 1); return s;
        }
    }
}
