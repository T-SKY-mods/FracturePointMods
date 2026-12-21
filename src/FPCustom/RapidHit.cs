using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using HarmonyLib;
using Il2CppBallistics;
using EnemyHealth = Il2CppEnemyAI.EnemyHealth;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 調査用（autotest -Dev -Scenario rapidhit、FP_RH_ID=34、FP_RH_DIST=10）：連射した弾が、敵に当たるはずなのに当たらないことがあるか。
    //   エンドレスで敵を1人止めて正面に置き、構えて連射する。弾を1発ずつ追い、
    //   弾が動いた区間（前の位置 → 今の位置）が敵の当たり判定を通ったのに当たりの処理が来なかった弾を数え、その区間に何があったかを記録する
    public static class RapidHit
    {
        public static void Register() { TestMode.ExternalScenarios["rapidhit"] = Steps; TestMode.ExternalScenarios["rapidcov"] = CovSteps; TestMode.ExternalScenarios["rapidaim"] = AimSteps; }

        // 敵の種類ごと（ゲームの敵データの元の形を1体ずつ出す）：見えている体のうち当たり判定に入る割合
        static List<(string, Action)> CovSteps()
        {
            var s = new List<(string, Action)> { ("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()) };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            var prefabs = new List<GameObject>();
            s.Add(("collect", () =>
            {
                Invincible();
                foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>())
                    foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs) if (p != null && !prefabs.Any(x => x.name == p.name)) { prefabs.Add(p); Main.Log($"[rhit] prefab {e.type} '{p.name}'"); }
                foreach (var le in Resources.FindObjectsOfTypeAll<LivingEntity>()) if (le.Boss && !le.gameObject.scene.IsValid() && !prefabs.Any(x => x.name == le.gameObject.name)) { prefabs.Add(le.gameObject); Main.Log($"[rhit] boss prefab '{le.gameObject.name}' {le.BossName}"); }
                // 今いる敵は止めて遠ざける（邪魔にならないよう）
                foreach (var e in UnityEngine.Object.FindObjectsOfType<EnemyHealth>()) { Freeze(e); e.transform.position += Vector3.down * 200f; }
            }));
            for (int k = 0; k < 12; k++)
            {
                int kk = k;
                s.Add(($"spawn {k}", () =>
                {
                    if (kk >= prefabs.Count) return;
                    var go = UnityEngine.Object.Instantiate(prefabs[kk]);
                    _pick = go.GetComponentInChildren<EnemyHealth>();
                    if (_pick == null) { Main.Log($"[rhit] '{prefabs[kk].name}' has no EnemyHealth"); return; }
                    Place();
                }));
                s.Add(("wait", () => { }));
                s.Add(($"cov {k}", () =>
                {
                    if (kk >= prefabs.Count || _pick == null) return;
                    Coverage(prefabs[kk].name);
                    UnityEngine.Object.Destroy(_pick.transform.root.gameObject); _pick = null;
                }));
            }
            return s;
        }

        // 実際の弾で確かめる（rapidaim、FP_RH_PREFAB=NVG_enemy など）：1発ごとに、見えている体の点がその弾の線上（10m）に来るよう敵を置き直す（反動に関係なく「照準が体の上」）
        static List<(string, Action)> AimSteps()
        {
            var want = Environment.GetEnvironmentVariable("FP_RH_PREFAB") ?? "NVG_enemy";
            int id = Id;
            var s = new List<(string, Action)>
            {
                ($"add {id}", () =>
                {
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                    Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                }),
                ("mags", () => { for (int k = 0; k < 3; k++) Tracker.Inv.AddMag(id); ReloadProbe.FillMags(); }),
                ("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()),
            };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("equip + spawn", () =>
            {
                Invincible();
                foreach (var e in UnityEngine.Object.FindObjectsOfType<EnemyHealth>()) { Freeze(e); e.transform.position += Vector3.down * 200f; }
                var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                var inst = Refs.Fps.InstantiatedWeapons;
                for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); break; }
                GameObject pf = null;
                foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>()) foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs) if (p != null && p.name == want) pf = p;
                if (pf == null) foreach (var le in Resources.FindObjectsOfTypeAll<LivingEntity>()) if (le.Boss && le.BossName == want) pf = le.gameObject;
                if (pf == null) { TestMode.Check($"prefab '{want}'", false); return; }
                _pick = UnityEngine.Object.Instantiate(pf).GetComponentInChildren<EnemyHealth>();
                Place();
            }));
            s.Add(("wait", () => { }));
            s.Add(("wait", () => { }));
            s.Add(("coverage", () => Coverage(want)));
            s.Add(("fire", () => { _aim = true; Fire(); }));
            for (int i = 0; i < 10; i++) s.Add(("wait", () => { }));
            s.Add(("report", AimReport));
            return s;
        }
        static bool _aim;
        static int _ti;
        // 新しい弾が見つかったとき：次の狙う点がその弾の線上に来るよう、敵を置き直す
        static string PointBox => Environment.GetEnvironmentVariable("FP_RH_POINT");
        static void AimAt(Track t, BulletData b)
        {
            if (!_aim || _enemy == null) return;
            Vector3 wp;
            if (!string.IsNullOrEmpty(PointBox))
            {
                // 一点集中：当たり判定の箱の中心（毎発いまの位置）
                var box = _boxes.FirstOrDefault(c => c != null && c.name == PointBox && c.enabled && c.gameObject.activeInHierarchy);
                if (box == null) return;
                wp = box.bounds.center; t.Target = PointBox + " center"; t.Predicted = "hit";
            }
            else
            {
                if (_targets.Count == 0) return;
                var tg = _targets[(_ti++ * 7) % _targets.Count];   // 体じゅうに散らす
                t.Target = tg.where; t.Predicted = tg.predicted;
                wp = _enemy.transform.TransformPoint(tg.local);
            }
            // 敵は動かさず、弾の向きをその点へ（照準をその点に合わせたのと同じ。反動・ばらつきは入らない）
            var mag = b.bulletDir.magnitude;
            var nd = (wp - b.bulletPos).normalized;
            b.bulletDir = nd * mag;
            t.Dir = nd; t.Start = b.bulletPos;
        }
        static int _dmgCount; static float _dmgSum;
        static void Damage_Pre(LivingEntity __instance, float damage)
        {
            if (!_on || _enemy == null || __instance == null) return;
            if (__instance.EnemyHealth == null || __instance.EnemyHealth.Pointer != _enemy.Pointer) return;
            _dmgCount++; _dmgSum += damage;
        }
        static void AimReport()
        {
            if (!string.IsNullOrEmpty(PointBox))
            {
                var mine = _all.Where(t => t.Target != null).ToList();
                int h1 = mine.Count(t => t.Hit);
                Main.Log($"[rhit] aim point '{PointBox}': {mine.Count} bullets, hit {h1}, damage applied {_dmgCount} times, total {_dmgSum:0.0}, enemy health now {_enemy?.health:0}");
                foreach (var t in mine) Main.Log($"[rhit] aim point: #{t.N} hit={t.Hit} part={t.HitPart} enemy-side dmg={t.Dmg:0.0} -> {t.HpAfter:0.0}, hit-box side dmg={t.LeDmg:0.0}");
                int dmgHits = mine.Count(t => t.Hit && t.Dmg > 0f);
                TestMode.Check($"one point '{PointBox}': enemy health drops on every hit ({dmgHits} of {h1})", h1 > 0 && dmgHits == h1);
                foreach (var t in mine.Where(t => !t.Hit)) Main.Log($"[rhit] aim point: miss #{t.N} -> {t.HitPart ?? "nothing"} | crossed {(t.Crossed ? t.CrossPart + " path " + t.Blocker : "no")} upd={t.Updates}");
                Main.Log($"[rhit] aim point: armor hits {_armorHits}, blue marker on {_armorBlue}");
                if (_marker != null) TestMode.Check($"hit marker: blue on every armor hit ({_armorBlue} of {_armorHits})", _armorBlue == _armorHits);
                TestMode.Check($"one point '{PointBox}': all {mine.Count} bullets hit ({h1})", mine.Count >= 45 && h1 == mine.Count);
                TestMode.Check($"one point '{PointBox}': damage on every hit ({_dmgCount} of {h1})", h1 > 0 && _dmgCount >= h1);
                return;
            }
            var rows = _all.Where(t => t.Target != null).ToList();
            int hit = rows.Count(t => t.Hit);
            Main.Log($"[rhit] aim: {rows.Count} bullets aimed at the visible body, hit {hit} ({100f * hit / Mathf.Max(1, rows.Count):0.0}%)");
            foreach (var g in rows.GroupBy(t => t.Hit ? "hit" : t.HitPart == null ? "nothing (passed through)" : "stopped by " + t.HitPart.Split('@')[0]).OrderByDescending(g => g.Count()))
                Main.Log($"[rhit] aim:   {g.Key}: {g.Count()} (predicted {string.Join(", ", g.GroupBy(x => x.Predicted).Select(x => x.Key + " x" + x.Count()))})");
            foreach (var t in rows.Where(t => !t.Hit).Take(25)) Main.Log($"[rhit] aim:   miss #{t.N} at '{t.Target}' predicted {t.Predicted} -> {t.HitPart ?? "nothing"} | crossed {(t.Crossed ? t.CrossPart + "@" + t.CrossAt.ToString("0.00") + " path " + t.Blocker : "no")} upd={t.Updates}");
            int cr = rows.Count(t => t.Crossed), crHit = rows.Count(t => t.Crossed && t.Hit);
            Main.Log($"[rhit] aim: crossed a hit box {cr}, of those hit {crHit}");
            int agree = rows.Count(t => (t.Predicted == "hit") == t.Hit);
            Main.Log($"[rhit] aim: prediction agrees on {agree}/{rows.Count}");
            TestMode.Check($"aim: every bullet aimed at the visible body hits ({hit}/{rows.Count})", rows.Count > 0 && hit == rows.Count);
        }

        internal static void Freeze(EnemyHealth e)
        {
            foreach (var mb in e.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var n = mb.GetIl2CppType().Name;
                if (n == "StateController" || n == "EnemyAnimation" || n.Contains("NavMesh") || n == "EnemyShooting" || n == "AIShooting") mb.enabled = false;
            }
            var agent = e.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (agent != null) agent.enabled = false;
        }

        sealed class Track
        {
            public int N; public Vector3 Start, Dir; public float Born;
            public bool Hit, Gone, Crossed; public string HitPart, CrossPart, Blocker, EndWhy;
            public int Updates; public float CrossAt = -1f; public string Target, Predicted; public float Dmg = float.NaN, LeDmg, HpAfter;
        }
        static readonly Dictionary<IntPtr, Track> _t = new();
        static readonly List<Track> _all = new();
        static bool _on;
        internal static EnemyHealth _enemy;
        static List<Collider> _boxes = new();
        static int _frameUpdates, _maxQueue;
        static readonly List<(float at, Action act)> _timed = new();

        public static void Tick()
        {
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { Main.Log("[rhit] timed failed " + e); } }
        }

        internal static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static int Id => int.TryParse(Environment.GetEnvironmentVariable("FP_RH_ID"), out var v) ? v : 34;
        static float Dist => float.TryParse(Environment.GetEnvironmentVariable("FP_RH_DIST"), out var v) ? v : 10f;

        static List<(string, Action)> Steps()
        {
            int id = Id;
            var s = new List<(string, Action)>
            {
                ($"add {id}", () =>
                {
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                    Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                }),
                ("mags", () => { for (int k = 0; k < 3; k++) Tracker.Inv.AddMag(id); ReloadProbe.FillMags(); }),
                ("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()),
            };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("equip", () =>
            {
                Invincible();
                var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                var inst = Refs.Fps.InstantiatedWeapons;
                for (int i = 0; i < inst.Count; i++)
                    if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
            }));
            s.Add(("wait", () => { }));
            s.Add(("wait", () => { }));
            s.Add(("place enemy", Place));
            s.Add(("wait", () => { }));
            s.Add(("coverage", () => Coverage("idle")));
            s.Add(("fire", Fire));
            for (int i = 0; i < 6; i++) s.Add(("wait", () => { }));
            s.Add(("report", Report));
            return s;
        }

        internal static void Invincible() { try { var p = UnityEngine.Object.FindObjectsOfType<LivingEntity>().FirstOrDefault(e => e.PlayerHealthManager != null); if (p != null) p.PlayerHealthManager.invincible = true; } catch { } }

        internal static EnemyHealth _pick;   // 決めた敵（無ければいちばん近い敵）
        internal static void Place()
        {
            var cam = Camera.main.transform;
            var all = UnityEngine.Object.FindObjectsOfType<EnemyHealth>().Where(e => e.health > 0f).ToList();
            foreach (var e in all) Main.Log($"[rhit] enemy '{e.name}' type={e.enemyType} hp={e.health} armor={(e.Armor != null ? e.Armor.name : "-")} boxes={e.GetComponentsInChildren<LivingEntityCollider>(true).Count}");
            _enemy = _pick != null ? _pick : all.OrderBy(e => (e.transform.position - cam.position).sqrMagnitude).FirstOrDefault();
            if (_enemy == null) { TestMode.Check("an enemy to shoot", false); return; }
            // 動かない・撃たない（当たりの体は動きのまま）。倒れないよう体力を多く
            foreach (var mb in _enemy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var n = mb.GetIl2CppType().Name;
                if (n == "StateController" || n == "EnemyAnimation" || n.Contains("NavMesh") || n == "EnemyShooting" || n == "AIShooting") mb.enabled = false;
            }
            var agent = _enemy.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (agent != null) agent.enabled = false;
            _enemy.health = 100000f;   // 敵側の体力（倒れるかを決める）だけ多く。当たり判定側はそのまま
            // （当たり判定側の LivingEntity.Health を大きくすると、ゲームが差を一度に入れてしまうので触らない）
            // 正面に障害物が無い向き・距離を選ぶ（目の高さの水平線上。敵の胸が目の高さに来るよう、足を目の 1.35m 下に）
            var fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            float clear = Clear(cam.position, fwd);
            if (clear < Dist + 1.5f && !_placedOnce)
            {
                for (int k = 1; k < 8 && clear < Dist + 1.5f; k++)
                {
                    var f2 = Quaternion.Euler(0f, 45f * k, 0f) * fwd; float c2 = Clear(cam.position, f2);
                    if (c2 > clear) { Refs.Fps.transform.rotation = Quaternion.LookRotation(f2, Vector3.up) ; fwd = f2; clear = c2; }
                }
            }
            _placedOnce = true;
            float dist = Mathf.Min(Dist, clear - 1.5f);
            var pos = cam.position + fwd * dist; pos.y = cam.position.y - 1.35f;
            foreach (var gh in Physics.RaycastAll(pos + Vector3.up * 1.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
                if (gh.collider.GetComponentInParent<EnemyHealth>() == null) { pos.y = gh.point.y; break; }
            Main.Log($"[rhit] clear {clear:0.0}m ahead, enemy at {dist:0.0}m");
            var rot = Quaternion.LookRotation(-fwd, Vector3.up);
            if (_enemy.puppet != null) _enemy.puppet.Teleport(pos, rot, true); else _enemy.transform.SetPositionAndRotation(pos, rot);
            _enemy.transform.SetPositionAndRotation(pos, rot);
            _boxes = _enemy.GetComponentsInChildren<LivingEntityCollider>(true).Select(c => c.GetComponent<Collider>()).Where(c => c != null).ToList();
            foreach (var c in _enemy.GetComponentsInChildren<Collider>(true))
                Main.Log($"[rhit]   collider '{c.name}' {c.GetIl2CppType().Name} layer={LayerMask.LayerToName(c.gameObject.layer)} trig={c.isTrigger} en={c.enabled && c.gameObject.activeInHierarchy} entity={(c.GetComponent<LivingEntityCollider>() != null ? "x" + c.GetComponent<LivingEntityCollider>().DamageMultiplier : "-")}");
            string Path(Transform t) { var p = t.name; for (var a = t.parent; a != null; a = a.parent) p = a.name + "/" + p; return p; }
            Main.Log($"[rhit]   EnemyHealth at '{Path(_enemy.transform)}', Armor field = {(_enemy.Armor != null ? Path(_enemy.Armor.transform) : "null")}");
            foreach (var c in _enemy.transform.root.GetComponentsInChildren<Collider>(true))
                if (c.name.StartsWith("armor")) { Main.Log($"[rhit]   armor collider path '{Path(c.transform)}' layer={LayerMask.LayerToName(c.gameObject.layer)} comps=[{string.Join(",", c.GetComponents<Component>().Select(x => x.GetIl2CppType().Name))}]"); break; }
            foreach (var c in _enemy.GetComponentsInChildren<Collider>(true))
                if (c.name.StartsWith("armor"))
                {
                    var comps = string.Join(",", c.GetComponents<Component>().Select(x => x.GetIl2CppType().Name));
                    var par = c.transform.parent != null ? c.transform.parent.name : "-";
                    Main.Log($"[rhit]   armor collider '{c.name}' parent '{par}' layer={LayerMask.LayerToName(c.gameObject.layer)} comps=[{comps}] size={c.bounds.size:F2}");
                }
            Main.Log($"[rhit] placed '{_enemy.name}' at {Dist}m, {_boxes.Count} hit boxes; cam y={cam.position.y:0.00} ground y={pos.y:0.00}");
        }

        // 見えている敵の体（描画の形）を狙った線のうち、ゲームの弾の判定（HitMask の層、手前から最初の物）で敵の当たり判定に入らない割合。
        //   入らない線は、最初に何に当たるか（敵の銃・ほかの物・何にも当たらない＝すき間）で分ける
        static readonly List<(Vector3 local, string where, string predicted)> _targets = new();
        static void Coverage(string tag)
        {
            _targets.Clear();
            if (_enemy == null) return;
            var cam = Camera.main; var dw = Active();
            var bw = dw?.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
            int mask = bw != null ? bw.HitMask.value : ~0;
            var temp = new List<GameObject>();
            var vis = new List<Collider>();
            try
            {
                foreach (var r in _enemy.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || r.TryCast<ParticleSystemRenderer>() != null) continue;
                    Mesh m = null;
                    var sk = r.TryCast<SkinnedMeshRenderer>();
                    if (sk != null) { m = new Mesh(); sk.BakeMesh(m, true); }
                    else { var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) m = mf.sharedMesh; }
                    if (m == null) { Main.Log($"[rhit] cov: skip renderer '{r.name}' (mesh not readable)"); continue; }
                    var go = new GameObject("FPC_cov_" + r.name); go.layer = 31; temp.Add(go);
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    if (sk == null) go.transform.localScale = r.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m; vis.Add(mc);
                }
                var b = _enemy.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                var cp = cam.transform.position;
                var right = Vector3.Cross(Vector3.up, (b.center - cp).normalized).normalized;
                int onBody = 0, ok = 0; var why = new Dictionary<string, int>(); var gapAt = new Dictionary<string, int>();
                const int NX = 24, NY = 48;
                for (int ix = 0; ix < NX; ix++)
                    for (int iy = 0; iy < NY; iy++)
                    {
                        var p = b.center + right * ((ix + 0.5f) / NX - 0.5f) * Mathf.Max(b.size.x, b.size.z) * 1.2f + Vector3.up * ((iy + 0.5f) / NY - 0.5f) * b.size.y;
                        var ray = new Ray(cp, (p - cp).normalized);
                        float dv = float.MaxValue; Collider vc = null;
                        foreach (var c in vis) if (c.Raycast(ray, out var vh, 200f) && vh.distance < dv) { dv = vh.distance; vc = c; }
                        if (vc == null) continue;
                        var hits = Physics.RaycastAll(ray, dv + 1.0f, mask).Where(h => h.collider.gameObject.layer != 31).OrderBy(h => h.distance).ToList();
                        // プレイヤー自身の物は飛ばす
                        hits = hits.Where(h => h.collider.GetComponentInParent<LivingEntity>()?.PlayerHealthManager == null && !h.collider.transform.IsChildOf(Refs.Fps.transform)).ToList();
                        if (hits.Count > 0 && hits[0].distance < dv - 0.3f && hits[0].collider.GetComponentInParent<EnemyHealth>()?.Pointer != _enemy.Pointer && !hits[0].collider.transform.IsChildOf(_enemy.transform)) continue;   // 手前の物に隠れて見えない所
                        onBody++;
                        var first = hits.FirstOrDefault();
                        var lec = first.collider != null ? first.collider.GetComponent<LivingEntityCollider>() : null;
                        var vp = ray.GetPoint(dv);
                        _targets.Add((_enemy.transform.InverseTransformPoint(vp), vc.name.Replace("FPC_cov_", "") + " h" + ((p.y - b.min.y) / b.size.y).ToString("0.0"), lec != null ? "hit" : first.collider == null ? "gap" : first.collider.name));
                        if (lec != null) { ok++; continue; }
                        string k = first.collider == null ? "nothing (gap)" : $"{first.collider.name} [{LayerMask.LayerToName(first.collider.gameObject.layer)}]";
                        why[k] = why.TryGetValue(k, out var n) ? n + 1 : 1;
                        if (first.collider == null) { var key = vc.name.Replace("FPC_cov_", "") + " h" + ((p.y - b.min.y) / b.size.y).ToString("0.0"); gapAt[key] = gapAt.TryGetValue(key, out var g) ? g + 1 : 1; }
                    }
                Main.Log($"[rhit] cov {tag}: enemy '{_enemy.name}' mask={mask:X} rays on the visible body {onBody}, register {ok} ({100f * ok / Mathf.Max(1, onBody):0.0}%)");
                foreach (var kv in why.OrderByDescending(x => x.Value)) Main.Log($"[rhit] cov {tag}:   no damage: {kv.Key} x{kv.Value}");
                foreach (var kv in gapAt.OrderByDescending(x => x.Value).Take(12)) Main.Log($"[rhit] cov {tag}:   gap on '{kv.Key}' x{kv.Value}");
                TestMode.Check($"cov {tag}: rays on the visible enemy that register ({100f * ok / Mathf.Max(1, onBody):0.0}%)", onBody > 0 && ok >= onBody * 0.97f);
            }
            finally { foreach (var g in temp) UnityEngine.Object.Destroy(g); }
        }

        static bool _placedOnce;
        static float Clear(Vector3 from, Vector3 dir)
        {
            float best = 60f;
            foreach (var h in Physics.RaycastAll(from, dir, 60f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInParent<EnemyHealth>() == null && h.collider.GetComponentInParent<LivingEntity>()?.PlayerHealthManager == null && h.distance < best) best = h.distance;
            foreach (var y in new[] { -1.2f, -0.6f })   // 胸・足元の高さも空いていること
                foreach (var h in Physics.RaycastAll(from + Vector3.up * y, dir, 60f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.GetComponentInParent<EnemyHealth>() == null && h.collider.GetComponentInParent<LivingEntity>()?.PlayerHealthManager == null && h.distance < best) best = h.distance;
            return best;
        }

        static void Fire()
        {
            var dw = Active();
            if (dw == null || _enemy == null) { TestMode.Check("weapon and enemy ready", false); return; }
            var h = new HarmonyLib.Harmony("fpcustom.rapidhit");
            h.Patch(AccessTools.Method(typeof(BulletHandler), "UpdateBullets"), new HarmonyMethod(typeof(RapidHit), nameof(Update_Pre)), new HarmonyMethod(typeof(RapidHit), nameof(Update_Post)));
            h.Patch(AccessTools.Method(typeof(BulletHandler), "BulletHit"), new HarmonyMethod(typeof(RapidHit), nameof(Hit_Pre)), new HarmonyMethod(typeof(RapidHit), nameof(Hit_Post)));
            h.Patch(AccessTools.Method(typeof(BulletHandler), "DeactivateBullet"), new HarmonyMethod(typeof(RapidHit), nameof(Gone_Pre)));
            _on = true;
            Main.Log($"[rhit] holding {dw.gameObject.name}; MaxBulletUpdatesPerFrame={BulletHandler.instance.MaxBulletUpdatesPerFrame} visualToReal={BulletHandler.instance.VisualBulletToRealBulletMovementTime}");
            float t0 = Time.unscaledTime;
            _timed.Add((t0, () => dw.OnAimPressed()));
            _timed.Add((t0 + 0.9f, () => { Place(); }));
            int bursts = _aim && string.IsNullOrEmpty(PointBox) ? 4 : 1;
            for (int k = 0; k < bursts; k++)
            {
                float tb = t0 + 1.0f + 2.6f * k;
                _timed.Add((tb, () => { var m = dw.SelectedMag; if (m != null) m.AmmoCount = m.MaxAmmoCount; dw.OnFirePressed(); }));
                _timed.Add((tb + (string.IsNullOrEmpty(PointBox) ? 2.0f : 4.5f), () => dw.OnFireReleased()));   // 一点集中は 1 マガジン（50 発）撃ち切る
            }
            h.Patch(AccessTools.Method(typeof(LivingEntity), "ApplyDamage"), new HarmonyMethod(typeof(RapidHit), nameof(Damage_Pre)));
            _timed.Add((t0 + 1.0f + 2.6f * bursts + 5.0f, () => { _on = false; h.UnpatchSelf(); }));
        }

        static void Update_Pre(BulletHandler __instance)
        {
            if (!_on) return;
            try
            {
                var arr = __instance.Bullets.ToArray();
                _maxQueue = Math.Max(_maxQueue, arr.Length);
                foreach (var b in arr)
                {
                    if (b == null || _t.ContainsKey(b.Pointer)) continue;
                    var t = new Track { N = _all.Count + 1, Start = b.LastPos, Dir = b.bulletDir.normalized, Born = Time.time };
                    // 生まれたとき、弾の線と敵の当たり判定の近さ（いちばん近い箱の中心まで）
                    float md = float.MaxValue; string mn = "-";
                    foreach (var c in _boxes) { if (c == null) continue; var w = c.bounds.center - t.Start; var dd = Vector3.Cross(t.Dir, w).magnitude; if (dd < md) { md = dd; mn = c.name; } }
                    t.EndWhy = $"aimOff {md:0.00}m from {mn}";
                    _t[b.Pointer] = t; _all.Add(t);
                    if (b.parentWeapon != null && Active() != null && b.parentWeapon.transform.IsChildOf(Active().transform.root)) AimAt(t, b);
                }
                foreach (var b in arr) if (b != null && _t.TryGetValue(b.Pointer, out var t)) { _seg[b.Pointer] = b.bulletPos; }
            }
            catch (Exception e) { Main.Log("[rhit] pre " + e.Message); }
        }
        static readonly Dictionary<IntPtr, Vector3> _seg = new();

        static void Update_Post(BulletHandler __instance)
        {
            if (!_on) return;
            try
            {
                foreach (var b in __instance.Bullets.ToArray())
                {
                    if (b == null || !_t.TryGetValue(b.Pointer, out var t) || !_seg.TryGetValue(b.Pointer, out var from)) continue;
                    var to = b.bulletPos;
                    if ((to - from).sqrMagnitude < 1e-8f) continue;
                    t.Updates++;
                    Cross(t, from, to);
                    _seg[b.Pointer] = to;
                }
            }
            catch (Exception e) { Main.Log("[rhit] post " + e.Message); }
        }

        // 区間が敵の当たり判定を通ったか。通ったなら、そこまでに何にぶつかるか（ゲームと同じく全部の層・トリガーなし）
        static void Cross(Track t, Vector3 from, Vector3 to)
        {
            if (t.Crossed) return;
            var d = to - from; float len = d.magnitude; var ray = new Ray(from, d / len);
            float best = float.MaxValue; Collider bc = null;
            foreach (var c in _boxes) if (c != null && c.enabled && c.gameObject.activeInHierarchy && c.Raycast(ray, out var h, len) && h.distance < best) { best = h.distance; bc = c; }
            if (bc == null) return;
            t.Crossed = true; t.CrossPart = bc.name; t.CrossAt = Vector3.Distance(t.Start, from) + best;
            var hits = Physics.RaycastAll(ray, best + 0.01f, ~0, QueryTriggerInteraction.Collide).OrderBy(x => x.distance).Take(4)
                .Select(x => $"{x.collider.name}[{LayerMask.LayerToName(x.collider.gameObject.layer)}{(x.collider.isTrigger ? ",trig" : "")}]@{x.distance:0.00}");
            t.Blocker = string.Join(" ", hits);
        }

        static void Hit_Pre(BulletData bullet, LivingEntityCollider hitEntity, Vector3 hitPoint)
        {
            if (!_on || bullet == null || !_t.TryGetValue(bullet.Pointer, out var t)) return;
            _mk0 = MarkerCount();
            if (hitEntity != null) { t.Hit = true; t.HitPart = hitEntity.name; _hpBefore = _enemy != null ? _enemy.health : 0f; _leBefore = hitEntity.ParentLivingEntity != null ? hitEntity.ParentLivingEntity.Health : 0f; return; }
            var near = Physics.OverlapSphere(hitPoint, 0.02f, ~0, QueryTriggerInteraction.Collide);
            t.HitPart = $"world {string.Join("/", near.Take(2).Select(c => c.name))}@{Vector3.Distance(t.Start, hitPoint):0.0}m";
        }
        static float _hpBefore, _leBefore;
        // ヒットマーカーmod（あれば）の表示回数と最後の種類
        static readonly Type _marker = Type.GetType("FPHitMarker.Marker, FPHitMarker");
        static int MarkerCount() { try { return (int)(_marker?.GetProperty("ShownForTest")?.GetValue(null) ?? _marker?.GetField("ShownForTest")?.GetValue(null) ?? -1); } catch { return -1; } }
        static string MarkerLast() { try { return (_marker?.GetProperty("Last")?.GetValue(null) ?? _marker?.GetField("Last")?.GetValue(null))?.ToString(); } catch { return null; } }
        static int _mk0;
        static int _armorHits, _armorBlue;
        static void Hit_Post(BulletData bullet, LivingEntityCollider hitEntity)
        {
            if (_on && bullet != null && hitEntity == null && _t.TryGetValue(bullet.Pointer, out var ta) && ta.HitPart != null && ta.HitPart.StartsWith("world armor"))
            {
                _armorHits++;
                bool blue = MarkerCount() == _mk0 + 1 && MarkerLast() == "Armor";
                if (blue) _armorBlue++;
                ta.HitPart += blue ? " [blue marker]" : $" [marker: count {_mk0}->{MarkerCount()} last {MarkerLast()}]";
            }
            if (!_on || bullet == null || hitEntity == null || _enemy == null || !_t.TryGetValue(bullet.Pointer, out var t)) return;
            var le = hitEntity.ParentLivingEntity;
            t.Dmg = _hpBefore - _enemy.health; t.LeDmg = le != null ? _leBefore - le.Health : 0f;
            t.HpAfter = _enemy.health;
        }
        static void Gone_Pre(BulletData bullet)
        {
            if (!_on || bullet == null || !_t.TryGetValue(bullet.Pointer, out var t)) return;
            t.Gone = true; t.EndWhy += $" end {Vector3.Distance(t.Start, bullet.bulletPos):0.0}m";
            _t.Remove(bullet.Pointer); _seg.Remove(bullet.Pointer);   // 同じアドレスが次の弾に使われることがある
        }

        static void Report()
        {
            int crossed = _all.Count(t => t.Crossed), hit = _all.Count(t => t.Hit), lost = _all.Count(t => t.Crossed && !t.Hit), extra = _all.Count(t => t.Hit && !t.Crossed);
            foreach (var t in _all)
                Main.Log($"[rhit] #{t.N} start={t.Start:F2} dir={t.Dir:F3} upd={t.Updates} crossed={(t.Crossed ? t.CrossPart + "@" + t.CrossAt.ToString("0.00") : "no")} hit={(t.Hit ? t.HitPart : "NO " + t.HitPart)} end={t.EndWhy ?? "-"}{(t.Crossed && !t.Hit ? " | path: " + t.Blocker : "")}");
            Main.Log($"[rhit] bullets {_all.Count}, on the enemy's hit boxes {crossed}, hit {hit}, LOST {lost}, hit without crossing {extra}, max queue {_maxQueue}");
            TestMode.Check($"bullets fired ({_all.Count})", _all.Count >= 10);
            TestMode.Check($"every bullet that crosses the enemy's hit boxes hits ({lost} lost of {crossed})", crossed > 0 && lost == 0);
        }
    }
}
