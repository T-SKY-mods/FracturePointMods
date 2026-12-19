using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 走っているボットに弾が当たるか（autotest -Dev -Scenario botrun）：
    //   敵 1 体だけで開始 → 敵を倒れないようにして、プレイヤーの正面 8m に置く
    //   → 立ったままの敵を 6 秒撃つ → 左右に走らせて 12 秒撃つ（本物の弾、のぞき込みで 0.2 秒ごとに 1 発）
    //   → 弾がボットの当たりに届いた数・体力が減った数を、立っているときと走っているときで比べる
    public static class BotRunTest
    {
        public static void Register() { TestMode.ExternalScenarios["botrun"] = Steps; }
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Log(string m) => Core.Log("[botrun] " + m);
        static void Shot(string n) { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", "botrun_" + n + ".png")); }

        static Bot _e; static float _firing, _nextTap; static bool _held;
        static int _cdN; static float _pitchSign = -1f, _errSum; static int _errN, _flips;
        static int _fires0, _aimed0, _bullet0, _taken0, _lost0;
        static readonly Vector3 PlayerAt = new(5f, 0f, 0f), A = new(-1.5f, 0f, -5f), B = new(-1.5f, 0f, 5f), Stand = new(-1.5f, 0f, 0f);

        public static void Tick()
        {
            if (_firing <= 0f || _e == null) return;
            _firing -= Time.deltaTime;
            var fps = Refs.Fps; var cam = Camera.main;
            if (fps == null || cam == null) return;
            var full = _e.Chest - cam.transform.position;
            var to = full; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) fps.transform.rotation = Quaternion.LookRotation(to);
            // 上下も胸へ（前は左右だけで、カメラは水平のまま＝胸より 0.4 m 上の頭の高さを撃っていた）
            if (Environment.GetEnvironmentVariable("FP_BOTRUN_OLDAIM") != "1")
            {
                float want = Mathf.Atan2(full.y, to.magnitude) * Mathf.Rad2Deg;              // 上が正
                float now = 90f - Vector3.Angle(cam.transform.forward, Vector3.up);
                float err = want - now;
                try
                {
                    // ゲームの見る角度（_playerInput.y、下が正のはず）に胸への角度をそのまま入れる。数フレームで向きが合わなければ符号を逆に
                    var pi = fps._playerInput;
                    if (_errN > 3 && Mathf.Abs(err) > 10f && _flips < 1) { _pitchSign = -_pitchSign; _flips++; }
                    pi.y = want * _pitchSign;
                    fps._playerInput = pi;
                    _errSum += Mathf.Abs(err); _errN++;
                }
                catch (Exception e) { if (_errN == 0) { Log("pitch aim failed: " + e.Message); _errN = 1; } }
            }
            try { var mag = Weapons.Active()?.SelectedMag; if (mag != null && mag.AmmoCount < 3) mag.AmmoCount = mag.MaxAmmoCount; } catch { }
            if (_held) { try { Weapons.Active()?.OnFireReleased(); } catch { } _held = false; }
            else if (Time.time >= _nextTap) { _nextTap = Time.time + 0.2f; try { Weapons.Active()?.OnFirePressed(); } catch { } _held = true; }
            if (_firing <= 0f) { try { Weapons.Active()?.OnFireReleased(); } catch { } _held = false; }
        }

        // 見た目の体を狙ったら当たりに当たる割合（頭・胴と腕・脚）
        static readonly int[] _cn = new int[3], _ch = new int[3];
        static void Cover(string tag)
        {
            if (_e == null) return;
            var (n, h) = _e.CoverageForTest(Camera.main, 300);
            for (int i = 0; i < 3; i++) { _cn[i] += n[i]; _ch[i] += h[i]; }
            string P(int a, int b) => b > 0 ? $"{100f * a / b:0}%" : "-";
            Log($"coverage {tag} (old boxes {Bot.OldBox}): aim at the visible body and hit a hitbox: head {P(h[0], n[0])} ({n[0]}), body+arms {P(h[1], n[1])} ({n[1]}), legs {P(h[2], n[2])} ({n[2]}), all {P(h.Sum(), n.Sum())}");
            if (tag == "running 2")
            {
                int an = _cn.Sum(), ah = _ch.Sum();
                Check($"aiming at the visible body hits a hitbox ({P(ah, an)} of {an} points; head {P(_ch[0], _cn[0])}, body {P(_ch[1], _cn[1])}, legs {P(_ch[2], _cn[2])})", an >= 100 && ah * 100 >= an * 85);
            }
        }

        // 弾の当たり調べ（ゲームの弾は CoopRagdolls.Raycast / RaycastAll で当たりを探す）：何に当たったか数える
        static readonly Dictionary<string, int> _rayHits = new();
        static bool _probeOn;
        static void InstallProbe()
        {
            var h = new HarmonyLib.Harmony("fpsurvival.test.botrun.ray");
            var ty = typeof(Il2CppCoop.CoopRagdolls);
            foreach (var m in ty.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                if (m.Name == "RaycastAll" && m.GetParameters().Length == 3) h.Patch(m, null, new HarmonyLib.HarmonyMethod(typeof(BotRunTest), nameof(RayAllPost)));
            }
            Log("ray probe installed");
        }
        static string Name(Collider c)
        {
            if (c == null) return "null";
            string owner = _e != null && _e.Go != null && c.transform.IsChildOf(_e.Go.transform) ? "BOT:" : Refs.Fps != null && c.transform.IsChildOf(Refs.Fps.transform) ? "ME:" : "";
            return owner + c.name + "[" + LayerMask.LayerToName(c.gameObject.layer) + "]";
        }
        static void Count(string k) { _rayHits[k] = (_rayHits.TryGetValue(k, out var n) ? n : 0) + 1; }
        static void RayPost(bool __result, ref RaycastHit hit)
        {
            if (!_probeOn) return;
            Count("ray " + (__result ? Name(hit.collider) : "none"));
        }
        static void RayAllPost(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> __result)
        {
            if (!_probeOn || __result == null) return;
            RaycastHit best = default; float bd = float.MaxValue;
            for (int i = 0; i < __result.Length; i++) { var x = __result[i]; if (x.collider != null && x.distance < bd) { bd = x.distance; best = x; } }
            Count("all " + (bd < float.MaxValue ? Name(best.collider) : "none") + $" (n {__result.Length})");
        }
        static void DumpProbe(string tag)
        {
            Log($"bullet rays {tag}: " + string.Join(", ", _rayHits.OrderByDescending(k => k.Value).Take(14).Select(k => $"{k.Key} x{k.Value}")));
            _rayHits.Clear();
        }

        static string AimErr() { var s = $"pitch aim error avg {(_errN > 0 ? _errSum / _errN : 0f):0.0} deg (sign {_pitchSign}, flips {_flips})"; _errSum = 0f; _errN = 0; return s; }
        static void Mark() { Log(AimErr());  _fires0 = BotMatch.PlayerFires; _aimed0 = BotMatch.AimedShots; _bullet0 = _e?.BulletHits ?? 0; _taken0 = _e?.HitsTaken ?? 0; }
        static (int fires, int aimed, int bullets, int taken) Since() => (BotMatch.PlayerFires - _fires0, BotMatch.AimedShots - _aimed0, (_e?.BulletHits ?? 0) - _bullet0, (_e?.HitsTaken ?? 0) - _taken0);

        static List<(string, System.Action)> Steps()
        {
            BotMatch.TimeLimit = 600f; BotMatch.ResultSeconds = 4f;
            var s = new List<(string, System.Action)>
            {
                ("pistol with RMR", () =>
                {
                    if (Environment.GetEnvironmentVariable("FP_BOTRUN_RMR") != "1") return;
                    // プレイと同じ：大型武器なし、Compact CV-1（id 23）に RMR
                    foreach (var h in Survival.Held(Refs.Inv).Where(h => h.Item.Type == WeaponItem.SlotType.Big || h.Item.Id != 23).ToList()) Refs.Bag.MoveWeaponToStash(h.Item);
                    if (!Survival.Held(Refs.Inv).Any(h => h.Item.Id == 23)) { var w = Weapons.ItemById(23); if (w != null) Log($"add {w.GetName()} -> {Refs.Inv.AddWeapon(w)}"); }
                    try
                    {
                        var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FPCustom");
                        var store = asm?.GetType("FPCustom.Store"); var cat = asm?.GetType("FPCustom.Cat");
                        store.GetMethod("SetForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(null, new object[] { 23, Enum.Parse(cat, "Sight"), "p_dot" });
                    }
                    catch (Exception e) { Log("equip failed: " + e.Message); }
                    Log("held: " + string.Join(",", Survival.Held(Refs.Inv).Select(h => h.Item.GetName())));
                }),
                ("ray probe", () => { try { InstallProbe(); } catch (Exception e) { Log("ray probe failed: " + e.Message); } }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }),
                ("page 3", () => { Tablet.SetPage(1); Tablet.SetPage(2); Tablet.ChooseSkillForTest(1); Tablet.ChooseRulesForTest(1, 100, 10); }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () =>
            {
                if (BotMatch.Now == BotMatch.State.Prep && BotMatch.CountdownShown > 0 && BotMatch.CountdownShown != _cdN) { _cdN = BotMatch.CountdownShown; Shot("countdown" + _cdN); }
                if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest();
            }));
            for (int i = 0; i < 24; i++) s.Add(("wait match", () =>
            {
                if (BotMatch.Now == BotMatch.State.Prep && BotMatch.CountdownShown > 0 && BotMatch.CountdownShown != _cdN) { _cdN = BotMatch.CountdownShown; Shot("countdown" + _cdN); }
                if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest();
            }));
            s.Add(("start shot", () => { Shot("start"); Log($"start: live {BotMatch.LiveSecondsForTest:0.0}s, countdown numbers {BotMatch.CountdownShown}"); }));
            s.Add(("setup", () =>
            {
                var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true;
                _e = BotMatch.BotsForTest.FirstOrDefault(b => b.Team == 1);
                Check($"one enemy bot ({BotMatch.BotsForTest.Count} bots)", _e != null);
                if (_e == null) return;
                float y = Arena.DoorPosForTest.y;
                _e.ImmortalForTest = true; _e.FrozenForTest = true;
                _e.Place(new Vector3(Stand.x, y, Stand.z), Quaternion.Euler(0f, 90f, 0f));
                var p = new Vector3(PlayerAt.x, y, PlayerAt.z);
                Arena.Teleport(p, new Vector3(Stand.x, y, Stand.z) - p);
                try { Refs.Fps.OnAim(true); } catch { }
            }));
            s.Add(("settle", () => { }));
            s.Add(("fire standing", () => { Mark(); _rayHits.Clear(); _probeOn = true; _firing = 6f; Shot("standing"); }));
            s.Add(("probe standing", () => Log($"standing probe: shots {BotMatch.ProbeShots}, view line on {BotMatch.ProbeRayOn}, muzzle line on {BotMatch.ProbeMuzzleOn}")));
            s.Add(("coverage standing", () => Cover("standing")));
            for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
            s.Add(("standing result", () =>
            {
                var (f, a, b, t) = Since();
                Log($"standing: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}"); DumpProbe("standing");
                Check($"standing bot: most shots hurt it (fired {f}, bullets reached {b}, hurt {t})", f >= 10 && t * 10 >= f * 7);
                _e.FrozenForTest = false;
                float y = Arena.DoorPosForTest.y;
                _e.RunForTest = new[] { new Vector3(A.x, y, A.z), new Vector3(B.x, y, B.z) };
            }));
            s.Add(("start running", () => { }));
            s.Add(("fire running", () => { Mark(); BotMatch.ProbeShots = BotMatch.ProbeRayOn = BotMatch.ProbeMuzzleOn = 0; BotMatch.ProbeLeadSum = BotMatch.ProbeLeadAbsSum = 0; _firing = 12f; }));
            for (int i = 0; i < 3; i++) s.Add(("wait", () => { }));
            s.Add(("running shot", () => { Shot("running"); Cover("running 1"); }));
            s.Add(("coverage running", () => Cover("running 2")));
            for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
            s.Add(("running result", () =>
            {
                var (f, a, b, t) = Since();
                Log($"running: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}; bot speed now {_e.SpeedForTest:0.0} m/s, run legs {_e.RunLegs}"); DumpProbe("running");
                Check($"running bot moved back and forth (legs {_e.RunLegs})", _e.RunLegs >= 2);
                Check($"running bot: shots hurt it as well (fired {f}, bullets reached {b}, hurt {t})", f >= 20 && t * 10 >= f * 5);
                Log($"probe: shots {BotMatch.ProbeShots}, view line on the bot {BotMatch.ProbeRayOn}, muzzle line on the bot {BotMatch.ProbeMuzzleOn}, aim ahead avg {BotMatch.ProbeLeadSum / Math.Max(1, BotMatch.ProbeShots):+0.00;-0.00}m abs {BotMatch.ProbeLeadAbsSum / Math.Max(1, BotMatch.ProbeShots):0.00}m");
                Log($"hit fix: old {BotMatch.OldHit}, physics syncs {BotMatch.HitSyncs}, fallback hits {BotMatch.FallbackHits}, aimed blocked {BotMatch.AimedBlocked}, aimed lost {BotMatch.AimedLost}");
                // 3：ふだんの動き（プレイヤーに気づいて撃ち合う）のボットを撃つ
                _e.RunForTest = null;
                Mark(); _lost0 = BotMatch.AimedLost; _firing = 15f;
            }));
            for (int i = 0; i < 8; i++) s.Add(("wait fight", () => { }));
            s.Add(("fight result", () =>
            {
                var (f, a, b, t) = Since();
                int lost = BotMatch.AimedLost - _lost0;
                Log($"fighting: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}, aimed shots that did nothing {lost}; speed {_e.SpeedForTest:0.0} m/s"); DumpProbe("fighting");
                Check($"fighting bot: shots hurt it (fired {f}, bullets reached {b}, hurt {t}, aimed but nothing {lost})", f >= 20 && t * 10 >= f * 4 && b == t);
                // 4：腰だめで走るボットを撃つ（のぞき込まない）
                try { Refs.Fps.OnAim(false); } catch { }
                float y = Arena.DoorPosForTest.y;
                _e.Place(new Vector3(Stand.x, y, Stand.z), Quaternion.Euler(0f, 90f, 0f));
                var p = new Vector3(PlayerAt.x, y, PlayerAt.z);
                Arena.Teleport(p, new Vector3(Stand.x, y, Stand.z) - p);
                _e.RunForTest = new[] { new Vector3(A.x, y, A.z), new Vector3(B.x, y, B.z) };
                Mark(); _lost0 = BotMatch.AimedLost; _firing = 12f;
            }));
            for (int i = 0; i < 7; i++) s.Add(("wait hip", () => { }));
            s.Add(("hip result", () =>
            {
                var (f, a, b, t) = Since();
                Log($"hip fire at a running bot: fired {f}, bullets reached its hitboxes {b}, damage taken {t}, aimed shots that did nothing {BotMatch.AimedLost - _lost0}"); DumpProbe("hip"); _probeOn = false;
                Check($"hip fire at a running bot hurts it sometimes (fired {f}, hurt {t})", f >= 20 && t * 10 >= f * 3);
                _e.RunForTest = null; _e.ImmortalForTest = false;
                BotMatch.TimeLimit = 1f;
            }));
            for (int i = 0; i < 6; i++) s.Add(("wait over", () => { if (BotMatch.Now == BotMatch.State.Over) TestMode.SkipWaitsForTest(); }));
            for (int i = 0; i < 20; i++) s.Add(("wait hub", () => { if (Main.Scene == Core.HubScene && Stash.Pending == null) TestMode.SkipWaitsForTest(); }));
            s.Add(("back", () => { Check("back at the hub", Main.Scene == Core.HubScene && Stash.Pending == null); BotMatch.TimeLimit = 600f; }));
            return s;
        }
    }
}
