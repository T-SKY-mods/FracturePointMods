using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play3（autotest -Dev -Scenario mallrerun、FP_MALL_CHANCE=1）：
    //   1 回目は通常のエンドレス、ハブに戻って 2 回目は調節（4/2/2）のエンドレス。どちらのランでもモールの階が
    //   - 特殊部隊の湧き位置になっている、漁れる家具が付いている、湧き位置がある（2 回目のランで本編の部品が壊れて止まっていた）
    //   - 置かれた戦利品・武器の名前を数え、同じ物ばかりでないか（種類の数・いちばん多い物の割合）を出す
    public static class ReRunTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallrerun"] = Steps; }
        static void Log(string m) => Main.Log("[rerun] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }

        static readonly Dictionary<string, int> _items = new(), _weapons = new();
        static bool _patched;
        static void Patch()
        {
            if (_patched) return; _patched = true;
            var h = new HarmonyLib.Harmony("fpmall.test.rerun");
            h.Patch(HarmonyLib.AccessTools.Method(typeof(SpawnableLoot), "GetLoot"), null, new HarmonyLib.HarmonyMethod(typeof(ReRunTest), nameof(LootPost)) { priority = HarmonyLib.Priority.Last });
        }
        static void LootPost(SpawnableLoot __instance, Il2CppSystem.Collections.Generic.List<LootDrop> __result)
        {
            try
            {
                if (__result == null || __instance == null) return;
                for (int i = 0; i < __result.Count; i++)
                {
                    var d = __result[i]; if (d == null) continue;
                    if (d.dropType == LootDrop.DropType.Item && LootIds.Item(__instance.LootData, d.ItemIndex) != null)
                    {
                        var li = LootIds.Item(__instance.LootData, d.ItemIndex); var n = __instance.name + ":" + li.GetName(); _items[n] = _items.TryGetValue(n, out var c) ? c + 1 : 1;
                        int tr = (int)li.GetRarity(); if (!_tier.TryGetValue(tr, out var td)) _tier[tr] = td = new Dictionary<string, int>(); td[n] = td.TryGetValue(n, out var c2) ? c2 + 1 : 1;
                    }
                    else if (d.dropType == LootDrop.DropType.Weapon && LootIds.Weapon(__instance.WeaponData, d.ItemIndex) != null)
                    { var n = LootIds.Weapon(__instance.WeaponData, d.ItemIndex).GetName(); _weapons[n] = _weapons.TryGetValue(n, out var c) ? c + 1 : 1; }
                }
            }
            catch { }
        }
        static readonly Dictionary<int, Dictionary<string, int>> _tier = new();
        static readonly HashSet<string> KnownMissing = new() { "prop Wheelbarrow", "prop Curtains", "prop group:pallet", "prop group:desk", "prop ph_cement_bag", "prop ph_metal_jerrycan" };
        static void SetFloor(int? f)
        {
            var pr = typeof(SpawnableLoot).GetProperty("GeneratingFloor", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (pr == null) { Log("GeneratingFloor not found"); return; }
            pr.SetValue(null, f.HasValue ? new Il2CppSystem.Nullable<int>(f.Value) : new Il2CppSystem.Nullable<int>());
        }
        // レアリティごと：その表にある種類の数・出た種類の数・その中でいちばん多い物の割合（同じレアの中で偏っていないか）
        static string TierSpread(SpawnableLoot t)
        {
            var avail = new Dictionary<int, HashSet<string>>();
            for (int i = 0; i < t.lootDrop.Count; i++)
            {
                var d = t.lootDrop[i]; if (d == null || d.dropType != LootDrop.DropType.Item) continue; var li = LootIds.Item(t.LootData, d.ItemIndex); if (li == null) continue;
                int tr = (int)li.GetRarity(); if (!avail.TryGetValue(tr, out var hs)) avail[tr] = hs = new HashSet<string>(); hs.Add(li.GetName());
            }
            int all = _tier.Values.Sum(x => x.Values.Sum()); var parts = new List<string>();
            foreach (var tr in avail.Keys.OrderBy(x => x))
            {
                _tier.TryGetValue(tr, out var td); int n = td?.Values.Sum() ?? 0;
                string top = td == null || n == 0 ? "-" : td.OrderByDescending(k => k.Value).First().Key.Split(':').Last() + $" {100.0 * td.Values.Max() / n:0}%";
                parts.Add($"r{tr} {100.0 * n / Math.Max(1, all):0}% ({td?.Count ?? 0}/{avail[tr].Count} kinds, top {top}, even {100.0 / avail[tr].Count:0}%)");
            }
            return string.Join(" | ", parts);
        }
        // 平均のレアリティ（0〜4）と、レアリティの中でいちばん偏った物（その中の割合 − 等分、種類 × 40 回以上出たレアだけ）
        static (double avg, double dev) TierStats()
        {
            int all = _tier.Values.Sum(x => x.Values.Sum()); if (all == 0) return (0, 0);
            double avg = _tier.Sum(kv => kv.Key * (double)kv.Value.Values.Sum()) / all, dev = 0;
            foreach (var kv in _tier) { int n = kv.Value.Values.Sum(); if (n < 40 * kv.Value.Count) continue; dev = Math.Max(dev, (double)kv.Value.Values.Max() / n - 1.0 / kv.Value.Count); }
            return (avg, dev);
        }
        static string Spread(Dictionary<string, int> d)
        {
            int n = d.Values.Sum(); if (n == 0) return "none";
            var top = d.OrderByDescending(k => k.Value).Take(5).Select(k => $"{k.Key} {100.0 * k.Value / n:0}%");
            return $"{n} drops, {d.Count} kinds, top: {string.Join(", ", top)}";
        }

        static void SetTuning(bool on)
        {
            try
            {
                var t = Type.GetType("FPEndless.Tuning, FPEndless");
                t?.GetMethod("SetForTest")?.Invoke(null, new object[] { on, on ? 4f : 1f, on ? 2f : 1f, on ? 2f : 1f });
                Link.SetSurvivalTabletPage?.Invoke(0);
                Log($"tuning set {on} (FPEndless {(t != null)})");
            }
            catch (Exception e) { Log("tuning failed: " + e.Message); }
        }
        static bool TuningActive() { try { return (bool)(Type.GetType("FPEndless.Tuning, FPEndless")?.GetProperty("Active")?.GetValue(null) ?? false); } catch { return false; } }

        static int _enemies0, _unified0;
        static bool _started;
        static void StartNow(bool tu)
        {
            var b = Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault();
            if (b == null) return;
            SetTuning(tu); if (Refs.Inv != null && Refs.Inv.DollarsCount < 60000f) Refs.Inv.DollarsCount = 60000f;
            Log($"start {(tu ? "tuned" : "normal")} run (scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name})"); _started = true; b.StartEndlessRun();
        }
        // 表から直に 400 回引いて、種類の数・いちばん多い物の割合を見る（調節の運が効く）
        static void Sample(string tag)
        {
            foreach (var tn in new[] { "DefaultLootList", "PC", "Health" })
            {
                var t = LootBoost.Vanilla(tn); if (t == null) { Log($"{tag} sample {tn}: no table"); continue; }
                _items.Clear(); _weapons.Clear();
                _tier.Clear(); for (int i = 0; i < 400; i++) t.GetLoot(1);
                Log($"{tag} sample {tn} x400: {Spread(_items)}");
                try { Log($"{tag} sample {tn} by rarity: {TierSpread(t)}"); } catch (Exception e) { Log("tier spread: " + e.Message); }
                if (tn == "DefaultLootList")
                {
                    int keep = PlayerPrefs.GetInt("currentFloor", 1);   // 階（試験の後で必ず戻す。セーブも試験の後で戻る）
                    var avgs = new List<double>(); double dev = 0;
                    foreach (int f in new[] { 1, 6, 16 })
                        try { PlayerPrefs.SetInt("currentFloor", f); SetFloor(f - 1); _items.Clear(); _tier.Clear(); for (int i = 0; i < 5000; i++) t.GetLoot(1); SetFloor(null); var st = TierStats(); avgs.Add(st.avg); dev = Math.Max(dev, st.dev); Log($"{tag} sample {tn} floor {f}: avg rarity {st.avg:0.00}, {TierSpread(t)}"); } catch (Exception e) { Log("floor sample: " + e.Message); }
                    if (TuningActive() && avgs.Count == 3)
                    {
                        Check($"{tag}: deeper floors give higher rarity ({string.Join(" < ", avgs.Select(x => x.ToString("0.00")))})", avgs[0] < avgs[1] && avgs[1] < avgs[2]);
                        Check($"{tag}: within each rarity the items are even (worst item {100 * dev:0} points above an even share)", dev < 0.12);
                    }
                    PlayerPrefs.SetInt("currentFloor", keep);
                }
            }
            var wt = LootBoost.Table("weapon_any", 1f);
            if (wt != null) { _items.Clear(); _weapons.Clear(); for (int i = 0; i < 400; i++) wt.GetLoot(1); Log($"{tag} sample weapons x400: {Spread(_weapons)}"); }
        }
        static void Measure(string tag)
        {
            var sp = Core.FindAll<EnemySpawner>().Where(x => x != null && x.gameObject.activeInHierarchy && x.name.StartsWith("FPMall spawner")).ToList();
            int sf = sp.Count(x => x.Type == Enemy.EnemyType.SpecialForces);
            var lci = Core.FindAll<LootableChanceItems>().Where(x => x != null && x.gameObject.activeInHierarchy).ToList();
            int uni = lci.Count(x => x.name.Contains(" unify "));
            int pts = Core.FindAll<LootSpawnPoint>().Count(x => x != null && x.gameObject.activeInHierarchy && x.name.StartsWith(LootLayout.LootName));
            Log($"{tag}: mall {Floor.Active}, tuning active {TuningActive()}, mall spawners {sp.Count} (special forces {sf}), searchable {lci.Count} (unify {uni}), mall loot points {pts}, play2 enemies +{Play2Fix.Enemies - _enemies0} unified +{Play2Fix.Unified - _unified0}");
            Log($"{tag} items: {Spread(_items)}");
            Log($"{tag} weapons: {Spread(_weapons)}");
            try { Sample(tag); } catch (Exception e) { Log("sample failed: " + e.Message); }
            Check($"{tag}: the floor is the mall", Floor.Active);
            {
                // ゲームのアップデートの確認：マップが使うゲームの部品（他の階の模型・材質）が見つかること。
                //   build 26841316 の時点で見つからない物（KnownMissing）は前から無い物。それ以外が増えたらアップデートで消えた・名前が変わった
                var miss = Lib.Missing.Distinct().Where(m => !KnownMissing.Contains(m)).ToList();
                Check($"{tag}: the game parts the map uses were all found (new missing {miss.Count}{(miss.Count > 0 ? ": " + string.Join(", ", miss.Take(10)) : "")})", miss.Count == 0);
            }
            {
                var wf = new List<string>(); int nwf = 0;
                foreach (var lp in Core.FindAll<LevelElevator>().Where(e => e != null && e.levelParent != null).Select(e => e.levelParent).Distinct())
                    for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy && Floor.IsMall(c.name)) nwf += Play2Fix.WrongFacing(c, wf); }
                Check($"{tag}: machines and cabinets by a wall face away from it (wrong {nwf}{(wf.Count > 0 ? ": " + string.Join("; ", wf.Take(5)) : "")})", nwf == 0);
            }
            Check($"{tag}: the floor was built without errors (errors {Floor.BuildErrors}) and the play2 pass ran (unified +{Play2Fix.Unified - _unified0})", Floor.BuildErrors == 0 && Play2Fix.Unified > _unified0);
            Check($"{tag}: mall enemy spawners are special forces ({sf}/{sp.Count})", sp.Count > 0 && sf * 10 >= sp.Count * 8);
            Check($"{tag}: searchable furniture and loot points exist (searchable {lci.Count}, points {pts})", lci.Count >= 40 && pts >= 40);
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4);
            foreach (bool tuned in new[] { false, true })
            {
                bool tu = tuned; string tag = tu ? "run 2 (tuned)" : "run 1 (normal)";
                s.Add(($"start {tag}", () =>
                {
                    _started = false; Patch(); _items.Clear(); _weapons.Clear(); _enemies0 = Play2Fix.Enemies; _unified0 = Play2Fix.Unified;
                    try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                    SetTuning(tu);
                    if (Refs.Inv != null && Refs.Inv.DollarsCount < 60000f) Refs.Inv.DollarsCount = 60000f;
                    // play4：本番と同じく、ハブへ戻ってから端末で調節のランを始める（2 回目のランで型が消える不具合はここでしか出ない）
                    if (tu) try { FPModOption.Link.SetSurvivalTabletPage?.Invoke(0); } catch { }
                    StartNow(tu);
                }));
                for (int k = 0; k < 10; k++) s.Add(("start retry", () => { if (_started) return; try { FPModOption.Link.SetSurvivalTabletPage?.Invoke(0); } catch { } StartNow(tu); }));
                if (tu) s.Add(("tuned check", () => Check("the tuned run started from the hub (tuning active)", _started && TuningActive())));
                Wait(s, 18);
                s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start)));
                Wait(s, 20);
                s.Add(($"measure {tag}", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } try { Measure(tag); } catch (Exception e) { Log("measure failed: " + e); Check(tag + " measure", false); } }));
                if (!tu)
                {
                    s.Add(("back to hub", () =>
                    {
                        var els = Core.FindAll<LevelElevator>().Where(x => x != null).ToList(); var el = els.FirstOrDefault(x => x.gameObject.activeInHierarchy) ?? els.FirstOrDefault();
                        Log($"back to hub with {(el != null ? el.name : "none")} (elevators {els.Count})"); try { el?.ReturnToHub(); } catch (Exception e) { Log("ReturnToHub: " + e.Message); }
                    }));
                    Wait(s, 10);
                    s.Add(("back to hub (fallback)", () =>
                    {
                        var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; Log($"scene after ReturnToHub: {sc}");
                        if (sc != Core.HubScene) { Log("loading the hub scene"); UnityEngine.SceneManagement.SceneManager.LoadScene(Core.HubScene); }
                    }));
                    Wait(s, 20);
                    s.Add(("in the hub", () => Check("returned to the hub before the tuned run", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Core.HubScene)));
                }
            }
            s.Add(("tuning off", () => SetTuning(false)));
            return s;
        }
    }
}
