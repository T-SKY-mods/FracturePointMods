using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;

namespace FPMall
{
    // 歩きながらの重さ（autotest_copy -Dev -Scenario walkperf）。立ち止まって測る mallperf では、歩いている間だけ重い処理が見えなかった（2026-12-25）。
    //   部屋をつなぐ道を 4.5 m/s で歩き、見回しながら、RoomCull.Mode を 2 秒おきに切り替えて比べる。FP_WALK_MODES=0,1,2  FP_WALK_SEC=60
    public static class WalkPerf
    {
        public static void Register() { TestMode.ExternalScenarios["walkperf"] = Steps; }
        static void Log(string m) => Main.Log("[walk] " + m);
        static bool _done;
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); void Wait(int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            if (uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs)) Floor.SeedForTest(fs);
            float sec = float.TryParse(Environment.GetEnvironmentVariable("FP_WALK_SEC"), out var q) ? q : 60f;
            int mob = int.TryParse(Environment.GetEnvironmentVariable("FP_WALK_MOB"), out var mb) ? mb : 24;
            Wait(4); s.Add(("tuning x4/x2/x2", () => { Type.GetType("FPEndless.Tuning, FPEndless")?.GetMethod("SetForTest")?.Invoke(null, new object[] { true, 4f, 2f, 2f }); if (Refs.Inv != null) Refs.Inv.DollarsCount = 60000f; }));
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(20);
            s.Add(("invincible", () => { G1Test.PickCard(); try { var p = UnityEngine.Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } })); Wait(3);
            s.Add(("enemies", () =>
            {
                var pl = Refs.Fps.transform; var sp = Core.FindAll<EnemySpawner>().Where(x => x != null && x.gameObject.activeInHierarchy).OrderBy(x => (x.transform.position - pl.position).sqrMagnitude).ToList();
                var wp = new Il2CppSystem.Collections.Generic.List<Transform>(); foreach (var x in sp) wp.Add(x.transform); int n = 0;
                foreach (var x in sp) { if (Alive() >= mob || n > 40) break; try { x.Spawn(1f, 1, pl, wp); n++; } catch (Exception e) { Log("spawn: " + e.Message); break; } }
                Log($"spawners {sp.Count}, used {n}, enemies alive {Alive()}");
            })); Wait(4);
            s.Add(("walk", () => { G1Test.PickCard(); MelonLoader.MelonCoroutines.Start(Walk(sec)); })); Wait((int)sec + 6);
            s.Add(("report", () => { TestMode.Check("walk finished", _done); })); Wait(1);
            return s;
        }
        static int Alive() => UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>().Count(e => e != null && e.health > 0f);
        static System.Collections.IEnumerator Walk(float sec)
        {
            var lp = PlayTest.Start?.levelParent; var fps = Refs.Fps; var pts = new List<Vector3>();
            for (int i = 0; lp != null && i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy && !c.name.Contains("Elevator") && NavMesh.SamplePosition(c.position + Vector3.up, out var h, 4f, NavMesh.AllAreas)) pts.Add(h.position); }
            // 近い順につないだ道
            var path = new List<Vector3>(); var at = fps.transform.position; if (NavMesh.SamplePosition(at, out var h0, 4f, NavMesh.AllAreas)) at = h0.position; var left = new List<Vector3>(pts);
            while (left.Count > 0)
            {
                var n = left.OrderBy(x => (x - at).sqrMagnitude).First(); left.Remove(n); var np = new NavMeshPath();
                NavMesh.CalculatePath(at, n, NavMesh.AllAreas, np); var cs = np.corners; if (cs == null || cs.Length < 2) continue; foreach (var c in cs) path.Add(c); at = cs[cs.Length - 1];
            }
            Log($"mall {Floor.Active}, rooms {pts.Count}, corners {path.Count}"); if (path.Count < 2) yield break;
            var modes = (Environment.GetEnvironmentVariable("FP_WALK_MODES") ?? "0,1,2").Split(',').Select(int.Parse).ToArray(); var d = modes.ToDictionary(m => m, _ => new List<float>()); var tick = modes.ToDictionary(m => m, _ => 0L); var cnt = modes.ToDictionary(m => m, _ => 0);
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; int cap = Application.targetFrameRate; Application.targetFrameRate = -1; float t0 = Time.unscaledTime; int seg = 1, dir = 1, turn = 0; var pos = path[0]; float yaw = 0f; int skip = 0, cur = -1; Vector3 back = fps.transform.position;
            while (Time.unscaledTime - t0 < sec)
            {
                float t = Time.unscaledTime - t0, dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); int w = (int)(t / 2f); if (w != cur) { cur = w; turn = (w + w / modes.Length) % modes.Length; RoomCull.Mode = modes[turn]; skip = 12; }   // 順番もずらす
                float go = 4.5f * dt; while (go > 0f) { var to = path[seg] - pos; float l = to.magnitude; if (l <= go) { pos = path[seg]; go -= l; seg += dir; if (seg >= path.Count || seg < 0) { dir = -dir; seg += 2 * dir; } } else { pos += to * (go / l); go = 0f; } }
                var f = path[seg] - pos; if (f.sqrMagnitude > 0.01f) { float want = (float)(Math.Atan2(f.x, f.z) * 180.0 / Math.PI), e = (want - yaw) % 360f; if (e > 180f) e -= 360f; if (e < -180f) e += 360f; yaw += e * Math.Min(1f, dt * 5f); }
                fps.transform.position = pos + Vector3.up * 0.1f; fps.transform.rotation = Quaternion.Euler(0f, yaw + 45f * Mathf.Sin(t * 1.3f), 0f);
                long b = RoomCull.TTick; int m = modes[turn]; yield return null;
                if (skip-- > 0) continue; d[m].Add(Time.unscaledDeltaTime * 1000f); tick[m] += RoomCull.TTick - b; cnt[m]++;
            }
            Application.targetFrameRate = cap; RoomCull.Mode = 0; Log($"enemies alive at the end {Alive()}, quality {QualitySettings.GetQualityLevel()}"); if (cc != null) cc.enabled = true;
            foreach (var m in modes)
            {
                var a = d[m]; if (a.Count == 0) continue; a.Sort(); float avg = a.Average(), p99 = a[(int)(a.Count * 0.99f)];
                Log($"mode {m} ({(m == 0 ? "cells" : m == 1 ? "old every frame" : m == 2 ? "no cull, game far" : m == 3 ? "no cull, far 130" : "cells, game far")}): frames {a.Count}, avg {avg:0.0} ms ({1000f / avg:0} fps), 1% low {p99:0.0} ms ({1000f / p99:0} fps), median {a[a.Count / 2]:0.0} ms, over 20 ms {a.Count(x => x > 20f)} | cull code {tick[m] * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, cnt[m]):0.000} ms per frame");
            }
            Log($"new cells {RoomCull.NNew}, {RoomCull.TNew * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, RoomCull.NNew):0.00} ms each"); _done = true;
        }
    }
}
