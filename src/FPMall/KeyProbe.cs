using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 調査（autotest -Dev -Scenario keyprobe、2026-12-15 カードキーの依頼）：警備隊長のボス部屋の手前のボタンとシャッター、アイテムの定義、死体の戦利品、武器のレアリティを書き出す。遊びには関わらない
    public static class KeyProbe
    {
        public static void Register() { TestMode.ExternalScenarios["keyprobe"] = Steps; }
        static void Log(string m) => Main.Log("[kp] " + m);
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static string Path(Transform t) { var l = new List<string>(); for (; t != null; t = t.parent) l.Insert(0, t.name); return string.Join("/", l); }
        static string Comps(GameObject g) => string.Join(",", g.GetComponents<Component>().Where(c => c != null).Select(c => c.GetIl2CppType().Name).Where(n => n != "Transform"));
        static void Try(string what, Action a) { try { a(); } catch (Exception e) { Log(what + " failed: " + e.Message.Split('\n')[0]); } }

        static void Tree(Transform t, int depth, int max, ref int left)
        {
            if (left-- <= 0) return;
            Log($"    {new string(' ', depth * 2)}{t.name} [{Comps(t.gameObject)}] pos {t.localPosition:0.00} rot {t.localEulerAngles:0} scale {t.localScale:0.00} layer {t.gameObject.layer} {(t.gameObject.activeSelf ? "" : "OFF")}");
            if (depth < max) for (int i = 0; i < t.childCount; i++) Tree(t.GetChild(i), depth + 1, max, ref left);
        }

        static void Data()
        {
            var inv = Refs.Inv; if (inv == null) { Log("no inventory"); return; }
            Try("loot", () => { foreach (var l in inv.LootData.Loot) Log($"LOOT id {l.Id} '{l.GetName()}' raw '{l.Name}' w {l.Weight} price {l.price} rarity {l.Rarity} prefab {(l.Prefab != null ? l.Prefab.name + " [" + Comps(l.Prefab) + "] layer " + l.Prefab.layer : "-")} sprite {(l.Image != null ? l.Image.name + " " + l.Image.rect.width + "x" + l.Image.rect.height : "-")}"); });
            Try("weapons", () => { foreach (var w in inv.WeaponData.Weapons) Log($"WEAPON id {w.Id} '{w.GetName()}' slot {w.Type} rarity {w.Rarity} raw {w.GetRarity()} price {w.price} prefab {(w.Prefab != null ? w.Prefab.name : "-")}"); });
            Try("limits", () => Log($"inventory max weight {inv.MaxWeight} big {inv.MaxBigWeapons} small {inv.MaxSmallWeapons}; loot kinds carried {inv.LootItems.Count}"));
        }

        static readonly List<(string n, Vector3 eye, Vector3 at)> _shots = new(); static readonly Dictionary<string, Vector3> _before = new(); static EventOnInteraction _btn;
        static void Room()
        {
            foreach (var e in Object.FindObjectsOfType<EventOnInteraction>(true)) Try("button", () =>
            {
                Log($"BUTTON {Path(e.transform)} active {e.gameObject.activeInHierarchy} at {e.transform.position:0.0} desc '{e.Description}' hold {e.Hold} [{Comps(e.gameObject)}]");
                for (int i = 0; e.Event != null && i < e.Event.GetPersistentEventCount(); i++)
                {
                    var tg = e.Event.GetPersistentTarget(i); var go = tg?.TryCast<GameObject>() ?? tg?.TryCast<Component>()?.gameObject;
                    Log($"    event {i}: {(tg != null ? tg.GetIl2CppType().Name : "null")} . {e.Event.GetPersistentMethodName(i)} on {(go != null ? Path(go.transform) : "-")}");
                    if (go != null) { int left = 60; Tree(go.transform, 0, 4, ref left); }
                }
                int l2 = 80; if (e.transform.parent != null) { Log("    around the button:"); Tree(e.transform.parent, 0, 3, ref l2); }
                if (_btn == null && e.gameObject.activeInHierarchy) _btn = e;
                var p = e.transform.position;
                foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                { if (_shots.Count >= 16) break; float free = Physics.Raycast(p + d * 0.15f, d, out var h, 4f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 4f; if (free > 1.2f) { _shots.Add(("near" + _shots.Count, p + d * 0.9f + Vector3.up * 0.1f, p)); _shots.Add(("far" + _shots.Count, p + d * Mathf.Min(free - 0.2f, 3.8f) + Vector3.up * 0.4f, p)); } }
            });
            foreach (var a in Object.FindObjectsOfType<Animation>(true)) Try("anim", () =>
            {
                var cl = new List<string>(); foreach (var o in a) { var st = o.TryCast<AnimationState>(); if (st != null) cl.Add($"{st.name} {st.length:0.0}s"); }
                Log($"ANIMATION {Path(a.transform)} auto {a.playAutomatically} clips {string.Join("; ", cl)}");
            });
            foreach (var d in Object.FindObjectsOfType<BossfightDoorsChecker>(true)) Try("doors", () => Log($"BOSSDOORS {Path(d.transform)} anim {(d.DoorsAnimation != null ? Path(d.DoorsAnimation.transform) : "-")} sound {d.OpenSource?.clip?.name}"));
            foreach (var h in Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>(true).Take(6)) Try("enemy", () =>
            {
                var root = h.transform.parent != null ? h.transform.parent : h.transform;
                Log($"ENEMY {Path(h.transform)} type {h.enemyType} [{Comps(h.gameObject)}]");
                foreach (var c in root.GetComponentsInChildren<LootableChanceItems>(true)) Log($"    search '{c.Name}' on {Path(c.transform)} active {c.gameObject.activeInHierarchy} enabled {c.enabled} table {c.loot?.name} nothing {c.loot?.chanceOfNothing} layer {c.gameObject.layer}");
            });
        }
        static void Snapshot(string when)
        {
            foreach (var t in Object.FindObjectsOfType<Transform>(true))
            {
                if (_btn == null || t == null || (t.position - _btn.transform.position).sqrMagnitude > 400f) continue;
                string k = t.GetInstanceID().ToString(); if (when == "before") { _before[k] = t.position; continue; }
                if (_before.TryGetValue(k, out var p) && (p - t.position).sqrMagnitude > 0.01f && t.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() == null) Log($"MOVED {Path(t)} by {t.position - p:0.00}");
            }
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            s.Add(("data", Data));
            s.Add(("start run", () =>
            {
                var f = Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalSetupForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                Log("boss floor hook found " + (f != null)); f?.SetValue(null, 2);
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(s, 24);
            s.Add(("setup", () => { G1Test.PickCard(); Try("invincible", () => { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; }); QualTest.MakeCam(); }));
            s.Add(("room", () => { Room(); Snapshot("before"); }));
            for (int i = 0; i < 16; i++)
            {
                int ii = i;
                s.Add(("aim", () => { if (ii < _shots.Count && QualTest._cam != null) { QualTest._cam.transform.position = _shots[ii].eye; QualTest._cam.transform.rotation = Quaternion.LookRotation(_shots[ii].at - _shots[ii].eye); } }));
                s.Add(("take", () => { if (ii < _shots.Count) QualTest.Shot("kp_" + _shots[ii].n); }));
            }
            s.Add(("press", () => Try("press", () => { Log("press " + (_btn != null ? Path(_btn.transform) : "none")); _btn?.Interact(); }))); Wait(s, 4);
            s.Add(("after", () => Snapshot("after")));
            for (int i = 0; i < 4; i++)
            {
                int ii = i;
                s.Add(("aim", () => { if (ii < _shots.Count && QualTest._cam != null) { QualTest._cam.transform.position = _shots[ii].eye; QualTest._cam.transform.rotation = Quaternion.LookRotation(_shots[ii].at - _shots[ii].eye); } }));
                s.Add(("take", () => { if (ii < _shots.Count) QualTest.Shot("kp_open_" + _shots[ii].n); }));
            }
            s.Add(("end", () => { foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; if (QualTest._cam != null) Object.Destroy(QualTest._cam); }));
            Wait(s, 2); return s;
        }
    }
}
