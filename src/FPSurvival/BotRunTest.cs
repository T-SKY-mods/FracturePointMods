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
        static int _fires0, _aimed0, _bullet0, _taken0, _lost0;
        static readonly Vector3 PlayerAt = new(5f, 0f, 0f), A = new(-1.5f, 0f, -5f), B = new(-1.5f, 0f, 5f), Stand = new(-1.5f, 0f, 0f);

        public static void Tick()
        {
            if (_firing <= 0f || _e == null) return;
            _firing -= Time.deltaTime;
            var fps = Refs.Fps; var cam = Camera.main;
            if (fps == null || cam == null) return;
            var to = _e.Chest - cam.transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) fps.transform.rotation = Quaternion.LookRotation(to);
            try { var mag = Weapons.Active()?.SelectedMag; if (mag != null && mag.AmmoCount < 3) mag.AmmoCount = mag.MaxAmmoCount; } catch { }
            if (_held) { try { Weapons.Active()?.OnFireReleased(); } catch { } _held = false; }
            else if (Time.time >= _nextTap) { _nextTap = Time.time + 0.2f; try { Weapons.Active()?.OnFirePressed(); } catch { } _held = true; }
            if (_firing <= 0f) { try { Weapons.Active()?.OnFireReleased(); } catch { } _held = false; }
        }

        static void Mark() { _fires0 = BotMatch.PlayerFires; _aimed0 = BotMatch.AimedShots; _bullet0 = _e?.BulletHits ?? 0; _taken0 = _e?.HitsTaken ?? 0; }
        static (int fires, int aimed, int bullets, int taken) Since() => (BotMatch.PlayerFires - _fires0, BotMatch.AimedShots - _aimed0, (_e?.BulletHits ?? 0) - _bullet0, (_e?.HitsTaken ?? 0) - _taken0);

        static List<(string, System.Action)> Steps()
        {
            BotMatch.TimeLimit = 600f; BotMatch.ResultSeconds = 4f;
            var s = new List<(string, System.Action)>
            {
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }),
                ("page 3", () => { Tablet.SetPage(1); Tablet.SetPage(2); Tablet.ChooseSkillForTest(1); Tablet.ChooseRulesForTest(1, 100, 10); }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest(); }));
            for (int i = 0; i < 24; i++) s.Add(("wait match", () => { if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest(); }));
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
            s.Add(("fire standing", () => { Mark(); _firing = 6f; Shot("standing"); }));
            for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
            s.Add(("standing result", () =>
            {
                var (f, a, b, t) = Since();
                Log($"standing: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}");
                Check($"standing bot: most shots hurt it (fired {f}, bullets reached {b}, hurt {t})", f >= 10 && t * 10 >= f * 7);
                _e.FrozenForTest = false;
                float y = Arena.DoorPosForTest.y;
                _e.RunForTest = new[] { new Vector3(A.x, y, A.z), new Vector3(B.x, y, B.z) };
            }));
            s.Add(("start running", () => { }));
            s.Add(("fire running", () => { Mark(); _firing = 12f; }));
            for (int i = 0; i < 3; i++) s.Add(("wait", () => { }));
            s.Add(("running shot", () => Shot("running")));
            for (int i = 0; i < 4; i++) s.Add(("wait", () => { }));
            s.Add(("running result", () =>
            {
                var (f, a, b, t) = Since();
                Log($"running: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}; bot speed now {_e.SpeedForTest:0.0} m/s, run legs {_e.RunLegs}");
                Check($"running bot moved back and forth (legs {_e.RunLegs})", _e.RunLegs >= 2);
                Check($"running bot: shots hurt it as well (fired {f}, bullets reached {b}, hurt {t})", f >= 20 && t * 10 >= f * 5);
                // 3：ふだんの動き（プレイヤーに気づいて撃ち合う）のボットを撃つ
                _e.RunForTest = null;
                Mark(); _lost0 = BotMatch.AimedLost; _firing = 15f;
            }));
            for (int i = 0; i < 8; i++) s.Add(("wait fight", () => { }));
            s.Add(("fight result", () =>
            {
                var (f, a, b, t) = Since();
                int lost = BotMatch.AimedLost - _lost0;
                Log($"fighting: fired {f}, aimed at the bot {a}, bullets reached its hitboxes {b}, damage taken {t}, aimed shots that did nothing {lost}; speed {_e.SpeedForTest:0.0} m/s");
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
                Log($"hip fire at a running bot: fired {f}, bullets reached its hitboxes {b}, damage taken {t}, aimed shots that did nothing {BotMatch.AimedLost - _lost0}");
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
