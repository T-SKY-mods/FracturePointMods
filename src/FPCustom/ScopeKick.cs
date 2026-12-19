using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 構えてタップ撃ちしたとき、反動で銃が目に近づいてスコープの中（筒の内側）が見えるか（2026-12-19 ユーザー指摘：PK-Prime + Burris）。
    //   autotest -Dev -Scenario scopekick（FP_KICK_IDS=30,36 で武器をしぼる・FP_KICK_ATTS=sr20_scope でサイトをしぼる）
    //   武器×サイトごとに：構える → 0.18 秒ごとに 5 発 → 毎フレーム、カメラから見て画面の中央（±15mm）にかかる武器の描画物のうち一番近い物までの前後の距離（gap）を測る。
    //   gap がカメラの近くの切り取り（nearClipPlane）より小さいと、その物の手前が切れて中が見える
    public static class ScopeKick
    {
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static void L(string s) => Main.Log("[kick] " + s);
        static readonly List<(float at, Action act)> _timed = new();
        static Run _cur;

        public static void Register() => TestMode.ExternalScenarios["scopekick"] = Steps;

        public static void Tick()
        {
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { L("timed failed " + e.Message); } }
            if (_cur != null) try { _cur.Sample(); } catch (Exception e) { L("sample failed " + e.Message); _cur = null; }
        }

        class Run
        {
            public int Id; public string Cfg; public bool Firing; public int Shots;
            public float Rest = 9f, Min = 9f, AimIn = 9f, Near; public bool Settled; public float Sx, Sy, SxMin = 9f, SxMax = -9f; public int Sn; public string RestWho = "-", MinWho = "-";
            public int Caps;
            public void Sample()
            {
                var dw = Active(); if (dw == null) return;
                var rends = dw.GetComponentsInChildren<MeshRenderer>(false);
                Camera cam = null;
                if (rends.Length > 0) { int layer = rends[0].gameObject.layer; var m = Camera.main; cam = m != null && (m.cullingMask & (1 << layer)) != 0 ? m : Camera.allCameras.Where(c => c.enabled && c.targetTexture == null && (c.cullingMask & (1 << layer)) != 0).OrderByDescending(c => c.depth).FirstOrDefault() ?? m; }
                if (cam == null) return;
                Near = cam.nearClipPlane;
                var w2c = cam.worldToCameraMatrix;
                float best = 9f; string who = "-";
                foreach (var r in rends)
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (Cfg != "factory" && !Under(r.transform, Mount.Prefix)) continue;   // 載せたサイトだけ（本体の大きな描画物の外形はカメラを囲んでしまう）
                    var mf = r.GetComponent<MeshFilter>(); var mesh = mf?.sharedMesh; if (mesh == null) continue;
                    var b = mesh.bounds; var l2w = r.transform.localToWorldMatrix;
                    Vector3 mn = Vector3.one * 99f, mx = -Vector3.one * 99f;
                    for (int i = 0; i < 8; i++)
                    {
                        var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                        var c = w2c.MultiplyPoint3x4(l2w.MultiplyPoint3x4(p)); c.z = -c.z;   // カメラの前が +z
                        mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
                    }
                    if (mx.z <= 0f || mn.x > 0.015f || mx.x < -0.015f || mn.y > 0.015f || mx.y < -0.015f) continue;
                    if (mn.z < best) { best = mn.z; who = r.transform.parent?.name + "/" + r.name; }
                }
                if (!Settled) { AimIn = Mathf.Min(AimIn, best); return; }
                if (!Firing)
                {
                    foreach (var r in rends)
                        if (r.gameObject.name == "scope pro glass (1) (Pro Glass)" && Under(r.transform, Mount.Prefix))
                        { var lc = cam.transform.InverseTransformPoint(r.bounds.center); Sx += lc.x; Sy += lc.y; Sn++; SxMin = Mathf.Min(SxMin, lc.x); SxMax = Mathf.Max(SxMax, lc.x); }
                    if (best < Rest) { Rest = best; RestWho = who; }
                    return;
                }
                if (best < Min)
                {
                    Min = best; MinWho = who;
                    if (best < Near + 0.01f && Caps < 3) { Caps++; ScreenCapture.CaptureScreenshot(Path.Combine(Main.Dir, "shots", $"kick_{Id}_{Cfg.Replace("@", "_f")}_{Caps}.png")); }
                }
            }
            public void Report()
            {
                bool bad = Math.Min(Min, AimIn) < Near;
                if (Sn > 0) L($"[{Id}] {Cfg}: lens from camera avg x={Sx / Sn * 1000f:F2} y={Sy / Sn * 1000f:F2} mm (x {SxMin * 1000f:F2}..{SxMax * 1000f:F2}, {Sn} frames)");
                L($"[{Id}] {Tracker.NameOf(Id)} {Cfg}: near={Near:F3} aim-in min={AimIn:F4} rest gap={Rest:F4} ({RestWho}) min gap while firing={Min:F4} ({MinWho}) kick={Rest - Min:F4} shots={Shots} {(bad ? "INSIDE" : Min < Near + 0.01f ? "close" : "ok")}");
                Main.Log($"[test] CHECK kick {Tracker.NameOf(Id)} {Cfg}: eye stays outside the sight: {(bad ? "FAIL" : "PASS")}");
            }
        }

        static bool Under(Transform t, string prefix) { for (; t != null; t = t.parent) if (t.name.StartsWith(prefix)) return true; return false; }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            void W(int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            s.Add(("setup", () => { Directory.CreateDirectory(Path.Combine(Main.Dir, "shots")); foreach (var f in Directory.GetFiles(Path.Combine(Main.Dir, "shots"), "kick_*.png")) File.Delete(f); }));
            var onlyIds = Environment.GetEnvironmentVariable("FP_KICK_IDS")?.Split(',').Select(int.Parse).ToHashSet();
            var onlyAtts = Environment.GetEnvironmentVariable("FP_KICK_ATTS")?.Split(',').ToHashSet();
            for (int id0 = 0; id0 <= 37; id0++)
            {
                int id = id0;
                if (Tracker.ItemById(id)?.Weapon == null || (onlyIds != null && !onlyIds.Contains(id))) continue;
                if (!Catalog.CatsFor(id).Contains(Cat.Sight)) continue;
                var cfgs = new List<string> { "factory" };
                cfgs.AddRange(Catalog.For(id, Cat.Sight).Where(a => a != null && !Catalog.IsFactory(a, id) && Optics.Supported(id, a)).Select(a => a.Id));
                if (onlyAtts != null) cfgs = cfgs.Where(onlyAtts.Contains).ToList();
                var fwds = Environment.GetEnvironmentVariable("FP_KICK_FWD");   // 例 0,0.02,0.04：スコープを前へずらす量ごとに測る
                var rep = int.TryParse(Environment.GetEnvironmentVariable("FP_KICK_REP"), out var rp) ? rp : 1;
                if (rep > 1) { var x = new List<string>(); for (int k = 0; k < rep; k++) x.AddRange(cfgs); cfgs = x; }
                if (fwds != null) { var x = new List<string>(); foreach (var c in cfgs) { if (c == "factory") x.Add(c); else foreach (var f in fwds.Split(',')) x.Add(c + "@" + f); } cfgs = x; }
                if (cfgs.Count == 0) continue;
                s.Add(($"add {id}", () =>
                {
                    foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                    if (!Tracker.Held.Any(h => h.Roll.WeaponId == id))
                    {
                        while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                        Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                    }
                    Tracker.ApplyAll();
                }));
                W();
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                }));
                W(2);
                foreach (var cf in cfgs)
                {
                    string cfg = cf;
                    s.Add(($"set {id} {cfg}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Tracker.ApplyAll(); var parts = cfg.Split('@'); Environment.SetEnvironmentVariable("FP_SCOPE_FWD", parts.Length > 1 ? parts[1] : null); if (cfg != "factory") Store.SetForTest(id, Cat.Sight, parts[0]); Tracker.ApplyAll(); }));
                    W(1);
                    if (cfg.Contains('@')) s.Add(($"look {id} {cfg}", () => Probe23.ScopeShots(id, cfg.Split('@')[0], "_f" + cfg.Split('@')[1])));
                    s.Add(($"run {id} {cfg}", () => Start(id, cfg)));
                    W(1);
                    s.Add(($"end {id} {cfg}", () => { _timed.Clear(); var c = _cur; _cur = null; try { Active()?.OnFireReleased(); Active()?.OnAimReleased(); } catch { } c?.Report(); }));
                    W();
                }
                s.Add(($"cleanup {id}", () => { Environment.SetEnvironmentVariable("FP_SCOPE_FWD", null); foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Tracker.ApplyAll(); try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); } catch { } }));
                W();
            }
            return s;
        }

        static void Start(int id, string cfg)
        {
            var dw = Active();
            if (dw == null || !dw.gameObject.name.Contains(Tracker.ItemById(id).Weapon.gameObject.name)) { L($"[{id}] {cfg}: not held ({dw?.name})"); return; }
            var run = new Run { Id = id, Cfg = cfg };
            float t0 = Time.unscaledTime;
            void At(float t, Action a) => _timed.Add((t0 + t, a));
            At(0.0f, () => dw.OnAimPressed());
            _cur = run;
            At(0.6f, () => run.Settled = true);
            At(0.8f, () =>
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(Main.Dir, "shots", $"kickads_{id}_{cfg.Replace("@", "_f")}.png"));
                var cam = Camera.main; if (cam == null) return;
                foreach (var r in dw.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!Under(r.transform, Mount.Prefix)) continue;
                    var b = r.bounds; var c = cam.WorldToViewportPoint(b.center); var f = cam.WorldToViewportPoint(b.center + cam.transform.forward * 0f);
                    // 画面の中央からのずれ（画面の幅・高さの割合）と、カメラから見た左右・上下（mm）
                    var lc = cam.transform.InverseTransformPoint(b.center);
                    L($"[{id}] {cfg} ads '{r.name}': view=({c.x - 0.5f:+0.0000;-0.0000},{c.y - 0.5f:+0.0000;-0.0000}) cam=({lc.x * 1000f:F1},{lc.y * 1000f:F1},{lc.z * 1000f:F1})mm");
                }
            });
            for (int i = 0; i < 5; i++)
            {
                float t = 0.9f + 0.18f * i;
                At(t, () => { var m = dw.SelectedMag; if (m != null && m.AmmoCount < 5) m.AmmoCount = 5; run.Firing = true; run.Shots++; dw.OnFirePressed(); });
                At(t + 0.05f, () => dw.OnFireReleased());
            }
        }
    }
}
