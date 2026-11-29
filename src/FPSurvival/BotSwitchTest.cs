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
    // ボット戦で武器を切り替えたときの調査（autotest -Dev -Scenario botswitch）：
    // ホイールと同じ切り替え（CycleWeapon）をして、毎フレームの位置の飛び・構えの状態・持っている物を記録する
    public static class BotSwitchTest
    {
        public static void Register() { TestMode.ExternalScenarios["botswitch"] = Steps; }
        static void Log(string m) => Core.Log("[botswitch] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static Vector3 _last; static bool _watch; static int _jumps; static bool _aimHold;
        static int _aimFrames, _aimOk;
        static Vector3 _push; static int _escapes; static float _camMax;

        public static void Tick()
        {
            if (!_watch) return;
            var fps = Refs.Fps;
            if (fps == null) return;
            if (_push != Vector3.zero)
            {
                // 壁に向かって走り続ける（ジャンプ相当の上向きも少し）
                var cc = fps.GetComponent<CharacterController>();
                if (cc != null && cc.enabled) cc.Move((_push * 6f + Vector3.down * 2f) * Time.deltaTime);
                _last = fps.transform.position;
            }
            var p = fps.transform.position;
            if (_last != Vector3.zero && Vector3.Distance(p, _last) > 1.0f && Time.time - Arena.LastTeleportAt > 0.3f)
            {
                _jumps++;
                if (_jumps < 20) Log($"JUMP {Vector3.Distance(p, _last):0.0}m {_last:F1} -> {p:F1} item {fps.GetActiveItem()?.name} aim {fps._aimState} action {fps._actionState} dead {BotMatch.PlayerDead}\n{Environment.StackTrace.Split('\n').Take(1).FirstOrDefault()}");
            }
            _last = p;
            // カメラが体から離れたか（カメラの飛び）
            var cam = Camera.main;
            if (cam != null)
            {
                var local = fps.transform.InverseTransformPoint(cam.transform.position);
                float off = new Vector2(local.x, local.z).magnitude;
                if (off > _camMax) { _camMax = off; if (off > 0.6f) Log($"CAMERA AWAY {off:0.00}m local {local:F2} item {fps.GetActiveItem()?.name} aim {fps._aimState}"); }
            }
            if (_aimHold)
            {
                _aimFrames++;
                // 構える → 放す → また構える（プレイで「最初に構えた後」に起きた）
                bool hold = _aimFrames < 60 || _aimFrames >= 90;
                try { fps.OnAim(hold); } catch { }
                if (_aimFrames < 90) return;
                var a = fps._aimState;
                if (a == Il2CppDemo.Scripts.Runtime.Character.FPSAimState.Aiming || a == Il2CppDemo.Scripts.Runtime.Character.FPSAimState.PointAiming) _aimOk++;
            }
        }

        static string State()
        {
            var fps = Refs.Fps;
            if (fps == null) return "no fps";
            var inv = Refs.Inv;
            string held = "";
            try { held = string.Join(",", Survival.Held(inv).Select(w => w.Item.GetName())); } catch { }
            return $"pos {fps.transform.position:F1} item {fps.GetActiveItem()?.name} aim {fps._aimState} action {fps._actionState} safe {fps.inSafeZone} held [{held}]";
        }

        static List<(string, Action)> Steps()
        {
            BotMatch.PrepSeconds = 3f;
            var s = new List<(string, Action)>
            {
                ("give sub", () =>
                {
                    // サブはプレイで不具合が出た GSH（id 24）にする
                    var held = Survival.Held(Refs.Inv);
                    foreach (var h in held.Where(h => h.Item.Type == WeaponItem.SlotType.Small && h.Item.Id != 24)) Refs.Bag.MoveWeaponToStash(h.Item);
                    if (!Survival.Held(Refs.Inv).Any(h => h.Item.Id == 24))
                    {
                        var gsh = Weapons.ItemById(24);
                        if (gsh != null) Log($"add {gsh.GetName()} -> {Refs.Inv.AddWeapon(gsh)}");
                    }
                    Log("held: " + string.Join(",", Survival.Held(Refs.Inv).Select(h => h.Item.GetName() + ":" + h.Item.Type)));
                    // プレイと同じく、GSH にストック（VP70）とドットサイトを付ける（FPCustom を反射で呼ぶ。セーブはテスト後に戻る）
                    try
                    {
                        var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FPCustom");
                        var store = asm?.GetType("FPCustom.Store"); var cat = asm?.GetType("FPCustom.Cat"); var catalog = asm?.GetType("FPCustom.Catalog");
                        foreach (var (c, id) in new[] { ("Stock", "p_poly_stock"), ("Sight", "p_dot"), ("Muzzle", "p_compensator") })
                        {
                            var m = store.GetMethod("SetForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                            m.Invoke(null, new object[] { 24, Enum.Parse(cat, c), id });
                            Log($"equip {id} on GSH");
                        }
                    }
                    catch (Exception e) { Log("equip failed: " + e.Message); }
                }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }),
                ("page 3", () => { Tablet.SetPage(1); Tablet.SetPage(2); Tablet.ChooseSkillForTest(0); }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { }));
            for (int i = 0; i < 24; i++) s.Add(("wait match", () => { if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest(); }));
            s.Add(("freeze bots", () =>
            {
                foreach (var b in BotMatch.BotsForTest) b.FrozenForTest = true;
                var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true;
                _watch = true; _last = Vector3.zero;
                Log("start: " + State());
            }));
            s.Add(("attachments", () =>
            {
                var bots = BotMatch.BotsForTest;
                foreach (var b in bots) Log($"{b.Name} {b.Weapon?.Label}: [{b.Attachments}]");
                Check($"bot weapons get attachments ({bots.Count(b => !string.IsNullOrEmpty(b.Attachments) && !b.Attachments.StartsWith("error"))}/{bots.Count})", bots.Count(b => !string.IsNullOrEmpty(b.Attachments) && !b.Attachments.StartsWith("error")) >= bots.Count - 1);
                var v = bots.FirstOrDefault();
                if (v != null) { var from = v.Pos + v.Go.transform.forward * 1.6f + v.Go.transform.right * 0.6f; Arena.Teleport(from, v.Pos - from); }
            }));
            s.Add(("attach shot", () => { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", "bots_attach.png")); }));
            s.Add(("back", () => Arena.Teleport(Arena.RoofStartForTest, -Arena.InwardForTest)));
            for (int k = 0; k < 4; k++)
            {
                int kk = k;
                s.Add(("cycle " + k, () =>
                {
                    _aimHold = false; try { Refs.Fps.OnAim(false); } catch { }
                    Log($"before cycle {kk}: " + State());
                    try { TestMode.Call(Refs.Fps, "CycleWeapon", kk % 2 == 0 ? 1 : -1); } catch (Exception e) { Log("cycle failed " + e.Message); }
                }));
                s.Add(("after", () => Log($"after cycle {kk}: " + State())));
                s.Add(("aim", () => { _aimFrames = _aimOk = 0; _aimHold = true; }));
                s.Add(("aim check", () =>
                {
                    Log($"aim {kk}: {_aimOk}/{_aimFrames} frames aiming; " + State());
                    Check($"can aim again after switch {kk} ({_aimOk}/{_aimFrames - 90} frames, item {Refs.Fps?.GetActiveItem()?.name}, camera off body max {_camMax:0.00}m)", _aimOk > (_aimFrames - 90) / 3 && _camMax < 0.6f);
                    _aimHold = false; try { Refs.Fps.OnAim(false); } catch { }
                }));
            }
            // 端の壁：4 方向それぞれ、壁の 2m 手前から外へ走り続けて、範囲の外に出ないか
            var dirs = new[] { ("+x", Vector3.right), ("-z", Vector3.back), ("+z", Vector3.forward), ("-x", Vector3.left) };
            foreach (var (label, d) in dirs)
            {
                var dd = d; var lab = label;
                s.Add(("wall " + lab, () =>
                {
                    float cx = (BotArena.MinX + BotArena.MaxX) / 2f, cz = (BotArena.MinZ + BotArena.MaxZ) / 2f;
                    var at = new Vector3(dd.x > 0 ? BotArena.MaxX - 2f : dd.x < 0 ? BotArena.MinX + 2f : cx + 5f, Arena.DoorPosForTest.y, dd.z > 0 ? BotArena.MaxZ - 2f : dd.z < 0 ? BotArena.MinZ + 2f : cz);
                    if (dd.x < 0) at.z = BotArena.MinZ + 6f;   // 非常口の前（空けてある）は避ける
                    if (UnityEngine.AI.NavMesh.SamplePosition(at, out var nh, 3f, UnityEngine.AI.NavMesh.AllAreas)) at = nh.position;
                    Arena.Teleport(at, dd);
                    _push = dd;
                    Log($"push {lab} from {at:F1}");
                }));
                s.Add(("pushing", () => { }));
                s.Add(("wall check " + lab, () =>
                {
                    _push = Vector3.zero;
                    var p = Refs.Fps.transform.position;
                    bool inside = BotArena.Inside(p, -0.3f);
                    if (!inside) _escapes++;
                    Log($"after push {lab}: {p:F1} inside {inside}");
                }));
            }
            s.Add(("walk", () => { Log("end: " + State()); Check($"the player cannot leave the arena ({_escapes} escapes)", _escapes == 0); }));
            s.Add(("result", () =>
            {
                Check($"no position jumps while switching ({_jumps})", _jumps == 0);
                _watch = false;
                BotMatch.ResultSeconds = 2f; BotMatch.TimeLimit = 1f;
            }));
            for (int i = 0; i < 6; i++) s.Add(("wait over", () => { }));
            s.Add(("restore", () => { BotMatch.TimeLimit = 600f; BotMatch.ResultSeconds = 8f; }));
            for (int i = 0; i < 20; i++) s.Add(("wait hub", () => { if (Main.Scene == Core.HubScene && Stash.Pending == null) TestMode.SkipWaitsForTest(); }));
            return s;
        }
    }
}
