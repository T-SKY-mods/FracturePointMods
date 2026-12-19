using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using FPModOption;
using Il2Cpp;
using UnityEngine;

namespace FPMall
{
    // 試験用（autotest -Dev -Scenario mallkit）：部品作りの時間の内訳（FP_MALL_PROF=1）と、出来た部屋の中身の書き出し（FP_MALL_KITDUMP=ファイル）。
    //   速くした前後で、部屋の中身（物の名前・位置・向き・大きさ・形・材料・明かり・当たり判定）が同じことを比べるため
    public static class KitProf
    {
        public static readonly bool On = Environment.GetEnvironmentVariable("FP_MALL_PROF") == "1";
        public static void Register() { TestMode.ExternalScenarios["mallkit"] = Steps; }
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");

        sealed class Cell { public string Name; public long Self, Incl, N; public int Depth; }
        static readonly Dictionary<MethodBase, Cell> _c = new(); static readonly Stack<(Cell c, long t0, long[] kids)> _st = new(); static int _thread;
        public static void Pre(MethodBase __originalMethod)
        {
            if (Environment.CurrentManagedThreadId != _thread) return; if (!_c.TryGetValue(__originalMethod, out var c)) _c[__originalMethod] = c = new Cell { Name = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name };
            c.N++; c.Depth++; _st.Push((c, Stopwatch.GetTimestamp(), new long[1]));
        }
        public static void Fin()
        {
            if (Environment.CurrentManagedThreadId != _thread || _st.Count == 0) return; var (c, t0, kids) = _st.Pop(); long d = Stopwatch.GetTimestamp() - t0; c.Self += d - kids[0]; if (--c.Depth == 0) c.Incl += d; if (_st.Count > 0) _st.Peek().kids[0] += d;
        }
        public static void Hook()
        {
            _thread = Environment.CurrentManagedThreadId; var h = new HarmonyLib.Harmony("fpmall.test.prof"); int n = 0, bad = 0;
            foreach (var t in typeof(Kit).Assembly.GetTypes().Where(t => t.Namespace == "FPMall" && !t.Name.Contains("Test") && !t.Name.Contains("Probe") && !t.Name.StartsWith("<") && t != typeof(KitProf) && t != typeof(Main) && t != typeof(Keycard) && t != typeof(Floor)))
                foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.IsGenericMethod || m.GetMethodBody() == null || m.Name.StartsWith("get_") || m.Name.StartsWith("set_") || m.GetMethodBody().GetILAsByteArray().Length < 40) continue;
                    try { h.Patch(m, new HarmonyLib.HarmonyMethod(typeof(KitProf), nameof(Pre)), null, null, new HarmonyLib.HarmonyMethod(typeof(KitProf), nameof(Fin)), null); n++; } catch { bad++; }
                }
            Main.Log($"[prof] {n} methods timed, {bad} not");
        }
        static void Report()
        {
            double f = 1000.0 / Stopwatch.Frequency; Main.Log("[prof] by own time: ms own / ms with callees / calls");
            foreach (var c in _c.Values.OrderByDescending(c => c.Self).Take(70)) Main.Log($"[prof] {c.Self * f,8:0} {c.Incl * f,8:0} {c.N,8} {c.Name}");
        }
        static string V(Vector3 v) => FormattableString.Invariant($"{Z(v.x):0.000},{Z(v.y):0.000},{Z(v.z):0.000}"); static float Z(float x) => Mathf.Abs(x) < 0.0005f ? 0f : x;
        public static void Dump(string file)
        {
            var sb = new StringBuilder(); int objs = 0;
            foreach (var kv in Kit.ByCategory) foreach (var g in kv.Value)
            {
                sb.Append("ROOM ").Append(kv.Key).Append(' ').Append(g.name).Append('\n');
                void Walk(Transform t, int d)
                {
                    objs++; sb.Append(d).Append(' ').Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)").Append(" L").Append(t.gameObject.layer).Append(" p ").Append(V(t.localPosition)).Append(" f ").Append(V(t.localRotation * Vector3.forward)).Append(" u ").Append(V(t.localRotation * Vector3.up)).Append(" s ").Append(V(t.localScale));
                    var mf = t.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) { var m = mf.sharedMesh; sb.Append(" mesh ").Append(m.name).Append('/').Append(m.vertexCount).Append(' ').Append(V(m.bounds.center)).Append(' ').Append(V(m.bounds.size)); }
                    var r = t.GetComponent<Renderer>(); if (r != null) { sb.Append(r.enabled ? " mats" : " mats(off)"); foreach (var m in r.sharedMaterials) sb.Append(' ').Append(m == null ? "-" : m.name); sb.Append(" sh ").Append((int)r.shadowCastingMode); }
                    foreach (var c in t.GetComponents<Collider>()) sb.Append(" col ").Append(c.GetIl2CppType().Name).Append(c.enabled ? "" : "(off)").Append(c.isTrigger ? "(t)" : "");
                    var l = t.GetComponent<Light>(); if (l != null) sb.Append(FormattableString.Invariant($" light {l.type} {l.intensity:0.00} {l.range:0.00} {l.color.r:0.00},{l.color.g:0.00},{l.color.b:0.00}"));
                    sb.Append('\n'); for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), d + 1);
                }
                Walk(g.transform, 0);
            }
            File.WriteAllText(file, sb.ToString()); Main.Log($"[kitdump] {objs} objects -> {Path.GetFileName(file)}");
        }
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
            s.Add(("prof", () => { if (On) Hook(); }));
            s.Add(("loading ui", () => { try { foreach (var m in Core.FindAll<SceneLoadingManager>()) {
                Transform top = m.LoadingCanvas.transform; while (top.parent != null) top = top.parent; Main.Log($"[ui] manager '{m.name}' canvas '{m.LoadingCanvas.name}' root '{top.name}' scene {m.gameObject.scene.name}, items '{m.ItemsCanvas?.name}', slider '{m.progress?.name}' {m.progress?.minValue}-{m.progress?.maxValue}, music {m.LoadingMusicSource?.clip?.name} loop {m.LoadingMusicSource?.loop} vol {m.LoadingMusicSource?.volume}");
                void W(Transform x, int d) { var cs = new List<string>(); foreach (var c in x.GetComponents<Component>()) if (c != null) cs.Add(c.GetIl2CppType().Name); Main.Log($"[ui] {new string('.', d)}{x.name} act {x.gameObject.activeSelf}: {string.Join(",", cs)}"); if (d < 7) for (int i = 0; i < x.childCount; i++) W(x.GetChild(i), d + 1); }
                var cv = m.LoadingCanvas.GetComponentInParent<Canvas>(true); W(cv != null ? cv.rootCanvas.transform : m.LoadingCanvas.transform, 0); } } catch (Exception e) { Main.Log("[ui] " + e); } }));
            s.Add(("start", () => { try { Link.SetSurvivalTabletPage?.Invoke(0); if (Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().First().StartEndlessRun(); } catch (Exception e) { Main.Log("[prof] start: " + e); } }));
            for (int i = 0; i < 24; i++) { int ii = i; s.Add(("shot", () => { if (LoadScreen.Covering && ii % 2 == 0) QualTest.Shot("load_" + ii.ToString("00")); })); }
            s.Add(("done", () =>
            {
                Check($"the parts of the map were built (ready {Kit.Ready}, rooms {Kit.ByCategory.Sum(k => k.Value.Count)})", Kit.Ready && Kit.ByCategory.Sum(k => k.Value.Count) == 25); if (On) Report();
                Main.Log($"[load] held {LoadScreen.Holds}, total {LoadScreen.LastSeconds:0.0} s, longest frame {LoadScreen.LongestFrameMs:0} ms, scene {Main.CurrentScene}, time scale {Time.timeScale}, sound paused {AudioListener.pause}");
                { var g = LoadScreen.Trace; bool up = true; for (int i = 1; i < g.Count; i++) if (g[i].v < g[i - 1].v - 1e-4f) up = false; string at = ""; if (g.Count > 1) for (int q = 0; q <= 10; q++) { float x = g[0].t + (g[^1].t - g[0].t) * q / 10f; at += $" {g.Where(y => y.t <= x + 0.001f).Last().v:0.00}"; } Main.Log($"[load] gauge at each tenth of the wait:{at}");
                  Check($"the loading screen waited for the parts, its gauge only went up and ended full ({g.Count} steps)", LoadScreen.Holds == 1 && g.Count > 40 && up && g[^1].v > 0.99f); Check("time and sound run again after the wait, the cover is gone", Time.timeScale == 1f && !AudioListener.pause && !LoadScreen.Covering && GameObject.Find("FPMall loading") == null); }
                foreach (var q in Kit.Pieces) Main.Log($"[piece] {q.k}|{q.ms}");
                var f = Environment.GetEnvironmentVariable("FP_MALL_KITDUMP"); if (!string.IsNullOrEmpty(f)) Dump(f);
            }));
            s.Add(("wait", () => { })); return s;
        }
    }
}
