using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FPModOption;
using Il2Cpp;
using UnityEngine;

namespace FPEndless
{
    // 出るマップの選択（autotest -Dev -Scenario mapsel。FP_MALL_CHANCE は付けない）
    //   端末：6 つ並ぶ・クリックで切り替わる・最後の 1 つは外せない・抽選の割合
    //   ラン 1：ボス部屋だけ（2 階続けて）→ 監獄 → ギャラリー → 駐車場 → オフィス。モールの部品は作らない
    //   ラン 2：モールと駐車場だけ。どの階もその 2 つのどちらか。最後にモールだけ
    public static class MapSelTest
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        public static void Register() { TestMode.ExternalScenarios["mapsel"] = () => Steps(false); TestMode.ExternalScenarios["mapselui"] = () => Steps(true); }
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static object Mall(string type, string member)
        {
            var t = Type.GetType($"FPMall.{type}, FPExtraMaps"); if (t == null) return null;
            var p = t.GetProperty(member, Any); if (p != null) return p.GetValue(null);
            var f = t.GetField(member, Any); if (f != null) return f.GetValue(null);
            return t.GetMethod(member, Any)?.Invoke(null, null);
        }
        static void Ride(LevelElevator el) => Type.GetType("FPMall.PlayTest, FPExtraMaps")?.GetMethod("Ride", Any)?.Invoke(null, new object[] { el });
        static object BossProp(string n) => Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetProperty(n, Any)?.GetValue(null);
        static bool Click(int m) { var p = Tablet.ScreenOf("map", m); return p.HasValue && Tablet.Click(p.Value); }
        static void Shot(string n) { var d = Path.Combine(Main.Dir, "shots"); Directory.CreateDirectory(d); ScreenCapture.CaptureScreenshot(Path.Combine(d, $"mapsel_{n}.png")); }
        static string Sel() => string.Join(",", Maps.Selected());

        static IntPtr _boss; static int _mallSeen;
        static int Kind()
        {
            if (Link.IsEndlessBossFloor()) return Maps.Boss;
            if (Mall("Floor", "Active") is true) return Maps.Mall;
            var el = Mall("PlayTest", "Start") as LevelElevator;
            return (el?.LevelBuilder?.gameObject.name ?? "") switch { "DungeonSnapOffice" => 0, "DungeonSnapGallery" => 1, "DungeonSnapBlack" => 2, "DungeonSnapPrison" => 3, _ => -1 };
        }
        static void Floor(string tag, int no, int[] want)
        {
            EndlessTest.Invincible(); var el = Mall("PlayTest", "Start") as LevelElevator; int k = Kind(); if (k == Maps.Mall) _mallSeen++;
            string b = el?.LevelBuilder?.gameObject.name;
            Check($"{tag}: floor {no} is one of the chosen maps (want {string.Join("/", want)}, got {k}, builder {b}, elevator {el?.name}, rooms {el?.levelParent?.childCount})", want.Contains(k) && (el?.name ?? "").EndsWith("_" + no) && el?.levelParent?.childCount > 0);
            if (k == Maps.Boss)
            {
                var m = BossProp("MainBoss") as Il2CppEnemyAI.EnemyHealth;
                Check($"{tag}: the boss of this room was prepared (health {m?.health}, a new boss {m != null && m.Pointer != _boss}, builder {b})", m != null && m.health >= 1999f && m.Pointer != _boss && b != "DungeonSnapOffice");
                _boss = m?.Pointer ?? IntPtr.Zero;
            }
            Shot($"{tag}_floor{no}");
        }
        static void Cards(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) { s.Add(("card", () => Type.GetType("FPMall.G1Test, FPExtraMaps")?.GetMethod("PickCard", Any)?.Invoke(null, null))); s.Add(("invincible", EndlessTest.Invincible)); } }
        static void Next(List<(string, Action)> s, string tag, int no, int[] want, bool set)
        {
            s.Add(("next " + no, () => { if (set) Maps.SetRunForTest(want); Mall("PlayTest", "WalkIn"); })); Wait(s, 3);
            s.Add(("exit button", () => { var r = Mall("PlayTest", "RideExit"); if (r is not true) { Check($"{tag}: the exit elevator of floor {no - 1} woke up", false); } }));
            Cards(s, 18); s.Add(("floor " + no, () => Floor(tag, no, want)));
        }
        static void StartRun(List<(string, Action)> s, int[] on)
        {
            s.Add(("start run", () =>
            {
                Link.SetSurvivalTabletPage?.Invoke(0); Tuning.SetForTest(true, 1, 1, 1); Maps.SetForTest(on); Maps.RunForTest = on; Refs.Inv.DollarsCount = 5000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 20);
        }

        static List<(string, Action)> Steps(bool ui)
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            s.Add(("focus tablet", () => { Tuning.SetForTest(true, 4, 2, 2); Maps.SetForTest(Enumerable.Range(0, Maps.Count).ToArray()); Tablet.TabletForTest?.Interact(); }));
            s.Add(("endless page", () => Link.SetSurvivalTabletPage?.Invoke(0))); Wait(s, 3);
            s.Add(("tablet", () =>
            {
                Main.Log("[test] maps: " + string.Join(" | ", Enumerable.Range(0, Maps.Count).Select(m => Tablet.MapTextForTest(m))));
                Check($"tablet: five maps offered (the boss room is not on the list and always in the draw), all chosen ({Sel()})", Sel() == "0,1,2,3,4,5" && Enumerable.Range(0, 5).All(m => Tablet.MapTextForTest(m).StartsWith("■ ")) && !Enumerable.Range(0, 6).Any(m => (Tablet.MapTextForTest(m) ?? "").Contains(Maps.Name(Maps.Boss))));
                var c = new int[6]; for (int i = 0; i < 40000; i++) c[Maps.Draw(Maps.Selected())]++; var p = c.Select(x => x / 400.0).ToArray();
                Check($"draw with everything chosen: 16.9/16.9/16.9/16.9/22.5/10 % ({string.Join("/", p.Select(x => x.ToString("0.0")))})", p.Take(4).All(x => Math.Abs(x - 16.9) < 1.2) && Math.Abs(p[4] - 22.5) < 1.2 && Math.Abs(p[5] - 10) < 1.2);
                Shot("all");
            })); Wait(s, 1);
            s.Add(("toggle", () =>
            {
                bool ok = Click(0) && Click(1) && Click(3); Check($"tablet: clicks take maps off, the boss room stays ({Sel()})", ok && Sel() == "2,4,5" && Tablet.MapTextForTest(0).StartsWith("□ ") && Tablet.MapTextForTest(4).StartsWith("■ "));
                var c = new int[6]; for (int i = 0; i < 20000; i++) c[Maps.Draw(Maps.Selected())]++; Check($"draw: only the chosen maps ({string.Join("/", c)})", c[0] + c[1] + c[3] == 0 && c[2] > 0 && c[4] > 0 && c[5] > 0);
                Shot("two");
            })); Wait(s, 1);
            s.Add(("last one", () =>
            {
                Click(2); Click(4); Check($"tablet: the last map cannot be taken off ({Sel()})", Sel() == "4,5"); Click(0); Check($"tablet: a click puts a map back ({Sel()})", Sel() == "0,4,5");
                Tuning.Load(); Check($"the choice is saved ({Sel()})", Sel() == "0,4,5");
                Check($"luck and fee do not change with the maps (luck {Tuning.LuckSet}, fee {Tuning.FeeSet})", Tuning.FeeSet == 50000);
                Tuning.Mode = false;
            })); Wait(s, 1);
            s.Add(("normal mode", () => { Check("tablet: the maps are hidden in normal mode", !Click(0)); Tuning.Mode = true; }));
            string lang = null;
            foreach (var l in new[] { "en", "de" })   // 長い名前の言語
            {
                var code = l; s.Add(("language " + l, () => { lang ??= Il2CppGameLocalization.LocManager.Code; Il2CppGameLocalization.LocManager.SetLanguage(code); })); Wait(s, 2);
                s.Add(("shot " + l, () => { Main.Log($"[test] {code}: " + string.Join(" | ", Enumerable.Range(0, Maps.Count).Select(m => Tablet.MapTextForTest(m)))); if (code == "en") Check("tablet: the game's English names", Tablet.MapTextForTest(2).EndsWith("HIGHRISE PARKING") && Tablet.MapTextForTest(4).EndsWith("SHOPPING MALL")); Shot(code); })); Wait(s, 1);
            }
            s.Add(("language back", () => Il2CppGameLocalization.LocManager.SetLanguage(string.IsNullOrEmpty(lang) ? "ja" : lang))); Wait(s, 1);
            if (ui) return s;

            StartRun(s, new[] { Maps.Boss });
            s.Add(("run 1", () => { Check($"run 1: tuning active, the mall parts were not built for a run without the mall (ready {Mall("Kit", "Ready")})", Tuning.Active && Mall("Kit", "Ready") is false); Ride(Mall("PlayTest", "Start") as LevelElevator); }));
            Cards(s, 18); s.Add(("floor 0", () => Floor("run1", 0, new[] { Maps.Boss })));
            Next(s, "run1", 1, new[] { Maps.Boss }, true); Next(s, "run1", 2, new[] { Maps.Prison }, true); Next(s, "run1", 3, new[] { Maps.Gallery }, true);
            Next(s, "run1", 4, new[] { Maps.Parking }, true); Next(s, "run1", 5, new[] { Maps.Office }, true);
            s.Add(("back to hub", () => { var el = Mall("PlayTest", "Start") as LevelElevator; try { el?.ReturnToHub(); } catch (Exception e) { Main.Log("ReturnToHub: " + e.Message); } })); Wait(s, 12);
            s.Add(("hub fallback", () => { if (Main.Scene != Core.HubScene) UnityEngine.SceneManagement.SceneManager.LoadScene(Core.HubScene); })); Wait(s, 12);
            s.Add(("in the hub", () => Check($"back in the hub, tuning off (scene {Main.Scene})", Main.Scene == Core.HubScene && !Tuning.Active)));

            var two = new[] { Maps.Parking, Maps.Mall }; StartRun(s, two); Wait(s, 45);
            s.Add(("run 2", () => { Check($"run 2: the mall parts are ready before the run (ready {Mall("Kit", "Ready")})", Mall("Kit", "Ready") is true); Ride(Mall("PlayTest", "Start") as LevelElevator); }));
            Cards(s, 18); s.Add(("floor 0", () => Floor("run2", 0, two)));
            for (int i = 1; i <= 3; i++) Next(s, "run2", i, two, false);
            Next(s, "run2", 4, new[] { Maps.Mall }, true); Next(s, "run2", 5, new[] { Maps.Boss }, true);
            s.Add(("result", () => { Check($"the mall came ({_mallSeen}) and no parts were built during the run ({Mall("Floor", "MidRunBuilds")})", _mallSeen > 0 && Mall("Floor", "MidRunBuilds") is 0); Check("no build errors", Mall("Floor", "BuildErrors") is 0); }));
            Wait(s, 2); return s;
        }
    }
}
