using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 重さの比べ（autotest -Dev -Scenario mallperf）：FP_MALL_CHANCE=1（モール）と 0（本編の階）で同じ測り方をする。
    //   最初の階で、部屋ごとに真ん中へ立ち、4 方向を向いて 60 フレームずつ測る（敵は動いたまま、プレイヤーは無敵）。
    //   描画している物・明かり・影を落とす明かり・物理の物・当たり判定の数も出す。階を作る時間は compose のログ（モールのみ）
    public static class PerfTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallperf"] = Steps; }
        static void Log(string m) => Main.Log("[perf] " + m);
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static readonly List<float> _all = new(); static readonly List<(string room, float avg, float low)> _rooms = new();
        static List<Transform> _list = new();

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            if (uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs)) Floor.SeedForTest(fs);
            Wait(s, 4);
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18);
            s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start)));
            Wait(s, 20);
            s.Add(("invincible", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            Wait(s, 3);
            s.Add(("rooms", () =>
            {
                G1Test.PickCard(); var lp = PlayTest.Start?.levelParent; _list = new List<Transform>();
                for (int i = 0; lp != null && i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy && !c.name.Contains("Elevator")) _list.Add(c); }
                Log($"floor mall {Floor.Active}, rooms {_list.Count}");
                Counts("floor");
            }));
            s.Add(("idle", () => MelonLoader.MelonCoroutines.Start(Measure("start", 120))));
            Wait(s, 4);
            for (int k = 0; k < 16; k++)
            {
                int i = k;
                s.Add(("go " + i, () => Go(i)));
                Wait(s, 2);
                s.Add(("measure " + i, () => { if (i < _list.Count) MelonLoader.MelonCoroutines.Start(Turn(_list[i].name)); }));
                Wait(s, 5);
            }
            s.Add(("report", () =>
            {
                if (_all.Count == 0) { Log("no frames"); return; }
                var a = _all.OrderBy(x => x).ToList(); float avg = a.Average(), p99 = a[(int)(a.Count * 0.99f)], p95 = a[(int)(a.Count * 0.95f)];
                Log($"TOTAL mall {Floor.Active}: frames {a.Count}, avg {avg:0.0} ms ({1000f / avg:0} fps), 5% low {p95:0.0} ms, 1% low {p99:0.0} ms ({1000f / p99:0} fps), max {a.Last():0.0} ms");
                foreach (var r in _rooms.OrderByDescending(r => r.avg).Take(6)) Log($"slowest room {r.room}: avg {r.avg:0.0} ms, 1% low {r.low:0.0} ms");
            }));
            Wait(s, 2);
            return s;
        }

        static void Go(int i)
        {
            G1Test.PickCard();
            if (i >= _list.Count) return; var room = _list[i]; var fps = Refs.Fps; if (fps == null || room == null) return;
            // 部屋の真ん中に近い、ナビメッシュの上
            var p = room.position; if (UnityEngine.AI.NavMesh.SamplePosition(p + Vector3.up, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas)) p = hit.position;
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            fps.transform.position = p + Vector3.up * 0.1f; if (cc != null) cc.enabled = true;
        }

        static System.Collections.IEnumerator Turn(string room)
        {
            var d = new List<float>(); var fps = Refs.Fps;
            for (int q = 0; q < 4; q++)
            {
                if (fps != null) fps.transform.rotation = Quaternion.Euler(0f, q * 90f, 0f);
                for (int i = 0; i < 60; i++) { yield return null; if (i >= 5) d.Add(Time.unscaledDeltaTime * 1000f); }
            }
            if (d.Count == 0) yield break;
            _all.AddRange(d); d.Sort(); float avg = d.Average(), low = d[(int)(d.Count * 0.99f)];
            _rooms.Add((room, avg, low)); Log($"room {room}: avg {avg:0.0} ms, 1% low {low:0.0} ms");
        }

        internal static System.Collections.IEnumerator Measure(string what, int n)
        {
            var d = new List<float>(); for (int i = 0; i < n; i++) { yield return null; d.Add(Time.unscaledDeltaTime * 1000f); }
            d.Sort(); Log($"{what}: avg {d.Average():0.0} ms, 1% low {d[(int)(d.Count * 0.99f)]:0.0} ms");
        }

        static int Mats(List<Renderer> rs) { var h = new HashSet<IntPtr>(); foreach (var r in rs) foreach (var m in r.sharedMaterials) if (m != null) h.Add(m.Pointer); return h.Count; }
        static void Counts(string what)
        {
            var rs = Core.FindAll<Renderer>().Where(r => r != null && r.enabled && r.gameObject.activeInHierarchy).ToList();
            var ls = Core.FindAll<Light>().Where(l => l != null && l.enabled && l.gameObject.activeInHierarchy).ToList();
            int tris = 0; foreach (var r in rs.OfType<MeshRenderer>()) { var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) try { tris += mf.sharedMesh.triangles.Length / 3; } catch { } }
            Log($"{what}: renderers {rs.Count}, materials {Mats(rs)}, tris {tris}, lights {ls.Count} (shadows {ls.Count(l => l.shadows != LightShadows.None)}), rigidbodies {Core.FindAll<Rigidbody>().Count(r => r != null && !r.isKinematic)}, colliders {Core.FindAll<Collider>().Count(c => c != null && c.enabled)}");
        }
    }
}
