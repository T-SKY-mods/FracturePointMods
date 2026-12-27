using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using HarmonyLib;
using Il2CppBallistics;
using UnityEngine;
using EnemyHealth = Il2CppEnemyAI.EnemyHealth;

namespace FPCustom
{
    // 調査用（autotest -Dev -Scenario armorpen、FP_AP_NAMES="PD-90,1911 Works,Swiss 751"）：敵の防具を弾が貫くか、貫いたときのダメージ。
    //   特殊部隊を正面に止め、胸（spine_02）の中心へ単発で 10 発（弾の向きを毎発その点へ）。防具ありと、防具の当たり判定を切ったときを比べる
    public static class ArmorPen
    {
        public static void Register() => TestMode.ExternalScenarios["armorpen"] = Steps;

        sealed class Shot
        {
            public string Weapon, Mode; public bool Armor, Body; public float ArmorSpeed, BodySpeed, Start, Dmg = float.NaN, Mult;
            public string End; public bool? MarkShield, MarkPierced; public string MarkKind;
        }
        static readonly Dictionary<IntPtr, Shot> _live = new();
        static readonly List<Shot> _shots = new();
        static string _weapon, _mode;
        static bool _on;
        static float _hp0;
        static readonly List<(float at, Action act)> _timed = new();
        public static void Tick()
        {
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { Main.Log("[apen] timed failed " + e); } }
        }

        // FP_AP_SUPP=1：PD-90 サプレッサーの有無も比べる
        static readonly bool Supp = Environment.GetEnvironmentVariable("FP_AP_SUPP") == "1";
        static readonly string SuppAtt = Environment.GetEnvironmentVariable("FP_AP_ATT");   // 比べる部品（choke など。無ければ PD-90 サプレッサー）
        static List<(string, Action)> Steps()
        {
            var names = (Environment.GetEnvironmentVariable("FP_AP_NAMES") ?? "PD-90,1911 Works,Swiss 751").Split(',').Select(x => x.Trim()).ToList();
            var ids = new List<int>();
            var s = new List<(string, Action)>
            {
                ("weapons", () =>
                {
                    foreach (int i in Enumerable.Range(0, 80).Concat(Enumerable.Range(90001, 9))) { string n = null; try { n = Tracker.NameOf(i); } catch { } if (n != null && names.Contains(n.Trim())) ids.Add(i); }
                    foreach (int i in Enumerable.Range(0, 80).Concat(Enumerable.Range(90001, 9))) if (Tracker.ItemById(i)?.Weapon?.GetComponentInChildren<Il2CppBallistics.Weapon>(true) is { } vb) Main.Log($"[speed] {i};{Tracker.NameOf(i)};{(Catalog.IsPistol(i) ? "sub" : "main")};{vb.MaxBulletSpeed:0};{vb.BulletMass};{vb.MuzzleDamage:0};{(vb.firePellets ? vb.pelletCount : 1)}");
                    Main.Log($"[apen] weapons {string.Join(", ", ids.Select(i => i + " " + Tracker.NameOf(i)))}");
                    foreach (var id in ids)
                    {
                        if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) continue;
                        while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => !ids.Contains(h.Roll.WeaponId)).Roll.WeaponId));
                        Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                    }
                }),
                ("mags", () => { foreach (var id in ids) for (int k = 0; k < 2; k++) Tracker.Inv.AddMag(id); ReloadProbe.FillMags(); }),
                ("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()),
            };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("spawn", () =>
            {
                RapidHit.Invincible();
                foreach (var e in UnityEngine.Object.FindObjectsOfType<EnemyHealth>()) { RapidHit.Freeze(e); e.transform.position += Vector3.down * 200f; }
                GameObject pf = null;
                foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>()) foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs) if (p != null && p.name == "NVG_enemy") pf = p;
                RapidHit._pick = UnityEngine.Object.Instantiate(pf).GetComponentInChildren<EnemyHealth>();
                RapidHit.Place();
                Patch();
                // 防具の材質
                var st = BulletHandler.instance.Settings;
                Main.Log($"[apen] settings: materials={st.useBallisticMaterials} drop={st.useBulletdrop} drag={st.useBulletdrag}");
                foreach (var c in Armor())
                {
                    var bo = c.GetComponent<BallisticObject>();
                    string md = "-";
                    if (bo != null && st.MaterialData != null && bo.MatID >= 0 && bo.MatID < st.MaterialData.Count) { var m = st.MaterialData[bo.MatID]; md = $"'{m.Name}' loss/unit={m.EnergylossPerUnit} spread={m.RndSpread}"; }
                    Main.Log($"[apen] armor '{c.name}' size={c.bounds.size:F3} MatID={(bo != null ? bo.MatID : -1)} {md}");
                }
                if (st.MaterialData != null) for (int i = 0; i < st.MaterialData.Count; i++) Main.Log($"[apen] material {i} '{st.MaterialData[i].Name}' loss/unit={st.MaterialData[i].EnergylossPerUnit}");
            }));
            for (int w = 0; w < (Environment.GetEnvironmentVariable("FP_AP_NAMES") ?? "a,b,c").Split(',').Length; w++)
            {
                int wi = w;
                s.Add(($"equip {w}", () =>
                {
                    if (wi >= ids.Count) return;
                    var pn = Tracker.ItemById(ids[wi]).Weapon.gameObject.name;
                    var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); break; }
                }));
                s.Add(("wait", () => { }));
                s.Add(("wait", () => { }));
                foreach (var mode in Supp ? new[] { "armor", "armor supp", "no armor", "no armor supp" } : new[] { "armor", "no armor" })
                {
                    var md = mode;
                    s.Add(($"fire {w} {mode}", () =>
                    {
                        if (wi >= ids.Count) return;
                        foreach (var c in Armor()) c.enabled = md.StartsWith("armor");
                        if (Supp)
                        {
                            Store.SetForTest(ids[wi], Cat.Muzzle, md.EndsWith("supp") ? SuppAtt ?? (Catalog.IsPistol(ids[wi]) ? "p_pd90_supp" : "pd90_supp") : ""); Tracker.ApplyAll();
                            var abw = RapidHit.Active()?.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
                            Main.Log($"[apen] {Tracker.NameOf(ids[wi])} [{md}] max speed {abw?.MaxBulletSpeed:0.#} muzzle damage {abw?.MuzzleDamage:0.#} (vanilla speed {Tracker.ItemById(ids[wi]).Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true).MaxBulletSpeed:0.#})");
                        }
                        _weapon = Tracker.NameOf(ids[wi]); _mode = md;
                        var dw = RapidHit.Active(); if (dw == null) return;
                        float t0 = Time.unscaledTime;
                        for (int k = 0; k < 10; k++)
                        {
                            float t = t0 + 0.35f * k;
                            _timed.Add((t, () => { var m = dw.SelectedMag; if (m != null && m.AmmoCount < 3) m.AmmoCount = m.MaxAmmoCount; _hp0 = RapidHit._enemy.health; dw.OnFirePressed(); }));
                            _timed.Add((t + 0.05f, () => dw.OnFireReleased()));
                        }
                    }));
                    for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
                }
            }
            s.Add(("report", Report));
            return s;
        }

        static IEnumerable<Collider> Armor() => RapidHit._enemy == null ? Enumerable.Empty<Collider>() : RapidHit._enemy.transform.root.GetComponentsInChildren<Collider>(true).Where(c => c.name.StartsWith("armor"));

        static void Patch()
        {
            if (_on) return; _on = true;
            var h = new HarmonyLib.Harmony("fpcustom.armorpen");
            h.Patch(AccessTools.Method(typeof(BulletHandler), "UpdateBullets"), new HarmonyMethod(typeof(ArmorPen), nameof(Update_Pre)));
            h.Patch(AccessTools.Method(typeof(BulletHandler), "BulletHit"), new HarmonyMethod(typeof(ArmorPen), nameof(Hit_Pre)), new HarmonyMethod(typeof(ArmorPen), nameof(Hit_Post)));
            h.Patch(AccessTools.Method(typeof(BulletHandler), "DeactivateBullet"), new HarmonyMethod(typeof(ArmorPen), nameof(Gone_Pre)));
        }

        static void Update_Pre(BulletHandler __instance)
        {
            if (_mode == null || RapidHit._enemy == null) return;
            var dw = RapidHit.Active(); if (dw == null) return;
            foreach (var b in __instance.Bullets.ToArray())
            {
                if (b == null || _live.ContainsKey(b.Pointer) || b.parentWeapon == null || !b.parentWeapon.transform.IsChildOf(dw.transform.root)) continue;
                var box = RapidHit._enemy.GetComponentsInChildren<LivingEntityCollider>(true).Select(c => c.GetComponent<Collider>()).FirstOrDefault(c => c != null && c.name == "spine_02" && c.enabled && c.gameObject.activeInHierarchy);
                if (box == null) continue;
                var sh = new Shot { Weapon = _weapon, Mode = _mode, Start = b.StartSpeed };
                _live[b.Pointer] = sh; _shots.Add(sh);
                var mag = b.bulletDir.magnitude;
                b.bulletDir = (box.bounds.center - b.bulletPos).normalized * mag;
            }
        }

        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _buf = new(8);
        static Shot _cur;
        static void Hit_Pre(BulletData bullet, LivingEntityCollider hitEntity, Vector3 hitPoint)
        {
            _cur = null;
            if (bullet == null || !_live.TryGetValue(bullet.Pointer, out var sh)) return;
            if (hitEntity == null)
            {
                int n = Physics.OverlapSphereNonAlloc(hitPoint, 0.03f, _buf, ~0, QueryTriggerInteraction.Collide);
                bool armor = false; string what = null;
                for (int i = 0; i < n; i++) if (_buf[i] != null) { what ??= _buf[i].name; if (_buf[i].name.StartsWith("armor")) armor = true; }
                if (armor && !sh.Armor) { sh.Armor = true; sh.ArmorSpeed = bullet.Speed; }
                else if (!armor && sh.End == null) sh.End = what ?? "world";
                return;
            }
            if (RapidHit._enemy == null || hitEntity.ParentLivingEntity?.EnemyHealth?.Pointer != RapidHit._enemy.Pointer || sh.Body) return;
            sh.Body = true; sh.BodySpeed = bullet.Speed; sh.Mult = hitEntity.DamageMultiplier; _cur = sh; _hp0 = RapidHit._enemy.health;
        }
        static void Hit_Post()
        {
            if (_cur == null || RapidHit._enemy == null) return;
            _cur.Dmg = _hp0 - RapidHit._enemy.health; _cur = null;
        }
        // ヒットマーカー MOD の表示（弾が消えるときに、その弾で出た印を読む）
        static readonly Type _mk = Type.GetType("FPHitMarker.Marker, FPHitMarker");
        static object Mk(string n) => _mk == null ? null : (object)AccessTools.Field(_mk, n)?.GetValue(null) ?? AccessTools.Property(_mk, n)?.GetValue(null);
        static void Gone_Pre(BulletData bullet)
        {
            if (bullet == null) return;
            if (_live.TryGetValue(bullet.Pointer, out var sh) && _mk != null && (sh.Armor || sh.Body))
            { sh.MarkShield = (bool)Mk("ArmorShownForTest"); sh.MarkPierced = (bool)Mk("PiercedForTest"); sh.MarkKind = Mk("Last")?.ToString(); }
            _live.Remove(bullet.Pointer);
        }

        static void Report()
        {
            foreach (var g in _shots.GroupBy(x => (x.Weapon, x.Mode)))
            {
                var l = g.ToList();
                int arm = l.Count(x => x.Armor), body = l.Count(x => x.Body), armBody = l.Count(x => x.Armor && x.Body), stopped = l.Count(x => x.Armor && !x.Body);
                var d = l.Where(x => x.Body && !float.IsNaN(x.Dmg)).ToList();
                string avg(Func<Shot, float> f, IEnumerable<Shot> xs) => xs.Any() ? xs.Average(f).ToString("0.0") : "-";
                Main.Log($"[apen] {g.Key.Weapon} [{g.Key.Mode}] shots {l.Count}: armor contact {arm}, body hit {body} (through armor {armBody}), stopped by armor {stopped}; " +
                         $"dmg avg {avg(x => x.Dmg, d)} (through armor {avg(x => x.Dmg, d.Where(x => x.Armor))}); speed start {avg(x => x.Start, l)} at armor {avg(x => x.ArmorSpeed, l.Where(x => x.Armor))} at body {avg(x => x.BodySpeed, d)} (through armor {avg(x => x.BodySpeed, d.Where(x => x.Armor))})");
                foreach (var x in l.Where(x => !x.Body)) Main.Log($"[apen]   {g.Key.Weapon} [{g.Key.Mode}] no body hit: armor={x.Armor} speed at armor {x.ArmorSpeed:0} end {x.End ?? "-"}");
            }
            TestMode.Check($"armor pen: shots recorded ({_shots.Count})", _shots.Count > 20);
            var stp = _shots.Where(x => x.Mode.StartsWith("armor") && x.Armor && !x.Body && x.MarkShield != null).ToList();
            var pierced = _shots.Where(x => x.Mode.StartsWith("armor") && x.Armor && x.Body && x.MarkShield != null).ToList();
            var plain = _shots.Where(x => x.Mode.StartsWith("no armor") && x.Body && x.MarkShield != null).ToList();
            TestMode.Check($"marker: stopped by armor = blue + shield, no slash ({stp.Count(x => x.MarkShield == true && x.MarkPierced == false && x.MarkKind == "Armor")} of {stp.Count})", stp.Count > 0 && stp.All(x => x.MarkShield == true && x.MarkPierced == false && x.MarkKind == "Armor"));
            TestMode.Check($"marker: through armor = body marker + slashed shield ({pierced.Count(x => x.MarkPierced == true && x.MarkKind != "Armor")} of {pierced.Count})", pierced.Count > 0 && pierced.All(x => x.MarkPierced == true && x.MarkKind != "Armor"));
            TestMode.Check($"marker: no armor = no shield ({plain.Count(x => x.MarkShield == false)} of {plain.Count})", plain.Count > 0 && plain.All(x => x.MarkShield == false));
            foreach (var x in stp.Where(x => !(x.MarkShield == true && x.MarkPierced == false && x.MarkKind == "Armor"))) Main.Log($"[apen]   stopped but marker {x.MarkKind} shield={x.MarkShield} slash={x.MarkPierced}: {x.Weapon} speed at armor {x.ArmorSpeed:0} end {x.End ?? "-"}");
            foreach (var x in pierced.Take(3)) Main.Log($"[apen]   pierced marker {x.Weapon}: kind {x.MarkKind} mult {x.Mult}");
        }
    }
}
