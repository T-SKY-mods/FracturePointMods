using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 調査用（autotest -Dev -Scenario sightline）：構えたときの目の位置と向きを、銃の座標で毎フレーム記録する（止まった時 → 連射 → 戻り）。
    //   前後のアイアンサイトとの合い方は research/flux/sight.py が模型と合わせて計算する。
    //   FP_SG_IDS=銃の番号、FP_SG_ATTS=none,p_flux_stock、FP_SG_SHOTS=連射の数（0 = 止まった時だけ）
    public static class SightLineLab
    {
        static readonly List<(float at, Action act)> _timed = new();
        static string _cfg; static bool _rec; static float _t0; static int _shots;
        public static void Register() { TestMode.ExternalScenarios["sightline"] = Steps; TestMode.ExternalScenarios["reloadaim"] = ReloadAim; TestMode.ExternalScenarios["viewbob"] = ViewBob; TestMode.ExternalScenarios["reloadcam"] = ReloadCam; }
        // リロードのカメラの揺れが、リロードの終わりからどれだけ後まで残るか（構えない）。old＝直す前。FP_RC_IDS
        static bool _rc; static Vector3 _rc0; static float _rcNext; static float _rcEnd, _rcLast, _rcMax; static readonly Dictionary<string, float> _rcTail = new();
        static List<(string, Action)> ReloadCam()
        {
            var s = new List<(string, Action)>(); void W(int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            foreach (var id in Env("FP_RC_IDS", "0,90009,23").Split(',').Select(int.Parse))
            {
                Hold(s, id, W); s.Add(("mags", () => { for (int k = 0; k < 2; k++) Tracker.Inv.AddMag(id); }));
                foreach (var k in Env("FP_RC_MODES", "e,t").Split(',')) foreach (var v in new[] { "none", "old", "fast" })
                {
                    s.Add(("set", () => { ReloadSpeed.CamOffForTest = v == "old"; foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); if (v != "none") Store.SetForTest(id, Cat.Mag, Catalog.IsPistol(id) ? "p_fast_mag" : "fast_mag"); Tracker.ApplyAll(); }));
                    s.Add(($"reload {id} {k} {v}", () => { var m = Weapons.Active().SelectedMag; ReloadProbe.FillMags(); m.AmmoCount = k == "e" ? 0 : m.MaxAmmoCount / 2; _t0 = Time.time; _rcEnd = _rcLast = -1f; _rcMax = 0f; _rcNext = 0f; _rc = true; Refs.Fps.OnReload(); })); W(4);
                    s.Add(("report", () =>
                    {
                        _rc = false; ReloadSpeed.CamOffForTest = false; float tail = _rcLast - _rcEnd; _rcTail[$"{id}{k}{v}"] = tail; Main.Log(FormattableString.Invariant($"[rc] {id} {k} {v}: action ends {_rcEnd:F2}s, camera still at {_rcLast:F2}s (tail {tail:F2}s), largest {_rcMax:F1} deg"));
                        if (v == "fast") TestMode.Check(FormattableString.Invariant($"reloadcam {id} {k}: camera tail vanilla {_rcTail[$"{id}{k}none"]:F2}s, fast before {_rcTail[$"{id}{k}old"]:F2}s, fast now {tail:F2}s"), _rcEnd > 0f && _rcMax > 0.5f && tail <= Mathf.Max(0.1f, _rcTail[$"{id}{k}none"]) + 0.08f);
                    }));
                }
            }
            return s;
        }
        static void RcTick()
        {
            if (!_rc) return; float t = Time.time - _t0; if (t > 0.3f && _rcEnd < 0f && Refs.Fps._actionState != Il2CppDemo.Scripts.Runtime.Character.FPSActionState.PlayingAnimation) _rcEnd = t;
            // 実際のカメラの向き（体と視線の値を除いた分）。始める前の向きとの差が 0.3 度を超えていた最後の時刻
            var cam = Camera.main; var c = Weapons.Active()?._fpsCameraController; if (cam == null || c == null) return;
            var e = (Quaternion.Inverse(Refs.Fps.transform.rotation) * cam.transform.rotation).eulerAngles; var v = new Vector3(Mathf.DeltaAngle(Refs.Fps._playerInput.y, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z));
            if (t < 0.02f) _rc0 = v; float a = (v - _rc0).magnitude; _rcMax = Mathf.Max(_rcMax, a); if (a > 0.3f) _rcLast = t;
            if (t >= _rcNext) { _rcNext = t + 0.1f; var q = c._activeCameraAnimation.rotation; Main.Log(FormattableString.Invariant($"[rcraw] {t:F2} cam {a:F2} play {c._animationPlayback:F2}/{c._animationLength:F2} stop {c._isStoppingCameraAnimation} q {q.x:F3} {q.y:F3} {q.z:F3} {q.w:F3}")); }
        }
        // 歩いたときの視点の揺れ：体から見たカメラの高さ・左右と、視線の値からの傾き（腰だめ・構え）。nosway: = 効果を切った FLUX
        static bool _walk, _bob, _side;
        static List<(string, Action)> ViewBob()
        {
            var s = new List<(string, Action)>(); void W(int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            foreach (var id in Env("FP_SG_IDS", "23").Split(',').Select(int.Parse))
            {
                Hold(s, id, W);
                foreach (var att in new[] { "none", "nosway:p_flux_stock", "p_flux_stock" })
                {
                    s.Add(($"set {id} {att}", () => { Effects.NoSwayOn = !att.StartsWith("nosway:"); foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Store.SetForTest(id, Cat.Sight, ""); if (att != "none") Store.SetForTest(id, Cat.Stock, "p_flux_stock"); Tracker.ApplyAll(); })); W(1);
                    foreach (var (aim, mode) in new[] { (false, "fwd"), (false, "side"), (true, "fwd"), (true, "side"), (true, "fire") })
                    {
                        var c = $"{id}_{att.Replace(":p_flux_stock", "").Replace("p_", "").Replace("_stock", "")}_{(aim ? "aim" : "hip")}_{mode}";
                        s.Add(("walk " + c, () => { if (aim) Refs.Fps.OnAim(true); _cfg = c; _t0 = Time.unscaledTime; _bob = true; _walk = mode != "fire"; _side = mode == "side";
                            if (mode == "fire") for (int i = 0; i < 4; i++) { _timed.Add((_t0 + 1.1f + i * 0.4f, () => { var m = Weapons.Active().SelectedMag; if (m != null) m.AmmoCount = m.MaxAmmoCount; Refs.Fps.inSafeZone = false; Weapons.Active().OnFirePressed(); })); _timed.Add((_t0 + 1.2f + i * 0.4f, () => Weapons.Active().OnFireReleased())); } })); W(2);
                        s.Add(("stop", () => { _walk = _bob = false; Refs.Fps._movementComponent._inputDirection = Vector2.zero; if (aim) Refs.Fps.OnAim(Refs.Fps.toggleAim); Refs.Fps.transform.Rotate(0f, 180f, 0f); })); W(1);
                    }
                }
            }
            return s;
        }
        static void Bob()
        {
            if (_walk && Refs.Fps?._movementComponent is { } mv) mv._inputDirection = _side ? new Vector2((int)((Time.unscaledTime - _t0) / 0.6f) % 2 == 0 ? 1f : -1f, 0f) : new Vector2(0f, 1f);
            var dw = Weapons.Active(); var cam = Camera.main; if (!_bob || dw == null || cam == null || Time.unscaledTime - _t0 < 1f) return;
            var r = Refs.Fps.transform; var c = cam.transform; var e = (Quaternion.Inverse(r.rotation) * c.rotation).eulerAngles;
            Main.Log($"[bob] {_cfg} pos {V(r.InverseTransformPoint(c.position))} rot {V(new Vector3(Mathf.DeltaAngle(Refs.Fps._playerInput.y, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z)))} gun {V(c.InverseTransformPoint(dw.transform.position))} shake {(dw._fpsCameraController != null ? V(dw._fpsCameraController._cameraShake) : "0 0 0")} at {V(r.position)}");
        }
        // 撃ち切り（e）・弾を残して（t）リロードし、終わった直後に構える。銃と目の位置が構えの形に落ち着くまでの時間を測る（FP_SG_IDS、FP_SG_ATTS は + でつなぐ）
        static bool _wait; static string _raCfg;
        static List<(string, Action)> ReloadAim()
        {
            var s = new List<(string, Action)>(); void W(int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            var dir = Path.Combine(Main.Dir, "shots"); s.Add(("setup", () => { Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir, "ra_*.png")) File.Delete(f); }));
            foreach (var id in Env("FP_SG_IDS", "23").Split(',').Select(int.Parse))
            {
                Hold(s, id, W);
                s.Add(("mags", () => { for (int k = 0; k < 2; k++) Tracker.Inv.AddMag(id); ReloadProbe.FillMags(); }));
                foreach (var att0 in (Catalog.IsPistol(id) ? Env("FP_SG_ATTS", "none,p_flux_stock") : Env("FP_RA_MAIN", "old:fast_mag,fast_mag")).Split(','))
                {
                    bool old = att0.StartsWith("old:"); var att = old ? att0.Substring(4) : att0;
                    s.Add(($"set {id} {att}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Stance.HurryOn = !old; if (Catalog.IsPistol(id)) Store.SetForTest(id, Cat.Sight, ""); if (att != "none") foreach (var a in att.Split('+')) Store.SetForTest(id, Catalog.Get(a).Cat, a); Tracker.ApplyAll(); })); W(1);
                    foreach (var k in Env("FP_RA_MODES", "e").Split(','))
                    {
                        s.Add(($"reload {id} {att} {k}", () =>
                        {
                            var dw = Weapons.Active(); if (dw == null || Weapons.IdOf(dw) != id) { Main.Log($"[test] CHECK reloadaim {id}: held: FAIL"); return; }
                            var m = dw.SelectedMag; m.AmmoCount = k == "e" ? 0 : m.MaxAmmoCount / 2; ReloadProbe.FillMags(); m.AmmoCount = k == "e" ? 0 : m.MaxAmmoCount / 2;
                            _raCfg = $"{id}{(old ? "old" : "")}_{att.Replace("p_", "").Replace("_stock", "")}_{k}"; _cfg = "ra " + _raCfg; _t0 = Time.unscaledTime; _shots = 0; _wait = true; Refs.Fps.OnReload();
                            Main.Log($"[sight] {_cfg} reload, state {Refs.Fps._actionState}");
                        }));
                        W(3);
                        s.Add(("down", () => { _wait = _rec = false; Refs.Fps.OnAim(Refs.Fps.toggleAim); }));
                    }
                }
            }
            return s;
        }
        static void AfterReload()
        {
            if (!_wait || Refs.Fps == null || Time.unscaledTime - _t0 < 0.3f || Refs.Fps._actionState == Il2CppDemo.Scripts.Runtime.Character.FPSActionState.PlayingAnimation) return;
            _wait = false; float len = Time.unscaledTime - _t0; _t0 = Time.unscaledTime; _rec = true; Refs.Fps.OnAim(true);
            Main.Log($"[sight] {_cfg} ended after {len:F2}s, aim now"); var dir = Path.Combine(Main.Dir, "shots"); var c = _raCfg;
            foreach (var t in new[] { 0.3f, 0.6f, 0.9f, 1.5f }) _timed.Add((_t0 + t, () => ScreenCapture.CaptureScreenshot(Path.Combine(dir, FormattableString.Invariant($"ra_{c}_{t:F1}.png")))));
        }
        static void Hold(List<(string, Action)> s, int id, Action<int> W)
        {
            s.Add(($"add {id}", () =>
            {
                foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                for (int guard = 0; guard < 4 && Tracker.Held.Any(h => h.Roll.WeaponId != id); guard++) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                Main.Log($"[sight] add {id}: {Tracker.Inv.AddWeapon(Tracker.ItemById(id))}");
            })); W(1);
            s.Add(($"equip {id}", () =>
            {
                var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                Main.Log($"[sight] {id} not in hands");
            })); W(2);
        }
        static string Env(string k, string d) => Environment.GetEnvironmentVariable(k) ?? d;
        static string V(Vector3 v) => FormattableString.Invariant($"{v.x:F5} {v.y:F5} {v.z:F5}");

        public static void Tick()
        {
            Sample(); AfterReload(); Bob(); RcTick();
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { Main.Log("[sight] step failed " + e.Message); } }
        }
        // Update の始め＝前のフレームで描いたままの姿勢（構えの層・Stance が動かし終えた後）で測る。LateUpdate はまだ途中の姿勢
        static void Sample()
        {
            if (!_rec) return;
            var dw = Weapons.Active(); var cam = Camera.main; if (dw == null || cam == null) return;
            var r = dw.transform; var ra = dw._recoilAnimation;
            Main.Log($"[sight] {_cfg} t {FormattableString.Invariant($"{Time.unscaledTime - _t0:F3}")} n {_shots} eye {V(r.InverseTransformPoint(cam.transform.position))} fwd {V(r.InverseTransformDirection(cam.transform.forward))} up {V(r.InverseTransformDirection(cam.transform.up))} pitch {FormattableString.Invariant($"{Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x):F3}")} yaw {FormattableString.Invariant($"{cam.transform.eulerAngles.y:F3}")} rot {(ra != null ? V(ra.OutRot) : "-")} loc {(ra != null ? V(ra.OutLoc) : "-")} shake {(dw._fpsCameraController != null ? V(dw._fpsCameraController._cameraShake) : "-")} {Stance.HoldForTest} look {FormattableString.Invariant($"{Refs.Fps._playerInput.y:F3}")}");
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); void W(int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            var dir = Path.Combine(Main.Dir, "shots"); int shots = int.Parse(Env("FP_SG_SHOTS", "8"));
            s.Add(("setup", () => { Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir, "sg_*.png")) File.Delete(f); }));
            foreach (var id in Env("FP_SG_IDS", "1,5,6,7,8,9,13,22,23,24,25,37").Split(',').Select(int.Parse))
            {
                var atts = Catalog.IsPistol(id) ? Env("FP_SG_ATTS", "none,p_flux_stock").Split(',') : new[] { "none" };
                s.Add(($"add {id}", () =>
                {
                    foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    // 持てる数は少ない（ハンドガンの枠は 1 つ）：前の銃を保管庫へ戻してから足す
                    for (int guard = 0; guard < 4 && Tracker.Held.Any(h => h.Roll.WeaponId != id); guard++) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                    Main.Log($"[sight] add {id}: {Tracker.Inv.AddWeapon(Tracker.ItemById(id))}, held {string.Join(",", Tracker.Held.Select(h => h.Roll.WeaponId))}");
                }));
                W(1);
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                    Main.Log($"[sight] {id} not in hands");
                }));
                W(2);
                foreach (var att0 in atts)
                { bool old = att0.StartsWith("old:"); var att = old ? att0.Substring(4) : att0;   // old: = SightReturn を切って同じ銃で比べる
                    s.Add(($"set {id} {att}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); if (Catalog.IsPistol(id)) Store.SetForTest(id, Cat.Sight, ""); if (att != "none") Store.SetForTest(id, Cat.Stock, att); SightReturn.On = !old; Tracker.ApplyAll(); }));
                    W(1);
                    s.Add(($"run {id} {att}", () => Run(id, (old ? "old_" : "") + att, shots, dir)));
                    W(2);
                }
            }
            return s;
        }

        static void Run(int id, string att, int shots, string dir)
        {
            var dw = Weapons.Active(); var fps = Refs.Fps;
            if (dw == null || Weapons.IdOf(dw) != id) { Main.Log($"[test] CHECK sightline {id}: held: FAIL"); return; }
            _cfg = $"{id} {att}"; _t0 = Time.unscaledTime; _shots = 0;
            void At(float t, Action a) => _timed.Add((_t0 + t, a));
            void Cap(string n) => ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"sg_{id:00}_{att}_{n}.png"));
            bool safe = fps.inSafeZone, consume = fps.consumeAmmo; float step = Mathf.Max(0.11f, 60f / Mathf.Max(60f, dw.fireRate));
            Main.Log($"[sight] {_cfg} start rate {dw.fireRate:F0} step {step:F3} root {dw.name}");
            fps.OnAim(true);
            At(1.05f, () => { _rec = true; Cap("0"); }); At(1.15f, () => _rec = false);
            float t0 = 1.2f;
            if (shots > 0)
            {
                At(t0, () => { _rec = true; var m = dw.SelectedMag; if (m != null) m.AmmoCount = m.MaxAmmoCount; fps.inSafeZone = false; fps.consumeAmmo = true; });
                for (int i = 0; i < shots; i++) { At(t0 + 0.02f + step * i, () => { _shots++; dw.OnFirePressed(); }); At(t0 + 0.02f + step * i + 0.05f, () => dw.OnFireReleased()); }
                At(t0 + step * (shots - 1) + 0.01f, () => Cap("fire"));
                t0 += step * shots;
                At(t0 + 0.5f, () => { _rec = false; fps.inSafeZone = safe; fps.consumeAmmo = consume; });
                t0 += 0.5f;
            }
            At(t0 + 0.05f, () => fps.OnAim(fps.toggleAim));
        }
    }
}
