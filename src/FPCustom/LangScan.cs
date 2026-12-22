using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;

namespace FPCustom
{
    // autotest -Dev -Scenario langscan：日本語で全部の画面を作ってから英語・ドイツ語に変え、日本語のまま残っている文字を探す（拠点）
    public static class LangScan
    {
        static readonly Regex Jp = new("[\u3040-\u30ff\u4e00-\u9fff]");
        static string _orig;
        static readonly HashSet<string> _seen = new();
        public static void Register() => TestMode.ExternalScenarios["langscan"] = Steps;
        static void Check(string what, bool ok) => Main.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static void Shot(string n) { var d = Path.Combine(Main.Dir, "shots"); Directory.CreateDirectory(d); ScreenCapture.CaptureScreenshot(Path.Combine(d, $"lang_{n}.png")); }

        static void Scan(string lang, string where)
        {
            int shown = 0, hidden = 0;
            void One(string text, Transform t, bool on)
            {
                if (string.IsNullOrEmpty(text) || !Jp.IsMatch(text)) return;
                if (on) shown++; else hidden++;
                var p = t.name; for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
                if (_seen.Add(lang + on + p + text)) Main.Log($"[lang] {lang} {where} {(on ? "SHOWN" : "hidden")} '{text.Replace("\n", " / ")}' at {p}");
            }
            foreach (var t in Resources.FindObjectsOfTypeAll<TMP_Text>()) if (t != null && t.gameObject.scene.IsValid()) One(t.text, t.transform, t.isActiveAndEnabled);
            foreach (var t in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Text>()) if (t != null && t.gameObject.scene.IsValid()) One(t.text, t.transform, t.isActiveAndEnabled);
            Main.Log($"[lang] {lang} {where}: {shown} shown, {hidden} hidden");
            if (lang != "ja") Check($"{lang} {where}: no Japanese on screen ({shown})", shown == 0);
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            s.Add(("setup", () => _orig = Il2CppGameLocalization.LocManager.Code));
            foreach (var l in new[] { "ja", "en", "de" })
            {
                var c = l;
                s.Add(("language " + c, () => Il2CppGameLocalization.LocManager.SetLanguage(c))); Wait(s);
                s.Add(("room", () => Scan(c, "room")));
                s.Add(("open stash", () => Refs.Bag.Interact())); Wait(s);
                s.Add(("stash", () => { Scan(c, "stash"); Shot(c + "_stash"); })); Wait(s);
                s.Add(("customize", () => CustomUi.OpenButtonForTest?.GetComponent<UnityEngine.UI.Button>()?.onClick.Invoke())); Wait(s);
                foreach (var id in new[] { 4, 34, 13 })
                {
                    s.Add(("select", () => { CustomUi.SelectForTest(id); int row = Array.IndexOf(Catalog.CatsFor(id), Cat.Sight); CustomUi.BrowseToForTest(row, null); })); Wait(s);
                    s.Add(("customize scan", () =>
                    {
                        Scan(c, "customize " + id); Shot($"{c}_customize_{id}");
                        Main.Log($"[lang] {c} {id}: {CustomUi.EffectsForTest.Replace("\n", " / ")}");
                        var probs = CustomUi.LayoutProblemsForTest(17f); Check($"{c} customize {id}: layout ({probs})", probs.Length == 0);
                    })); Wait(s);
                }
                s.Add(("all parts", () =>
                {
                    int bad = 0;
                    foreach (var id in CustomUi.CardIdsForTest.ToList())
                    {
                        CustomUi.SelectForTest(id);
                        for (int r = 0; r < Catalog.CatsFor(id).Length; r++)
                            foreach (var a in Catalog.For(id, Catalog.CatsFor(id)[r]))
                            {
                                CustomUi.BrowseToForTest(r, a.Id);
                                var t = CustomUi.EffectsForTest + CustomUi.RowForTest(r);
                                if (c != "ja" && Jp.IsMatch(t)) { bad++; Main.Log($"[lang] {c} part {id} {a.Id}: {t.Replace("\n", " / ")}"); }
                            }
                    }
                    if (c != "ja") Check($"{c}: every part of every weapon in English ({bad})", bad == 0);
                }));
                if (Link.MasteryActive)
                {
                    s.Add(("mastery", () => CustomUi.ClickMasteryTabForTest())); Wait(s);
                    s.Add(("mastery scan", () => { Scan(c, "mastery"); Shot(c + "_mastery"); })); Wait(s);
                }
                s.Add(("close", () => { Refs.Bag.ClosePage(); Refs.Bag.ClosePage(); })); Wait(s);
                s.Add(("tablet", () => (Type.GetType("FPEndless.Tablet, FPEndless")?.GetProperty("TabletForTest")?.GetValue(null) as Il2Cpp.EndlessModeTablet)?.Interact())); Wait(s);
                for (int p = 0; p < 4; p++)
                {
                    int pg = p; s.Add(("page", () => Link.SetSurvivalTabletPage?.Invoke(pg))); Wait(s, 2);
                    s.Add(("tablet scan", () => { Scan(c, "tablet " + pg); Shot($"{c}_tablet_{pg}"); })); Wait(s);
                }
                s.Add(("leave tablet", () => { Link.SetSurvivalTabletPage?.Invoke(0); })); Wait(s);
            }
            s.Add(("language back", () => Il2CppGameLocalization.LocManager.SetLanguage(string.IsNullOrEmpty(_orig) ? "ja" : _orig)));
            return s;
        }
    }
}
