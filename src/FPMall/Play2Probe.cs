using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using UnityEngine;

namespace FPMall
{
    // play2 の調べ（FP_MALL_PLAY2PROBE=1 のときだけ。ログだけ）：自販機・ATM の本編の仕組み、敵の種類、本編の部屋の戦利品の表の内訳
    public static class Play2Probe
    {
        public static bool On => Environment.GetEnvironmentVariable("FP_MALL_PLAY2PROBE") == "1";
        static string Types(Transform t) => string.Join(",", t.GetComponentsInChildren<MonoBehaviour>(true).Select(m => { try { return m.GetIl2CppType().Name; } catch { return "?"; } }).GroupBy(x => x).Select(g => g.Key + (g.Count() > 1 ? "x" + g.Count() : "")));
        public static void Run(IEnumerable<GameObject> mods)
        {
            Fronts(mods);
            foreach (var n in new[] { "VendingMachine1", "VendingMachine2", "ATM", "DrinksMachine" })
            {
                var t = Lib.PropSource(n); Main.Log($"[p2probe] prop {n}: {(t == null ? "missing" : "path " + t.parent?.name + "/" + t.name + " types " + Types(t))}");
            }
            foreach (var v in Resources.FindObjectsOfTypeAll<VendingMachine>()) Main.Log($"[p2probe] VendingMachine '{v.name}' scene '{v.gameObject.scene.name}' parent '{v.transform.parent?.name}' soda {(v.sodaPrefab != null ? v.sodaPrefab.name : "null")} types {Types(v.transform)}");
            foreach (var a in Resources.FindObjectsOfTypeAll<ATM>()) Main.Log($"[p2probe] ATM '{a.name}' scene '{a.gameObject.scene.name}' parent '{a.transform.parent?.name}' main {(a.MainPage != null)} look {(a.lookPos != null)}");
            foreach (var d in Resources.FindObjectsOfTypeAll<EnemyData>())
                Main.Log($"[p2probe] EnemyData '{d.name}': {string.Join("; ", (d.enemies?.ToArray() ?? new Enemy[0]).Select(e => e.type + " " + (e.prefabs?.Count ?? -1) + " [" + string.Join(",", (e.prefabs?.ToArray() ?? new GameObject[0]).Select(p => p == null ? "null" : p.name)) + "]"))}");
            var sp = new Dictionary<string, int>(); foreach (var s in Resources.FindObjectsOfTypeAll<EnemySpawner>()) { var k = s.Type + " data " + (s.EnemyData != null ? s.EnemyData.name : "null"); sp[k] = sp.TryGetValue(k, out var c) ? c + 1 : 1; }
            Main.Log($"[p2probe] spawners: {string.Join("; ", sp.Select(kv => kv.Key + " x" + kv.Value))}");
            var lp = new Dictionary<string, int>(); var lc = new Dictionary<string, int>(); int mn = 0;
            foreach (var m in mods)
            {
                if (m == null) continue; mn++;
                foreach (var x in m.GetComponentsInChildren<LootSpawnPoint>(true)) { var k = x.loot != null ? x.loot.name : "null"; lp[k] = lp.TryGetValue(k, out var c) ? c + 1 : 1; }
                foreach (var x in m.GetComponentsInChildren<LootableChanceItems>(true)) { var k = x.loot != null ? x.loot.name : "null"; lc[k] = lc.TryGetValue(k, out var c) ? c + 1 : 1; }
            }
            Main.Log($"[p2probe] vanilla modules {mn}: loot points {string.Join("; ", lp.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " x" + kv.Value))}");
            {   // play3：本編で漁れる物・直に湧く場所の物の名前（何を漁れる物にし、何を直に置く物にしているか）
                var sn = new Dictionary<string, int>(); var pn = new Dictionary<string, int>();
                static string Nm(Transform t) { var n = t.name; int k = n.IndexOfAny(new[] { ' ', '(', '_' }, 3); return n.Length > 22 ? n.Substring(0, 22) : n; }
                foreach (var m in mods) { if (m == null) continue;
                    foreach (var x in m.GetComponentsInChildren<LootableChanceItems>(true)) { var k = Nm(x.transform); sn[k] = sn.TryGetValue(k, out var c) ? c + 1 : 1; }
                    foreach (var x in m.GetComponentsInChildren<LootSpawnPoint>(true)) { var par = x.transform.parent; var k = par != null ? Nm(par) + (x.loot != null ? "/" + x.loot.name : "") : "-"; pn[k] = pn.TryGetValue(k, out var c) ? c + 1 : 1; } }
                Main.Log($"[p2probe] vanilla searchable objects: {string.Join("; ", sn.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " x" + kv.Value))}");
                Main.Log($"[p2probe] vanilla loot point parents: {string.Join("; ", pn.OrderByDescending(kv => kv.Value).Take(60).Select(kv => kv.Key + " x" + kv.Value))}");
            }
            Main.Log($"[p2probe] vanilla modules {mn}: search {string.Join("; ", lc.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " x" + kv.Value))}");
            try { Main.Log("[p2probe] loot mix vanilla modules: " + Play2Fix.Mix(mods.Where(m => m != null).Select(m => m.transform), true)); } catch (Exception e) { Main.Log("[p2probe] mix: " + e.Message); }
            foreach (var t in Resources.FindObjectsOfTypeAll<SpawnableLoot>())
            {
                if (t == null || t.lootDrop == null) continue;
                var by = t.lootDrop.ToArray().GroupBy(d => d.dropType.ToString()).Select(g => g.Key + " " + g.Count());
                Main.Log($"[p2probe] table '{t.name}' nothing {t.chanceOfNothing:0.#} drops {t.lootDrop.Count}: {string.Join(", ", by)}");
            }
        }
        // 本編の部屋で、物のどの面が壁に付いているか（＝正面はその反対）を数える。置いた物の座標の ±x・±z で
        static Bounds WB(Transform t)
        {
            Bounds? b = null;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue; var mb = mf.sharedMesh.bounds; var m = mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++) { var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)); var w = m.MultiplyPoint3x4(c); if (b == null) b = new Bounds(w, Vector3.zero); else { var x = b.Value; x.Encapsulate(w); b = x; } }
            }
            return b ?? new Bounds(t.position, Vector3.zero);
        }
        static void Fronts(IEnumerable<GameObject> mods)
        {
            var names = new[] { "FileCabinetC", "Cupboard", "FileCabinet_01", "SM_Office_Drawer01", "SM_Office_Drawer06", "LockerRooms", "Locker_02_B", "Shelf_09_Full", "Shelf_09", "Metal_Shelf", "Metal_Shelf_Tarped", "Rack", "Rack_A", "Displayfridge", "SM_Open_Cupboard_NN5", "VendingMachine1", "VendingMachine2", "ATM", "SM_Server_Case_001", "PrinterPro", "UtilitiesBox", "ElectricBox", "Relaybox_openable", "SM_Refrigerator_NN", "SM_Water_cooler_NN", "cupboard1", "Generator", "Table_CCTV", "CounterFridge_01", "Exchanger" };
            var votes = new Dictionary<string, Dictionary<string, int>>();
            foreach (var m in mods)
            {
                if (m == null) continue;
                var all = m.GetComponentsInChildren<Transform>(true);
                var walls = new List<(Transform t, Bounds b)>();
                foreach (var r in m.GetComponentsInChildren<MeshRenderer>(true)) { var b = WB(r.transform); if (b.size.y >= 1.8f && Mathf.Min(b.size.x, b.size.z) < 0.5f && Mathf.Max(b.size.x, b.size.z) > 1.0f) walls.Add((r.transform, b)); }
                foreach (var t in all)
                {
                    var k = t.name; int q = k.IndexOf(" ("); if (q > 0) k = k.Substring(0, q); k = k.Trim(); if (!names.Contains(k)) continue;
                    var B = WB(t); if (B.size.y < 0.3f) continue;
                    foreach (var (ax, d) in new[] { ("+x", t.right), ("-x", -t.right), ("+z", t.forward), ("-z", -t.forward) })
                    {
                        var dd = new Vector3(d.x, 0f, d.z); if (dd.sqrMagnitude < 0.5f) continue; dd.Normalize(); bool alongX = Mathf.Abs(dd.x) > 0.7f; if (!alongX && Mathf.Abs(dd.z) < 0.7f) continue;
                        float face = alongX ? (dd.x > 0 ? B.max.x : B.min.x) : (dd.z > 0 ? B.max.z : B.min.z);
                        foreach (var (wt, wb) in walls)
                        {
                            if (wt.IsChildOf(t)) continue;
                            float wf = alongX ? (dd.x > 0 ? wb.min.x : wb.max.x) : (dd.z > 0 ? wb.min.z : wb.max.z);
                            float gap = (wf - face) * (alongX ? Mathf.Sign(dd.x) : Mathf.Sign(dd.z)); if (gap < -0.05f || gap > 0.3f) continue;
                            float lo = alongX ? Mathf.Max(B.min.z, wb.min.z) : Mathf.Max(B.min.x, wb.min.x), hi = alongX ? Mathf.Min(B.max.z, wb.max.z) : Mathf.Min(B.max.x, wb.max.x);
                            if (hi - lo < 0.5f * (alongX ? B.size.z : B.size.x)) continue;
                            if (!votes.TryGetValue(k, out var v)) votes[k] = v = new Dictionary<string, int>(); v[ax] = v.TryGetValue(ax, out var c) ? c + 1 : 1; break;
                        }
                    }
                }
            }
            foreach (var kv in votes) Main.Log($"[p2probe] back to wall {kv.Key}: {string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Select(x => x.Key + " " + x.Value))}");
        }
    }
}
