using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FPModOption;
using UnityEngine;
using BallisticWeapon = Il2CppBallistics.Weapon;

namespace FPRarity
{
    // 武器ごとの「表示のダメージ」と「実際に敵に入るダメージ」を比べる（autotest -Scenario dmgaudit）。読むだけ
    //   ゲームは弾が当たったとき、ダメージ = 武器のダメージ × 部位の倍率 × (当たったときの弾の速さ ÷ 武器の最大の弾速)。
    //   弾は空気で遅くなる（速さ v は距離 x で v0・exp(-PreDrag・x)）ので、同じ表示のダメージでも、遅くなりやすい弾は遠いほど弱い。
    //   ここでは、ゲームの当たりの処理を 1 発ずつ呼び（敵の体力は減らさない）、0/10/25/50m での実際のダメージを測る
    public static class DamageAudit
    {
        static void Check(string what, bool ok) => Main.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");

        public static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)> { ("start endless run", () => { Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }) };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("measure damage", Run));
            return s;
        }

        static bool _capture; static float _last;
        static bool ApplyPre(float damage) { if (!_capture) return true; _last = damage; return false; }   // 測るときは敵の体力を減らさない

        static readonly float[] Dists = { 0f, 10f, 25f, 50f };

        static void Run()
        {
            var h = new HarmonyLib.Harmony("fprarity.dmgaudit");
            try { h.Patch(HarmonyLib.AccessTools.Method(typeof(Il2CppBallistics.LivingEntity), "ApplyDamage"), new HarmonyLib.HarmonyMethod(typeof(DamageAudit), nameof(ApplyPre))); }
            catch (Exception e) { Main.Log("[dmg] patch failed " + e.Message); return; }
            try { Measure(); }
            finally { _capture = false; h.UnpatchSelf(); }
        }

        static void Measure()
        {
            var enemy = UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>().FirstOrDefault(e => e.health > 0f);
            var col = enemy?.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).OrderBy(c => Mathf.Abs(c.DamageMultiplier - 1f)).FirstOrDefault();
            if (col == null) { Check("an enemy to measure on", false); return; }
            float hp0 = enemy.health;
            var settings = Il2CppBallistics.BulletHandler.instance?.Settings;
            float air = settings?.AirDensity ?? 0f; bool drag = settings?.useBulletdrag ?? false;
            Main.Log($"[dmg] enemy '{enemy.name}' part '{col.name}' x{col.DamageMultiplier:0.###} hp={hp0} | drag={drag} air={air}");

            // 持っている武器（Awake 済み）で、PreDrag の式（空気の密度 × 0.5 × 断面積 × 抗力係数 ÷ 質量）を確かめる
            var held = Refs.Fps?.GetComponentInChildren<BallisticWeapon>();
            if (held != null)
            {
                float mine = PreDrag(held, air);
                Main.Log($"[dmg] held '{held.name}' PreDrag game={held.PreDrag:0.########} formula={mine:0.########}");
                Check("PreDrag formula matches the game", held.PreDrag > 0f && Mathf.Abs(mine - held.PreDrag) / held.PreDrag < 0.02f);
            }

            var inv = Tracker.Inv;
            var weapons = inv.WeaponData.Weapons;
            var dir = (col.transform.position - Camera.main.transform.position).normalized;
            var csv = new StringBuilder("Id,Name,ShownDamage,Speed,SpeedRand,Mass,Diam,Drag,PreDrag,Pellets,Dmg0,Dmg10,Dmg25,Dmg50,Ratio0,Ratio25,Ratio50\n");
            var rows = new List<(int id, string name, float shown, float[] d)>();
            for (int i = 0; i < weapons.Count; i++)
            {
                var wi = weapons[i];
                var bw = wi.Weapon?.GetComponentInChildren<BallisticWeapon>(true);
                if (bw == null) continue;
                string name; try { name = wi.GetName().Trim(); } catch { name = "?"; }
                float pd = drag ? PreDrag(bw, air) : 0f;
                var got = new float[Dists.Length];
                for (int k = 0; k < Dists.Length; k++)
                {
                    float v = bw.MaxBulletSpeed * Mathf.Exp(-pd * Dists[k]);
                    _last = float.NaN; _capture = true;
                    try { TestMode.BulletHit(bw, col, dir, v); } catch (Exception e) { Main.Log($"[dmg] [{wi.Id}] hit failed {e.InnerException?.Message ?? e.Message}"); }
                    _capture = false;
                    got[k] = _last / Mathf.Max(col.DamageMultiplier, 0.0001f);   // 部位の倍率を除いた、1 発のダメージ
                }
                float shown = bw.MuzzleDamage;
                rows.Add((wi.Id, name, shown, got));
                string R(float x) => shown > 0 ? (x / shown).ToString("0.000") : "";
                csv.AppendLine(string.Join(",", wi.Id, "\"" + name + "\"", F(shown), F(bw.MaxBulletSpeed), F(bw.randomSpeedOffset), F(bw.BulletMass), F(bw.Diameter), F(bw.DragCoefficient),
                    pd.ToString("0.########"), bw.firePellets ? bw.pelletCount.ToString() : "1", F(got[0]), F(got[1]), F(got[2]), F(got[3]), R(got[0]), R(got[2]), R(got[3])));
                Main.Log($"[dmg] [{wi.Id}] {name}: shown {shown:0.#} | speed {bw.MaxBulletSpeed:0}±{bw.randomSpeedOffset:0} mass {bw.BulletMass} diam {bw.Diameter} cd {bw.DragCoefficient} preDrag {pd:0.#####}{(bw.firePellets ? $" pellets {bw.pelletCount}" : "")}" +
                         $" | real 0m {got[0]:0.#} 10m {got[1]:0.#} 25m {got[2]:0.#} 50m {got[3]:0.#} ({R(got[0])} / {R(got[2])} / {R(got[3])} of shown)");
            }
            try { File.WriteAllText(Path.Combine(Main.Dir, "damage_audit.csv"), csv.ToString(), new UTF8Encoding(true)); } catch (Exception e) { Main.Log("[dmg] csv failed " + e.Message); }

            Check("enemy health not changed by the measuring", Mathf.Abs(enemy.health - hp0) < 0.001f);
            Check("every weapon measured", rows.Count > 0 && rows.All(r => !float.IsNaN(r.d[0])));
            // 銃口（0m）では表示どおり（弾の速さが最大のとき 表示 × 1）
            foreach (var r in rows) Check($"[{r.id}] {r.name}: damage at the muzzle = shown ({r.d[0]:0.#} / {r.shown:0.#})", r.shown <= 0 || Mathf.Abs(r.d[0] / r.shown - 1f) < 0.02f);
            // 同じ表示のダメージの武器どうしで、25m での実際のダメージの差
            foreach (var g in rows.GroupBy(r => Mathf.Round(r.shown)).Where(g => g.Count() > 1))
                Main.Log($"[dmg] shown {g.Key}: " + string.Join(" | ", g.Select(r => $"{r.name} 25m {r.d[2]:0.#} 50m {r.d[3]:0.#}")));
        }

        static float PreDrag(BallisticWeapon bw, float air)
        {
            float area = Mathf.PI * Mathf.Pow(bw.Diameter * 0.5f, 2f);
            return bw.BulletMass > 0 ? air * 0.5f * area * bw.DragCoefficient / bw.BulletMass : 0f;
        }

        static string F(float x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }
}
