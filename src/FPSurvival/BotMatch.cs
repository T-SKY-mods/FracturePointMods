using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦（チームデスマッチ）：屋上で プレイヤー＋味方ボット 対 敵ボット。
    //   1 キル 1 ポイントで、先に ScoreLimit ポイント取ったチームの勝ち（時間切れは多い方。同じなら引き分け）。倒れても自分のチームの出現地点からすぐ復活。
    //   舞台・開始・預かり・拠点へ戻る は サバイバルの仕組み（Arena / Stash）をそのまま使う
    public static class BotMatch
    {
        // ---------- 決まりごと（テストで変えられる） ----------
        public static int ScoreLimit = 100;
        public static float TimeLimit = 600f, PrepSeconds = 7f, RespawnSeconds = 4f, PlayerProtect = 2f, ResultSeconds = 8f, CorpseSeconds = 30f;
        public static int Allies = 3, Enemies = 4;
        public const int MaxAllies = 4, MaxEnemies = 5;  // プレイヤーを含めて 4 対 4（端末で 1 対 1〜4 対 4 を選ぶ）
        public const int PlayerHp = 150;   // ボット戦の体力（プレイヤーもボットも同じ）
        // 部位の倍率（プレイヤーの弾もボットの弾も同じ）：頭 1.6・胴 1・腕と脚 0.8
        public const float TorsoMultiplier = 1f, LimbMultiplier = 0.8f;
        public const float BotHp = PlayerHp, HeadMultiplier = 1.6f, ViewRange = 70f, HearRange = 45f, WalkSpeed = 3.2f, SprintSpeed = 5.6f;

        public static readonly string[] SkillJa = { "イージー", "ノーマル", "ハード", "エキスパート" };
        public static readonly string[] SkillEn = { "EASY", "NORMAL", "HARD", "EXPERT" };
        static readonly BotSkill[] Skills =
        {
            // イージー：まっすぐ走って来て、立ち止まって撃つ。すぐ忘れる。角を見ない
            new() { Reaction = 0.85f, Accuracy = 0.27f, HeadChance = 0.04f, TurnSpeed = 160f, ViewAngle = 110f, PushRange = 30f, MaxRpm = 450f, SemiDelay = 2.2f, ReloadMult = 1.4f, DamageToPlayer = 0.45f, CoverChance = 0.35f, Speed = 0.85f, RecoilControl = 0.2f,
                    Memory = 3f, Flank = 0f, PreAim = 0f, AimHeight = 1.2f, Strafe = 0.15f, Retreat = 0f, Hold = 0f, Caution = 0f, HearMult = 0.6f, Flick = 22f, Slide = 0f, Relocate = 0f },
            // ノーマル：基本の撃ち合い。ときどき隠れる
            new() { Reaction = 0.55f, Accuracy = 0.38f, HeadChance = 0.08f, TurnSpeed = 240f, ViewAngle = 130f, PushRange = 25f, MaxRpm = 600f, SemiDelay = 1.7f, ReloadMult = 1.15f, DamageToPlayer = 0.6f, CoverChance = 0.6f, Speed = 0.93f, RecoilControl = 0.45f,
                    Memory = 6f, Flank = 0.1f, PreAim = 0.3f, AimHeight = 1.35f, Strafe = 0.5f, Retreat = 0.3f, Hold = 0.05f, Caution = 0.3f, HearMult = 0.85f, Flick = 14f, Slide = 0.2f, Relocate = 0.1f },
            // ハード：遮蔽物を使い、角を先に狙い、回り込む
            new() { Reaction = 0.35f, Accuracy = 0.50f, HeadChance = 0.14f, TurnSpeed = 340f, ViewAngle = 150f, PushRange = 20f, MaxRpm = 750f, SemiDelay = 1.4f, ReloadMult = 1f, DamageToPlayer = 0.8f, CoverChance = 0.8f, Speed = 1f, RecoilControl = 0.7f,
                    Memory = 9f, Flank = 0.35f, PreAim = 0.7f, AimHeight = 1.5f, Strafe = 0.8f, Retreat = 0.45f, Hold = 0.15f, Caution = 0.7f, HearMult = 1f, Flick = 9f, Slide = 0.35f, Relocate = 0.35f },
            // エキスパート：人のような立ち回り。頭の高さに狙いを置いて角を確認し、撃つ前に止まり、左右に細かく動く。
            //   不利なら下がって回復し、見失った敵には回り込み、倒したら場所を変える。角で待ち伏せもする
            new() { Reaction = 0.22f, Accuracy = 0.62f, HeadChance = 0.22f, TurnSpeed = 460f, ViewAngle = 170f, PushRange = 16f, MaxRpm = 900f, SemiDelay = 1.2f, ReloadMult = 0.9f, DamageToPlayer = 1f, CoverChance = 0.9f, Speed = 1.08f, RecoilControl = 0.9f,
                    Memory = 12f, Flank = 0.6f, PreAim = 1f, AimHeight = 1.6f, Strafe = 1f, Retreat = 0.55f, Hold = 0.25f, Caution = 1f, HearMult = 1.25f, Flick = 6f, Slide = 0.4f, Relocate = 0.6f },
        };
        static readonly string[] AllyNames = { "Bravo", "Charlie", "Delta", "Echo", "Foxtrot" };
        static readonly string[] EnemyNames = { "Viper", "Cobra", "Raven", "Wolf", "Jackal", "Hawk" };

        public enum State { Off, Prep, Live, Over }
        public static State Now { get; private set; }
        public static int Skill { get; private set; }       // 敵のボットの強さ
        public static int AllySkill { get; private set; }   // 味方のボットの強さ
        public static int SkillIndex(int team) => Math.Clamp(team == 0 ? AllySkill : Skill, 0, Skills.Length - 1);
        public static BotSkill SkillFor(int team) => Skills[SkillIndex(team)];
        public static string SkillName(int s) => Main.Ja ? SkillJa[Math.Clamp(s, 0, 3)] : SkillEn[Math.Clamp(s, 0, 3)];
        public static string SkillsLabel => Allies > 0 ? Main.T($"敵 {SkillName(Skill)}・味方 {SkillName(AllySkill)}", $"ENEMY {SkillName(Skill)} / ALLY {SkillName(AllySkill)}") : SkillName(Skill);
        public static readonly int[] Score = new int[2];
        public static int PlayerKills, PlayerDeaths, PlayerHs;
        public static string MapLabel => BotMaps.Current.LabelNow;
        static readonly List<Bot> _bots = new();
        static readonly List<Vector3>[] _pools = { new(), new() };
        static readonly List<Vector3> _all = new();
        static readonly List<BotWeapon> _weapons = new(), _subs = new();
        // 弾：武器ごとにマガジン Survival.StartMags 本ぶん＋予備 Ammo 発（プレイヤーと同じ）。出現ごとに元に戻る
        public const int Ammo = 200, PlayerGrenades = 2;
        // 防具：プレイヤーもボットもレジェンダリーのヘルメットとボディアーマー。ゲームと同じく、ダメージから両方の吸収率の合計を引く
        public static float ArmorCut;
        public static Armor LegendHelmet, LegendVest;
        // ボットの武器のレアリティ：ほとんどレジェンダリー、ときどきエリート
        public const float LegendaryShare = 0.85f;
        static float _liveAt, _overAt, _protectUntil;
        public static int NavArea = NavMesh.AllAreas;
        static int _mask;
        public static int Mask => _mask != 0 ? _mask : Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
        static readonly object _playerTarget = new();
        public static object PlayerTarget => _playerTarget;
        // 倒されたとき：DeathSeconds の間は倒された画面（その間に味方の側へ移しておく）。体力は撃たれずに RegenDelay 秒で回復し始める
        public const float DeathSeconds = 3f, RegenDelay = 5f, RegenPerSec = 45f;
        public const int KillPoints = 100, HeadPoints = 50;
        static float _deadUntil = -1f, _playerHurtAt = -99f, _regenAcc;
        static string _killedBy;
        public static int PlayerScore, MarkersShown, SoundErrors;
        static int _partLogs;
        public static readonly HashSet<string> PartsHit = new();
        public static bool PlayerDead => Time.time < _deadUntil;
        static bool _lastHitHead;
        static object _lastPlayerHitter;
        static float _lastPlayerHitAt;
        static TMP_Text _feed;
        static readonly List<(string text, float at)> _feedLines = new();
        static readonly List<(Bot bot, TMP_Text mark)> _marks = new();
        static bool _patched;
        static Vector3 _prevPlayer, _playerVel; static float _playerSpeed;

        public static void Log(string m) => Main.Log("[bots] " + m);
        static BotSkill Sk => Skills[Math.Clamp(Skill, 0, Skills.Length - 1)];
        public static BotSkill SkillNow => Sk;

        public static void OnSceneLoaded()
        {
            foreach (var b in _bots) { try { b.Cleanup(true); } catch { } }
            BotGrenades.Clear();
            BotArena.Clear(); BotDungeon.Clear(); BotCountdown.Clear();
            _pMinX = _pMinZ = 999f; _pMaxX = _pMaxZ = -999f; PlayerJumps = 0; _lastPlayerPos = Vector3.zero; _lastItem = IntPtr.Zero; _jumpLogs = _switchLogs = 0; PartsHit.Clear(); _partLogs = 0;
            _bots.Clear(); _bySponge.Clear(); _all.Clear(); _pools[0].Clear(); _pools[1].Clear(); _feedLines.Clear(); _marks.Clear();
            _feed = null; _aimName = null; Now = State.Off; Score[0] = Score[1] = 0; PlayerKills = PlayerDeaths = PlayerHs = 0;
        }

        // ---------- 準備（屋上ができたとき） ----------
        public static void Setup(List<Vector3> points, Vector3 playerStart, int skill, Vector3? enemyStart = null)
        {
            Skill = skill;
            // 端末で選んだ人数・ポイント・時間
            var pd = Stash.Pending;
            AllySkill = pd != null && pd.BotAllySkill >= 0 ? pd.BotAllySkill : skill;
            if (pd != null && pd.BotEnemies >= 1) { Allies = Math.Clamp(pd.BotAllies, 0, MaxAllies); Enemies = Math.Clamp(pd.BotEnemies, 1, MaxEnemies); }
            else if (pd != null && pd.BotTeam >= 1) { Allies = Math.Clamp(pd.BotTeam, 1, 4) - 1; Enemies = Math.Clamp(pd.BotTeam, 1, 4); }
            if (pd != null && pd.BotScore > 0) ScoreLimit = pd.BotScore;
            if (pd != null && pd.BotMinutes > 0 && TimeLimit > 30f) TimeLimit = pd.BotMinutes * 60f;   // テストで短くしているときはそのまま
            Log($"rules: {Allies + 1} vs {Enemies}, enemy {SkillEn[Math.Clamp(Skill, 0, 3)]}, ally {SkillEn[Math.Clamp(AllySkill, 0, 3)]}, first to {ScoreLimit}, {TimeLimit / 60f:0} min");
            // 遊べる範囲の中の地点だけ使う
            var inside = points.Where(p => BotArena.Inside(p, 1.5f)).ToList();
            Log($"points inside the arena {inside.Count}/{points.Count}");
            if (inside.Count >= 20) points = inside;
            // 壁・箱の中の地点は使わない（そこに出ると、めり込んで動けない）
            int before = points.Count;
            var clear = points.Where(p => !Blocked(p)).ToList();
            if (clear.Count >= 20) points = clear;
            SpawnPointsRemoved = before - points.Count;
            Log($"spawn points: {points.Count} clear, {SpawnPointsRemoved} inside walls or props removed");
            _all.Clear(); _all.AddRange(points);
            int ignore = LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
            _mask = Physics.DefaultRaycastLayers & ~ignore;
            int agentType = 0;
            try { var ag = Resources.FindObjectsOfTypeAll<NavMeshAgent>().FirstOrDefault(a => a != null); if (ag != null) agentType = ag.agentTypeID; } catch { }

            // 出現地点：プレイヤーの開始地点の側を味方、いちばん遠い側を敵
            var far = enemyStart ?? points.OrderByDescending(p => Vector3.Distance(p, playerStart)).FirstOrDefault();
            if (enemyStart.HasValue)
            {
                // 設計の出現地点：そのまわり 9m（少なければ近い 12 か所）
                foreach (var (team, c) in new[] { (0, playerStart), (1, far) })
                {
                    var near = points.Where(p => Vector3.Distance(p, c) < 9f).ToList();
                    if (near.Count < 6) near = points.OrderBy(p => Vector3.Distance(p, c)).Take(12).ToList();
                    _pools[team].AddRange(near);
                }
            }
            else
            {
                var sorted = points.OrderBy(p => Vector3.Distance(p, playerStart) - Vector3.Distance(p, far)).ToList();
                int n = Math.Max(4, sorted.Count / 4);
                _pools[0].AddRange(sorted.Take(n));
                _pools[1].AddRange(sorted.Skip(sorted.Count - n));
            }
            BuildWeapons();
            FindLegendArmor();
            WearLegendArmor();
            KeepPlayerHp(true);
            Log($"setup: skill {SkillEn[Skill]}, points {points.Count}, pools {_pools[0].Count}/{_pools[1].Count}, ally side {Center(0):F1} enemy side {Center(1):F1}, weapons {_weapons.Count}, nav agent type {agentType}");

            int idx = 0;
            for (int i = 0; i < Allies + Enemies; i++)
            {
                int team = i < Allies ? 0 : 1;
                var b = new Bot(idx++, team) { Name = team == 0 ? AllyNames[i % AllyNames.Length] : EnemyNames[(i - Allies) % EnemyNames.Length] };
                GiveLoadout(b);
                var at = SpawnPoint(team);
                if (!b.Build(at)) continue;
                GiveLoadout(b);   // 2 組目
                b.Prewarm();
                b.Place(at, FaceInto(team, at));
                _bots.Add(b);
                Log($"+ {b.Name} ({(team == 0 ? "ally" : "enemy")}) {b.Main?.Label} {b.Main?.TierLabel} dmg {b.Main?.Damage:0} rpm {b.Main?.Rpm:0} / {b.Sub?.Label} {b.Sub?.TierLabel} dmg {b.Sub?.Damage:0} at {at:F1}");
            }
            { long g0 = Ticks; BotGrenades.Prewarm(); Prof("prewarm grenades", g0); }
            { long j0 = Ticks; PrepareCode(); Prof("prewarm code", j0); Log($"prewarm: code {(Ticks - j0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0}ms ({CodePrepared} methods), clips loaded {Bot.ClipsLoaded}"); }
            BuildHud();
            InstallPatches();
            Now = State.Prep;
            _prepEnd = -1f; _holdSet = false; _titleHidden = 0; _nextTitleLook = 0f;   // 数え始めは、画面が見えてから（TickCountdown）

        }

        // 人が立てない所（壁・箱の中）：腰から頭までの筒が何かに当たる
        public static bool Blocked(Vector3 p)
        {
            int mask = _mask != 0 ? _mask : Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
            return Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.6f, 0.32f, mask, QueryTriggerInteraction.Ignore);
        }

        // 出られない所の地点を外す（開始のとき。木の壁・物のナビメッシュの穴がもう開いている）：
        //   自分の側の真ん中まで、道がつながっていて、道の上を体が通れること（細いすき間を通る道は、ナビメッシュではつながっていても体が通れない）
        static void PruneCutOff()
        {
            int before = _all.Count;
            var cut = new List<Vector3>();
            foreach (var team in new[] { 0, 1 })
            {
                var c = Center(team);
                if (!NavMesh.SamplePosition(c, out var ch, 6f, NavMesh.AllAreas)) continue;
                foreach (var p in _pools[team].ToList())
                    if (!Reachable(p, ch.position)) { _pools[team].Remove(p); cut.Add(p); }
            }
            var mid = (Center(0) + Center(1)) / 2f;
            if (NavMesh.SamplePosition(mid, out var mh, 8f, NavMesh.AllAreas))
                foreach (var p in _all.ToList())
                    if (!cut.Contains(p) && !Reachable(p, mh.position)) cut.Add(p);
            if (_all.Count - cut.Count >= 20) _all.RemoveAll(p => cut.Contains(p));
            SpawnPointsCutOff = cut.Count;
            // 開始前に閉じた所に出てしまったボットは、自分の側の出現地点へ移す
            foreach (var bt in _bots)
            {
                if (bt.Go == null || !bt.Alive) continue;
                var c = Center(bt.Team);
                if (!NavMesh.SamplePosition(c, out var ch, 6f, NavMesh.AllAreas) || Reachable(bt.Pos, ch.position)) continue;
                var to = SpawnPoint(bt.Team);
                Log($"{bt.Name} started in a closed spot {bt.Pos:F1}; moved to {to:F1}");
                bt.Place(to, FaceInto(bt.Team, to));
            }
            try { var st = NavMesh.GetSettingsByIndex(0); Log($"navmesh agent radius {st.agentRadius:0.00}, height {st.agentHeight:0.00}, climb {st.agentClimb:0.00}"); } catch { }
            Log($"spawn points cut off from the map: {cut.Count} ({string.Join(" ", cut.Take(8).Select(p => p.ToString("F1")))}); left {_all.Count}, pools {_pools[0].Count}/{_pools[1].Count}");
        }
        static int _cutLogs;
        // 閉じ込められた所の近く（3m）の出現地点は、この試合では使わない
        public static int SpawnsBanned;
        public static void BanSpawnsNear(Vector3 p)
        {
            int n = 0;
            bool Near(Vector3 q) => new Vector2(q.x - p.x, q.z - p.z).sqrMagnitude < 9f;
            if (_all.Count(q => !Near(q)) >= 20) n += _all.RemoveAll(Near);
            foreach (var pool in _pools) if (pool.Count(q => !Near(q)) >= 3) pool.RemoveAll(Near);
            SpawnsBanned += n;
            Log($"spawn points near the trap {p:F1} removed: {n}; left {_all.Count}");
        }
        // 人（プレイヤー・ボット）の当たりか
        public static bool IsPerson(Collider c)
        {
            if (c == null) return false;
            var fps = Refs.Fps;
            if (fps != null && c.transform.IsChildOf(fps.transform)) return true;
            foreach (var b in _bots) if (b.Go != null && c.transform.IsChildOf(b.Go.transform)) return true;
            return false;
        }

        static bool Reachable(Vector3 from, Vector3 to)
        {
            if (Bot.BodyBlocked(from)) return false;
            if (!NavMesh.SamplePosition(from, out var fh, 0.5f, NavMesh.AllAreas)) return false;   // ナビメッシュから外れた地点（給水塔の南のくぼみなど）は使わない
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(fh.position, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            var cs = path.corners;
            int mask = _mask != 0 ? _mask : Physics.DefaultRaycastLayers;
            for (int i = 1; i < cs.Length; i++)
            {
                float len = Vector3.Distance(cs[i - 1], cs[i]);
                for (float d = 0f; d <= len; d += 0.25f)
                {
                    var q = Vector3.Lerp(cs[i - 1], cs[i], len > 0f ? d / len : 0f);
                    if (Physics.CheckCapsule(q + Vector3.up * 0.4f, q + Vector3.up * 1.1f, 0.16f, mask, QueryTriggerInteraction.Ignore))
                    {
                        if (_cutLogs++ < 10) { var h = Physics.OverlapCapsule(q + Vector3.up * 0.4f, q + Vector3.up * 1.1f, 0.16f, mask, QueryTriggerInteraction.Ignore).FirstOrDefault(); Log($"cut off: path from {from:F1} blocked at {q:F2} by '{h?.name}' parent '{h?.transform.parent?.name}' layer {(h != null ? LayerMask.LayerToName(h.gameObject.layer) : "")} size {h?.bounds.size:F1}"); }
                        return false;
                    }
                }
            }
            return true;
        }

        static Vector3 Center(int team) => _pools[team].Count == 0 ? Vector3.zero : _pools[team].Aggregate(Vector3.zero, (a, p) => a + p) / _pools[team].Count;

        static Quaternion FaceInto(int team, Vector3 at)
        {
            var d = Center(1 - team) - at; d.y = 0f;
            return d.sqrMagnitude > 0.01f ? Quaternion.LookRotation(d) : Quaternion.identity;
        }

        // プレイヤーが使える武器（大型）を、ボット用の値にする
        static void BuildWeapons()
        {
            _weapons.Clear(); _subs.Clear();
            var ws = Refs.Inv?.WeaponData?.Weapons;
            if (ws == null) return;
            for (int i = 0; i < ws.Count; i++)
            {
                var wi = ws[i];
                if (wi?.Weapon == null || (wi.Type != WeaponItem.SlotType.Big && wi.Type != WeaponItem.SlotType.Small)) continue;
                bool sub = wi.Type == WeaponItem.SlotType.Small;
                if (!Weapons.Released(wi.Id)) continue;
                string prefab = wi.Weapon.gameObject.name;
                string low = prefab.ToLowerInvariant();
                if (low.Contains("old") || low.Contains("rpg") || low.Contains("1212")) continue;
                var bw = wi.Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
                AudioClip[] fire = null, reload = null;
                try
                {
                    var fc = wi.Weapon.fireClips;
                    if (fc != null && fc.Count > 0) { fire = new AudioClip[fc.Count]; for (int k = 0; k < fc.Count; k++) fire[k] = fc[k]; }
                    reload = new[] { wi.Weapon.ReloadClip }.Where(c => c != null).ToArray();
                }
                catch { }
                float muzzle = bw != null ? bw.MuzzleDamage : 40f;
                var w = new BotWeapon { Prefab = prefab, Label = SafeName(wi), Item = wi, IsSub = sub, Rpm = Mathf.Max(60f, wi.Weapon.fireRate), Range = sub ? 30f : 45f, Reload = sub ? 1.8f : 2.4f, Mag = sub ? 15 : 30, Semi = !wi.Weapon.supportsAuto };
                if (low.Contains("saiga")) { w.Range = 14f; w.Mag = 8; w.Reload = 2.8f; muzzle *= 4f; }
                else if (low.Contains("751") || low.Contains("howa")) { w.Range = 90f; w.Mag = 5; w.Reload = 3f; }
                else if (low.Contains("pkp")) { w.Mag = 100; w.Reload = 5f; w.Range = 60f; }
                else if (low.Contains("mp5") || low.Contains("unp45") || low.Contains("vityag") || low.Contains("ar75") || low.Contains("pm40")) { w.Range = 30f; }
                // Update 23 の武器：二連銃（2 発ずつ・散弾。ダメージは 2 発分の合計）、ボルトアクション
                else if (low.Contains("double barrel")) { w.Range = 14f; w.Mag = 2; w.Reload = 3f; }
                else if (low.Contains("sr20")) { w.Range = 90f; w.Mag = 5; w.Reload = 3f; }
                // 1 発のダメージ：プレイヤーの弾と同じ大きさ（銃口のダメージの約 8 割が胴に入る。防具はゲームの処理で引かれる）
                w.Damage = muzzle * 0.82f;
                w.Kick = Mathf.Lerp(0.14f, 0.02f, Mathf.Clamp01(wi.Control / 100f));
                // 構えと反動（ゲームのエルゴノミクス・コントロールの値から）
                w.Kind = (low.Contains("saiga") || low.Contains("double barrel")) ? "shotgun" : (low.Contains("751") || low.Contains("howa") || low.Contains("sr20")) ? "sniper" : low.Contains("pkp") ? "lmg" : sub ? "pistol" : (low.Contains("mp5") || low.Contains("unp45") || low.Contains("vityag") || low.Contains("ar75") || low.Contains("pm40") || low.Contains("aksu") || low.Contains("vector") || low.Contains("uzi") || low.Contains("p90") || low.Contains("mp9") || low.Contains("ppsh")) ? "smg" : "rifle";
                w.Ergo = wi.Ergonomic;
                float ergo01 = Mathf.Clamp01(wi.Ergonomic / 100f);
                float baseAds = w.Kind switch { "sniper" => 0.45f, "lmg" => 0.5f, "shotgun" => 0.3f, "smg" => 0.22f, "pistol" => 0.16f, _ => 0.3f };
                w.AdsTime = baseAds * Mathf.Lerp(1.35f, 0.7f, ergo01);
                w.HipRange = w.Kind switch { "shotgun" => 12f, "smg" => 9f, "pistol" => 7f, "lmg" => 4f, "sniper" => 2f, _ => 6f };
                w.HipSpread = (w.Kind switch { "shotgun" => 3f, "smg" => 3f, "pistol" => 2.6f, "lmg" => 6f, "sniper" => 9f, _ => 4.5f }) * Mathf.Lerp(1.15f, 0.85f, ergo01);
                w.KickDeg = w.Kick * 7f * (w.Kind == "sniper" ? 2f : w.Kind == "shotgun" ? 2.5f : 1f);
                // マガジンの大きさはゲームのマガジンのデータから
                try { foreach (var m in Refs.Inv.MagData.Mags) if (m != null && m.WeaponName == w.Label && m.MaxAmmoCount > 0) { w.Mag = m.MaxAmmoCount; break; } } catch { }
                w.FireClips = fire; w.ReloadClips = reload;
                (sub ? _subs : _weapons).Add(w);
            }
            Log("weapons: " + string.Join(", ", _weapons.Concat(_subs).Select(w => $"{w.Label}({w.Prefab}) {w.Kind} dmg {w.Damage:0} kick {w.Kick:0.00} ergo {w.Ergo:0} ads {w.AdsTime:0.00}s hip<{w.HipRange:0}m rpm {w.Rpm:0} mag {w.Mag}{(w.Semi ? " semi" : "")}{(w.IsSub ? " sub" : "")} sounds {w.FireClips?.Length ?? 0}/{w.ReloadClips?.Length ?? 0}")));
            try { Log($"footsteps enabled {Il2CppCoop.CoopPuppet.FootstepsEnabled}"); Il2CppCoop.CoopPuppet.FootstepsEnabled = true; } catch { }
        }

        // 出現ごとの武器：メインとサブをランダムに、レアリティはほとんどレジェンダリー
        public const float LoadoutChange = 0.2f;
        public static void Refill(Bot b)
        {
            foreach (var w in new[] { b.Main, b.Sub }) if (w != null) { w.Loaded = w.Mag; w.Reserve = w.Mag * (Survival.StartMags - 1) + Ammo; }
            b.Weapon = b.Main ?? b.Sub;
        }
        // 装備：ボットごとに 2 組（開始前に作って、見た目の武器のアタッチメントも付けておく）。復活のときの持ち替えはこの 2 組の間だけ
        //   （試合中に新しい武器を作ると、アタッチメントの模型の読み込み・色合わせで 0.1〜0.4 秒固まっていた）
        public const int KitsPerBot = 2;
        public static void GiveLoadout(Bot b)
        {
            if (b.Kits.Count >= KitsPerBot)
            {
                int cur = b.Kits.FindIndex(k => k.Main == b.Main);
                int pick = UnityEngine.Random.Range(0, b.Kits.Count - 1);
                if (cur >= 0 && pick >= cur) pick++;
                b.Main = b.Kits[pick].Main; b.Sub = b.Kits[pick].Sub;
                Refill(b);
                return;
            }
            int reserve(BotWeapon w) => w.Mag * (Survival.StartMags - 1) + Ammo;
            Tier? roll() => UnityEngine.Random.value < LegendaryShare ? Tier.Legendary : Tier.Elite;
            var m = _weapons.Count > 0 ? _weapons[UnityEngine.Random.Range(0, _weapons.Count)] : null;
            var s = _subs.Count > 0 ? _subs[UnityEngine.Random.Range(0, _subs.Count)] : null;
            b.Main = m?.Instance(roll(), reserve(m));
            b.Sub = s?.Instance(roll(), reserve(s));
            b.Weapon = b.Main ?? b.Sub;
            if (b.Main != null || b.Sub != null) b.Kits.Add((b.Main, b.Sub));
        }

        // ゲームの防具の中で、いちばん吸収率の高いレジェンダリーのヘルメットとボディアーマー
        static void FindLegendArmor()
        {
            LegendHelmet = LegendVest = null;
            try
            {
                foreach (var a in Refs.Inv.ArmorData.Armor)
                {
                    if (a == null) continue;
                    int r; try { r = (int)a.GetRarity(); } catch { continue; }
                    if (r != 4) continue;
                    if (a.Type == Armor.ArmorType.Helmet) { if (LegendHelmet == null || a.DamageConsumptionPercent > LegendHelmet.DamageConsumptionPercent) LegendHelmet = a; }
                    else if (LegendVest == null || a.DamageConsumptionPercent > LegendVest.DamageConsumptionPercent) LegendVest = a;
                }
            }
            catch (Exception e) { Log("armor search failed: " + e.Message); }
            int pct = (LegendHelmet?.DamageConsumptionPercent ?? 0) + (LegendVest?.DamageConsumptionPercent ?? 0);
            ArmorCut = Mathf.Clamp(pct / 100f, 0f, 0.8f);
            Log($"legendary armor: helmet {LegendHelmet?.GetName()} {LegendHelmet?.DamageConsumptionPercent}% vest {LegendVest?.GetName()} {LegendVest?.DamageConsumptionPercent}% → bots take x{1f - ArmorCut:0.00}");
        }

        // 体力の回復（撃たれずに RegenDelay 秒）と、構えられないときの記録
        static float _aimHeldFrom = -1f, _aimLogAt = -99f;
        static int _safeLogs;
        static void TickPlayer()
        {
            var phm = Phm;
            if (phm != null && Now == State.Live && !PlayerDead && Time.time - _playerHurtAt > RegenDelay && phm.Health < phm.MaxHealth)
            {
                _regenAcc += RegenPerSec * Time.deltaTime;
                int add = (int)_regenAcc;
                if (add > 0) { _regenAcc -= add; try { phm.Health = Math.Min(phm.MaxHealth, phm.Health + add); } catch { } }
            }
            try
            {
                var mouse = UnityEngine.InputSystem.Mouse.current;
                var fps = Refs.Fps;
                if (fps == null) return;
                WatchPlayer(fps);
                // ゲームの「安全な場所」（エレベーターの近く）では銃を下げて撃てない。ボット戦では全部が戦う場所
                if (fps.inSafeZone && Now != State.Off) { fps.inSafeZone = false; if (_safeLogs++ < 3) Log("safe zone flag cleared (weapon would be lowered)"); }
                if (mouse == null) return;
                if (!mouse.rightButton.isPressed) { _aimHeldFrom = -1f; return; }
                if (_aimHeldFrom < 0f) _aimHeldFrom = Time.time;
                var aim = fps._aimState;
                if (aim == Il2CppDemo.Scripts.Runtime.Character.FPSAimState.Aiming || aim == Il2CppDemo.Scripts.Runtime.Character.FPSAimState.PointAiming) return;
                if (Time.time - _aimHeldFrom < 0.5f || Time.time - _aimLogAt < 5f) return;
                _aimLogAt = Time.time;
                Log($"aim held but not aiming: aim {aim} action {fps._actionState} pause {fps.IsPauseMenuOpened} safe {fps.inSafeZone} item {fps.GetActiveItem()?.name} dead {PlayerDead}");
            }
            catch (Exception e) { Core.LogOnce("botaimdiag", "[bots] aim check failed: " + e.Message); }
        }

        // 調査用の記録：プレイヤーの位置の飛び（こちらの Teleport 以外）・持ち替え・動いた範囲
        static Vector3 _lastPlayerPos; static IntPtr _lastItem; static int _jumpLogs, _switchLogs;
        static float _pMinX = 999f, _pMaxX = -999f, _pMinZ = 999f, _pMaxZ = -999f;
        public static int PlayerJumps;
        static void WatchPlayer(Il2CppDemo.Scripts.Runtime.Character.FPSController fps)
        {
            var pos = fps.transform.position;
            if (Now == State.Live)
            {
                _pMinX = Math.Min(_pMinX, pos.x); _pMaxX = Math.Max(_pMaxX, pos.x); _pMinZ = Math.Min(_pMinZ, pos.z); _pMaxZ = Math.Max(_pMaxZ, pos.z);
                float d = _lastPlayerPos == Vector3.zero ? 0f : Vector3.Distance(pos, _lastPlayerPos);
                if (d > 1.5f && Time.time - Arena.LastTeleportAt > 0.5f)
                {
                    PlayerJumps++;
                    if (_jumpLogs++ < 15)
                    {
                        string near = string.Join(", ", _bots.Where(b => b.Alive).Select(b => $"{b.Name} {Vector3.Distance(b.Pos, pos):0.0}m"));
                        Log($"PLAYER JUMP {d:0.0}m {_lastPlayerPos:F1} -> {pos:F1} dt {Time.deltaTime:0.000} item {fps.GetActiveItem()?.name} aim {fps._aimState} action {fps._actionState} dead {PlayerDead} | bots {near}");
                    }
                }
            }
            _lastPlayerPos = pos;
            var item = fps.GetActiveItem();
            var ip = item != null ? item.Pointer : IntPtr.Zero;
            if (ip != _lastItem)
            {
                if (_lastItem != IntPtr.Zero && _switchLogs++ < 30) Log($"player switched to {item?.name} at {pos:F1} (aim {fps._aimState} action {fps._actionState})");
                _lastItem = ip;
            }
        }
        static void LogPlayerRange() => Log($"player moved within x {_pMinX:0.0}..{_pMaxX:0.0} z {_pMinZ:0.0}..{_pMaxZ:0.0} (arena x {BotArena.MinX:0.0}..{BotArena.MaxX:0.0} z {BotArena.MinZ:0.0}..{BotArena.MaxZ:0.0}), jumps {PlayerJumps}");

        // プレイヤーの最大体力を PlayerHp にする（試合の場面だけ。拠点に戻るとゲームが元の値で作り直す）
        static void KeepPlayerHp(bool fill)
        {
            var phm = Phm;
            if (phm == null) return;
            try
            {
                var run = Stash.Pending;
                if (run != null && run.OwnMaxHp < 0 && phm.MaxHealth != PlayerHp && phm.MaxHealth > 0) { run.OwnMaxHp = phm.MaxHealth; Stash.SavePending(); Log($"own max health {phm.MaxHealth} recorded"); }
                if (phm.MaxHealth != PlayerHp) { phm.MaxHealth = PlayerHp; if (phm.Health > PlayerHp) phm.Health = PlayerHp; fill |= Now == State.Prep; }
                if (fill) phm.Health = PlayerHp;
            }
            catch { }
        }

        // プレイヤーにレジェンダリーの防具を着せる（元の装備は開始時に記録済み。拠点で戻す）
        static void WearLegendArmor()
        {
            var inv = Refs.Inv;
            if (inv == null || Stash.Pending?.ArmorLent != true) return;
            try
            {
                if (LegendHelmet != null) inv.HelmetEquipped = LegendHelmet.Clone();
                if (LegendVest != null) inv.VestEquipped = LegendVest.Clone();
                Log($"player armor: {inv.HelmetEquipped?.GetName()} / {inv.VestEquipped?.GetName()}");
                Survival.GiveBotGrenades(inv);
                Log("player grenades: " + Survival.GrenadeText(inv));
            }
            catch (Exception e) { Log("player armor failed: " + e.Message); }
        }

        static string SafeName(WeaponItem wi) { try { return wi.GetName(); } catch { return wi.Weapon.gameObject.name; } }

        // 復活する場所（CoD のチームデスマッチの考え方）：
        //   ・敵から近すぎる所・敵から見えている所には出さない（出た瞬間に撃たれない）
        //   ・生きている味方の近く（少し離れた後ろ側）を好む。味方がいなければ自分の側
        //   ・敵が自分の側に入り込んでいれば、反対側へ移ることもある（出現の入れ替わり）
        //   ・同じ所に続けて出さない
        public static int SpawnsSeen, SpawnsNear, SpawnsBlocked, SpawnPointsRemoved, SpawnPointsCutOff;
        static readonly List<(Vector3 p, float at)> _recentSpawns = new();
        public static Vector3 SpawnPoint(int team)
        {
            if (_all.Count == 0) return Refs.Fps?.transform.position ?? Vector3.zero;
            if (Now != State.Live) return PoolPoint(team);   // 試合の前は自分の側
            var enemies = EnemiesOf(team).ToList();
            var mates = new List<Vector3>();
            foreach (var b in _bots) if (b.Alive && b.Team == team && b.Go != null) mates.Add(b.Pos);
            if (team == 0 && Refs.Fps != null && !PlayerDead) mates.Add(Refs.Fps.transform.position);
            var own = Center(team);
            _recentSpawns.RemoveAll(r => Time.time - r.at > 4f);
            Vector3 best = Vector3.zero; float bestScore = float.MinValue; bool bestSeen = true; float bestEnemy = 0f;
            int tries = Math.Min(_all.Count, 48);
            for (int k = 0; k < tries; k++)
            {
                var p = _all[UnityEngine.Random.Range(0, _all.Count)];
                float dE = 999f; bool seen = false;
                var eye = p + Vector3.up * 1.5f;
                foreach (var (_, c) in enemies)
                {
                    float d = Vector3.Distance(c, p);
                    dE = Math.Min(dE, d);
                    if (!seen && d < ViewRange && Clear(c, eye)) seen = true;
                }
                float score = Math.Min(dE, 35f) * 2f;
                if (dE < 10f) score -= 400f;
                if (seen) score -= 300f;
                // 味方：6〜20m に誰かいれば加点（近すぎると一緒に倒される）
                float dM = 999f; foreach (var m in mates) dM = Math.Min(dM, Vector3.Distance(m, p));
                if (mates.Count > 0) { if (dM > 5f && dM < 20f) score += 40f; else if (dM <= 2f) score -= 60f; }
                // 自分の側を少し好む
                score -= Vector3.Distance(p, own) * 0.5f;
                foreach (var r in _recentSpawns) if (Vector3.Distance(r.p, p) < 4f) score -= 80f;
                foreach (var b in _bots) if (b.Alive && b.Go != null && Vector3.Distance(b.Pos, p) < 1.2f) score -= 200f;
                if (Blocked(p)) score -= 2000f;
                score += UnityEngine.Random.value * 10f;
                if (score > bestScore) { bestScore = score; best = p; bestSeen = seen; bestEnemy = dE; }
            }
            if (Blocked(best)) SpawnsBlocked++;
            _recentSpawns.Add((best, Time.time));
            SpawnsSeen++; if (bestSeen || bestEnemy < 10f) SpawnsNear++;
            return best;
        }

        // 自分の側の出現地点（試合の前）：8 か所を試して、敵の側からいちばん遠い所
        static Vector3 PoolPoint(int team)
        {
            var pool = _pools[team].Count > 0 ? _pools[team] : _all;
            Vector3 best = pool[0]; float bestD = -1f;
            for (int k = 0; k < 8; k++)
            {
                var p = pool[UnityEngine.Random.Range(0, pool.Count)];
                float d = Vector3.Distance(p, Center(1 - team));
                foreach (var b in _bots) if (b.Alive && b.Go != null && Vector3.Distance(b.Pos, p) < 1.2f) d -= 50f;
                if (d > bestD) { bestD = d; best = p; }
            }
            return best;
        }

        public static Vector3 EnemySide(int team) => Center(1 - team);

        public static Vector3 RoamPoint(Bot b)
        {
            if (_all.Count == 0) return b.Pos;
            // 半分は真ん中あたり、残りは相手の側
            var mid = (Center(0) + Center(1)) / 2f;
            if (UnityEngine.Random.value < 0.5f)
            {
                var near = _all.OrderBy(p => Vector3.Distance(p, mid)).Take(Math.Max(8, _all.Count / 3)).ToList();
                return near[UnityEngine.Random.Range(0, near.Count)];
            }
            var enemy = _pools[1 - b.Team];
            return enemy.Count > 0 ? enemy[UnityEngine.Random.Range(0, enemy.Count)] : _all[UnityEngine.Random.Range(0, _all.Count)];
        }

        // ---------- 開始・毎フレーム ----------
        public static void Begin()
        {
            try { PruneCutOff(); } catch (Exception e) { Log("prune failed: " + e.Message); }
            Now = State.Live;
            _liveAt = Time.realtimeSinceStartup;

            Log("live");
        }

        public static void Tick(float now)
        {
            if (Now == State.Off) return;
            FrameProbe();
            long tickStart = _sw.ElapsedTicks;
            float dt = Time.deltaTime;
            var fps = Refs.Fps;
            if (fps != null && dt > 0f)
            {
                var p = fps.transform.position;
                _playerSpeed = Mathf.Lerp(_playerSpeed, (p - _prevPlayer).magnitude / dt, 0.2f);
                var pv = Vector3.ClampMagnitude((p - _prevPlayer) / dt, 9f);   // 移した瞬間の飛びは抑える
                _playerVel = Vector3.Lerp(_playerVel, pv, 0.25f);
                _prevPlayer = p;
            }
            BotGrenades.Tick();
            Footsteps();
            TickAimChecks();
            TickCountdown();
            KeepPlayerHp(false);
            TickPlayer();
            float hpFrac = 1f; try { var ph = Phm; if (ph != null && ph.MaxHealth > 0f) hpFrac = ph.Health / ph.MaxHealth; } catch { }
            BotHud.Tick(_deadUntil - Time.time, _killedBy, Now == State.Over, hpFrac);
            if (Now == State.Live)
            {
                foreach (var b in _bots)
                {
                    try
                    {
                        long t0 = _sw.ElapsedTicks;
                        if (b.Alive) { b.Tick(dt, SkillFor(b.Team)); Prof("think", t0); }
                        else if (Time.time >= b.RespawnAt) { var at = SpawnPoint(b.Team); b.Respawn(at, FaceInto(b.Team, at)); Prof("respawn", t0); Event("respawn"); }
                        t0 = _sw.ElapsedTicks; b.Cleanup(false); Prof("cleanup", t0);
                    }
                    catch (Exception e) { Core.LogOnce("bottick" + b.Index, "[bots] tick failed: " + e); }
                }
                // 生きているのに遊べる範囲の外（非常口の中など）に 1 秒いたら、味方の側へ戻す
                if (fps != null && !PlayerDead && BotArena.Active)
                {
                    var pp = fps.transform.position;
                    if (BotArena.Inside(pp, -0.5f)) _outsideSince = -1f;
                    else if (_outsideSince < 0f) _outsideSince = Time.time;
                    else if (Time.time - _outsideSince > 1f)
                    {
                        var at = SpawnPoint(0);
                        Log($"player outside the arena at {pp:F2} (last teleport {Time.time - Arena.LastTeleportAt:0.0}s ago, deaths {PlayerDeaths}) → back to {at:F1}");
                        Arena.Teleport(at, Center(1) - at); _outsideSince = -1f; PlayerReturned++;
                    }
                }
                var phm = Phm;
                if (phm != null && _protectUntil > 0f && Time.time >= _protectUntil) { _protectUntil = 0f; try { phm.invincible = false; } catch { } }
                if (Score[0] >= ScoreLimit || Score[1] >= ScoreLimit || now - _liveAt >= TimeLimit) Finish();
            }
            else if (Now == State.Over && now - _overAt >= ResultSeconds)
            {
                Now = State.Off;
                foreach (var b in _bots) b.Cleanup(true);
                _bots.Clear();
                BotGrenades.Clear();
                Arena.LeaveBots();
            }
            // 動いたボットの当たりを、すぐ物理に反映する（しないと、次の物理の更新まで弾が古い位置の当たりを見て、走っているボットに届かないことがあった）
            if (!OldHit) { long s0 = _sw.ElapsedTicks; Physics.SyncTransforms(); HitSyncs++; Prof("sync physics", s0); }
            { long h0 = _sw.ElapsedTicks; UpdateHud(now); Prof("hud", h0); }
            _ourMs = (_sw.ElapsedTicks - tickStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        // ---------- 重さの計測（固まりの原因を探す） ----------
        static readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
        static readonly Dictionary<string, double> _profMs = new(), _profMax = new();
        static double _ourMs; static string _events = ""; static float _probeAt; static int _frames, _f50, _f100; static float _worst; static double _ourWorst;
        public static int Hitches50, Hitches100, SpikeLogs; public static float WorstFrameMs;
        public static long Ticks => _sw.ElapsedTicks;
        // ボットの処理を前もって機械語にしておく（試合が始まった最初のフレームに、初めて動く処理の変換で 30ms ほど固まっていた）
        public static int CodePrepared; static bool _codeReady;
        static void PrepareCode()
        {
            if (_codeReady) return;
            _codeReady = true;
            const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var ty in typeof(Bot).Assembly.GetTypes())
            {
                if (!ty.Name.StartsWith("Bot") && ty.Name != "Cover" && ty.Name != "Arena") continue;
                if (ty.ContainsGenericParameters || ty.Name.EndsWith("Test") || ty.Name.EndsWith("Probe")) continue;
                foreach (var m in ty.GetMethods(BF))
                {
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); CodePrepared++; } catch { }
                }
            }
        }
        public static void Prof(string k, long t0)
        {
            double ms = (_sw.ElapsedTicks - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            _profMs[k] = (_profMs.TryGetValue(k, out var a) ? a : 0) + ms;
            // 1 つの処理が 12ms を超えたら記録（どこで固まるか）
            if (ms > 12.0 && Now == State.Live && SpikeLogs < 40) { SpikeLogs++; Log($"perf spike {k} {ms:0.0}ms events: {_events}"); }
            if (!_profMax.TryGetValue(k, out var m) || ms > m) _profMax[k] = ms;
        }
        public static void Event(string e) { if (_events.Length < 200) _events += e + " "; }
        static void FrameProbe()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (Now == State.Live)
            {
                _frames++;
                if (ms > 50f) { _f50++; Hitches50++; }
                if (ms > 100f) { _f100++; Hitches100++; }
                if (ms > _worst) _worst = ms;
                if (ms > WorstFrameMs) WorstFrameMs = ms;
                if (_ourMs > _ourWorst) _ourWorst = _ourMs;
                if (ms > 70f) Log($"perf hitch {ms:0}ms (our tick last frame {_ourMs:0.0}ms) events: {_events}");
            }
            _events = "";
            if (Time.unscaledTime - _probeAt >= 15f)
            {
                if (_frames > 0)
                    Log($"perf {_frames / Mathf.Max(0.01f, Time.unscaledTime - _probeAt):0} fps, >50ms {_f50}, >100ms {_f100}, worst {_worst:0}ms, our worst {_ourWorst:0.0}ms | " + string.Join(", ", _profMs.Select(kv => $"{kv.Key} {kv.Value / Mathf.Max(1, _frames):0.00}/f max {_profMax[kv.Key]:0.0}")));
                _probeAt = Time.unscaledTime; _frames = _f50 = _f100 = 0; _worst = 0f; _ourWorst = 0; _profMs.Clear(); _profMax.Clear();
            }
        }

        // 勝ったときのドル：敵の数・敵の強さが多いほど、味方が少ないほど多い（最高 $5,000、$50 単位）
        public const int MaxReward = 10000;   // いちばん上（100 ポイント）
        public static int TopReward(int score) => Math.Clamp(score, 50, 100) * 100;
        // 勝利報酬：敵が多く強いほど、味方が少なく弱いほど多い（味方 1 人ごとに、イージー -5%・ノーマル -10%・ハード -15%・エキスパート -20%）
        public static int RewardFor(int enemies, int skill, int allies, int allySkill = 2, int score = 50)
        {
            int top = TopReward(score);
            float perAlly = 0.05f * (Math.Clamp(allySkill, 0, 3) + 1);
            float r = top * (Math.Clamp(enemies, 1, 5) / 5f) * ((Math.Clamp(skill, 0, 3) + 1) / 4f) * (1f - perAlly * Math.Clamp(allies, 0, 4));
            return Math.Clamp((int)Math.Round(r / 50f) * 50, 50, top);
        }
        public static int Reward, MasteryKills;
        static bool _quit;
        static void Finish()
        {
            Now = State.Over;
            Reward = 0;
            if (!_quit && Score[0] > Score[1])
            {
                Reward = RewardFor(Enemies, Skill, Allies, AllySkill, ScoreLimit);
                var run = Stash.Pending;
                if (run != null) { run.BotReward = Reward; Stash.SavePending(); }
                BotHud.Popup(Main.T($"勝利報酬  <color=#FFD23C>+${Reward:N0}</color>", $"WIN REWARD  <color=#FFD23C>+${Reward:N0}</color>"));
                Log($"won: reward ${Reward}");
            }
            _quit = false;
            _overAt = Time.realtimeSinceStartup;
            foreach (var b in _bots) if (b.Alive) b.Target = null;
            Log($"over: {Score[0]} - {Score[1]}, player {PlayerKills}/{PlayerDeaths}");
            LogPlayerRange(); Log($"hit parts: ray {Bot.PartRayHits}, near {Bot.PartNearHits}; parts [{string.Join(", ", PartsHit)}]");
            var rows = _bots.Select(b => new BotBoard.Row { Name = b.Name, Team = b.Team, Kills = b.Kills, Deaths = b.Deaths, Hs = b.Hs, Score = b.Kills * KillPoints + b.Hs * HeadPoints })
                .Append(new BotBoard.Row { Name = Main.T("あなた", "You"), Team = 0, Kills = PlayerKills, Deaths = PlayerDeaths, Hs = PlayerHs, Score = PlayerScore, You = true }).ToList();
            BotBoard.Show(rows, Score[0], Score[1], Main.T("チームデスマッチ", "TEAM DEATHMATCH") + "   ·   " + MapLabel + "   ·   " + SkillsLabel);
            Log($"board: banner {BotBoard.BannerForTest}, mvp {BotBoard.MvpForTest}, rows {BotBoard.RowsForTest}");
            Log($"weapons: switches {_bots.Sum(b => b.Switches)} shots {_bots.Sum(b => b.Shots)}");
            Log($"actions: slides {_bots.Sum(b => b.Slides)} grenades {_bots.Sum(b => b.Throws)} exploded {BotGrenades.Exploded} reloads {_bots.Sum(b => b.Reloads)}");
            foreach (var b in _bots) Log("  " + b.Describe());
        }

        public static void Quit()
        {
            if (Now == State.Off) return;
            Log("quit by the door");
            _quit = true;
            if (Now != State.Over) Finish();
            _quit = false;
            _overAt = Time.realtimeSinceStartup - ResultSeconds + 2f;
        }

        // ---------- 敵・見えるか ----------
        static PlayerHealthManager _phm;
        static PlayerHealthManager Phm => _phm != null ? _phm : (_phm = Object.FindObjectOfType<PlayerHealthManager>());

        public static IEnumerable<(object t, Vector3 chest)> EnemiesOf(int team)
        {
            foreach (var b in _bots) if (b.Alive && b.Team != team && b.Go != null) yield return (b, b.Chest);
            if (team == 1 && Refs.Fps != null && Now != State.Over && !PlayerDead) yield return (_playerTarget, PlayerChest());
        }

        static Vector3 PlayerChest()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform.position - Vector3.up * 0.3f : Refs.Fps.transform.position + Vector3.up * 1.3f;
        }

        // ボットの弾が当たった部位（null = 外れ）。aimHead：頭を狙った（それ以外は胸）。sigma：ぶれ（m）
        //   プレイヤー：目の高さと足元から体の形を決めて、当たった高さ・横のずれで頭・胴・腕・脚を決める（しゃがむと低くなる）
        //   ボット：その骨の当たりへ光線を引いて、最初に当たった部位
        public static int[] PartCounts = new int[5];   // 頭・胴・腕脚・外れ・（予備）
        public static (string part, float mult) PartHit(object target, Vector3 from, bool aimHead, float sigma)
        {
            static float N() { float u = Mathf.Max(1e-6f, UnityEngine.Random.value), v = UnityEngine.Random.value; return Mathf.Sqrt(-2f * Mathf.Log(u)) * Mathf.Cos(2f * Mathf.PI * v); }
            float vy = N() * sigma, lx = N() * sigma;
            (string, float) R(string p, float m) { PartCounts[p == null ? 3 : p == "head" ? 0 : p == "torso" ? 1 : 2]++; return (p, m); }
            if (target is Bot b)
            {
                var c = b.PartCenter(aimHead ? "head" : "torso") ?? b.Chest;
                var dir = c - from; var side = Vector3.Cross(Vector3.up, dir).normalized;
                var at = c + Vector3.up * vy + side * lx;
                var (p, m) = b.RayPart(new Ray(from, (at - from).normalized), (at - from).magnitude + 2f);
                return R(p, m);
            }
            var cam = Camera.main;
            if (cam == null) return R("torso", TorsoMultiplier);
            float eye = cam.transform.position.y, feet = eye - 1.6f;
            if (Physics.Raycast(cam.transform.position, Vector3.down, out var g, 2.2f, _mask, QueryTriggerInteraction.Ignore)) feet = g.point.y;
            float hgt = Mathf.Max(0.8f, eye - feet);
            float y = (aimHead ? eye - 0.03f : feet + hgt * 0.72f) + vy, ax = Mathf.Abs(lx);
            if (y > eye + 0.12f || y < feet) return R(null, 0f);
            if (y >= eye - 0.13f) return ax <= 0.12f ? R("head", HeadMultiplier) : R(null, 0f);
            if (y >= feet + hgt * 0.5f) return ax <= 0.2f ? R("torso", TorsoMultiplier) : ax <= 0.32f ? R("arm", LimbMultiplier) : R(null, 0f);
            return ax <= 0.18f ? R("leg", LimbMultiplier) : R(null, 0f);
        }

        public static bool Clear(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, _mask, QueryTriggerInteraction.Ignore);

        public static bool AliveTarget(object t) => t is Bot b ? b.Alive : !PlayerDead;
        public static Vector3? PosOf(object t) => t is Bot b ? (b.Alive ? b.Pos : null) : ReferenceEquals(t, _playerTarget) && Refs.Fps != null ? PlayerFeet() : null;
        // プレイヤーの足元（ボットは「足元 + 狙いの高さ」を狙うので、体の中心などを返すと頭の上を狙ってしまう）
        static int _feetFrame = -1; static Vector3 _feet;
        public static Vector3 PlayerFeet()
        {
            if (_feetFrame == Time.frameCount) return _feet;
            _feetFrame = Time.frameCount;
            var cam = Camera.main;
            var top = cam != null ? cam.transform.position : Refs.Fps.transform.position + Vector3.up * 1.5f;
            _feet = Physics.Raycast(top, Vector3.down, out var g, 2.4f, _mask, QueryTriggerInteraction.Ignore) ? g.point : new Vector3(top.x, top.y - 1.6f, top.z);
            if (!_feetLogged && cam != null) { _feetLogged = true; Log($"player root y {Refs.Fps.transform.position.y - _feet.y:0.00} above feet, camera {top.y - _feet.y:0.00}"); }
            return _feet;
        }
        static bool _feetLogged;
        public static Vector3? ChestOf(object t) => t is Bot b ? (b.Alive ? b.Chest : null) : ReferenceEquals(t, _playerTarget) && Refs.Fps != null ? PlayerChest() : null;
        // 走る足音：走っているプレイヤー・ボットの近くの敵のボットが聞く（0.5 秒ごと）
        static float _nextSteps;
        static void Footsteps()
        {
            if (Now != State.Live || Time.time < _nextSteps) return;
            _nextSteps = Time.time + 0.5f;
            var fps = Refs.Fps;
            if (fps != null && !PlayerDead && _playerSpeed > WalkSpeed * 1.2f)
                foreach (var b in _bots) if (b.Team == 1) b.HearSteps(fps.transform.position);
            foreach (var s in _bots)
                if (s.Alive && s.Moving && s.Speed > WalkSpeed * 1.2f)
                    foreach (var b in _bots) if (b.Team != s.Team) b.HearSteps(s.Pos);
        }
        public static Vector3 VelOf(object t) => t is Bot b ? b.Vel : ReferenceEquals(t, _playerTarget) ? _playerVel : Vector3.zero;
        public static bool TargetMoving(object t) => t is Bot b ? b.Moving : _playerSpeed > 1f;
        public static string NameOf(object t) => t is Bot b ? b.Name : ReferenceEquals(t, _playerTarget) ? Main.T("あなた", "You") : "-";

        // ---------- 撃つ・当たる ----------
        public static int Shots;
        public static void OnGunshot(Bot shooter)
        {
            Shots++;
            foreach (var b in _bots) if (b.Team != shooter.Team) b.Hear(shooter.Pos);
        }

        public static int PlayerFires;
        // テスト用：撃った瞬間に、画面の中心の線と銃口からの線がいちばん近い敵の当たりに当たっているか。狙いが敵の進む方向の前・後ろどちらにずれているか
        public static int ProbeShots, ProbeRayOn, ProbeMuzzleOn; public static double ProbeLeadSum, ProbeLeadAbsSum; static int _probeLogs;
        static void ShotProbe()
        {
            var cam = Camera.main; if (cam == null) return;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Bot b = _bots.Where(x => x.Team == 1 && x.Alive && x.Go != null).OrderBy(x => Vector3.Distance(x.Pos, ray.origin)).FirstOrDefault();
            if (b == null) return;
            ProbeShots++;
            int enemy = LayerMask.GetMask("Enemy");
            bool OnBot(Ray r) => Physics.RaycastAll(r, 80f, enemy, QueryTriggerInteraction.Collide).Any(h => h.collider != null && h.collider.transform.IsChildOf(b.Go.transform));
            bool rayOn = OnBot(ray); if (rayOn) ProbeRayOn++;
            bool muzOn = false; string muz = "?";
            var w = Weapons.Active(); var bw = w != null ? w.GetComponentInChildren<Il2CppBallistics.Weapon>(true) : null;
            var sp = bw?.PhysicalBulletSpawnPoint;
            if (sp != null) { muzOn = OnBot(new Ray(sp.position, sp.forward)); if (muzOn) ProbeMuzzleOn++; muz = $"{Vector3.Angle(sp.forward, ray.direction):0.00} deg from the view"; }
            // 胸の高さで、狙いの線が胸からどれだけ前（進む方向）にずれているか
            var c = b.Chest; float tt = Vector3.Dot(c - ray.origin, ray.direction); var q = ray.origin + ray.direction * tt;
            var v = b.Vel; v.y = 0f; float lead = v.sqrMagnitude > 0.25f ? Vector3.Dot(q - c, v.normalized) : 0f;
            ProbeLeadSum += lead; ProbeLeadAbsSum += Math.Abs(lead);
            if (_probeLogs++ < 30) Log($"shot probe at {b.Name} {tt:0.0}m speed {b.Vel.magnitude:0.0}: view line on bot {rayOn}, muzzle line on bot {muzOn} ({muz}), aim ahead of chest {lead:+0.00;-0.00}m, off chest {(q - c).magnitude:0.00}m");
        }
        // 敵を狙って撃ったのに当たらなかった弾を調べる（無敵のように見えるボットの原因を探す）
        //   カメラの光線が敵の体の近く（25cm 以内）を通ったとき、最初に当たった物を記録し、0.3 秒後にその敵に当たりが届いたか見る
        public static int AimedShots, AimedBlocked, AimedLost;
        public static bool OldHit => Environment.GetEnvironmentVariable("FP_BOT_OLDHIT") == "1";
        public static int HitSyncs;
        static readonly List<(Bot b, int hits, int bullets, float at, string first, string part, float muzzle)> _aimChecks = new();
        static int _aimDiagLogs, _maskLogs;
        public static int GamePathBlocked;
        static void CheckAimedShot()
        {
            var cam = Camera.main; if (cam == null) return;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Bot aimed = null; float best = 0.25f, bestT = 0f;
            foreach (var b in _bots)
            {
                if (b.Team != 1 || !b.Alive || b.Go == null) continue;
                foreach (var pt in new[] { b.Pos + Vector3.up * 0.5f, b.Chest, b.Eye })
                {
                    float t = Vector3.Dot(pt - ray.origin, ray.direction);
                    if (t < 0.5f || t > 90f) continue;
                    float d = Vector3.Distance(ray.origin + ray.direction * t, pt);
                    if (d < best) { best = d; aimed = b; bestT = t; }
                }
            }
            if (aimed == null) return;
            AimedShots++;
            string first = "nothing", part = null; bool pathBlocked = false; float muzzle = 0f;
            RaycastHit h = default; bool any = false;
            if (OldHit) any = Physics.Raycast(ray, out h, bestT + 1.5f, Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player"), QueryTriggerInteraction.Ignore);
            else
            {
                // 自分の体・銃・アタッチメント（ドットサイトのレンズなど）は飛ばす。レンズで止まると、届かなかった弾の代わりの当たりが働かなかった
                var me = Refs.Fps != null ? Refs.Fps.transform : null;
                foreach (var x in Physics.RaycastAll(ray, bestT + 1.5f, Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player"), QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
                {
                    if (x.collider == null || (me != null && x.collider.transform.IsChildOf(me))) continue;
                    if (Camera.main != null && x.collider.transform.IsChildOf(Camera.main.transform)) continue;
                    h = x; any = true; break;
                }
            }
            if (any)
            {
                bool own = h.collider.transform.IsChildOf(aimed.Go.transform);
                if (own && h.collider.name.StartsWith("FPSurvival hit ")) part = h.collider.name.Substring("FPSurvival hit ".Length);
                first = $"'{h.collider.name}' ({LayerMask.LayerToName(h.collider.gameObject.layer)}, {h.collider.GetIl2CppType().Name}, parent '{h.collider.transform.parent?.name}') at {h.distance:0.0}m";
                if (!own && h.distance < bestT - 0.4f)
                {
                    AimedBlocked++;
                    if (_aimDiagLogs++ < 40) Log($"aimed shot at {aimed.Name} ({bestT:0.0}m, hp {aimed.Hp:0}) stopped by {first}; bot at {aimed.Pos:F2} inside object {Bot.BodyBlocked(aimed.Pos)}");
                    return;
                }
            }
            // ゲームの弾と同じ通り道（銃口から、武器の当たる層、引き金の当たりも含める）で最初に当たる物
            try
            {
                var w = Weapons.Active(); var bw = w != null ? w.GetComponentInChildren<Il2CppBallistics.Weapon>(true) : null;
                if (bw != null)
                {
                    var sp = bw.PhysicalBulletSpawnPoint;
                    muzzle = bw.MuzzleDamage;
                    int mask = bw.HitMask.value;
                    if (_maskLogs++ < 1) Log($"player weapon hit mask: {string.Join(",", Enumerable.Range(0, 32).Where(i => (mask & (1 << i)) != 0).Select(LayerMask.LayerToName))}");
                    if (sp != null)
                    {
                        var aimPt = ray.origin + ray.direction * bestT;
                        var dir = (aimPt - sp.position).normalized;
                        var hits = Physics.RaycastAll(sp.position, dir, bestT + 1.5f, mask, QueryTriggerInteraction.Collide).OrderBy(x => x.distance).ToArray();
                        var g = hits.FirstOrDefault(x => x.collider != null && !x.collider.transform.IsChildOf(Refs.Fps.transform));
                        if (g.collider != null && !g.collider.transform.IsChildOf(aimed.Go.transform))
                        {
                            first += $"; game bullet path from the muzzle hits '{g.collider.name}' ({LayerMask.LayerToName(g.collider.gameObject.layer)}, trigger {g.collider.isTrigger}, parent '{g.collider.transform.parent?.name}') at {g.distance:0.0}m first";
                            GamePathBlocked++; pathBlocked = true;
                        }
                    }
                }
            }
            catch (Exception e) { Core.LogOnce("aimpath", "[bots] bullet path check failed: " + e.Message); }
            _aimChecks.Add((aimed, aimed.HitsTaken, aimed.BulletHits, Time.time, first, pathBlocked ? null : part, muzzle));
        }
        static void TickAimChecks()
        {
            for (int i = _aimChecks.Count - 1; i >= 0; i--)
            {
                var (b, hits, bullets, at, first, part, muzzle) = _aimChecks[i];
                if (Time.time - at < 0.3f) continue;
                _aimChecks.RemoveAt(i);
                if (b.HitsTaken == hits && b.Alive)
                {
                    AimedLost++;
                    // 狙いの線が最初にこのボットの当たりに当たり、銃口からの道もふさがっていないのに、ゲームの弾が届かなかった：当たったことにする
                    //（走っているボットにゲームの弾が届かないことがあり、無敵に見えていた）
                    bool fallback = part != null && b.BulletHits == bullets && muzzle > 0f && Now == State.Live;
                    if (fallback)
                    {
                        float mult = b.PartsForTest.FirstOrDefault(x => x.name == part).mult;
                        if (mult <= 0f) mult = 1f;
                        _partMult = mult; _lastHitHead = mult > 1.3f; _lastPartAbs = mult;
                        PartsHit.Add(part);
                        OnBotShotByPlayer(b, muzzle * _hitRatio);
                        FallbackHits++;
                    }
                    if (_aimDiagLogs++ < 40) Log($"aimed shot at {b.Name} (hp {b.Hp:0}) did nothing{(fallback ? $" -> counted as a hit on {part} ({muzzle * _hitRatio:0} x{_partMult:0.0})" : "")} (bullets reached its hitboxes {b.BulletHits - bullets}, speed {b.SpeedForTest:0.0} m/s, aiming {AdsForDiag()}); first collider {first}; bot at {b.Pos:F2} inside object {Bot.BodyBlocked(b.Pos)}, hitboxes on {b.PartsForTest.Count(p => p.col != null && p.col.enabled && p.col.gameObject.activeInHierarchy)}/{b.PartsForTest.Count}");
                }
            }
        }

        // ゲームの弾のダメージと銃口のダメージの比（胴に当たった弾から求める）。届かなかった弾の代わりのダメージに使う
        static float _hitRatio = 0.45f;
        public static int FallbackHits;
        static string AdsForDiag() { try { return Refs.Fps != null ? "aim " + Refs.Fps._aimState : "?"; } catch { return "?"; } }
        static void OnPlayerFire()
        {
            PlayerFires++;
            if (Now != State.Live || Refs.Fps == null) return;
            try { CheckAimedShot(); } catch (Exception e) { Core.LogOnce("aimcheck", "[bots] aim check failed: " + e.Message); }
            if (TestMode.Active) try { ShotProbe(); } catch (Exception e) { Core.LogOnce("shotprobe", "[bots] shot probe failed: " + e.Message); }
            var p = Refs.Fps.transform.position;
            foreach (var b in _bots) if (b.Team == 1) b.Hear(p);
        }

        public static void Hit(Bot shooter, object target, float dmg, bool head)
        {
            if (Now != State.Live) return;
            if (target is Bot b) { _lastKillHead = head; b.Hurt(dmg, shooter); return; }
            if (!ReferenceEquals(target, _playerTarget)) return;
            var phm = Phm;
            if (phm == null || Time.time < _protectUntil) return;
            int v = Math.Max(1, (int)Math.Round(dmg * SkillFor(1).DamageToPlayer));
            _lastPlayerHitter = shooter; _lastPlayerHitAt = Time.time; _playerHurtAt = Time.time; _lastPlayerHitHead = head;
            if (shooter != null) BotHud.HitFrom(shooter.Pos);
            try { phm.Damage(v); } catch (Exception e) { Core.LogOnce("botdmg", "[bots] player damage failed: " + e.Message); }
            HitsOnPlayer++;
        }
        public static int HitsOnPlayer;

        // プレイヤーの弾がボットに当たった（ゲームの弾の処理から）
        public static void OnBotShotByPlayer(Bot b, float dmg)
        {
            if (Now != State.Live || b == null || !b.Alive) return;
            PlayerHitsOnBots++; b.HitsTaken++;
            if (b.Team == 0) return;   // 味方には当たってもダメージなし
            bool head = _lastHitHead; _lastHitHead = false;
            _lastPartAbsForRatio = _lastPartAbs;
            bool weak = !head && _lastPartAbs < 0.99f; _lastPartAbs = 1f;
            if (Math.Abs(_partMult - 1f) < 0.01f && Math.Abs(_lastPartAbsForRatio - 1f) < 0.01f)
            {
                try { var w = Weapons.Active(); var bw = w != null ? w.GetComponentInChildren<Il2CppBallistics.Weapon>(true) : null; if (bw != null && bw.MuzzleDamage > 0f) _hitRatio = Mathf.Clamp(Mathf.Lerp(_hitRatio, dmg / bw.MuzzleDamage, 0.3f), 0.15f, 1.2f); } catch { }
            }
            dmg *= _partMult; _partMult = 1f;
            if (_hitLogs++ < 10)
            {
                float muzzle = -1f;
                try { var w = Weapons.Active(); var bw = w != null ? w.GetComponentInChildren<Il2CppBallistics.Weapon>(true) : null; if (bw != null) muzzle = bw.MuzzleDamage; } catch { }
                Log($"player hit {b.Name}: amount {dmg:0.0} weapon muzzle {muzzle:0} hp {b.Hp:0}");
            }
            _lastKillHead = head;
            b.Hurt(dmg, _playerTarget);
            bool killed = !b.Alive;
            // 印：0 白（胴）・1 青（腕・脚）・2 頭・3 倒した・4 頭で倒した
            Link.ShowHitMarker(killed ? (head ? 4 : 3) : head ? 2 : weak ? 1 : 0); MarkersShown++;
            if (weak) WeakMarkers++; if (head) HeadMarkers++;
            if (killed)
            {
                int pts = KillPoints + (head ? HeadPoints : 0);
                PlayerScore += pts;
                BotHud.Popup((head ? Main.T("ヘッドショット  ", "HEADSHOT  ") : "") + $"<color=#FFD23C>+{pts}</color>\n<size=75%>" + Main.T($"{b.Name} を倒した", $"Killed {b.Name}") + "</size>");
            }
        }
        public static int PlayerHitsOnBots;
        static int _hitLogs;

        public static void OnKilled(Bot victim, object by)
        {
            int team = by is Bot k ? k.Team : 0;
            if (team != victim.Team) Score[team]++;
            if (by is Bot kb) { kb.Kills++; if (_lastKillHead) kb.Hs++; }
            else if (ReferenceEquals(by, _playerTarget)) { PlayerKills++; if (_lastKillHead) PlayerHs++; if (victim.Team == 1) { Link.AddBotKill(); MasteryKills++; } }
            victim.Die();
            Feed(by, victim.Name, victim.Team, _lastKillHead);
            _lastKillHead = false;
            Log($"{NameOf(by)} killed {victim.Name} → {Score[0]} - {Score[1]}");
        }

        // プレイヤーが倒れた（ゲームの死亡処理の代わり）：相手に 1 点、自分の側の出現地点で復活
        public static void PlayerDown()
        {
            if (Now != State.Live) return;
            PlayerDeaths++;
            var by = Time.time - _lastPlayerHitAt < 3f ? _lastPlayerHitter : null;
            Score[1]++;
            if (by is Bot k) { k.Kills++; if (_lastPlayerHitHead) k.Hs++; }
            Feed(by, Main.T("あなた", "You"), 0, by != null && _lastPlayerHitHead);
            Log($"player down by {NameOf(by)} → {Score[0]} - {Score[1]}");
            foreach (var b in _bots) if (ReferenceEquals(b.Target, _playerTarget)) b.Target = null;
            _killedBy = by is Bot kb2 ? kb2.Name : null;
            _deadUntil = Time.time + DeathSeconds;
            RespawnPlayer();
            try { Refs.Fps?.ResetActionState(); } catch { }   // 倒された画面の裏で味方の側へ移す（画面が明けるまで撃たれない）
        }

        static void RespawnPlayer()
        {
            var phm = Phm;
            var at = SpawnPoint(0);
            Arena.Teleport(at, Center(1) - at);
            try { if (phm != null) { phm.died = false; phm.Health = phm.MaxHealth; phm.invincible = true; } } catch { }
            _protectUntil = Math.Max(Time.time, _deadUntil) + PlayerProtect;
            _playerHurtAt = -99f;
            try { Refs.Fps?.ResetActionState(); } catch { }
            var inv = Refs.Inv;
            if (inv != null) foreach (var m in inv.MagStored) if (m != null) m.AmmoCount = m.MaxAmmoCount;
            Survival.ResetAmmo(inv, Ammo);
            if (Stash.Pending?.OwnGrenades != null) Survival.GiveBotGrenades(inv);   // 復活ごとに 2 個
            try { var mag = Weapons.Active()?.SelectedMag; if (mag != null) mag.AmmoCount = mag.MaxAmmoCount; } catch { }
        }

        // ---------- 開始前：動けない・カウントダウン ----------
        static float _prepEnd, _holdAt; static bool _holdSet; static Vector3 _hold;
        public static int CountdownShown, HoldResets, Beeps, PlayerReturned;
        static float _outsideSince = -1f;
        public static bool Frozen => Now == State.Prep;
        // 開始してよいか（Arena が見る）：画面が見えてから PrepSeconds 経った
        public static bool PrepOver => _prepEnd > 0f && Time.realtimeSinceStartup >= _prepEnd;
        static int _titleHidden; static float _nextTitleLook;
        public static int AreaTitleHidden => _titleHidden;
        // ゲームの地名の表示（「屋上 / LOOT TIER:」）がカウントダウンに重なるので、ボット戦では消す
        static void HideAreaTitle()
        {
            if (Time.realtimeSinceStartup < _nextTitleLook) return;
            _nextTitleLook = Time.realtimeSinceStartup + 0.25f;
            foreach (var t in Object.FindObjectsOfType<TMP_Text>())
            {
                if (t == null || t.text == null || t.text.IndexOf("loot tier", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (t.gameObject.name.StartsWith("FPSurvival")) continue;
                // 地名の文字と「LOOT TIER」の文字は同じ入れ物の中：入れ物ごと隠す（入れ物が画面全体なら文字だけ）
                var box = t.transform.parent != null ? t.transform.parent.gameObject : t.gameObject;
                bool whole = box.GetComponent<Canvas>() != null || box.GetComponentsInChildren<TMP_Text>(true).Length > 4;
                if (whole)
                {
                    foreach (var s in box.GetComponentsInChildren<TMP_Text>(true))
                        if (s != null && s.gameObject.activeSelf && (s == t || s.rectTransform.anchoredPosition.y > t.rectTransform.anchoredPosition.y - 5f && Mathf.Abs(s.rectTransform.position.x - t.rectTransform.position.x) < 400f && s.rectTransform.position.y - t.rectTransform.position.y < 200f && s.rectTransform.position.y >= t.rectTransform.position.y - 5f))
                        { s.gameObject.SetActive(false); _titleHidden++; Log($"area title text hidden: '{s.gameObject.name}' '{s.text}'"); }
                }
                else if (box.activeSelf) { box.SetActive(false); _titleHidden++; Log($"area title hidden: '{box.name}' (parent '{box.transform.parent?.name}')"); }
            }
        }
        static void TickCountdown()
        {
            var fps = Refs.Fps;
            if ((Now == State.Prep || PlayerDead) && fps != null)
            {
                // 開始まで動けない（向きは変えられる）。動いた分を戻す
                if (!_holdSet || Arena.LastTeleportAt > _holdAt) { _hold = fps.transform.position; _holdSet = true; _holdAt = Time.time; }
                var p = fps.transform.position;
                if (new Vector2(p.x - _hold.x, p.z - _hold.z).sqrMagnitude > 0.0025f || p.y > _hold.y + 0.05f)
                {
                    var cc = fps.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    fps.transform.position = _hold;
                    if (cc != null) cc.enabled = true;
                    HoldResets++;
                }
            }
            if (Now == State.Prep && _prepEnd < 0f && fps != null && Time.timeSinceLevelLoad > 2.5f) { _prepEnd = Time.realtimeSinceStartup + PrepSeconds; Log("countdown started"); }
            if (Now == State.Prep || (Now == State.Live && Time.time - _liveAt < 10f)) { try { HideAreaTitle(); } catch { } }
            if (_prepEnd > 0f && (Now == State.Prep || Now == State.Live)) BotCountdown.Tick(_prepEnd - Time.realtimeSinceStartup, PrepSeconds, Now == State.Live);
            CountdownShown = BotCountdown.Shown; Beeps = BotCountdown.Sounds;
        }

        // ---------- 画面 ----------
        static void BuildHud()
        {
            BotCountdown.Build(Main.T("チームデスマッチ", "TEAM DEATHMATCH"),
                Main.T($"屋上　・　{Allies + 1} 対 {Enemies}　・　{ScoreLimit} ポイント先取　・　{TimeLimit / 60f:0} 分", $"ROOFTOP  ·  {Allies + 1} V {Enemies}  ·  FIRST TO {ScoreLimit}  ·  {TimeLimit / 60f:0} MIN"));
            BotHud.Build();
            PlayerScore = 0; _deadUntil = -1f; _playerHurtAt = -99f; _killedBy = null;
            _feed = Arena.AddHudText("bots feed", 24f, new Vector2(1f, 1f), new Vector2(-30f, -170f), TextAlignmentOptions.TopRight, new Vector2(760f, 220f));
            _aimName = Arena.AddHudText("bots aim name", 24f, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), TextAlignmentOptions.Center, new Vector2(400f, 50f));
            if (_aimName != null) _aimName.gameObject.SetActive(false);
            FeedLog.Clear();
            _marks.Clear();
            foreach (var b in _bots.Where(b => b.Team == 0))
            {
                var t = Arena.AddHudText("bots mark " + b.Index, 26f, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center, new Vector2(200f, 60f));
                if (t == null) continue;
                t.color = new Color(0.35f, 0.75f, 1f);
                _marks.Add((b, t));
            }
        }

        // キルの一覧：倒した側 [武器] 倒された側（ヘッドショットは印付き）。自分が関わった行は太字
        static bool _lastKillHead, _lastPlayerHitHead;
        static void Feed(object killer, string victim, int victimTeam, bool head)
        {
            string Col(string s, int team) => $"<color={(team == 0 ? "#5AB4FF" : "#FF6A5A")}>{s}</color>";
            string weapon = null;
            if (killer is Bot kb) weapon = kb.Weapon?.Label;
            else if (ReferenceEquals(killer, _playerTarget)) { try { weapon = Weapons.NameOf(Weapons.IdOf(Weapons.Active())); } catch { } }
            string mid = "  <color=#C8C8C8><size=80%>[" + (string.IsNullOrEmpty(weapon) ? "?" : weapon) + "]</size></color>" + (head ? " <color=#FFD23C><size=80%>" + Main.T("頭", "HS") + "</size></color>" : "") + "  ";
            string line = killer == null ? Col(victim, victimTeam) + Main.T(" が倒れた", " died") : Col(NameOf(killer), killer is Bot kb2 ? kb2.Team : 0) + mid + Col(victim, victimTeam);
            bool mine = ReferenceEquals(killer, _playerTarget) || victim == Main.T("あなた", "You");
            if (mine) line = "<b>" + line + "</b>";
            _feedLines.Add((line, Time.time));
            FeedLog.Add(System.Text.RegularExpressions.Regex.Replace(line, "<.*?>", ""));
            while (_feedLines.Count > 5) _feedLines.RemoveAt(0);
        }
        public static readonly List<string> FeedLog = new();

        // 狙っている相手の名前（照準の下）：敵は赤、味方は青
        static TMP_Text _aimName;
        public const bool AimNamesOn = false;
        static int _aimLogs; static float _nameLogAt;
        public static string AimNameForTest;
        static void UpdateAimName()
        {
            if (_aimName == null) return;
            // 照準を合わせた敵の名前は出さない（ユーザーの指定）
            if (!AimNamesOn) { AimNameForTest = null; if (_aimName.gameObject.activeSelf) _aimName.gameObject.SetActive(false); return; }
            string name = null; int team = 1;
            var cam = Camera.main;
            if (cam != null && !PlayerDead && Now == State.Live)
            {
                int mask = _mask | LayerMask.GetMask("Enemy");
                // 照準の少し周りまで（細い腕や脚でも出るように）
                if (Physics.SphereCast(cam.transform.position + cam.transform.forward * 0.5f, 0.2f, cam.transform.forward, out var hit, 80f, mask, QueryTriggerInteraction.Ignore))
                {
                    foreach (var b in _bots)
                        if (b.Alive && b.Go != null && b.Team == 1 && hit.collider.transform.IsChildOf(b.Go.transform)) { name = b.Name; team = b.Team; break; }
                    if (name == null && TestMode.Active && Time.time > _nameLogAt && _aimLogs++ < 12) Log($"aim ray hit '{hit.collider.name}' layer {LayerMask.LayerToName(hit.collider.gameObject.layer)} at {hit.distance:0.0}m");
                    if (name == null) _nameLogAt = Time.time + 2f;
                }
            }
            AimNameForTest = name;
            bool show = name != null;
            if (_aimName.gameObject.activeSelf != show) _aimName.gameObject.SetActive(show);
            if (show) _aimName.text = $"<color={(team == 0 ? "#5AB4FF" : "#FF6A5A")}>{name}</color>";
        }

        static void UpdateHud(float now)
        {
            string top, sub = "";
            string score = $"<color=#5AB4FF>{Score[0]}</color>  -  <color=#FF6A5A>{Score[1]}</color>";
            switch (Now)
            {
                case State.Prep:
                    top = SkillsLabel;   // ルールはカウントダウンの帯に出す
                    sub = "";
                    break;
                case State.Live:
                    float left = Math.Max(0f, TimeLimit - (now - _liveAt));
                    top = score;
                    sub = $"{(int)left / 60}:{(int)left % 60:00}";
                    if (Time.time < _protectUntil && !PlayerDead) sub += Main.T("   復活", "   RESPAWNED");
                    break;
                case State.Over:
                    top = ""; sub = "";   // 終了画面（BotBoard）に出す
                    break;
                default: return;
            }
            Arena.SetHud(top, sub);
            UpdateAimName();
            if (_feed != null)
            {
                _feedLines.RemoveAll(l => Time.time - l.at > 6f);
                _feed.text = string.Join("\n", _feedLines.Select(l => l.text));
            }
            var cam = Camera.main;
            foreach (var (b, t) in _marks)
            {
                if (t == null) continue;
                bool show = cam != null && b.Alive && b.Go != null && Now != State.Over && !PlayerDead;
                Vector3 sp = Vector3.zero;
                if (show) { sp = cam.WorldToScreenPoint(b.Eye + Vector3.up * 0.45f); show = sp.z > 0f; }
                if (t.gameObject.activeSelf != show) t.gameObject.SetActive(show);
                if (!show) continue;
                t.rectTransform.position = new Vector3(sp.x, sp.y, 0f);
                t.text = Vector3.Distance(cam.transform.position, b.Pos) < 25f ? b.Name + "\n▼" : "▼";
            }
        }

        // プレイヤーの発砲（ボットに聞こえる）
        static void InstallPatches()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                var h = new HarmonyLib.Harmony("FPSurvival.BotMatch");
                SafePatcher.Patch(h, typeof(FPSFireManager), "Fire", new[] { typeof(UnityEngine.Transform) }, null, nameof(Fire_Post), typeof(BotMatch));
                // 弾がボットの体に当たると、ゲームは LivingEntity.OnHealthChanged を呼ぶ（co-op の受け皿は別の関数なので届かず、元の処理は敵・プレイヤー用で止まる）。ボットの分はここで受け取る
                // co-op の受け皿（CoopDamageSponge）は OnHealthChanged を自分で持っている：弾はそちらに届く
                bool a = SafePatcher.Patch(h, typeof(Il2CppCoop.CoopDamageSponge), "OnHealthChanged", null, nameof(SpongeHealth_Pre), null, typeof(BotMatch));
                bool b = SafePatcher.Patch(h, typeof(Il2CppBallistics.LivingEntity), "OnHealthChanged", null, nameof(Health_Pre), null, typeof(BotMatch));
                SafePatcher.Patch(h, typeof(Il2CppBallistics.BulletHandler), "BulletHit", null, nameof(BulletHit_Pre), null, typeof(BotMatch));
                if (!a && !b) Log("no hit hook: the player's bullets will not hurt bots");
            }
            catch (Exception e) { Log("fire hook failed: " + e.Message); }
        }
        static void Fire_Post() { try { OnPlayerFire(); } catch { } }
        // 弾が当たった部位：ボットの頭の当たり（倍率 2）なら頭
        // 弾が当たった：ゲームは体の根元の当たりとして扱うことがあるので、当たった点にいちばん近い部位を探し、その倍率にする（OnBotShotByPlayer で掛ける）
        static float _partMult = 1f, _lastPartAbs = 1f, _lastPartAbsForRatio = 1f;
        public static int WeakMarkers, HeadMarkers;
        static void BulletHit_Pre(Il2CppBallistics.LivingEntityCollider hitEntity, Vector3 hitPoint, Vector3 bDir)
        {
            try
            {
                if (Now == State.Off) return;
                _partMult = 1f;
                _lastHitHead = hitEntity != null && hitEntity.DamageMultiplier > 1.3f;
                _lastPartAbs = hitEntity != null ? hitEntity.DamageMultiplier : 1f;
                if (hitEntity == null) return;
                Bot bot = null;
                foreach (var b in _bots) if (b.Go != null && hitEntity.transform.IsChildOf(b.Go.transform)) { bot = b; break; }
                if (bot == null) return;
                bot.BulletHits++;
                string part = hitEntity.gameObject.name;
                if (!part.StartsWith("FPSurvival hit"))
                {
                    var (name, mult) = bot.PartAt(hitPoint, bDir);
                    if (name != null)
                    {
                        part = name;
                        _partMult = mult / Math.Max(0.01f, hitEntity.DamageMultiplier);
                        _lastHitHead = mult > 1.3f;
                        _lastPartAbs = mult;
                    }
                }
                PartsHit.Add(part);
                if (_partLogs++ < 12) Log($"player hit {bot.Name} at {part} (x{_partMult:0.00} on {hitEntity.gameObject.name} x{hitEntity.DamageMultiplier:0.0})");
            }
            catch (Exception e) { Core.LogOnce("botpart", "[bots] hit part failed: " + e.Message); }
        }

        static readonly Dictionary<IntPtr, Bot> _bySponge = new();
        public static void RegisterSponge(IntPtr p, Bot b) => _bySponge[p] = b;
        static bool SpongeHealth_Pre(Il2CppCoop.CoopDamageSponge __instance, float amount) => Health_Pre(__instance, amount);
        static bool Health_Pre(Il2CppBallistics.LivingEntity __instance, float amount)
        {
            try
            {
                if (__instance == null || !_bySponge.TryGetValue(__instance.Pointer, out var b)) return true;
                if (amount < 0f) OnBotShotByPlayer(b, -amount);
                return false;
            }
            catch { return true; }
        }

        // ---------- テスト用 ----------
        public static IReadOnlyList<Bot> BotsForTest => _bots;
        public static float LiveSecondsForTest => Now == State.Live ? Time.realtimeSinceStartup - _liveAt : 0f;
        public static void ForceSkillForTest(int s) => Skill = AllySkill = s;
    }
}
