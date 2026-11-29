using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppEnemyAI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の試作の確認（autotest -Dev -Scenario botprobe）。屋上（サバイバルの準備中）で:
    //   1. co-op の「相手の体」を作る仕組みで、プレイヤーの体の複製を 1 体出す（見た目・アニメーション・武器）
    //   2. 敵 AI を 2 体出し、片方を味方（Friend）にして撃ち合うか
    public static class BotProbe
    {
        public static void Register() { TestMode.ExternalScenarios["botprobe"] = Steps; }

        static void Log(string m) => Core.Log("[botprobe] " + m);
        static void Safe() { var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) { phm.invincible = true; phm.Health = phm.MaxHealth; } }
        static void Shot(string n) { System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Core.Dir, "shots", "bot_" + n + ".png")); }

        static Il2CppCoop.CoopPuppet.Peer _peer;
        static GameObject _puppet;
        static bool _drive;
        static float _driveT;
        static UnityEngine.AI.NavMeshAgent _navDrive;
        static Vector3 _center;
        static StateController _friend, _foe;
        static EnemyHealth _friendHp, _foeHp;

        // 毎フレーム（テスト中だけ）：複製を円の上で歩かせる
        public static void Tick()
        {
            if (_navDrive != null && _puppet != null)
            {
                try
                {
                    var v = _navDrive.velocity; v.y = 0f;
                    if (v.sqrMagnitude > 0.01f) { var r = Quaternion.LookRotation(v); _peer?.FpsAnimator?.SetView(r, 0f, Mathf.Clamp01(v.magnitude / 3f), v.magnitude > 3.5f, 0f, 0f, false); }
                    else _peer?.FpsAnimator?.SetView(_puppet.transform.rotation, 0f, 0f, false, 0f, 0f, false);
                }
                catch { }
                return;
            }
            if (!_drive || _puppet == null) return;
            try
            {
                _driveT += Time.deltaTime;
                float a = _driveT * 0.5f;
                var pos = _center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 3f;
                var dir = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                var rot = Quaternion.LookRotation(dir);
                _puppet.transform.SetPositionAndRotation(pos, rot);
                _peer?.FpsAnimator?.SetView(rot, 0f, 1f, false, 0f, 0f, false);
            }
            catch (Exception e) { Log("drive failed " + e.Message); _drive = false; }
        }

        static void Face(Vector3 target)
        {
            var fps = Refs.Fps; if (fps == null) return;
            var from = target - (target - fps.transform.position).normalized * 5f;
            from.y = fps.transform.position.y;
            Arena.Teleport(from, target - from);
        }

        static void Describe(GameObject go)
        {
            var comps = go.GetComponentsInChildren<Component>(true).Where(c => c != null).GroupBy(c => c.GetIl2CppType().Name).Select(g => g.Key + (g.Count() > 1 ? "x" + g.Count() : ""));
            Log($"puppet '{go.name}' active={go.activeInHierarchy} layer={LayerMask.LayerToName(go.layer)} children={go.transform.childCount} comps: {string.Join(", ", comps)}");
            var rs = go.GetComponentsInChildren<Renderer>(true);
            Log($"renderers {rs.Length}, enabled {rs.Count(r => r.enabled && r.gameObject.activeInHierarchy)}: {string.Join(", ", rs.Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => r.name).Take(30))}");
        }

        static List<(string, System.Action)> Steps()
        {
            Arena.PrepSeconds = 900f; Arena.KeepStraysForTest = true;
            var s = new List<(string, System.Action)>
            {
                ("loadout", () =>
                {
                    var held = Survival.Held(Refs.Inv);
                    foreach (var type in new[] { WeaponItem.SlotType.Big, WeaponItem.SlotType.Small })
                        foreach (var w in held.Where(h => h.Item.Type == type).Skip(1)) Refs.Bag.MoveWeaponToStash(w.Item);
                }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch (Exception e) { Log("focus failed " + e.Message); } }),
                ("page 2", () => Tablet.SetPage(1)),
                ("wait", () => { }),
                ("wait", () => { }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { }));
            for (int i = 0; i < 16; i++) s.Add(("wait arena", () => { Safe(); }));

            // 1. プレイヤーの体の複製
            s.Add(("puppet create", () =>
            {
                Log($"arena phase {Arena.Now}, coop active {SafeCoop()}");
                var fps = Refs.Fps;
                _center = Arena.RoofStartForTest - Arena.InwardForTest * 6f;
                try
                {
                    try { Il2CppCoop.CoopPuppet.Tick(); } catch (Exception e) { Log("Tick failed: " + e.Message); }
                    Log($"local player after Tick: {Il2CppCoop.CoopPuppet._localPlayer?.name}");
                    if (Il2CppCoop.CoopPuppet._localPlayer == null) Il2CppCoop.CoopPuppet._localPlayer = fps.transform;
                    try { Il2CppCoop.CoopPuppet.RegisterLocalChest(); } catch (Exception e) { Log("RegisterLocalChest failed: " + e.Message); }
                    Log($"local player {Il2CppCoop.CoopPuppet._localPlayer?.name} chest {Il2CppCoop.CoopPuppet._localChest?.name}");
                    _peer = new Il2CppCoop.CoopPuppet.Peer();
                    _peer.Id = 901;
                    _peer.TargetPos = _center;
                    _peer.TargetYaw = 0f;
                    _peer.LastSeen = Time.time;
                    Il2CppCoop.CoopPuppet.CreatePuppet(_peer);
                    _puppet = _peer.Go;
                    Log($"CreatePuppet ok: go={_puppet != null} animator={_peer.Animator != null} fpsAnimator={_peer.FpsAnimator != null} chest={_peer.Chest != null} eyes={_peer.Eyes != null} health={_peer.Health != null}");
                }
                catch (Exception e) { Log("CreatePuppet failed: " + e); }
                if (_puppet != null)
                {
                    _puppet.transform.position = _center;
                    Describe(_puppet);
                }
                Log($"coop active after {SafeCoop()}, CoopGuard.Off {CoopGuard.Off}");
            }));
            s.Add(("coop log hook", () =>
            {
                try
                {
                    var h = new HarmonyLib.Harmony("fpsurvival.botprobe");
                    h.Patch(HarmonyLib.AccessTools.Method(typeof(Il2CppCoop.CoopLog), "Write"), new HarmonyLib.HarmonyMethod(typeof(BotProbe), nameof(CoopLogPre)));
                }
                catch (Exception e) { Log("coop log hook failed " + e.Message); }
            }));
            s.Add(("puppet weapon", () =>
            {
                if (_puppet == null) return;
                try
                {
                    Il2CppCoop.CoopWeapons.Show(_puppet, "AK12_Scriptable");
                    var shown = Il2CppCoop.CoopWeapons.ShownWeapon(_puppet);
                    var rs = _puppet.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => r.name);
                    Log($"Show AK12 → shown {(shown != null ? shown.name : "none")}; visible: {string.Join(", ", rs)}");
                }
                catch (Exception e) { Log("Show failed: " + e); }
                Face(_puppet.transform.position + Vector3.up);
            }));
            s.Add(("shot weapon", () => Shot("puppet_ak")));
            s.Add(("shot effects", () =>
            {
                try
                {
                    Il2CppCoop.CoopWeapons.QueueShotEffects(901, _puppet, "AK12_Scriptable");
                    Il2CppCoop.CoopWeapons.PlayPendingShotEffects(_puppet);
                    Log("shot effects played");
                }
                catch (Exception e) { Log("shot effects failed: " + e); }
                Shot("puppet_fire");
            }));
            s.Add(("nav", () =>
            {
                try
                {
                    var ag = _puppet.AddComponent<UnityEngine.AI.NavMeshAgent>();
                    ag.speed = 5f; ag.angularSpeed = 720f; ag.acceleration = 20f; ag.radius = 0.35f; ag.height = 1.8f;
                    ag.Warp(_puppet.transform.position);
                    var dest = _center + Arena.InwardForTest * -8f;
                    bool ok = ag.SetDestination(dest);
                    Log($"nav agent on mesh {ag.isOnNavMesh}, set dest {ok} to {dest}");
                    _navDrive = ag;
                }
                catch (Exception e) { Log("nav failed: " + e); }
            }));
            s.Add(("nav watch", () => Log($"nav pos {_puppet.transform.position} vel {_navDrive?.velocity.magnitude:0.00} rem {(_navDrive != null && _navDrive.isOnNavMesh ? _navDrive.remainingDistance : -1):0.0}")));
            s.Add(("nav watch", () => { Log($"nav pos {_puppet.transform.position} vel {_navDrive?.velocity.magnitude:0.00}"); Face(_puppet.transform.position + Vector3.up); }));
            s.Add(("nav shot", () => { Shot("puppet_nav"); }));
            s.Add(("nav stop", () => { if (_navDrive != null) { _navDrive.isStopped = true; } _navDrive = null; }));
            // プレイヤーの弾が複製に当たるか
            s.Add(("player aim", () =>
            {
                var sp = _puppet?.GetComponent<Il2CppCoop.CoopDamageSponge>();
                if (sp != null) try { sp.add_OnHit((Il2CppSystem.Action<float>)(System.Action<float>)(d => Log($"puppet OnHit {d:0.0}"))); } catch (Exception e) { Log("add_OnHit failed " + e.Message); }
                var fps = Refs.Fps; var chest = _peer?.Chest;
                if (fps == null || chest == null) return;
                var from = chest.position - _puppet.transform.forward * -6f; from.y = fps.transform.position.y;
                Arena.Teleport(from, chest.position - from);
                Log($"player at {fps.transform.position}, chest {chest.position}");
            }));
            for (int i = 0; i < 3; i++) s.Add(("player fire", () =>
            {
                var dw = Refs.Fps?.GetActiveItem()?.GetComponent<Il2CppDemo.Scripts.Runtime.Item.Weapon>();
                if (dw == null) { Log("no weapon"); return; }
                var m = dw.SelectedMag; if (m != null) m.AmmoCount = m.MaxAmmoCount;
                Refs.Fps.inSafeZone = false;
                dw.OnFirePressed(); dw.OnFireReleased();
                var cam = Camera.main;
                if (cam != null && Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 50f)) Log($"camera ray hits {hit.collider.name} layer {LayerMask.LayerToName(hit.collider.gameObject.layer)} at {hit.distance:0.0}m");
            }));
            s.Add(("player damage", () =>
            {
                var phm = Object.FindObjectOfType<PlayerHealthManager>();
                if (phm == null) return;
                phm.invincible = false; phm.Health = phm.MaxHealth;
                float before = phm.Health;
                try { phm.Damage(20); } catch (Exception e) { Log("Damage failed " + e.Message); }
                Log($"player Damage(20): {before:0} → {phm.Health:0} (max {phm.MaxHealth:0})");
                phm.invincible = true; phm.Health = phm.MaxHealth;
            }));
            s.Add(("ragdoll", () =>
            {
                try
                {
                    Il2CppCoop.CoopRagdolls.SetEnabled(true);
                    Il2CppCoop.CoopRagdolls.Spawn(9001, _puppet, Il2CppCoop.CoopWeapons.ShownWeapon(_puppet), false);
                    _puppet.SetActive(false);
                    Log("ragdoll spawned");
                }
                catch (Exception e) { Log("ragdoll failed: " + e); }
            }));
            s.Add(("ragdoll shot", () => { var c = Arena.RoofStartForTest; Shot("puppet_dead"); }));
            s.Add(("end", () => { _drive = false; Log("done"); }));
            return s;
        }

        static void CoopLogPre(string msg) { Log("[coop] " + msg); }
        static string SafeCoop() { try { return Il2CppCoop.Coop.Active.ToString(); } catch (Exception e) { return "err " + e.Message; } }
    }
}
