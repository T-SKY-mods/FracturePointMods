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
        public static void Register() => TestMode.ExternalScenarios["sightline"] = Steps;
        static string Env(string k, string d) => Environment.GetEnvironmentVariable(k) ?? d;
        static string V(Vector3 v) => FormattableString.Invariant($"{v.x:F5} {v.y:F5} {v.z:F5}");

        public static void Tick()
        {
            Sample();
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { Main.Log("[sight] step failed " + e.Message); } }
        }
        // Update の始め＝前のフレームで描いたままの姿勢（構えの層・Stance が動かし終えた後）で測る。LateUpdate はまだ途中の姿勢
        static void Sample()
        {
            if (!_rec) return;
            var dw = Weapons.Active(); var cam = Camera.main; if (dw == null || cam == null) return;
            var r = dw.transform; var ra = dw._recoilAnimation;
            Main.Log($"[sight] {_cfg} t {FormattableString.Invariant($"{Time.unscaledTime - _t0:F3}")} n {_shots} eye {V(r.InverseTransformPoint(cam.transform.position))} fwd {V(r.InverseTransformDirection(cam.transform.forward))} up {V(r.InverseTransformDirection(cam.transform.up))} pitch {FormattableString.Invariant($"{Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x):F3}")} yaw {FormattableString.Invariant($"{cam.transform.eulerAngles.y:F3}")} rot {(ra != null ? V(ra.OutRot) : "-")} loc {(ra != null ? V(ra.OutLoc) : "-")} shake {(dw._fpsCameraController != null ? V(dw._fpsCameraController._cameraShake) : "-")} look {FormattableString.Invariant($"{Refs.Fps._playerInput.y:F3}")}");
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
