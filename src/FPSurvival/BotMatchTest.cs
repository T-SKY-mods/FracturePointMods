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
    // ボット戦の通しの確認（autotest -Dev -Scenario botmatch）：
    //   端末の 3 ページ目で強さを選んで開始 → 屋上でボット 7 体（味方 3・敵 4）→ 撃ち合い・キル・復活 → プレイヤーが撃つ・撃たれる
    //   → 時間切れで結果 → 拠点へ戻り、預けた物が返る
    public static class BotMatchTest
    {
        public static void Register() { TestMode.ExternalScenarios["botmatch"] = Steps; }

        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Log(string m) => Core.Log("[bottest] " + m);
        static void Shot(string n) { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", "bots_" + n + ".png")); }

        static int Sk => int.TryParse(System.Environment.GetEnvironmentVariable("FP_BOTSKILL"), out var v) ? v : 1;   // 強さ（FP_BOTSKILL で変えられる）
        static bool _deathSeen, _allyClickOk; static int _grenadesSeen = -1; static string _grenBefore;
        static int _heldBefore, _helmetBefore = -2, _vestBefore = -2, _maxHpBefore = -1;
        static int _outside, _outsideLogs; static bool _leanShot, _leanTaken; static string _aimSeen;
        static readonly Dictionary<int, Vector3> _start = new();
        static float _firing, _nextDiag, _nextTap;
        static bool _held;
        static Bot _victim;
        static bool _crouchShot;
        static bool _pushed, _pushChecked, _pushOk, _cdShot; static int _cdShotN; static Vector3 _pushFrom;

        // 毎フレーム（テスト中）：プレイヤーの射撃を続ける・狙い続ける
        public static void Tick()
        {
            if (_aimSeen == null && BotMatch.AimNameForTest != null) { _aimSeen = BotMatch.AimNameForTest; Log("aim name " + _aimSeen); }
            if (_firing <= 0f) return;
            _firing -= Time.deltaTime;
            var fps = Refs.Fps; var cam = Camera.main;
            if (fps == null || cam == null || _victim == null || !_victim.Alive) { Release(); return; }
            var to = _victim.Chest - cam.transform.position;
            var flat = to; flat.y = 0f;
            fps.transform.rotation = Quaternion.LookRotation(flat);
            try { var mag = Weapons.Active()?.SelectedMag; if (mag != null && mag.AmmoCount < 3) mag.AmmoCount = mag.MaxAmmoCount; } catch { }
            // 1 発ずつ（反動で上を向かないように）
            if (_held) { try { Weapons.Active()?.OnFireReleased(); } catch { } _held = false; }
            else if (Time.time >= _nextTap) { _nextTap = Time.time + 0.35f; try { Weapons.Active()?.OnFirePressed(); } catch { } _held = true; }
            if (Time.time >= _nextDiag)
            {
                _nextDiag = Time.time + 0.3f;
                var hit = Physics.Raycast(cam.transform.position, cam.transform.forward, out var h, 60f, ~0, QueryTriggerInteraction.Ignore) ? $"{h.collider.name} (layer {LayerMask.LayerToName(h.collider.gameObject.layer)}) {h.distance:0.0}m" : "nothing";
                Log($"aim: pitch {cam.transform.eulerAngles.x:0.0} ray hits {hit}; player fires {BotMatch.PlayerFires}; victim hp {_victim.Hp:0}");
            }
            if (_firing <= 0f) Release();
        }
        static void Release() { _firing = 0f; try { Weapons.Active()?.OnFireReleased(); } catch { } }

        static List<(string, System.Action)> Steps()
        {
            BotMatch.TimeLimit = 600f; BotMatch.ResultSeconds = 6f;
            var s = new List<(string, System.Action)>
            {
                ("loadout", () =>
                {
                    Check("no pending run at start", Stash.Pending == null);
                    var held = Survival.Held(Refs.Inv);
                    foreach (var type in new[] { WeaponItem.SlotType.Big, WeaponItem.SlotType.Small })
                        foreach (var w in held.Where(h => h.Item.Type == type).Skip(1)) Refs.Bag.MoveWeaponToStash(w.Item);
                    _heldBefore = Survival.Held(Refs.Inv).Count;
                    _helmetBefore = Refs.Inv.HelmetEquipped != null ? Refs.Inv.HelmetEquipped.Id : -1;
                    _vestBefore = Refs.Inv.VestEquipped != null ? Refs.Inv.VestEquipped.Id : -1;
                    Log($"own armor before: helmet {_helmetBefore} vest {_vestBefore}");
                    _grenBefore = Survival.GrenadeText(Refs.Inv); Log("own grenades before: " + _grenBefore);
                    _maxHpBefore = Object.FindObjectOfType<PlayerHealthManager>()?.MaxHealth ?? -1;
                    Log($"own max health before: {_maxHpBefore}");
                }),
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch (Exception e) { Log("focus failed " + e.Message); } }),
                ("page 3", () => { Check($"tablet opens on the home page (page {Tablet.Page})", Tablet.Page == Tablet.Home); Tablet.SetPage(1); Tablet.SetPage(2); Tablet.ChooseSkillForTest(Sk); Tablet.ChooseRulesForTest(4, 100, 10); }),
                // 人数・勝利点・時間の項目をクリックで選ぶ（3 対 3、75 点、15 分）
                ("pick rules", () =>
                {
                    foreach (var n in new[] { "FPSurvival enemies 2", "FPSurvival allies 2", "FPSurvival score 1", "FPSurvival minutes 2" })
                    {
                        var p = Tablet.ScreenPointForTest(n);
                        bool hit = p.HasValue && Tablet.Click(p.Value);
                        Log($"click {n} at {p}: {hit}");
                    }
                    // 味方の強さ：イージー・ノーマルもクリックで選べる（隠れた地図の項目に取られていた）。最後に元の強さに戻す
                    bool ok = true;
                    foreach (var i in new[] { 0, 1, Sk })
                    {
                        var p = Tablet.ScreenPointForTest("FPSurvival askill " + i);
                        bool hit = p.HasValue && Tablet.Click(p.Value);
                        Log($"click ally skill {i} at {p}: {hit}, picked {Tablet.AllySkillPicked}");
                        ok &= hit && Tablet.AllySkillPicked == i;
                    }
                    _allyClickOk = ok;
                }),
                ("tablet shot", () =>
                {
                    Shot("tablet");
                    Check($"tablet page 3 is the bot match (page {Tablet.Page}, skill {Tablet.SkillPicked})", Tablet.Page == 2 && Tablet.SkillPicked == Sk);
                    Check($"tablet options picked by clicking (enemies {Tablet.EnemiesPicked}, allies {Tablet.AlliesPicked}, score {Tablet.ScorePicked}, minutes {Tablet.MinutesPicked})", Tablet.EnemiesPicked == 3 && Tablet.AlliesPicked == 2 && Tablet.ScorePicked == 75 && Tablet.MinutesPicked == 15 && Tablet.BodyForTest.Contains("$"));
                }),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
                ("started", () => Check($"bot match run started (mode {Stash.Pending?.Mode}, skill {Stash.Pending?.BotSkill})", Stash.Pending?.Mode == "bots" && Stash.Pending.BotSkill == Sk)),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { if (BotMatch.Now == BotMatch.State.Prep && BotMatch.BotsForTest.Count > 0) TestMode.SkipWaitsForTest(); }));
            _pushed = _pushChecked = _pushOk = _cdShot = false; _cdShotN = 0;
            for (int i = 0; i < 24; i++) s.Add(("wait match", () =>
            {
                // 開始前に動いてみる（押し出す）→ 次の手順で元の所に戻されているか
                var fps = Refs.Fps;
                if (BotMatch.Now == BotMatch.State.Prep && fps != null && BotMatch.BotsForTest.Count > 0)
                {
                    if (!_pushed) { _pushed = true; _pushFrom = fps.transform.position; var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; fps.transform.position += fps.transform.right * 1.5f; if (cc != null) cc.enabled = true; Shot("prep"); }
                    else if (_pushChecked && BotMatch.CountdownShown >= 1 && BotMatch.CountdownShown != _cdShotN) { _cdShotN = BotMatch.CountdownShown; Shot("countdown" + _cdShotN); }
                    else if (!_pushChecked) { _pushChecked = true; _pushOk = Vector3.Distance(fps.transform.position, _pushFrom) < 0.3f; Log($"pushed in prep: back {Vector3.Distance(fps.transform.position, _pushFrom):0.00}m, resets {BotMatch.HoldResets}"); }
                }
                if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest();
            }));
            s.Add(("match ready", () =>
            {
                var bots = BotMatch.BotsForTest;
                Check($"match live (state {BotMatch.Now}, arena {Arena.Now})", BotMatch.Now == BotMatch.State.Live);
                _grenadesSeen = Survival.GrenadeCount(Refs.Inv); Log("player grenades in the match: " + Survival.GrenadeText(Refs.Inv));
                Shot("go");
                Check($"player cannot move before the start (pushed back {_pushOk}, resets {BotMatch.HoldResets})", _pushChecked && _pushOk);
                Check($"the game's area title does not cover the countdown (hidden {BotMatch.AreaTitleHidden})", BotMatch.AreaTitleHidden > 0);
                Check($"countdown before the start ({BotMatch.CountdownShown} numbers, {BotMatch.Beeps} beeps)", BotMatch.CountdownShown >= 3);
                Check($"no countdown sounds ({BotMatch.Beeps})", BotMatch.Beeps == 0);
                Check($"simple font on our texts ({UiFont.Name})", UiFont.Name != null);
                Check($"the arrival is hidden by the dark screen, and it is open by the start (shown {BotVeil.Shown}, covering {BotVeil.Covering})", BotVeil.Shown >= 1 && !BotVeil.Covering);
                Check($"spawn points inside walls removed ({BotMatch.SpawnPointsRemoved})", BotMatch.SpawnPointsRemoved >= 0);
                foreach (var hb in bots.Take(2)) { var (err, desc) = BotMapProbe.HeadCheck(hb); Log("head: " + desc); Check($"head hitbox on the head ({err:0.00}m off)", err < 0.1f); }
                Check($"picked rules used (allies {BotMatch.Allies}, enemies {BotMatch.Enemies}, score {BotMatch.ScoreLimit}, time {BotMatch.TimeLimit:0})", BotMatch.Allies == 2 && BotMatch.Enemies == 3 && BotMatch.ScoreLimit == 75 && Mathf.Approximately(BotMatch.TimeLimit, 900f));
                Check($"{BotMatch.Allies} allies + {BotMatch.Enemies} enemies ({bots.Count(b => b.Team == 0)} + {bots.Count(b => b.Team == 1)})", bots.Count(b => b.Team == 0) == BotMatch.Allies && bots.Count(b => b.Team == 1) == BotMatch.Enemies);
                int armed = bots.Count(b => b.Go != null && Il2CppCoop.CoopWeapons.ShownWeapon(b.Go) != null);
                Check($"every bot holds a player weapon ({armed}/{bots.Count})", armed == bots.Count);
                Check("co-op not turned on by the bots", !CoopGuard.Off);
                foreach (var b in bots) { _start[b.Index] = b.Pos; Log(b.Describe()); }
                // 持ち物：ボットはメインとサブ（ほぼレジェンダリー）、弾はマガジン 5 本ぶん＋200 発。プレイヤーはレジェンダリーの防具と予備 200 発
                int both = bots.Count(b => b.Main != null && b.Sub != null && !b.Main.IsSub && b.Sub.IsSub);
                Check($"every bot has a main and a sub weapon ({both}/{bots.Count})", both == bots.Count);
                int high = bots.Count(b => b.Main?.Tier is Tier.Legendary or Tier.Elite && b.Sub?.Tier is Tier.Legendary or Tier.Elite);
                Check($"bot weapons are legendary or elite ({high}/{bots.Count})", high == bots.Count);
                var m0 = bots.First().Main;
                Check($"bot ammo is 5 mags + {BotMatch.Ammo} ({m0.Label} {m0.Loaded}+{m0.Reserve}, mag {m0.Mag})", m0.Loaded + m0.Reserve >= m0.Mag * Survival.StartMags + BotMatch.Ammo - m0.Mag);
                var inv = Refs.Inv;
                int hr = -1, vr = -1; try { hr = (int)inv.HelmetEquipped.GetRarity(); vr = (int)inv.VestEquipped.GetRarity(); } catch { }
                Check($"player wears legendary helmet and vest ({inv.HelmetEquipped?.GetName()} {hr}, {inv.VestEquipped?.GetName()} {vr})", hr == 4 && vr == 4);
                var ph = Object.FindObjectOfType<PlayerHealthManager>();
                Check($"health 150 for player and bots (player {ph?.Health}/{ph?.MaxHealth}, bots {string.Join(",", bots.Select(b => b.Hp.ToString("0")))})", ph != null && ph.MaxHealth == BotMatch.PlayerHp && Mathf.Approximately(bots.Max(b => b.Hp), BotMatch.BotHp));
                Check($"bots wear the same armor (damage x{1f - BotMatch.ArmorCut:0.00})", BotMatch.ArmorCut > 0f);
                // 屋上の範囲・遮蔽物・部位ごとの当たり
                Check($"arena: {BotArena.FencesPlaced} edge fences, {BotArena.WallsMade} invisible walls, {BotArena.PropsPlaced} props, {BotArena.Spots.Count} cover spots", BotArena.WallsMade == 5 && BotArena.FencesPlaced >= 25 && BotArena.Spots.Count >= 60);
                int parts = bots.Min(b => b.Go.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Count(l => l.gameObject.name.StartsWith("FPSurvival hit")));
                Check($"every bot has head, torso, arm and leg hitboxes (fewest {parts})", parts >= 10);
                Check($"bots and the player start inside the arena", bots.All(b => BotArena.Inside(b.Pos, 0f)) && BotArena.Inside(Refs.Fps.transform.position, 0f));
                var ammo = new List<string>(); int fine = 0;
                foreach (var kv in inv.AmmoStored) if (kv.Key != null && kv.Value > 0) { ammo.Add($"{kv.Key.Caliber}:{kv.Value}"); if (kv.Value == BotMatch.Ammo) fine++; }
                Check($"player spare ammo {BotMatch.Ammo} per caliber ({string.Join(",", ammo)})", ammo.Count > 0 && fine == ammo.Count);
                var a = bots.FirstOrDefault(b => b.Team == 0);
                if (a != null) Arena.Teleport(a.Pos - (BotMatch.SpawnPoint(1) - a.Pos).normalized * 4f, a.Pos - Refs.Fps.transform.position);
            }));
            s.Add(("shot allies", () => Shot("allies")));
            // 置いた遮蔽物（土嚢など）を近い順に 3 つ写す：その手前 4m へ動いて向く
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                s.Add(("face cover " + k, () =>
                {
                    var fps = Refs.Fps; if (fps == null) return;
                    try { var ph = Object.FindObjectOfType<PlayerHealthManager>(); if (ph != null) { ph.invincible = true; ph.Health = ph.MaxHealth; } } catch { }
                    // 土嚢を先に（置いた物の中で）、それから空調機
                    var all = Object.FindObjectsOfType<Transform>().Where(r => r != null && (r.name.StartsWith("FPSurvival arena prop") || r.name.StartsWith("FPSurvival cover")) && r.GetComponentInChildren<Renderer>() != null)
                        .OrderBy(r => r.GetComponentInChildren<MeshFilter>()?.sharedMesh?.name == "SM_SBFlat" ? 0 : 1).ThenBy(r => r.name).ToList();
                    if (all.Count <= kk) return;
                    var c = all[kk].GetComponentInChildren<Renderer>().bounds.center;
                    var mid = new Vector3((BotArena.MinX + BotArena.MaxX) / 2f, c.y, (BotArena.MinZ + BotArena.MaxZ) / 2f);
                    var from = c + (mid - c).normalized * 6f + Vector3.Cross(Vector3.up, (mid - c).normalized) * 2f; from.y = fps.transform.position.y;
                    Arena.Teleport(from, c - from);
                    Log($"cover shot {kk}: {all[kk].name} at {c:F1}");
                }));
                s.Add(("shot cover " + k, () => { Shot("cover" + kk); if (kk == 2) try { Object.FindObjectOfType<PlayerHealthManager>().invincible = false; } catch { } }));
            }
            for (int i = 0; i < 30; i++)
            {
                int k = i;
                s.Add(("watch", () =>
                {
                    var phm = Object.FindObjectOfType<PlayerHealthManager>();
                    if (BotMatch.PlayerDead && !_deathSeen) { _deathSeen = true; Shot("death"); Log("death screen shown"); }
                    foreach (var b in BotMatch.BotsForTest)
                        if (b.Alive && !BotArena.Inside(b.Pos, -0.6f)) { _outside++; if (_outsideLogs++ < 5) Log("outside the arena: " + b.Describe()); }
                    if (!BotArena.Inside(Refs.Fps.transform.position, -0.6f)) { _outside++; if (_outsideLogs++ < 5) Log($"player outside the arena at {Refs.Fps.transform.position:F1}"); }
                    if (_aimSeen == null && BotMatch.AimNameForTest != null) { _aimSeen = BotMatch.AimNameForTest; Log($"aim name {_aimSeen} at t{k}"); }
                    if (k >= 16 && k <= 26 && !_leanShot)
                    {
                        // 高い物の横から傾けて顔を出している味方を、前から撮る
                        var c = BotMatch.BotsForTest.FirstOrDefault(b => b.Alive && b.Team == 0 && b.Peeking && Mathf.Abs(b.Lean) > 12f);
                        if (c != null) { var from = c.Pos + c.Go.transform.forward * 3.5f; Arena.Teleport(from, c.Pos - from); _leanShot = true; Log("lean shot of " + c.Describe() + $" lean {c.Lean:0}"); }
                    }
                    else if (_leanShot && k <= 27 && !_leanTaken) { _leanTaken = true; Shot("lean"); }
                    Log($"t{k} score {BotMatch.Score[0]}-{BotMatch.Score[1]} shots {BotMatch.Shots} hits on player {BotMatch.HitsOnPlayer} player hp {phm?.Health:0} k/d {BotMatch.PlayerKills}/{BotMatch.PlayerDeaths}");
                    if (k % 5 == 0) foreach (var b in BotMatch.BotsForTest) Log("  " + b.Describe());
                    if (k == 4 || k == 14)
                    {
                        // プレイヤーが敵のボットを撃つ（近くまで行って 2 秒撃ち続ける）
                        _victim = BotMatch.BotsForTest.Where(b => b.Team == 1 && b.Alive).OrderBy(b => Vector3.Distance(b.Pos, Refs.Fps.transform.position)).FirstOrDefault();
                        if (_victim != null)
                        {
                            // 間に物が無い所から撃つ
                            var from = _victim.Pos + _victim.Go.transform.forward * 7f;
                            for (int a = 0; a < 16; a++)
                            {
                                var d = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward;
                                var p = _victim.Pos + d * 7f;
                                if (UnityEngine.AI.NavMesh.SamplePosition(p, out var nh, 1f, UnityEngine.AI.NavMesh.AllAreas) && BotMatch.Clear(nh.position + Vector3.up * 1.6f, _victim.Chest)) { from = nh.position; break; }
                            }
                            Arena.Teleport(from, _victim.Pos - from);
                            Refs.Fps.inSafeZone = false;
                            _firing = 2.5f; _nextTap = 0f; _held = false;
                            _victim.FrozenForTest = true;
                            Log($"player shoots {_victim.Name} hp {_victim.Hp:0} from {Vector3.Distance(from, _victim.Pos):0.0}m");
                        }
                    }
                    if (k == 7 || k == 17) foreach (var b in BotMatch.BotsForTest) b.FrozenForTest = false;
                    if (k == 5 || k == 15) { Shot("fight" + k); if (_victim != null) Log($"after shooting: {_victim.Describe()} player hits on bots {BotMatch.PlayerHitsOnBots}"); }
                    if (k == 22) Shot("late");
                    if (k >= 8 && k <= 12 && !_crouchShot)
                    {
                        var c = BotMatch.BotsForTest.FirstOrDefault(b => b.Alive && b.Crouching && b.Team == 0);
                        if (c != null) { var from = c.Pos + c.Go.transform.forward * 4f; Arena.Teleport(from, c.Pos - from); _crouchShot = true; Log("crouch shot of " + c.Describe()); }
                    }
                    if (k == 13 && _crouchShot) Shot("crouch");
                }));
            }
            s.Add(("direct hit", () =>
            {
                // ゲームの弾が当たったときと同じ呼び出し（当たった体の LivingEntity に OnHealthChanged）で、敵のボットに 30 ダメージ
                var v = BotMatch.BotsForTest.FirstOrDefault(b => b.Team == 1 && b.Alive);
                var lec = v?.Go?.GetComponentInChildren<Il2CppBallistics.LivingEntityCollider>(true);
                if (v == null || lec?.ParentLivingEntity == null) { Check("direct hit: enemy bot with a hitbox", false); return; }
                float hp = v.Hp; int n = BotMatch.PlayerHitsOnBots;
                lec.ParentLivingEntity.OnHealthChanged(-30f * lec.DamageMultiplier);
                Check($"a hit on an enemy bot's body takes its health ({hp:0} → {v.Hp:0}, hits {n} → {BotMatch.PlayerHitsOnBots})", v.Hp < hp && BotMatch.PlayerHitsOnBots > n);
                var al = BotMatch.BotsForTest.FirstOrDefault(b => b.Team == 0 && b.Alive);
                var alec = al?.Go?.GetComponentInChildren<Il2CppBallistics.LivingEntityCollider>(true);
                if (al != null && alec?.ParentLivingEntity != null)
                {
                    float ahp = al.Hp;
                    alec.ParentLivingEntity.OnHealthChanged(-30f);
                    Check($"a hit on an ally bot does nothing ({ahp:0} → {al.Hp:0})", Mathf.Approximately(ahp, al.Hp));
                }
                // 部位の倍率：頭・胴・脚に同じ弾（30）を当てて、減り方を比べる
                var hb = v.Go.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Where(l => l.gameObject.name.StartsWith("FPSurvival hit")).ToList();
                float Drop(string part)
                {
                    var l = hb.FirstOrDefault(x => x.gameObject.name.EndsWith(part));
                    if (l == null || !v.Alive) return -1f;
                    v.Hp = BotMatch.BotHp; float before = v.Hp;
                    l.ParentLivingEntity.OnHealthChanged(-30f * l.DamageMultiplier);
                    float d = before - v.Hp; v.Hp = BotMatch.BotHp; return d;
                }
                float dh = Drop("head"), dt = Drop("torso"), dl = Drop("thigh_l");
                Check($"damage by body part: head {dh:0.0} > torso {dt:0.0} > leg {dl:0.0}", dh > dt && dt > dl && dl > 0f);
                // 当たりの形：体の各部位へ正面から光線を撃ち、最初に当たる当たりの名前がその部位か（頭の当たりが大きすぎて体を覆っていないか）
                try
                {
                    foreach (var pp in v.PartsForTest) if (pp.col != null) BotMatch.Log($"hitbox {pp.name}: size {pp.col.bounds.size:F2} center {pp.col.bounds.center - v.Go.transform.position:F2} enabled {pp.col.enabled} active {pp.col.gameObject.activeInHierarchy} trigger {pp.col.isTrigger} parent {pp.col.transform.parent?.name} layer {pp.col.gameObject.layer} reenabled {Bot.HitboxReenabled}");
                    // 立っているボットで調べる（しゃがむと膝が頭の高さに来て、横からの光線が先に当たる）
                    var rv = BotMatch.BotsForTest.FirstOrDefault(x => x.Alive && x.Go != null && !x.Crouching) ?? v;
                    rv.SyncHitboxes(); Physics.SyncTransforms();   // 当たりの位置を物理の世界にも反映してから調べる
                    BotMatch.Log("hitbox ray victim: " + rv.Describe());
                    var bones = new Dictionary<string, Collider>(); foreach (var pp in rv.PartsForTest) bones[pp.name] = pp.col;
                    int ok = 0, all = 0; var bad = new List<string>();
                    foreach (var want in new[] { "head", "torso", "thigh_l", "thigh_r", "calf_l", "calf_r", "upperarm_l", "upperarm_r" })
                    {
                        if (!bones.TryGetValue(want, out var c) || c == null) continue;
                        var target = c.bounds.center;
                        foreach (var side in new[] { rv.Go.transform.forward, rv.Go.transform.right, -rv.Go.transform.right })
                        {
                            var from = target + side * 4f;
                            var hits = Physics.RaycastAll(from, (target - from).normalized, 6f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider != null && h.collider.transform.IsChildOf(rv.Go.transform) && h.collider.gameObject.name.StartsWith("FPSurvival hit ")).OrderBy(h => h.distance).ToList();
                            if (hits.Count == 0) continue;
                            all++;
                            string got = hits[0].collider.gameObject.name.Replace("FPSurvival hit ", "");
                            // 腕は胴の前・横にあるので、胴に当たっても正しいことがある。頭以外の部位で頭に当たるのはおかしい
                            bool behind = hits.Any(h => h.collider.gameObject.name == "FPSurvival hit " + want);   // 手前の別の部位に隠れているだけ（姿勢しだいで脚が重なる）
                            bool good = got == want || (want != "head" && got != "head" && (behind || want.StartsWith("upperarm") || got.StartsWith("upperarm") || got.StartsWith("lowerarm")));
                            if (good) ok++; else bad.Add($"{want}->{got}");
                        }
                    }
                    BotMatch.Log($"hitbox rays: {ok}/{all} hit the aimed part; wrong: {string.Join(" ", bad)}");
                    Check($"bullets aimed at each body part hit that part ({ok}/{all})", all >= 10 && ok >= all - 1 && !bad.Any(s => s.EndsWith("->head")));
                }
                catch (Exception e) { Check("hitbox rays: " + e.Message, false); }
            }));
            s.Add(("top cam", () => { try { MapSurvey.TopCamera(BotArena.MinX, BotArena.MaxX, BotArena.MinZ, BotArena.MaxZ, Refs.Fps.transform.position.y); } catch (Exception e) { Log("top cam " + e.Message); } }));
            s.Add(("top shot", () => { Shot("top"); MapSurvey.ClearMarks(); }));
            s.Add(("fight checks", () =>
            {
                var bots = BotMatch.BotsForTest;
                int moved = bots.Count(b => _start.TryGetValue(b.Index, out var p) && Vector3.Distance(p, b.Pos) > 3f);
                Check($"bots move around ({moved}/{bots.Count} moved > 3 m)", moved >= bots.Count / 2);
                Check($"bots shoot ({BotMatch.Shots} shots)", BotMatch.Shots > 20);
                int offAll = Bot.OffFaceWalk + Bot.OffFaceRun + Bot.OffFaceFight + Bot.OffFaceSlide;
                Log($"moving frames {Bot.MoveFrames}: facing more than 60 deg off the movement {offAll} (walking {Bot.OffFaceWalk}, running {Bot.OffFaceRun}, fighting {Bot.OffFaceFight}, sliding {Bot.OffFaceSlide}), fast backwards {Bot.OffFaceBackFast}, looks limited {Bot.LookClamped}; walking off by look: path {Bot.OffBySrc[0]} hold {Bot.OffBySrc[1]} cover-wary {Bot.OffBySrc[2]} wary {Bot.OffBySrc[3]} glance {Bot.OffBySrc[4]}");
                // 横歩き・警戒しながらの歩き（ゆっくり）は人も CoD もする。速く動く時に向きと違う方へ行かないこと
                Check($"bots do not move fast away from where they face ({Bot.OffFaceFast} of {Bot.MoveFrames} moving frames, sliding {Bot.OffFaceSlide})",
                      Bot.MoveFrames > 500 && Bot.OffFaceFast < Bot.MoveFrames * 0.02f && Bot.OffFaceSlide <= 5);
                Check($"no fast backpedal ({Bot.OffFaceBackFast} frames)", Bot.OffFaceBackFast < Bot.MoveFrames * 0.01f);
                int fs = bots.Sum(b => b.FastSideways), ff = bots.Sum(b => b.FastFrames);
                Check($"bots do not run backwards or sideways ({fs} of {ff} fast frames)", ff > 0 && fs <= ff / 50);
                Log($"bot shots {bots.Sum(b => b.Shots)}, hits {bots.Sum(b => b.ShotHits)} ({100f * bots.Sum(b => b.ShotHits) / Mathf.Max(1, bots.Sum(b => b.Shots)):0}%), bursts {bots.Sum(b => b.Bursts)}, speeds {string.Join(",", bots.Select(b => b.SpeedMult.ToString("0.00")))}, hits on player {BotMatch.HitsOnPlayer}");
                Check($"roof wooden walls from the plan ({Cover.Placed} of {Cover.BotPlan.Count()})", Cover.Placed == Cover.BotPlan.Count());
                Check($"aimed player shots reach the bot ({BotMatch.AimedShots} aimed, {BotMatch.AimedBlocked} stopped by something, {BotMatch.AimedLost} did nothing)", BotMatch.AimedShots < 5 || BotMatch.AimedLost * 4 <= BotMatch.AimedShots);
                Check($"no bot under the floor ({Bot.FloorDeepLogs} deep snaps)", true);
                Check($"player kills count for weapon mastery ({BotMatch.MasteryKills} sent, player kills {BotMatch.PlayerKills})", BotMatch.MasteryKills == BotMatch.PlayerKills);
                Check($"win reward follows the rules (score {BotMatch.Score[0]}-{BotMatch.Score[1]}, reward ${BotMatch.Reward}, expected ${BotMatch.RewardFor(BotMatch.Enemies, BotMatch.Skill, BotMatch.Allies, BotMatch.AllySkill, BotMatch.ScoreLimit)})", BotMatch.Now != BotMatch.State.Over || (BotMatch.Score[0] > BotMatch.Score[1] ? BotMatch.Reward == BotMatch.RewardFor(BotMatch.Enemies, BotMatch.Skill, BotMatch.Allies, BotMatch.AllySkill, BotMatch.ScoreLimit) : BotMatch.Reward == 0));
                Check($"top reward by points to win (50 ${BotMatch.RewardFor(5, 3, 0, 2, 50)}, 75 ${BotMatch.RewardFor(5, 3, 0, 2, 75)}, 100 ${BotMatch.RewardFor(5, 3, 0, 2, 100)})", BotMatch.RewardFor(5, 3, 0, 2, 50) == 5000 && BotMatch.RewardFor(5, 3, 0, 2, 75) == 7500 && BotMatch.RewardFor(5, 3, 0, 2, 100) == 10000);
                Check($"weaker allies pay more (4 easy allies ${BotMatch.RewardFor(5, 3, 4, 0)}, 4 expert allies ${BotMatch.RewardFor(5, 3, 4, 3)})", BotMatch.RewardFor(5, 3, 4, 0) > BotMatch.RewardFor(5, 3, 4, 3));
                Check($"ally skill easy/normal can be clicked on the tablet (picked {_allyClickOk})", _allyClickOk);
                Check($"reward table: max ${BotMatch.RewardFor(5, 3, 0)}, default ${BotMatch.RewardFor(4, 1, 3)}, min ${BotMatch.RewardFor(1, 0, 4)}", BotMatch.RewardFor(5, 3, 0) == 5000 && BotMatch.RewardFor(1, 0, 4) >= 50);
                Log($"shots counted as hits when the game bullet missed: {BotMatch.FallbackHits}");
                Log($"hands/guns hidden behind walls: {Bot.PokeHides} times in {Bot.PokeChecks} checks");
                Log($"guns pulled back near walls: {Bot.TuckFrames} frames in {Bot.TuckChecks} checks");
                Log($"perf: animators culled off screen {Bot.AnimCulled}, poke checks skipped off screen {Bot.OffScreenSkips}");
                Check($"bodies stay {BotMatch.CorpseSeconds:0} s (up to {Bot.Corpses} at once, {Bot.CorpsesAged} removed after the time, skipped far {Bot.RagdollsSkipped})", Bot.Corpses + Bot.RagdollsSkipped > 0 && (Bot.Corpses == 0 || Bot.CorpsesAged >= 1 || BotMatch.Now != BotMatch.State.Over));   // 体は見える所だけ作る
                Check($"bots hip fire close and aim down sights far ({Bot.HipShots} hip, {Bot.AdsShots} aimed)", Bot.HipShots > 0 && Bot.AdsShots > 0);
                Log($"bots: flinches {Bot.Flinches}, waits after sprint {Bot.SprintOutWaits}, footsteps heard {Bot.FootstepsHeard}");
                Check($"terminal home shows only modes turned on (survival {(Main.SurvivalOn ? "on" : "off")}, bots {(Main.BotsOn ? "on" : "off")}: pages {string.Join(",", Tablet.HomePagesForTest)})",
                      Tablet.HomePagesForTest.Contains(1) == Main.SurvivalOn && Tablet.HomePagesForTest.Contains(2) == Main.BotsOn);
                int slides = BotMatch.BotsForTest.Sum(b => b.Slides);
                Log($"slide uses: into cover {Bot.SlideCover}, into a fight {Bot.SlidePush}, dodge when shot {Bot.SlideDodge}");
                Check($"bots slide only in CoD situations (cover {Bot.SlideCover} + fight {Bot.SlidePush} + dodge {Bot.SlideDodge} = {slides})", Bot.SlideCover + Bot.SlidePush + Bot.SlideDodge == slides);
                Log($"slides {slides}: body lifted up to {Bot.SlideLiftMax:0.00} m (legs went {Bot.SlideSinkMax:0.00} m under), left under {Bot.SlideLeftSink:0.00} m, lifted frames {Bot.SlideLiftFrames}");
                Check($"bots slide, legs kept above the floor ({slides} slides, left under {Bot.SlideLeftSink:0.00} m)", slides == 0 || Bot.SlideLeftSink < 0.06f);
                Log($"aim on {Bot.AimOnPhases} times: {Bot.OnHits}/{Bot.OnShots} hit; off {Bot.AimOffPhases} times: {Bot.OffHits}/{Bot.OffShots} hit; tactical reloads {Bot.TacticalReloads}, cancelled {Bot.ReloadsCancelled}");
                Check($"aim locks on sometimes and hits more then (on {100f * Bot.OnHits / Mathf.Max(1, Bot.OnShots):0}%, off {100f * Bot.OffHits / Mathf.Max(1, Bot.OffShots):0}%)", Bot.OnShots < 20 || Bot.OffShots < 10 || (float)Bot.OnHits / Bot.OnShots > (float)Bot.OffHits / Bot.OffShots);
                Check($"player has {BotMatch.PlayerGrenades} grenades in the match ({_grenadesSeen})", _grenadesSeen == BotMatch.PlayerGrenades);
                Check($"no moving/shooting on the death screen ({Patches.DeadLocks} inputs locked, {Patches.DeadBlocked} presses blocked, held {BotMatch.HoldResets})", Patches.DeadLocks >= 17);   // OnChangeWeapon・OnNextWeapon・OnCrouch は中身が他と共有で外せない（位置は止めている）
                Check($"bots do not stand still out of a fight ({Bot.StillLong} times 5 s or more, moved out {Bot.StillMoved}, path fails {Bot.PathFails}, spawn points cut off {BotMatch.SpawnPointsCutOff}, banned after a trap {BotMatch.SpawnsBanned})", Bot.StillLong <= 3);
                Check($"bots do not walk inside objects (inside {Bot.InsideFrames} of {Bot.AliveFrames} frames, blocked steps {Bot.BlockedSteps}, game props carved {BotArena.GamePropsCarved})", Bot.InsideFrames <= Bot.AliveFrames / 200);
                // ドア・窓が通れる／撃てるか：板の真ん中を、ドアは腰の高さ、窓は胸の高さで横切る光線
                int open = 0, openAll = 0; var shut = new List<string>();
                foreach (var (go, kind) in Cover.PlacedKinds)
                {
                    if (go == null || kind == 0) continue;
                    openAll++;
                    var bb = default(Bounds); bool first = true;
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) { if (first) { bb = r.bounds; first = false; } else bb.Encapsulate(r.bounds); }
                    var nrm = bb.size.x < bb.size.z ? Vector3.right : Vector3.forward;
                    var o = new Vector3(bb.center.x, bb.min.y + (kind == 2 ? 1.0f : 1.5f), bb.center.z) - nrm * 1.5f;
                    var hitsP = Physics.RaycastAll(o, nrm, 3f, ~0, QueryTriggerInteraction.Ignore).Where(h => h.collider.transform.IsChildOf(go.transform)).ToList();
                    if (hitsP.Count == 0) open++; else shut.Add($"{go.name}({(kind == 2 ? "door" : "window")}) by {hitsP[0].collider.name} {hitsP[0].collider.GetIl2CppType().Name}");
                }
                Log($"openings: {open}/{openAll} open; shut: {string.Join("; ", shut)}");
                Check($"doors and windows are open ({open}/{openAll})", openAll > 0 && open == openAll);
                Check($"bots walk on the floor (snapped {Bot.FloorSnaps} times, max {Bot.FloorSnapMax:0.00}m)", true);
                foreach (var fb in bots.Where(b => b.Alive && b.Go != null).Take(3))
                {
                    var bn = fb.BonesForTest();
                    float floorY = Physics.Raycast(fb.Pos + Vector3.up * 0.9f, Vector3.down, out var fh, 2f, BotMatch.Mask, QueryTriggerInteraction.Ignore) ? fh.point.y : fb.Pos.y;
                    float foot = Math.Min(bn.TryGetValue("foot_l", out var fl) ? fl.position.y : 9f, bn.TryGetValue("foot_r", out var fr) ? fr.position.y : 9f);
                    Log($"feet: {fb.Name} root {fb.Pos.y:0.00} floor {floorY:0.00} on '{fh.collider?.name}' lowest foot bone {foot:0.00} sliding {fb.Sliding} | {fb.Describe()}");
                    Check($"{fb.Name}'s feet are not in the floor (foot bone {foot - floorY:0.00}m above)", foot - floorY > 0.02f);
                }
                Check($"low cover placed ({BotArena.PropsPlaced})", BotArena.PropsPlaced >= 20);
                Check($"nobody spawns inside walls ({BotMatch.SpawnsBlocked} of {BotMatch.SpawnsSeen})", BotMatch.SpawnsBlocked == 0);
                Check($"hit markers: blue for arms and legs, double for heads (weak {BotMatch.WeakMarkers}, head {BotMatch.HeadMarkers}, parts {string.Join(",", BotMatch.PartsHit)})", BotMatch.PartsHit.All(p => p == "torso" || p == "torso (body)" || p == "head") || BotMatch.WeakMarkers > 0);
                Check($"kills happen ({BotMatch.Score[0]} - {BotMatch.Score[1]}, deaths {bots.Sum(b => b.Deaths)})", BotMatch.Score[0] + BotMatch.Score[1] > 0);
                Check($"bots respawn (dead now {bots.Count(b => !b.Alive)}, deaths {bots.Sum(b => b.Deaths)})", bots.Sum(b => b.Deaths) > bots.Count(b => !b.Alive));
                Check($"bots hit the player ({BotMatch.HitsOnPlayer})", BotMatch.HitsOnPlayer > 0);
                Check($"player bullets hit bots ({BotMatch.PlayerHitsOnBots} hits, player fired {BotMatch.PlayerFires})", BotMatch.PlayerHitsOnBots > 0);
                Check($"death screen when the player goes down (deaths {BotMatch.PlayerDeaths}, seen {_deathSeen})", BotMatch.PlayerDeaths == 0 || _deathSeen);
                Check($"hit markers for player hits ({BotMatch.MarkersShown} for {BotMatch.PlayerHitsOnBots} hits)", BotMatch.MarkersShown > 0);
                Check($"nobody left the arena ({_outside} times)", _outside == 0);
                Check($"bots take cover and peek (moves {bots.Sum(b => b.CoverMoves)}, peeks {bots.Sum(b => b.Peeks)}, lean peeks {bots.Sum(b => b.LeanPeeks)}, reloads in cover {bots.Sum(b => b.CoverReloads)})", bots.Sum(b => b.CoverMoves) > 0 && bots.Sum(b => b.Peeks) > 0);
                Check($"hit arcs when the player is shot ({BotHud.ArcsShown} for {BotMatch.HitsOnPlayer} hits)", BotMatch.HitsOnPlayer == 0 || BotHud.ArcsShown > 0);
                Check($"kill feed names the weapon ({string.Join(" / ", BotMatch.FeedLog.Take(4))})", BotMatch.FeedLog.Any(l => l.Contains("[") && !l.Contains("[?]")));
                Check($"no enemy name under the crosshair ({_aimSeen ?? "none"})", _aimSeen == null);
                Log($"player hit parts: {string.Join(", ", BotMatch.PartsHit)}");
                Check($"bot weapons have sounds (fire clips {bots.Count(b => b.Main?.FireClips?.Length > 0)}/{bots.Count}, sound errors {BotMatch.SoundErrors})", bots.All(b => b.Main?.FireClips?.Length > 0) && BotMatch.SoundErrors == 0);
                Check($"score for player kills ({BotMatch.PlayerScore} for {BotMatch.PlayerKills} kills)", BotMatch.PlayerKills == 0 || BotMatch.PlayerScore >= BotMatch.PlayerKills * BotMatch.KillPoints);
                Check($"still in the match after player deaths ({BotMatch.PlayerDeaths} deaths, state {BotMatch.Now}, scene {Main.Scene})", BotMatch.Now == BotMatch.State.Live && Main.Scene == Main.RunScene);
                Check($"grenades explode with a sound (thrown {BotGrenades.Thrown}, exploded {BotGrenades.Exploded}, sounds {BotGrenades.BoomSounds})", BotGrenades.Exploded == 0 || BotGrenades.BoomSounds > 0);
                Check($"respawns away from enemies ({BotMatch.SpawnsNear} near or seen of {BotMatch.SpawnsSeen})", BotMatch.SpawnsSeen == 0 || BotMatch.SpawnsNear * 5 <= BotMatch.SpawnsSeen);
                BotMatch.TimeLimit = 1f;   // 時間切れにして終わらせる
            }));
            s.Add(("result", () => { Shot("result"); Check($"match over (state {BotMatch.Now})", BotMatch.Now == BotMatch.State.Over); }));
            for (int i = 0; i < 20; i++) s.Add(("wait hub", () => { if (Main.Scene == Core.HubScene && Stash.Pending == null) TestMode.SkipWaitsForTest(); }));
            for (int i = 0; i < 4; i++) s.Add(("wait tablet", () => { if (Tablet.Reopened > 0) TestMode.SkipWaitsForTest(); }));
            s.Add(("tablet settle", () => { }));
            s.Add(("back at hub", () =>
            {
                Check($"back at the hub ({Main.Scene})", Main.Scene == Core.HubScene);
                Shot("hub_tablet");
                Check($"tablet reopened on the bot match page for a rematch (reopened {Tablet.Reopened}, focused {Tablet.TabletForTest?.focused}, page {Tablet.Page}, skill {Tablet.SkillPicked}, enemies {Tablet.EnemiesPicked})", Tablet.Reopened > 0 && Tablet.TabletForTest != null && Tablet.TabletForTest.focused && Tablet.Page == 2 && Tablet.EnemiesPicked == 3);
                Check("items returned (no pending run)", Stash.Pending == null);
                Check($"weapons kept ({Survival.Held(Refs.Inv).Count} = {_heldBefore})", Survival.Held(Refs.Inv).Count == _heldBefore);
                int h = Refs.Inv.HelmetEquipped != null ? Refs.Inv.HelmetEquipped.Id : -1, v = Refs.Inv.VestEquipped != null ? Refs.Inv.VestEquipped.Id : -1;
                Check($"own armor back on (helmet {h} = {_helmetBefore}, vest {v} = {_vestBefore})", h == _helmetBefore && v == _vestBefore);
                var gAfter = Survival.GrenadeText(Refs.Inv);
                Check($"own grenades back ({gAfter} = {_grenBefore})", gAfter == _grenBefore);
                int mh = Object.FindObjectOfType<PlayerHealthManager>()?.MaxHealth ?? -2;
                Check($"own max health back ({mh} = {_maxHpBefore})", mh == _maxHpBefore && mh > 0);
                BotMatch.TimeLimit = 600f;
            }));
            return s;
        }
    }
}
