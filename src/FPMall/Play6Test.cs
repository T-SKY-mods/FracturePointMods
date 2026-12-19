using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play6（autotest -Dev -Scenario mallplay6、2026-12-15 の指摘）：ロッカー・コンテナは漁れず中に直に湧く／足場の脚立が無い／彩度が本編のまま。数を数えて、近くから撮る
    public static class Play6Test
    {
        public static void Register() { TestMode.ExternalScenarios["mallplay6"] = Steps; }
        static void Log(string m) => Main.Log("[p6] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static readonly List<(string n, Vector3 eye, Vector3 at)> _shots = new();
        static int _units, _filled, _points, _items, _search, _unreach, _floors, _scaf, _cargo, _cargoBad; static readonly Dictionary<string, (int u, int f)> _by = new();

        static void Count(uint seed)
        {
            _shots.Clear(); if (!Floor.Active) { Log("seed " + seed + " not a mall"); return; } _floors++; var per = new Dictionary<string, int>();
            var items = Core.FindAll<LootableItem>().Where(i => i != null && i.gameObject.activeInHierarchy).Select(i => i.transform.position).ToList();
            foreach (var rm in QualTest.MallRooms())
                foreach (var t in Play2Fix.Units(rm))
                {
                    string bn = Play2Fix.DName(t); if (bn == "Locker") continue; bool scaf = bn.Contains("scaffold"); bool cargo = Play2Fix.IsCargo(bn); if (!scaf && !cargo && !Play2Fix.IsDirect(bn)) continue;
                    var b0 = Play2Fix.RB(t); if (b0 == null) continue; var b = b0.Value; string kind = scaf ? "scaffold" : bn;
                    if (scaf) _scaf++;
                    else if (cargo)
                    {
                        _cargo++; var cx = b; cx.Expand(0.1f);
                        foreach (var l in rm.GetComponentsInChildren<LootSpawnPoint>(false)) if (cx.Contains(l.transform.position)) { _cargoBad++; Log($"cargo loot: {rm.name}/{l.name}"); }
                        foreach (var c in rm.GetComponentsInChildren<LootableChanceItems>(false)) { var cb = c.GetComponent<Collider>(); if (cb != null && cx.Contains(cb.bounds.center)) { _cargoBad++; Log($"cargo search: {rm.name}/{c.name}"); } }
                    }
                    else
                    {
                        _units++; var pts = t.GetComponentsInChildren<LootSpawnPoint>(true).Where(p => p.name.StartsWith("FPMall")).ToList();   /* 抽選で外れた位置は非表示になる（本編と同じ）。位置としては数える */ _points += pts.Count; if (pts.Count > 0) _filled++; else Log($"EMPTY {rm.name}/{t.name} at {rm.InverseTransformPoint(t.position):0.0} yaw {t.localEulerAngles.y:0}: inactive points {t.GetComponentsInChildren<LootSpawnPoint>(true).Length}, children {string.Join(" ", t.GetComponentsInChildren<Transform>(true).Where(q => q.name.StartsWith("FPMall")).Select(q => q.name + (q.gameObject.activeInHierarchy ? "+" : "-")).Take(6))}, direct: {(Play2Fix.DirectNote.TryGetValue(t.GetInstanceID(), out var dn) ? dn : "never seen")}");
                        _by.TryGetValue(bn, out var v); _by[bn] = (v.u + 1, v.f + (pts.Count > 0 ? 1 : 0));
                        foreach (var p in pts) { if (items.Any(q => (q - p.transform.position).sqrMagnitude < 0.12f)) _items++; if (!Play2Fix.Reach(p.transform.position, rm.position.y, rm)) { _unreach++; Log($"not reachable: {rm.name}/{t.name}/{p.name}"); } }
                        var bx = b; bx.Expand(-0.1f);
                        foreach (var c in rm.GetComponentsInChildren<LootableChanceItems>(false)) { var cb = c.GetComponent<Collider>(); if (cb != null && bx.Contains(cb.bounds.center)) { _search++; Log($"still searchable: {rm.name}/{t.name} <- {c.name}"); } }
                    }
                    per.TryGetValue(kind, out int k); if (k >= 2) continue;
                    Vector3 eye, at = b.center; at.y = Mathf.Min(b.center.y, rm.position.y + 1.0f);
                    {
                        Vector3 best = default; float bd = 0f;
                        foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                        { float ext = Mathf.Abs(Vector3.Dot(b.extents, d)); var o = at + d * (ext + 0.05f); float free = Physics.Raycast(o, d, out var h, 3f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 3f; if (free > bd) { bd = free; best = d * (ext + Mathf.Min(free - 0.15f, scaf ? 2.6f : 1.5f)); } }
                        if (bd < 0.6f) continue; eye = at + best; eye.y = rm.position.y + 1.6f;
                    }
                    // 離れたアイテムの表示は本編が切る（EssentialOptimizer）。撮影の間だけ出す
                    if (!scaf && !cargo) foreach (var it in Core.FindAll<LootableItem>().Where(i => i != null && b.Contains(i.transform.position))) { var top = it.transform.parent != null && it.transform.parent.name.EndsWith("(Clone)") && it.transform.parent.GetComponent<LootSpawnPoint>() == null ? it.transform.parent : it.transform; foreach (var o in top.GetComponentsInChildren<MonoBehaviour>(true)) if (o.GetIl2CppType().Name.Contains("Optimizer")) o.enabled = false; foreach (var rr in top.GetComponentsInChildren<Renderer>(true)) rr.enabled = true; }
                    per[kind] = k + 1; _shots.Add(($"s{seed}_{kind.Replace(' ', '_')}_{k}_{rm.name.Replace("(Clone)", "")}", eye, at));
                }
            Log($"seed {seed}: units {_units} filled {_filled} points {_points} items {_items} shots {_shots.Count}");
        }
        static Volume Air() => Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v != null && v.name == "FPMall air");
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(s, 20);
            s.Add(("setup", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } Check("the floor is the mall", Floor.Active); QualTest.MakeCam(); }));
            foreach (uint seed in new uint[] { 1, 11, 222, 3333, 4711, 5150 })
            {
                uint sd = seed;
                if (sd != 1) { s.Add(("rebuild", () => PlayTest.Rebuild(sd))); Wait(s, 6); }
                s.Add(("count", () => { G1Test.PickCard(); try { Count(sd); } catch (Exception e) { Log("count: " + e); Check("count ran", false); } }));
                for (int i = 0; i < 10; i++)
                {
                    int ii = i;
                    s.Add(("aim", () => { if (ii < _shots.Count && QualTest._cam != null) { QualTest._cam.transform.position = _shots[ii].eye; QualTest._cam.transform.rotation = Quaternion.LookRotation(_shots[ii].at - _shots[ii].eye); } }));
                    s.Add(("take", () => { if (ii < _shots.Count) QualTest.Shot("p6_" + _shots[ii].n); }));
                }
                if (sd == 1)
                {
                    s.Add(("colour", () =>
                    {
                        var v = Air(); ColorAdjustments ca = null; if (v?.sharedProfile != null) foreach (var c in v.sharedProfile.components) { var x = c.TryCast<ColorAdjustments>(); if (x != null) ca = x; }
                        float now = VolumeManager.instance.stack.GetComponent<ColorAdjustments>()?.saturation.value ?? -999f; float game = 0f;
                        foreach (var g in Object.FindObjectsOfType<Volume>().Where(x => x != null && x.isGlobal && x.name != "FPMall air").OrderBy(x => x.priority)) if (g.sharedProfile != null) foreach (var c in g.sharedProfile.components) { var x = c.TryCast<ColorAdjustments>(); if (x != null && x.active && x.saturation.overrideState) game = x.saturation.value; }
                        Check($"the mall does not change the game's saturation (now {now:0.0}, game {game:0.0}, mod override {ca?.saturation.overrideState})", ca != null && !ca.saturation.overrideState && Mathf.Abs(now - game) < 0.5f);
                    }));
                    var r0 = new Vector3[2];
                    s.Add(("wide", () => { var rm = QualTest.MallRooms().OrderByDescending(r => Kit.InfoOf(r.name.Replace("(Clone)", "").Trim())?.SX ?? 0f).First(); QualTest._cam.transform.position = rm.position + new Vector3(-3f, 1.7f, -3f); QualTest._cam.transform.rotation = Quaternion.LookRotation(new Vector3(1f, -0.05f, 1f)); }));
                    s.Add(("wide take", () => QualTest.Shot("p6_colour_new")));
                    s.Add(("old colour", () => { var v = Air(); if (v?.sharedProfile != null) foreach (var c in v.sharedProfile.components) { var x = c.TryCast<ColorAdjustments>(); if (x != null) { x.saturation.overrideState = true; x.saturation.value = -30f; } } }));
                    Wait(s, 1); s.Add(("old take", () => QualTest.Shot("p6_colour_old")));
                    s.Add(("restore colour", () => { var v = Air(); if (v?.sharedProfile != null) foreach (var c in v.sharedProfile.components) { var x = c.TryCast<ColorAdjustments>(); if (x != null) x.saturation.overrideState = false; } }));
                }
            }
            s.Add(("result", () =>
            {
                Log("by kind: " + string.Join("; ", _by.Select(k => $"{k.Key} {k.Value.f}/{k.Value.u}")));
                Check($"lockers cannot be searched (still searchable {_search}, floors {_floors}, units {_units})", _units > 0 && _search == 0);
                Check($"lockers hold loot that spawns directly (with spawn points {_filled}/{_units}, points {_points}, items there now {_items})", _units > 0 && _filled >= _units * 0.9f && _items > 0);
                Check($"every such spawn point can be seen and reached (bad {_unreach}/{_points})", _points > 0 && _unreach == 0);
                Check($"containers (blue crates and big cargo) are scenery only: no search, no loot ({_cargo} containers, bad {_cargoBad})", _cargo > 0 && _cargoBad == 0);
                { var js = Lib.ModelWidth("bl2_scaffold"); Check($"the scaffold model has no ladder (width {js:0.00} m, with the ladder 2.67)", js > 1f && js < 2.3f); }
                foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; if (QualTest._cam != null) Object.Destroy(QualTest._cam);
            }));
            Wait(s, 2); return s;
        }
    }
}
