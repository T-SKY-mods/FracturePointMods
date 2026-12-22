using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // autotest -Dev -Scenario newatt1222：PD-90 サプレッサー（全武器）と GL-CORE ストック（全対応武器）の横の絵と、効果の確認（拠点）
    public static class NewAtt1222
    {
        public static void Register() => TestMode.ExternalScenarios["newatt1222"] = Steps;
        static void Check(string what, bool ok) => Main.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.003f * Mathf.Max(1f, Mathf.Abs(b));
        static string Shots => Path.Combine(Main.Dir, "shots");
        static float _walk, _sprint, _crouch, _ergo;
        const int Ak12 = 2, M1911 = 25, Pd90 = 34;

        static (float w, float s, float c) Speeds() { var m = Refs.Fps._movementComponent.movementSettings; return (m.walking.velocity, m.sprinting.velocity, m.crouching.velocity); }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(Shots); foreach (var f in Directory.GetFiles(Shots, "na_*.png")) File.Delete(f); }) };
            int supp = 0, stock = 0;
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                if (!Catalog.Eligible(wi)) continue;
                int id = wi.Id; bool pistol = Catalog.IsPistol(id); string sid = pistol ? "p_pd90_supp" : "pd90_supp";
                void Shot(string name, Cat cat, string att) => s.Add(($"{name} {id}", () =>
                {
                    Store.SetForTest(id, cat, att);
                    Preview.Render(id); Preview.Save(Path.Combine(Shots, $"na_{name}_{id:00}.png"));
                    Store.SetForTest(id, cat, null);
                }));
                if (Catalog.CatsFor(id).Contains(Cat.Muzzle) && Catalog.For(id, Cat.Muzzle).Any(a => a.Id == sid)) { Shot("supp", Cat.Muzzle, sid); supp++; }
                if (id == Pd90) Shot("kk", Cat.Muzzle, "suppressor");
                if (Catalog.CatsFor(id).Contains(Cat.Stock) && Catalog.For(id, Cat.Stock).Any(a => a.Id == "stock_glcore")) { Shot("glcore", Cat.Stock, "stock_glcore"); stock++; }
            }
            s.Add(("main only", () => Check("GL-CORE never offered on a handgun", !Tracker.Inv.WeaponData.Weapons.ToArray().Any(w => Catalog.IsPistol(w.Id) && Catalog.For(w.Id, Cat.Stock).Any(a => a.Id == "stock_glcore")))));
            s.Add(("counts", () =>
            {
                Main.Log($"[na] suppressor on {supp} weapons, GL-CORE on {stock}");
                Check($"GL-CORE on every weapon with a stock row ({stock})", stock == RifleStocks.Fits.Count);
                Check("PD-90: factory muzzle = PD-90 suppressor, sound untouched", Catalog.IsFactory(Store.Equipped(Pd90, Cat.Muzzle), Pd90) && Store.Equipped(Pd90, Cat.Muzzle)?.Id == "pd90_supp" && Sound.DonorFor(Pd90) == null);
                foreach (var id in new[] { "pd90_supp", "p_pd90_supp", "stock_glcore" }) { var a = Catalog.Get(id); Main.Log($"[na] {a.Name(true)} / {a.Name(false)}: {string.Join(", ", a.Effects.Select(e => $"{e.Stat} {e.Value:+0;-0}"))} | {string.Join(", ", a.Notes.Select(n => n.Ja + " / " + n.En))}"); }
            }));
            EffectTest.HoldForLab(s, Ak12);
            s.Add(("none", () => { foreach (var c in Catalog.CatsFor(Ak12)) Store.SetForTest(Ak12, c, ""); Tracker.ApplyAll(); }));
            s.Add(("wait", () => { }));
            s.Add(("base", () => { (_walk, _sprint, _crouch) = Speeds(); _ergo = AdsSpeed.ErgoOf(Active()); Store.SetForTest(Ak12, Cat.Stock, "stock_glcore"); Tracker.ApplyAll(); }));
            s.Add(("wait", () => { }));
            s.Add(("glcore check", () =>
            {
                var (w, sp, c) = Speeds(); float e = AdsSpeed.ErgoOf(Active());
                Check($"GL-CORE: sprint x{sp / _sprint:0.000}, walk x{w / _walk:0.000}, crouch x{c / _crouch:0.000}, ergo {_ergo:0.#} -> {e:0.#}", Near(sp / _sprint, 1.05f) && Near(w, _walk) && Near(c, _crouch) && Near(e, _ergo + 5f));
                Store.SetForTest(Ak12, Cat.Stock, "stock_prs"); Tracker.ApplyAll();
            }));
            s.Add(("wait", () => { }));
            s.Add(("prs check", () => { var (w, sp, _) = Speeds(); Check($"PRS still -10% for walk and sprint (x{w / _walk:0.000}, x{sp / _sprint:0.000})", Near(w / _walk, 0.9f) && Near(sp / _sprint, 0.9f)); Store.SetForTest(Ak12, Cat.Stock, ""); Tracker.ApplyAll(); }));
            s.Add(("wait", () => { }));
            s.Add(("removed check", () => { var (w, sp, _) = Speeds(); Check($"removed: speeds back (x{w / _walk:0.000}, x{sp / _sprint:0.000})", Near(w, _walk) && Near(sp, _sprint)); }));
            s.Add(("supp on", () =>
            {
                var dw = Active(); var bw = dw.GetComponentInChildren<Il2CppBallistics.Weapon>(true); float v0 = bw.MaxBulletSpeed, d0 = bw.MuzzleDamage, a0 = dw.customAlertDistance;
                Store.SetForTest(Ak12, Cat.Muzzle, "pd90_supp"); Tracker.ApplyAll(); Tracker.ApplyAll();
                Check($"PD-90 suppressor: speed {v0:0} -> {bw.MaxBulletSpeed:0}, damage {d0:0.#} -> {bw.MuzzleDamage:0.#}, alert {a0} -> {dw.customAlertDistance}, weak flash {!Effects.FlashShownForTest(dw)}",
                    Near(bw.MaxBulletSpeed, v0 * Effects.PenSpeed) && Near(bw.MuzzleDamage, d0 + Effects.PenDamage) && Near(dw.customAlertDistance, a0) && !Effects.FlashShownForTest(dw));
            }));
            s.Add(("points", () =>
            {
                Store.SetForTest(Ak12, Cat.Muzzle, ""); float c0 = Effects.PointsForTest(Ak12, FPModOption.WeaponStat.Control), e0 = Effects.PointsForTest(Ak12, FPModOption.WeaponStat.Ergo);
                Store.SetForTest(Ak12, Cat.Muzzle, "pd90_supp"); float c1 = Effects.PointsForTest(Ak12, FPModOption.WeaponStat.Control);
                Check($"PD-90 suppressor: control {c0:0.#} -> {c1:0.#}", Near(c1, c0 - 5f));
                Store.SetForTest(Ak12, Cat.Sight, "holo"); float e1 = Effects.PointsForTest(Ak12, FPModOption.WeaponStat.Ergo) - Catalog.Get("holo").Effects.Where(e => e.Stat == FPModOption.WeaponStat.Ergo).Sum(e => e.Value);
                Store.SetForTest(Ak12, Cat.Sight, "");
                Check($"no sight: ergo {e1:0.#} -> {e0:0.#}", Near(e0, e1 + 6f));
                Main.Log($"[na] PD-90 itself: base damage {Tracker.ItemById(Pd90).Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true).MuzzleDamage:0.#}, factory suppressor {Effects.DamageAdd(Pd90):0.#}, control {Effects.PointsForTest(Pd90, FPModOption.WeaponStat.Control):0.#}");
                Main.Log("[na] no-sight bonus on: " + string.Join(", ", Tracker.Inv.WeaponData.Weapons.ToArray().Where(w => Catalog.Eligible(w) && Catalog.NoSightOk(w.Id)).Select(w => Tracker.NameOf(w.Id))));
                Main.Log("[na] not on: " + string.Join(", ", Tracker.Inv.WeaponData.Weapons.ToArray().Where(w => !Catalog.Eligible(w) || !Catalog.NoSightOk(w.Id)).Select(w => Tracker.NameOf(w.Id))));
            }));
            s.Add(("same sound", () =>
            {
                string Clips(int id, string att)
                {
                    var wp = Tracker.ItemById(id).Weapon.gameObject; var go = UnityEngine.Object.Instantiate(wp.GetComponent<DemoWeapon>().gameObject, Vector3.down * 500f, Quaternion.identity); go.SetActive(false);
                    var dw = go.GetComponent<DemoWeapon>(); Store.SetForTest(id, Cat.Muzzle, att); Sound.Apply(dw, wp.GetComponent<DemoWeapon>(), id); Store.SetForTest(id, Cat.Muzzle, null);
                    var l = new List<string>(); if (dw.fireClips != null) for (int i = 0; i < dw.fireClips.Count; i++) l.Add(dw.fireClips[i]?.name ?? "null");
                    UnityEngine.Object.Destroy(go); return string.Join(",", l);
                }
                foreach (var (id, a, b) in new[] { (Ak12, "suppressor", "pd90_supp"), (36, "suppressor", "pd90_supp"), (M1911, "p_suppressor", "p_pd90_supp") })
                { var x = Clips(id, a); var y = Clips(id, b); Check($"{Tracker.NameOf(id)}: same shot sound as the suppressor ({y})", x == y && x.Length > 0 && x != Clips(id, "")); }
                Store.SetForTest(Ak12, Cat.Muzzle, "pd90_supp"); Tracker.ApplyAll();
            }));
            s.Add(("wait", () => { }));
            s.Add(("hip shot", () => ScreenCapture.CaptureScreenshot(Path.Combine(Shots, "na_hip_ak12.png"))));
            s.Add(("supp off", () =>
            {
                Store.SetForTest(Ak12, Cat.Muzzle, ""); Tracker.ApplyAll();
                var bw = Active().GetComponentInChildren<Il2CppBallistics.Weapon>(true); var pb = Tracker.ItemById(Ak12).Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
                Check($"removed: speed back to {bw.MaxBulletSpeed:0}", Near(bw.MaxBulletSpeed, pb.MaxBulletSpeed));
            }));
            return s;
        }
    }
}
