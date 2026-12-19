using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FPModOption;
using Il2Cpp;
using Il2CppFIMSpace.FOptimizing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play7（2026-12-17 の依頼）：アイテムの番号とレアリティの一覧・調節の運の割合、カードを保管庫に入れて戻してからラン、出口の部屋の明かり（本編の階とモールの比べ）、武器部屋の並びと光の写真
    public static class Play7Test
    {
        // 写真に敵と自分の体が写り込まないように、描くのだけ止める
        static void HideBodies()
        {
            try { foreach (var e in Core.FindAll<Il2CppEnemyAI.EnemyHealth>()) foreach (var r in e.GetComponentsInChildren<Renderer>(false)) r.enabled = false; } catch { }
            try { foreach (var r in Refs.Fps.transform.root.GetComponentsInChildren<Renderer>(false)) r.enabled = false; } catch { }
        }
        public static void Register() { TestMode.ExternalScenarios["mallplay7"] = Steps; }
        static void Log(string m) => Main.Log("[p7] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static void Try(string w, Action a) { try { a(); } catch (Exception e) { Log(w + " failed: " + e); Check(w + " ran without an error", false); } }
        static readonly string[] R = { "Common", "Uncommon", "Rare", "Elite", "Legendary" };
        static Type Tuning => Type.GetType("FPEndless.Tuning, FPEndless");

        static void Items()
        {
            var data = Refs.Inv.LootData; int shifted = 0, n = 0;
            for (int i = 0; i < data.Loot.Count; i++)
            {
                var l = data.Loot[i]; if (l == null) continue; n++; if (l.Id != i) shifted++;
                Log($"ITEM|{i}|{l.Id}|{l.Name}|{l.GetName()}|{l.price}|{R[Math.Clamp((int)l.GetRarity(), 0, 4)]}");
            }
            Log($"items {n}, number differs from the list position for {shifted}");
            foreach (var t in Resources.FindObjectsOfTypeAll<SpawnableLoot>()) if (t != null && t.lootDrop != null && !t.name.StartsWith("FPMall"))
            {
                var c = new int[5]; var game = new int[5]; int bad = 0, items = 0; var seen = new HashSet<int>();
                for (int i = 0; i < t.lootDrop.Count; i++) { var d = t.lootDrop[i]; if (d == null || d.dropType != LootDrop.DropType.Item || !seen.Add(d.ItemIndex)) continue; items++; var it = LootIds.Item(t.LootData, d.ItemIndex); if (it == null) { bad++; continue; } c[LootIds.Rarity(t, d)]++; }
                if (items > 0) Log($"TABLE|{t.name}|rows {t.lootDrop.Count}|kinds C/U/R/E/L {string.Join("/", c)}|unknown ids {bad}");
            }
        }
        // 実際に引く（本編の GetLoot ＋ 調節の運）。数える物のレアリティは名前から（番号で引いた本編のアイテム）
        static void Luck()
        {
            int keep = PlayerPrefs.GetInt("currentFloor", 1); float was = (float)Tuning.GetProperty("Luck").GetValue(null); var set = Tuning.GetMethod("SetLuckForTest", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); var got = new Dictionary<string, int>(); double at1 = 0, at4 = 0;
            try
            {
                foreach (var tn in new[] { "DefaultLootList", "PC", "Health" })
                {
                    var t = LootBoost.Vanilla(tn); if (t == null) continue;
                    foreach (int f in new[] { 1, 5, 10 }) foreach (float k in new[] { 1f, 2f, 3f, 4f, 7.5f })
                    {
                        PlayerPrefs.SetInt("currentFloor", f); set.Invoke(null, new object[] { k }); var c = new int[5]; int n = 0;
                        for (int i = 0; i < 3000; i++) { var l = t.GetLoot(1); if (l == null) continue; for (int j = 0; j < l.Count; j++) { var d = l[j]; if (d == null || d.dropType != LootDrop.DropType.Item) continue; var it = LootIds.Item(t.LootData, d.ItemIndex); if (it == null) continue; c[(int)it.GetRarity()]++; n++; if (tn == "DefaultLootList" && f == 1 && k == 4f) got[it.GetName()] = got.TryGetValue(it.GetName(), out var x) ? x + 1 : 1; } }
                        if (n == 0) continue; Log($"LUCK|{tn}|floor {f}|luck {k}|C/U/R/E/L % {string.Join("/", c.Select(x => (100.0 * x / n).ToString("0")))}|n {n}");
                        if (tn == "DefaultLootList" && f == 1) { double hi = 100.0 * (c[3] + c[4]) / n; if (k == 1f) at1 = hi; if (k == 4f) at4 = hi; }
                    }
                }
                Log("luck 4, floor 1, most drawn: " + string.Join(", ", got.OrderByDescending(x => x.Value).Take(14).Select(x => $"{x.Key} {x.Value}")));
                Check($"at luck 4 on floor 1 most items are Elite or Legendary (luck 1: {at1:0}%, luck 4: {at4:0}%)", at4 > 85 && at1 < 60);
            }
            finally { PlayerPrefs.SetInt("currentFloor", keep); set.Invoke(null, new object[] { was }); }
        }

        // ---------- カード：保管庫に入れて、戻して、ラン ----------
        static string Cards()
        {
            var inv = Refs.Inv; string keys = ""; if (inv?.LootItems != null) foreach (var kv in inv.LootItems) if (kv.Key != null && (kv.Key.Id == Keycard.Id || kv.Key.GetName() == Keycard.Name)) keys += $" [{kv.Key.Pointer:x} id {kv.Key.Id} x{kv.Value}]";
            int st = 0; var b = Refs.Bag; if (b?.saveData?.LootItems != null) foreach (var e in b.saveData.LootItems) if (e != null && e.itemId == Keycard.Id) st += e.count;
            return $"held {Keycard.Held()} keys{keys}, item {Keycard.Item?.Pointer:x}, stash list {(b == null ? "-" : st.ToString())}, stored {Keycard.Stored()}";
        }
        static LootItem CardIn(LootData d) { foreach (var l in d.Loot) if (l != null && l.Id == Keycard.Id) return l; return null; }

        // ---------- 出口の部屋の明かり ----------
        static string Lights(string tag)
        {
            var ex = PlayTest.Exit(); if (ex == null) return "no exit"; var room = ex.transform.parent; var cam = Camera.main; int on = 0, all = 0; var rows = new List<string>();
            foreach (var l in room.GetComponentsInChildren<Light>(true))
            {
                all++; bool lit = l.enabled && l.gameObject.activeInHierarchy && l.intensity > 0.01f; if (lit) on++; var o = l.GetComponentInParent<Optimizer_Base>(true);
                rows.Add($"{l.name} {(lit ? "ON" : "off")} en {l.enabled} act {l.gameObject.activeInHierarchy} int {l.intensity:0.0} range {l.range:0.0} col {l.color:0.00} at {room.InverseTransformPoint(l.transform.position):0.0}" + (o == null ? " no optimizer" : $" opt {o.OptimizingMethod} en {o.enabled} max {o.MaxDistance:0} lod {o.CurrentLODLevel} culled {o.IsCulled} hidden {o.IsHidden} far {o.OutOfDistance} noview {o.OutOfCameraView} cam {(o.TargetCamera != null ? o.TargetCamera.name : "null")} prev {(o.PreviousPosition - o.transform.position).magnitude:0.0}"));
            }
            Log($"LIGHT|{tag}|mall {Floor.Active}|lit {on}/{all}|camera {(cam != null ? Vector3.Distance(cam.transform.position, room.position) : -1f):0.0} m|exit awake {ex.enabled} anim {ex.Anims?.isPlaying}"); foreach (var r in rows) Log($"   {tag}: {r}");
            return $"{on}/{all}";
        }
        static void Face() { var ex = PlayTest.Exit(); var f = Refs.Fps; if (ex == null || f == null) return; var d = ex.transform.position - f.transform.position; d.y = 0f; f.transform.rotation = Quaternion.LookRotation(d); }
        static void Near(float dist)
        {
            var ex = PlayTest.Exit(); if (ex == null) return; Transform trig = null; foreach (var t in ex.transform.parent.GetComponentsInChildren<OnTriggerAction>(true)) trig = t.transform; var c = trig != null ? trig.GetComponent<Collider>().bounds.center : ex.transform.parent.position;
            Vector3 best = c; float bd = 999f; for (int i = 0; i < 400; i++) { var q = c + Quaternion.Euler(0f, i * 23f, 0f) * Vector3.forward * (dist + (i % 7) * 0.5f); if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var h, 1.2f, UnityEngine.AI.NavMesh.AllAreas)) continue; float d = Mathf.Abs((h.position - c).magnitude - dist); if (d < bd) { bd = d; best = h.position; } }
            RideTest.Put(best + Vector3.up * 1.05f); Face(); Log($"player {(best - c).magnitude:0.0} m from the exit trigger");
        }
        static void ExitLook(List<(string, Action)> s, string tag)
        {
            s.Add(("far", () => Try("lights", () => Lights(tag + " far"))));
            s.Add(("15 m", () => Try("near", () => Near(15f)))); Wait(s, 3); s.Add(("lights 15", () => Try("lights", () => Lights(tag + " 15 m"))));
            s.Add(("walk in", () => { PlayTest.WalkIn(); Face(); })); Wait(s, 4); s.Add(("lights in", () => Try("lights", () => { var r = Lights(tag + " in the room").Split('/'); Check($"the exit room's lights are on ({tag} floor, {string.Join("/", r)})", r.Length == 2 && int.Parse(r[0]) >= int.Parse(r[1]) - 4); QualTest.Shot("p7_exit_" + tag); }))); Wait(s, 2);
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4); bool tuned = Environment.GetEnvironmentVariable("FP_MALL_TUNED") == "1";
            if (uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs)) Floor.SeedForTest(fs);
            s.Add(("items", () => Try("items", Items)));
            s.Add(("card", () => Try("card", () => { Keycard.Register(); Refs.Inv.AddLootItem(Keycard.Id, 1, false); Log("start: " + Cards()); Refs.Inv.gameObject.SetActive(true); Object.FindObjectOfType<SavesManager>()?.Save(); }))); Wait(s, 3);
            s.Add(("hub again", () => { Log("before the hub loads again: " + Cards()); UnityEngine.SceneManagement.SceneManager.LoadScene(Core.HubScene); })); Wait(s, 16);
            s.Add(("deposit", () => Try("deposit", () => { Log("hub: " + Cards()); Refs.Bag.Interact(); Log("bag open: " + Cards()); Refs.Bag.MoveLootToStash(CardIn(Refs.Inv.LootData), 1); Log("deposited: " + Cards()); Refs.Bag.SaveProgress(); }))); Wait(s, 4);
            s.Add(("deposited", () => Try("deposited", () => Log("after the stash save: " + Cards()))));
            s.Add(("withdraw", () => Try("withdraw", () => { Refs.Bag.MoveLootToInventory(CardIn(Refs.Inv.LootData), 1); Log("withdrawn: " + Cards()); }))); Wait(s, 2);
            s.Add(("start run", () => Try("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (tuned) Tuning?.GetMethod("SetForTest")?.Invoke(null, new object[] { true, 4f, 2f, 2f }); Link.SetSurvivalTabletPage?.Invoke(0); if (Refs.Inv.DollarsCount < 60000f) Refs.Inv.DollarsCount = 60000f;
                Log("before the run: " + Cards()); Core.FindAll<ButtonStartEndlessMode>().First().StartEndlessRun(); Log("run asked: " + Cards());
            })));
            Wait(s, 18);
            s.Add(("card in run", () => Try("card in run", () => { Log("in the run: " + Cards()); Check($"a card put in the stash and taken back comes along into the run (scene {Main.CurrentScene}, held {Keycard.Held()})", Main.CurrentScene != Core.HubScene && Keycard.Held() == 1); })));
            s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); for (int i = 0; i < 14; i++) { s.Add(("pick", () => G1Test.PickCard())); Wait(s, 1); }
            s.Add(("setup", () => { try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            if (tuned) s.Add(("luck", () => Try("luck", Luck)));
            ExitLook(s, "game");
            s.Add(("button", () => PlayTest.RideExit())); for (int i = 0; i < 18; i++) { s.Add(("pick", () => G1Test.PickCard())); Wait(s, 1); }
            s.Add(("mall?", () => Check($"the second floor is the mall and the card is still held (mall {Floor.Active}, held {Keycard.Held()})", Floor.Active && Keycard.Held() >= 1)));
            ExitLook(s, "mall");
            // 写真：2 階の店の並び（武器部屋と隣の店）、自販機
            s.Add(("cam", () => Try("cam", () => { QualTest.MakeCam(); })));
            var views = new (string n, Vector3 eye, Vector3 at)[] { ("row_front", new(0f, 6.6f, 3f), new(0f, 6f, 14f)), ("row_west", new(-12.5f, 6.1f, 10.2f), new(3f, 5.8f, 13.6f)), ("row_east", new(12.5f, 6.1f, 10.2f), new(-3f, 5.8f, 13.6f)), ("armory", new(0f, 6.1f, 9.8f), new(0f, 6f, 14f)), ("passage", new(10f, 1.7f, 9f), new(10f, 1.5f, 19f)), ("hall", new(-11f, 1.7f, -4f), new(3f, 4f, 2f)) };
            foreach (var v in views) { var w = v; s.Add(("aim", () => { var r = QualTest.MallRooms().FirstOrDefault(x => x.name.StartsWith("Atrium_Skylight")); if (r == null || QualTest._cam == null) return; var e = r.TransformPoint(w.eye); QualTest._cam.transform.position = e; QualTest._cam.transform.rotation = Quaternion.LookRotation(r.TransformPoint(w.at) - e); RideTest.Put(e); })); Wait(s, 2); s.Add(("hide", HideBodies)); s.Add(("take", () => QualTest.Shot("p7_" + w.n))); }
            for (int i = 0; i < 3; i++)
            {
                int ii = i; s.Add(("aim vend", () => { var vm = new List<VendingMachine>(); foreach (var rm in QualTest.MallRooms()) foreach (var x in rm.GetComponentsInChildren<VendingMachine>(false)) vm.Add(x); vm.Sort((x, y) => x.transform.position.x.CompareTo(y.transform.position.x)); if (vm.Count == 0 || QualTest._cam == null) return; var v = vm[ii * (vm.Count - 1) / 2]; var b = Kit.LocalBounds(v.gameObject, v.transform.root); var c = v.transform.root.TransformPoint(b.center); Vector3 e = c; float far = 0f; for (int a = 0; a < 16; a++) { var d = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward; float q = Physics.Raycast(c + d * 0.9f, d, out var h, 4f) ? h.distance : 4f; if (Vector3.Dot(d, v.transform.forward) < 0.7f) q *= 0.3f; if (q > far) { far = q; e = c + d * (0.7f + q * 0.8f); } } QualTest._cam.transform.position = e; QualTest._cam.transform.rotation = Quaternion.LookRotation(c - e); RideTest.Put(e); }));
                Wait(s, 2); s.Add(("hide", HideBodies)); s.Add(("take", () => QualTest.Shot("p7_vend" + ii)));
            }
            s.Add(("english", () => Try("english", () =>
            {
                string was = Il2CppGameLocalization.LocManager.Code; var f = typeof(Il2CppGameLocalization.LocManager).GetMethod("SetLanguageInternal", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); int bad = 0; string seen = "";
                try { foreach (var c in new[] { "en", "de", "ru", "zh", "ko", "ja" }) { f.Invoke(null, new object[] { c, false, false }); string n = Keycard.Item.GetName(), i = Keycard.Info, code = Il2CppGameLocalization.LocManager.Code; bool ja = code?.StartsWith("ja") == true, jt = (n + i).Any(x => x > 0x3000); seen += $"{c}({code})='{n}' "; if (ja != jt) bad++; } }
                finally { f.Invoke(null, new object[] { was, false, false }); }
                Check($"the card's name and text are Japanese only in Japanese, English otherwise ({seen})", bad == 0);
            })));
            s.Add(("end", () => { foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; if (QualTest._cam != null) Object.Destroy(QualTest._cam); })); Wait(s, 2); return s;
        }
    }
}
