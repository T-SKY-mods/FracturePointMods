using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 紹介用の撮影（autotest -Dev -Scenario mallshow。2026-12-19 ユーザー依頼）
    //   1. 拠点で英語にして、カードキーを手持ちに入れて保管庫の画面を開き、カードにカーソルを重ねて撮る
    //   2. モールの階で、エスカレーターの吹き抜け・開けた武器部屋・ほかの場所を、候補をいくつか撮る（あとで選ぶ）
    //   セーブ・keycards.json・言語の設定は autotest.ps1 が前後で控えて戻す
    public static class ShowTest
    {
        public static void Register() => TestMode.ExternalScenarios["mallshow"] = Steps;
        static void Log(string m) => Main.Log("[show] " + m);
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static void Try(string what, Action a) { try { a(); } catch (Exception e) { Log(what + " failed: " + e); } }
        static string _lang;
        static bool Only => Environment.GetEnvironmentVariable("FP_SHOW_ONLY") == "atrium" || Planters;   // 吹き抜けだけ撮り直す
        static bool Planters => Environment.GetEnvironmentVariable("FP_SHOW_ONLY") == "planter";   // 植え込みの縁を近くから（2026-12-22）

        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        static void Tap(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); }

        static void HoverCard()
        {
            var list = Refs.Bag?.InventoryList; if (list == null) { Log("no inventory list"); return; }
            RectTransform hit = null;
            for (int i = 0; i < list.childCount && hit == null; i++)
            {
                var c = list.GetChild(i);
                foreach (var t in c.GetComponentsInChildren<Il2CppTMPro.TMP_Text>(true)) if (t.text != null && t.text.Contains("Keycard")) { hit = c.GetComponent<RectTransform>(); break; }
                if (hit == null) foreach (var im in c.GetComponentsInChildren<UnityEngine.UI.Image>(true)) if (im.sprite != null && Keycard.Item?.Image != null && im.sprite.Pointer == Keycard.Item.Image.Pointer) { hit = c.GetComponent<RectTransform>(); break; }
            }
            if (hit == null) { Log($"keycard not found in the inventory list ({list.childCount} items)"); hit = list.childCount > 0 ? list.GetChild(0).GetComponent<RectTransform>() : null; if (hit == null) return; }
            var canvas = hit.GetComponentInParent<Canvas>(); var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var sp = RectTransformUtility.WorldToScreenPoint(cam, hit.TransformPoint(hit.rect.center));
            var pt = new POINT { X = (int)sp.x, Y = Screen.height - (int)sp.y }; ClientToScreen(System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle, ref pt); SetCursorPos(pt.X, pt.Y);
            Log($"cursor on '{hit.name}' at {pt.X},{pt.Y}");
        }

        static readonly List<(string name, Vector3 eye, Vector3 at)> _spots = new();
        static void Aim(Vector3 eye, Vector3 at) { var c = QualTest._cam; if (c == null) return; c.transform.position = eye; c.transform.rotation = Quaternion.LookRotation(at - eye); }
        static void Light(bool on) { var l = QualTest._cam?.GetComponentInChildren<Light>(true); if (l != null) l.enabled = on; }

        static void FindSpots()
        {
            _spots.Clear();
            if (Planters)
            {
                foreach (var rm in QualTest.MallRooms().OrderByDescending(r => r.GetComponentsInChildren<Transform>(false).Any(t => t.name.StartsWith("escalator "))))
                {
                    int n = 0; var rn = rm.name.Replace("(Clone)", "");
                    foreach (var t in rm.GetComponentsInChildren<Transform>(false))
                    {
                        if (!(t.name == "island" || t.name.StartsWith("island ~")) || n >= 2) continue; n++;
                        _spots.Add(($"planter_{rn}_{n}_eye", t.TransformPoint(new Vector3(2.7f, 1.65f, -2.0f)), t.TransformPoint(new Vector3(0.5f, 0.85f, 0f))));
                        _spots.Add(($"planter_{rn}_{n}_rim", t.TransformPoint(new Vector3(1.9f, 1.0f, 1.3f)), t.TransformPoint(new Vector3(0.9f, 0.93f, 0f))));
                    }
                    if (n > 0) Log($"islands in {rn}: {n}");
                }
                Log($"spots {_spots.Count}"); return;
            }
            // エスカレーター：長い方向と横から、上の階・下の階の両方の高さで
            var esc = new List<Bounds>();
            foreach (var rm in QualTest.MallRooms()) foreach (var t in rm.GetComponentsInChildren<Transform>(false)) if (t.name.StartsWith("escalator ")) foreach (var r in t.GetComponentsInChildren<MeshRenderer>(false)) if (r.enabled) esc.Add(r.bounds);
            if (esc.Count > 0)
            {
                var b = esc[0]; foreach (var x in esc) if ((x.center - esc[0].center).magnitude < 8f) b.Encapsulate(x);
                bool alongX = b.size.x > b.size.z; var along = alongX ? Vector3.right : Vector3.forward; var side = alongX ? Vector3.forward : Vector3.right; var c = b.center; float len = Mathf.Max(b.size.x, b.size.z);
                Log($"escalator bounds {b.center} size {b.size}");
                _spots.Add(("atrium_a", c - along * (len * 0.5f + 5f) + side * 3.5f + Vector3.up * (b.max.y - c.y + 0.4f), c));
                _spots.Add(("atrium_b", c + along * (len * 0.5f + 5f) - side * 3.5f + Vector3.up * (b.min.y - c.y + 1.7f), c + Vector3.up * 1.5f));
                _spots.Add(("atrium_c", c + side * 7f + Vector3.up * (b.max.y - c.y + 1.2f), c - along * 1f));
                _spots.Add(("atrium_d", c - side * 6f - along * 3f + Vector3.up * (b.min.y - c.y + 1.7f), c + along * 2f + Vector3.up * 2f));
                _spots.Add(("atrium_e", c - side * 9f + along * 6f + Vector3.up * (b.max.y - c.y + 1.7f), c - along * 2f));
                _spots.Add(("atrium_f", c + side * 9f - along * 8f + Vector3.up * (b.min.y - c.y + 1.7f), c + along * 3f + Vector3.up * 2.5f));
            }
            else Log("no escalator found");
            // ほかの場所：部屋の対角から（床の高さ = 部屋の根元）
            if (Only) { Log($"spots {_spots.Count}"); return; }
            foreach (var rm in QualTest.MallRooms())
            {
                var n = rm.name.Replace("(Clone)", "");
                if (!new[] { "Mall_Plaza", "Mall_Long", "Mall_Corner", "Shop_Apparel", "Shop_Electronics", "Shop_Outdoor", "Works_Scaffold" }.Any(k => n.StartsWith(k))) continue;
                var rs = rm.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled).ToList(); if (rs.Count == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float y = rm.position.y; var lo = new Vector3(b.min.x, y, b.min.z); var hi = new Vector3(b.max.x, y, b.max.z); var inset = new Vector3(1.2f, 0f, 1.2f);
                var e1 = lo + inset + Vector3.up * 1.7f; var a1 = hi - inset + Vector3.up * 0.9f;
                var e2 = new Vector3(hi.x - 1.2f, y + 1.7f, lo.z + 1.2f); var a2 = new Vector3(lo.x + 1.2f, y + 0.9f, hi.z - 1.2f);
                _spots.Add(($"area_{n}_a", e1, a1)); _spots.Add(($"area_{n}_b", e2, a2));
                Log($"room {n} at {rm.position} bounds {b.min}..{b.max}");
            }
            // 武器部屋（開けた後）：外から・中から
            if (Armory.Root != null)
            {
                var R = Armory.Root; _spots.Add(("armory_front", R.TransformPoint(new Vector3(-1.2f, 1.65f, -3.2f)), R.TransformPoint(new Vector3(0.2f, 1.3f, 2.5f))));
                _spots.Add(("armory_inside", R.TransformPoint(new Vector3(-0.7f, 1.6f, -0.6f)), R.TransformPoint(new Vector3(0.6f, 1.1f, 4.4f))));
                _spots.Add(("armory_wall", R.TransformPoint(new Vector3(3.0f, 1.65f, 0.6f)), R.TransformPoint(new Vector3(-0.6f, 1.2f, 4.0f))));
            }
            Log($"spots {_spots.Count}");
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            if (!Only) {
            // 1. 英語の保管庫の画面でカードキー
            s.Add(("english", () => Try("english", () => { _lang = Il2CppGameLocalization.LocManager.Code; Il2CppGameLocalization.LocManager.SetLanguage("en"); Keycard.Register(); KeycardTest.SetCards(1); Log($"cards {Keycard.Held()}, lang {_lang}"); }))); Wait(s, 2);
            s.Add(("open stash", () => Try("open stash", () => Refs.Bag.Interact()))); Wait(s, 3);
            s.Add(("hover", () => Try("hover", HoverCard))); Wait(s, 2);
            s.Add(("shot inventory", () => QualTest.Shot("show_keycard_inventory"))); Wait(s, 1);
            s.Add(("close", () => Tap(0x1B))); Wait(s, 2);
            }
            // 2. モール
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(s, 24);
            s.Add(("setup", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } Log($"mall {Floor.Active}, armory {Armory.Root != null}"); }));
            s.Add(("open armory", () => Try("open armory", () => { if (Armory.Root == null) return; KeycardTest.SetCards(1); Armory.Button?.Interact(); Log($"armory open {Armory.IsOpen}"); }))); Wait(s, 4);
            s.Add(("camera", () => Try("camera", () => { QualTest.MakeCam(); FindSpots(); })));
            for (int i = 0; i < 24; i++)
            {
                int ii = i;
                foreach (var on in new[] { false, true })
                {
                    bool o = on;
                    s.Add(("aim", () => { if (ii < _spots.Count) { Aim(_spots[ii].eye, _spots[ii].at); Light(o); } })); Wait(s, 1);
                    s.Add(("take", () => { if (ii < _spots.Count) QualTest.Shot($"show_{_spots[ii].name}{(o ? "_lit" : "")}"); }));
                }
            }
            s.Add(("language back", () => Il2CppGameLocalization.LocManager.SetLanguage(string.IsNullOrEmpty(_lang) ? "ja" : _lang)));
            return s;
        }
    }
}
