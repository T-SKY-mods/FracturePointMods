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
    // ボットのアニメーションの確認（autotest -Dev -Scenario botanim）：ボット戦の準備中に 1 体だけ決まった動きをさせ、横から連続で撮る。
    //   止まる → 止まって構える → 歩く → 構えて横歩き → 走る → しゃがんで構える → 撃つ
    public static class BotAnimTest
    {
        public static void Register() { TestMode.ExternalScenarios["botanim"] = Steps; }
        static void Log(string m) => Core.Log("[botanim] " + m);
        static string ShotDir => Path.Combine(Core.Dir, "shots");

        static Bot _bot;
        static Camera _zoom;
        static Vector3 _center, _across, _toCam, _cam;
        static string _phase = "";
        static float _phaseAt;
        static int _shotN;
        static readonly float[] ShotTimes = { 0.5f, 0.8f, 1.1f, 1.4f, 1.8f, 2.4f, 3.0f, 3.9f, 4.3f };
        static int _nextShotIdx;
        static float _nextFx;
        static bool _acted;

        public static void Tick()
        {
            if (_bot == null || string.IsNullOrEmpty(_phase) || !_bot.Alive) return;
            float t = Time.time - _phaseAt, dt = Time.deltaTime;
            // 往復：中心から ±3.5m
            float side = Mathf.Sin(t * 0.9f);
            switch (_phase)
            {
                case "idle": _bot.AimForTest = false; _bot.DriveForTest(Vector3.zero, _across, false, dt); break;
                case "aim": _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _toCam, false, dt); break;
                case "aimlevel": _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _across, false, dt); break;
                case "aimup20": _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _across + Vector3.up * 0.364f, false, dt); break;
                case "aimdown20": _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _across - Vector3.up * 0.364f, false, dt); break;
                case var ph when ph.StartsWith("aimp"):   // aimp5 / aimp-10 …：その角度（度）を狙う
                    { float deg = float.Parse(ph.Substring(4)); _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _across + Vector3.up * Mathf.Tan(deg * Mathf.Deg2Rad), false, dt); break; }
                case "walk": _bot.AimForTest = false; _bot.DriveForTest(_across * BotMatch.WalkSpeed * Mathf.Sign(Mathf.Cos(t * 1.2f)), _across * Mathf.Sign(Mathf.Cos(t * 1.2f)), false, dt); break;
                case "strafe": _bot.AimForTest = true; _bot.DriveForTest(_across * BotMatch.WalkSpeed * 0.8f * Mathf.Sign(Mathf.Cos(t * 1.2f)), _toCam, false, dt); break;
                case "sprint": _bot.AimForTest = false; _bot.DriveForTest(_across * BotMatch.SprintSpeed * Mathf.Sign(Mathf.Cos(t * 2.0f)), _across * Mathf.Sign(Mathf.Cos(t * 2.0f)), false, dt); break;
                case "crouch": _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _toCam + _across * 0.5f, true, dt); break;
                case "reload": case "reloadempty": case "grenade": case "melee": case "heal":
                    _bot.AimForTest = false; _bot.DriveForTest(Vector3.zero, _toCam + _across * 0.7f, false, dt);
                    if (!_acted && t > 0.3f) { _acted = true; if (_phase == "grenade") { _bot.ThrowAt(_center - _across * 5f + _toCam * 1f); Log($"grenade thrown, template log above"); } else Log($"{_phase} play: {_bot.PlayAction(_phase)}"); }
                    break;
                case "slide":
                    {
                        BotCountdown.Clear();
                        if (!_acted && t > 0.6f) { _acted = true; Bot.SlideSinkMax = Bot.SlideLiftMax = Bot.SlideLeftSink = 0f; _bot.StartSlide(); Log("slide started"); }
                        if (_acted && t > 0.6f && t < 2.2f && (int)(t * 10f) != (int)((t - dt) * 10f)) Log($"slide t{t:0.0}: lift {_bot.SlideLiftForTest:0.00} sink max {Bot.SlideSinkMax:0.00} left {Bot.SlideLeftSink:0.00} | {_bot.SlidePoseForTest()}");
                        var v = t < 0.6f ? _across * BotMatch.SprintSpeed : _across * BotMatch.SprintSpeed * 1.1f * Mathf.Clamp01(1f - (t - 0.6f) / 0.9f);
                        _bot.AimForTest = false; _bot.DriveForTest(v, _across, false, dt);
                    }
                    break;
                case "leanR": case "leanL":
                    // 傾け：+ が右に見えるか（カメラ側から見て）
                    _bot.AimForTest = true; _bot.LeanForTest = (_phase == "leanR" ? 1f : -1f) * Bot.LeanDegrees;
                    _bot.DriveForTest(Vector3.zero, _toCam, false, dt);
                    break;
                case "fire":
                    _bot.AimForTest = true; _bot.DriveForTest(Vector3.zero, _toCam + _across * 0.5f, false, dt);
                    if (Time.time >= _nextFx) { _nextFx = Time.time + 0.1f; try { Il2CppCoop.CoopWeapons.QueueShotEffects(_bot.PeerId, _bot.Go, _bot.Weapon.Prefab); Il2CppCoop.CoopWeapons.PlayPendingShotEffects(_bot.Go); } catch { } }
                    break;
            }
            // 拡大して横から：別のカメラ（画面の上に重ねる）をボットの胸へ向け、画角を狭める
            if ((_phase.StartsWith("aim") || _phase == "slide") && Camera.main != null)
            {
                if (_zoom == null)
                {
                    var go = new GameObject("FPSurvival zoom cam"); _zoom = go.AddComponent<Camera>();
                    _zoom.CopyFrom(Camera.main); _zoom.depth = Camera.main.depth + 10f; _zoom.fieldOfView = 12f;
                }
                var mp = Camera.main.transform.position;
                _zoom.transform.position = mp;
                _zoom.transform.rotation = Quaternion.LookRotation((_phase == "slide" ? _bot.Pos + Vector3.up * 0.5f : _bot.Chest + Vector3.up * 0.05f) - mp);
                if (_phase == "slide") _zoom.fieldOfView = 50f;
            }
            else if (_zoom != null) { Object.Destroy(_zoom.gameObject); _zoom = null; }
            if (_nextShotIdx < ShotTimes.Length && t >= ShotTimes[_nextShotIdx])
            {
                Directory.CreateDirectory(ShotDir);
                ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"botanim_{_shotN:00}_{_phase}_{_nextShotIdx}.png"));
                if (_nextShotIdx == 1 || _nextShotIdx == 3) Log($"{_phase} {t:0.0}s: {_bot.AnimParamsForTest()}");
                if (_phase.StartsWith("aim")) Log($"{_phase} t{t:0.0} gun: {_bot.GunPitchForTest()} | {_bot.AnimParamsForTest()}");
                _nextShotIdx++;
            }
        }

        static void Phase(string p) { _phase = p; _phaseAt = Time.time; _nextShotIdx = 0; _shotN++; _acted = false; _bot.LeanForTest = null; _bot.Place(p == "slide" ? SlideStart() : _center, Quaternion.LookRotation(_across)); }
        // 滑る道：カメラに近い所（物に隠れないように）
        static Vector3 SlideStart()
        {
            var s = _cam + (_center - _cam) * 0.9f - _across * 5f;
            if (UnityEngine.AI.NavMesh.SamplePosition(s, out var h, 2f, UnityEngine.AI.NavMesh.AllAreas)) s = h.position;
            return s;
        }

        static List<(string, System.Action)> Steps()
        {
            BotMatch.PrepSeconds = 9999f;
            var s = new List<(string, System.Action)>
            {
                ("loadout", () =>
                {
                    var held = Survival.Held(Refs.Inv);
                    foreach (var type in new[] { WeaponItem.SlotType.Big, WeaponItem.SlotType.Small })
                        foreach (var w in held.Where(h => h.Item.Type == type).Skip(1)) Refs.Bag.MoveWeaponToStash(w.Item);
                }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }),
                ("page 3", () => Tablet.ChooseSkillForTest(1)),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { }));
            for (int i = 0; i < 24; i++) s.Add(("wait match", () => { if (BotMatch.Now == BotMatch.State.Prep && BotMatch.BotsForTest.Count > 0) TestMode.SkipWaitsForTest(); }));
            s.Add(("setup", () =>
            {
                var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true;
                _bot = BotMatch.BotsForTest.FirstOrDefault();
                if (_bot == null) { Log("no bot"); return; }
                // 他のボットは遠くへ
                foreach (var b in BotMatch.BotsForTest.Skip(1)) b.Place(b.Pos + Vector3.down * 50f, Quaternion.identity);
                var fp = Refs.Fps.transform;
                _cam = fp.position;
                var fwd = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                _center = _cam + fwd * 4.5f;
                if (UnityEngine.AI.NavMesh.SamplePosition(_center, out var nh, 3f, UnityEngine.AI.NavMesh.AllAreas)) _center = nh.position;
                _toCam = -fwd;
                _across = Vector3.Cross(Vector3.up, fwd).normalized;
                Log($"bot {_bot.Name} weapon {_bot.Weapon?.Prefab} center {_center:F1} cam {_cam:F1}");
                var lp = Il2CppCoop.CoopPuppet._localPlayer;
                var la = lp != null ? lp.GetComponentInChildren<Animator>() : null;
                if (false && la != null) { var names = new List<string>(); for (int i = 0; i < la.parameterCount; i++) { var pr = la.GetParameter(i); names.Add(pr.name + ":" + pr.type); } Log("player animator: " + la.runtimeAnimatorController?.name + " " + string.Join(" ", names)); }
            }));
            // 今回は傾けだけ（ほかの動作は確認済み。全部見るときは下の一覧を使う）
            var only = Environment.GetEnvironmentVariable("FP_BOTANIM_PHASES");
            var phases = !string.IsNullOrEmpty(only) ? only.Split(',') : Environment.GetEnvironmentVariable("FP_BOTANIM_ALL") == "1" ? new[] { "reload", "reloadempty", "grenade", "slide", "melee", "heal", "fire", "leanR", "leanL" } : new[] { "leanR", "leanL" };
            foreach (var p in phases)
            {
                string ph = p;
                s.Add(("phase " + ph, () => Phase(ph)));
                s.Add(("wait", () => { })); s.Add(("wait", () => { })); if (ph == "grenade" || ph == "slide") s.Add(("wait", () => { }));
            }
            s.Add(("end", () => { _phase = ""; Log($"done: grenades thrown {BotGrenades.Thrown} exploded {BotGrenades.Exploded} live {BotGrenades.LiveCountForTest} slides {_bot?.Slides} throws {_bot?.Throws}"); }));
            return s;
        }
    }
}
