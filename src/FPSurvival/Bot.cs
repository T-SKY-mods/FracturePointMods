using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦のボット 1 体。見た目は co-op の「相手の体」（プレイヤーの体の複製）をそのまま使い、
    // 動き・狙い・撃つ・当たり・倒れる はこの MOD が行う。
    //   ・歩く/走る：ナビメッシュの道すじに沿って自分で動かす（走る・止まって撃つ・撃ちながら横へ動く）
    //   ・撃つ：見えている敵を、強さに応じた反応の速さと命中率で撃つ（当たればダメージ。プレイヤーにはゲームのダメージ処理で＝防具が効く）
    //   ・撃たれる：体（胴と頭）に当たり判定。プレイヤーの弾はゲームの弾の処理のまま当たる
    //   ・倒れる：co-op の倒れた体（ラグドール）を出し、しばらくして味方の出現地点に復活
    public sealed class Bot
    {
        public readonly int Index;
        public readonly uint PeerId;
        public readonly int Team;              // 0 = プレイヤーの味方、1 = 敵
        public string Name;
        public BotWeapon Weapon;               // 今持っている方（Main か Sub）
        public BotWeapon Main, Sub;            // 出現ごとに選び直す（レアリティ付き、弾の数もこの中）
        float _switchUntil, _subSince = -1f;
        AudioSource _audio, _nearAudio;
        float _regenAcc;
        public float Hp;
        public int HitsTaken, BulletHits;   // プレイヤーの弾で体力が減った回数・弾が当たりに届いた回数（調べる用）
        public bool ImmortalForTest; public Vector3[] RunForTest; public int RunLegs; int _runIdx;
        public float SpeedForTest => new Vector2(_vel.x, _vel.z).magnitude;
        public bool Alive;
        public float RespawnAt;
        public int Kills, Deaths, Hs;

        public Il2CppCoop.CoopPuppet.Peer Peer;
        public GameObject Go;
        Il2CppCoop.CoopDamageSponge _sponge;
        Transform _head, _chest;

        // 動き
        readonly List<Vector3> _path = new();
        int _corner;
        Vector3 _goal;
        float _nextThink, _nextRepath, _strafeUntil, _stuckCheckAt;
        Vector3 _stuckFrom, _vel, _lastPos, _moveVel, _glance, _stillFrom; float _stillSince;
        float _strafeSign, _glanceUntil;
        bool _sprint;
        float _crouchUntil;   // 撃ち合いで、止まってしゃがんで撃つ間
        public bool Crouching => Time.time < _crouchUntil || (_cover != null && !_cover.Tall && !_peeking && AtCoverGoal);
        // 遮蔽物：隠れる ↔ 顔を出す（低い物は立ち上がる、高い物は横へずれて傾ける）。リロード中・体力が少ないときは隠れる
        BotArena.Spot _cover; Vector3 _peekPos, _coverGoal; float _peekLean, _phaseUntil, _nextCoverTry, _lean; bool _peeking, _rush; int _cycles, _cyclesMax;
        bool AtCoverGoal => (Pos - _coverGoal).sqrMagnitude < 0.3f;
        public bool InCover => _cover != null;
        public bool Peeking => _peeking && _cover != null && AtCoverGoal;
        public float Lean => _lean;
        public static float LeanDegrees = 22f;
        public int CoverMoves, Peeks, CoverReloads, LeanPeeks;
        public bool FrozenForTest;
        // スライディング・グレネード
        float _slideAt = -99f; Vector3 _slideDir; int _preSlideState; bool _slideExit;
        public bool Sliding => Time.time - _slideAt < SlideTime;
        const float SlideTime = 0.85f;
        static bool SlidesOn => Environment.GetEnvironmentVariable("FP_BOT_NOSLIDE") != "1";
        // スライディングの形は腰が床より下に来る（脚が床に埋まる）ので、滑っている間は体を持ち上げて、脚・腰を床の上に出す
        Transform[] _slideBones; float[] _slideMargin;
        float _slideLift, _lastRootY;
        public static float SlideSinkMax, SlideLiftMax, SlideLeftSink; public static int SlideLiftFrames;
        public float SlideLiftForTest => _slideLift;
        public static bool SlideDry => Environment.GetEnvironmentVariable("FP_SLIDE_DRY") == "1";
        public string SlidePoseForTest()
        {
            if (_slideBones == null || Go == null) return "";
            float r = Go.transform.position.y;
            var sb = new System.Text.StringBuilder($"root {r:0.00}");
            foreach (var b in _slideBones) if (b != null) sb.Append($" {b.name} {b.position.y - r:0.00}");
            return sb.ToString();
        }
        void SlideLift(float dt)
        {
            if (Go == null) return;
            bool near = Time.time - _slideAt < SlideTime + 0.6f;
            if (!near && _slideLift <= 0.0005f) { _slideLift = 0f; _lastRootY = Go.transform.position.y; return; }
            if (_slideBones == null)
            {
                var bs = Bones();
                // 足・すねは足を床に付ける処理（IK）が床に留めるので測らない（測ると、上げても下がって見え、上げ続けてしまう）
                string[] keys = { "thigh_l", "thigh_r", "hips" };
                float[] m = { 0.11f, 0.11f, 0.14f };   // 骨から体の表面まで
                var l = new List<Transform>(); var lm = new List<float>();
                for (int i = 0; i < keys.Length; i++) if (bs.TryGetValue(keys[i], out var t) && t != null) { l.Add(t); lm.Add(m[i]); }
                _slideBones = l.ToArray(); _slideMargin = lm.ToArray();
            }
            // 骨は前のフレームの形（体の根元 _lastRootY からの高さ）。床より下に出る分だけ持ち上げる
            float want = 0f;
            if (near)
                for (int i = 0; i < _slideBones.Length; i++)
                {
                    var b = _slideBones[i]; if (b == null) continue;
                    want = Mathf.Max(want, _slideMargin[i] - (b.position.y - _lastRootY));
                }
            want = Mathf.Clamp(want, 0f, 0.2f);
            if (SlideDry) { SlideSinkMax = Mathf.Max(SlideSinkMax, want); _lastRootY = Go.transform.position.y; return; }
            if (near) SlideSinkMax = Mathf.Max(SlideSinkMax, want);
            // 下がる時は速く追い、戻す時はなめらかに
            _slideLift = want > _slideLift ? Mathf.Lerp(_slideLift, want, 0.7f) : Mathf.MoveTowards(_slideLift, want, 1.2f * dt);
            if (near) SlideLeftSink = Mathf.Max(SlideLeftSink, want - _slideLift - 0.03f);
            SlideLiftMax = Mathf.Max(SlideLiftMax, _slideLift);
            if (_slideLift > 0.001f) SlideLiftFrames++;
            var p = Go.transform.position; p.y += _slideLift;
            Go.transform.position = p;
            _lastRootY = p.y;
        }
        float _throwAt = -99f, _releaseAt = -1f, _nextGrenade, _nextGrenadeRoll; Vector3 _throwTo;
        public bool Throwing => Time.time - _throwAt < 1.0f;
        public int Slides, Throws, Reloads;
        Quaternion _view = Quaternion.identity;

        // 戦い
        public object Target;                  // Bot か、プレイヤー（BotMatch.PlayerTarget）
        float _seenAt = -1f, _nextShot, _reloadUntil;
        Vector3 _lastKnown; float _lastKnownAt = -99f;
        // 立ち回り：狙いのずれ（見つけた瞬間に大きく、すぐ小さくなる）、反応の速さ（毎回少し違う）、撃つ前に止まる、角で待つ、回り込む
        Vector2 _aimErr; float _react = 0.5f, _stopUntil, _holdUntil, _lastShotAt = -99f; Vector3 _holdDir, _flankPoint, _flankFor = new(9999f, 0f, 0f); bool _flanking;
        public int Flanks, Holds, Stops, Retreats, Relocates;
        public float LastHurtAt = -99f;
        // 倒れた体：30 秒残す（復活が早いので、ボットごとに何体か同時に残る）。全体で MaxCorpses 体まで、古いものから消す
        readonly List<(int Id, float At)> _corpses = new();
        static readonly List<(Bot Owner, int Id)> _allCorpses = new();
        const int MaxCorpses = 14;
        static int _ragdollIds = 9100;

        public Bot(int index, int team)
        {
            Index = index; Team = team; PeerId = (uint)(910 + index);
        }

        public Vector3 Pos => Go != null ? Go.transform.position : Vector3.zero;
        public Vector3 Chest => _chest != null ? _chest.position : Pos + Vector3.up * 1.35f;
        public Vector3 Eye => _head != null ? _head.position : Pos + Vector3.up * 1.6f;
        public bool Moving => _vel.sqrMagnitude > 0.5f;
        public float Speed => _vel.magnitude;
        public Vector3 Vel => _vel;
        // 移動の速さ：強さで決まる速さ × 持っている武器のアタッチメント（PRS・SBA3 ストックは遅く、ハンドガンはストックが無ければ少し速い。プレイヤーと同じ値）
        BotSkill _sk;
        public float SpeedMult => (_sk?.Speed ?? 1f) * GearSpeed();
        float Walk => BotMatch.WalkSpeed * SpeedMult;
        float Sprint => BotMatch.SprintSpeed * SpeedMult;
        float GearSpeed()
        {
            var a = Attachments ?? "";
            if (Weapon != null && Weapon.IsSub) return a.Contains("p_stock") || a.Contains("p_poly_stock") ? 1f : 1.05f;
            return (a.Contains("stock_prs") ? 0.9f : 1f) * (a.Contains("stock_sba3") ? 0.93f : 1f);
        }

        // ---------- 体を作る ----------
        public bool Build(Vector3 at)
        {
            try
            {
                if (Il2CppCoop.CoopPuppet._localPlayer == null)
                {
                    try { Il2CppCoop.CoopPuppet.Tick(); } catch { }
                    if (Il2CppCoop.CoopPuppet._localPlayer == null && Refs.Fps != null) Il2CppCoop.CoopPuppet._localPlayer = Refs.Fps.transform;
                    try { Il2CppCoop.CoopPuppet.RegisterLocalChest(); } catch { }
                }
                Peer = new Il2CppCoop.CoopPuppet.Peer();
                Peer.Id = PeerId; Peer.TargetPos = at; Peer.LastSeen = Time.time;
                Il2CppCoop.CoopPuppet.CreatePuppet(Peer);
                Go = Peer.Go;
                if (Go == null) { BotMatch.Log($"bot {Index}: no body"); return false; }
                Go.name = $"FPSurvival bot {Index} ({(Team == 0 ? "ally" : "enemy")})";
                Go.transform.SetParent(null, true);
                _chest = Peer.Chest;
                _head = FindDeep(Go.transform, "Head");
                SetupHitboxes();
                ShowWeapon();
                Place(at, Quaternion.identity);
                Alive = true; Hp = BotMatch.BotHp;
                // 画面に映っていない間は体のアニメーションの骨を動かさない（位置・向きは動く）。ボットが多いと重かった
                try { foreach (var an in Go.GetComponentsInChildren<Animator>(true)) if (an != null) { an.cullingMode = AnimatorCullingMode.CullUpdateTransforms; AnimCulled++; } } catch { }
                return true;
            }
            catch (Exception e) { BotMatch.Log($"bot {Index} build failed: {e}"); return false; }
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), name); if (r != null) return r; }
            return null;
        }

        // プレイヤーの弾は「Player」の層に当たらない（自分を撃たないため）。敵と同じ層にして、胴と頭の当たりを付ける
        void SetupHitboxes()
        {
            int enemy = LayerMask.NameToLayer("Enemy");
            Go.layer = enemy;
            _sponge = Go.GetComponentInChildren<Il2CppCoop.CoopDamageSponge>(true) ?? Il2CppCoop.CoopDamageSponge.Install(Go);
            BotMatch.RegisterSponge(_sponge.Pointer, this);
            // 体の当たり（co-op が付けた物）が指す受け皿も、このボットとして受け取る
            foreach (var lec in Go.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true))
            {
                if (lec?.ParentLivingEntity != null) BotMatch.RegisterSponge(lec.ParentLivingEntity.Pointer, this);
                // co-op の体の当たりはプレイヤー同士用に x0.4。ボット戦ではボットの武器と同じ強さにするため x1
                if (lec != null) lec.DamageMultiplier = 1f;
            }
            // 部位ごとの当たり：co-op の体全体の当たり（1 つの筒）は止め、骨に頭・胴・腕・脚の当たりを付ける（倍率は BotMatch の部位の倍率）
            var parent = Go.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Select(c => c.ParentLivingEntity).FirstOrDefault(p => p != null) ?? _sponge;
            var src = Go.GetComponent<Il2Cpp.DefaultBallisticObject>();
            var bones = Bones();
            int made = 0;
            // 当たりは骨の下ではなく、いつも有効な入れ物の下に作り、毎フレーム骨の位置へ動かす（co-op は骨の一部を止めることがあり、その下の当たりが消えていた）
            var holder = new GameObject("FPSurvival hitboxes"); holder.layer = enemy; holder.transform.SetParent(Go.transform, false);
            void Box(string name, Transform from, Transform to, float radius, float mult, bool sphere = false, float up = HeadUp)
            {
                if (from == null || (!sphere && to == null)) return;
                var hb = new GameObject("FPSurvival hit " + name);
                hb.layer = enemy;
                hb.transform.SetParent(holder.transform, false);
                if (sphere)
                {
                    var sc = hb.AddComponent<SphereCollider>(); sc.radius = radius;
                }
                else
                {
                    var cc = hb.AddComponent<CapsuleCollider>();
                    cc.direction = 2; cc.radius = radius; cc.height = (from.position - to.position).magnitude + radius * 2f;
                }
                // 胴の筒は首の骨までにする（両端に半径ぶん伸びるので、上側は伸ばさない。伸びると顎・顔の下が胴になっていた）
                float trim = name == "torso" ? radius : 0f;
                if (trim > 0f) ((CapsuleCollider)hb.GetComponent<Collider>()).height -= trim;
                _follow.Add((hb.transform, from, sphere ? null : to, from.InverseTransformVector(Vector3.up * up), trim));
                // 弾の処理は当たった Rigidbody の持ち主から部位を探すので、部位ごとに動かない Rigidbody を付ける（無いと体の根元の当たりとして扱われる）
                var rb = hb.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
                var lec = hb.AddComponent<Il2CppBallistics.LivingEntityCollider>();
                lec.DamageMultiplier = mult;
                lec.ParentLivingEntity = parent;
                try { var bo = hb.AddComponent<Il2Cpp.DefaultBallisticObject>(); if (src != null) { bo.MatID = src.MatID; bo.isStatic = false; } } catch { }
                _parts.Add((hb.GetComponent<Collider>(), mult, name));
                made++;
            }
            Transform B(string k) => bones.TryGetValue(k, out var t) ? t : null;
            _pokeBones = new[] { B("lowerarm_l"), B("lowerarm_r") };
            _pokeHands = new[] { B("hand_l"), B("hand_r") };
            Box("head", B("head"), null, HeadRadius, BotMatch.HeadMultiplier, sphere: true);
            // 当たりは見た目の体（服・防具の厚み）に合わせる。骨に沿った細い筒だけだと、走って手足が開いた時に
            //   腰の下・肩・手足の外側を撃っても抜けていた（2026-11-29）。FP_BOT_OLDBOX=1 で前の大きさ
            bool old = OldBox;
            Box("torso", B("hips"), B("neck") ?? B("head"), old ? 0.2f : 0.22f, BotMatch.TorsoMultiplier);
            if (!old)
            {
                Box("pelvis", B("thigh_l"), B("thigh_r"), 0.15f, BotMatch.TorsoMultiplier);          // 腰（股の上まで）
                Box("shoulders", B("upperarm_l"), B("upperarm_r"), 0.12f, BotMatch.TorsoMultiplier);  // 肩幅・防具
            }
            foreach (var s in new[] { "l", "r" })
            {
                Box("upperarm_" + s, B("upperarm_" + s), B("lowerarm_" + s), old ? 0.07f : 0.09f, BotMatch.LimbMultiplier);
                Box("lowerarm_" + s, B("lowerarm_" + s), B("hand_" + s), old ? 0.06f : 0.075f, BotMatch.LimbMultiplier);
                Box("thigh_" + s, B("thigh_" + s), B("calf_" + s), old ? 0.1f : 0.125f, BotMatch.LimbMultiplier);
                Box("calf_" + s, B("calf_" + s), B("foot_" + s), old ? 0.08f : 0.095f, BotMatch.LimbMultiplier);
                if (!old)
                {
                    Box("hand_" + s, B("hand_" + s), null, 0.075f, BotMatch.LimbMultiplier, sphere: true, up: 0f);
                    Box("foot_" + s, B("foot_" + s), null, 0.08f, BotMatch.LimbMultiplier, sphere: true, up: 0f);
                }
            }
            if (made >= 6)
            {
                // 体全体の筒は弾に当たらないようにする（骨の当たりの外側を覆ってしまうため）。プレイヤーとぶつかる筒は別に付ける
                // co-op の体の当たり（筒・CharacterController など、根元に付いている物すべて）を止める
                foreach (var col in Go.GetComponentsInChildren<Collider>(true))
                {
                    if (col == null || col.gameObject.name.StartsWith("FPSurvival")) continue;
                    if (Index == 0) BotMatch.Log($"bot {Index}: collider '{col.gameObject.name}' {col.GetIl2CppType().Name} trigger {col.isTrigger} layer {LayerMask.LayerToName(col.gameObject.layer)} off");
                    col.enabled = false;
                }
                var block = new GameObject("FPSurvival bot block");
                block.layer = LayerMask.NameToLayer("Player");
                block.transform.SetParent(Go.transform, false);
                var bc = block.AddComponent<CapsuleCollider>(); bc.height = 1.75f; bc.radius = 0.3f; bc.center = new Vector3(0f, 0.88f, 0f);
                // 弾はどの層にも当たるので、この筒は近くにプレイヤーがいる時だけ有効にする（いつも有効だと、走るボットの手足の間を撃った弾がこの筒で止まり、ダメージにならなかった）。
                //   近くで当たった時は体の当たりとして扱う（部位は BulletHit_Pre で当たった点から探す）
                if (!OldHitLayer)
                {
                    _block = bc; bc.enabled = false;
                    var brb = block.AddComponent<Rigidbody>(); brb.isKinematic = true; brb.useGravity = false;
                    var blec = block.AddComponent<Il2CppBallistics.LivingEntityCollider>(); blec.DamageMultiplier = 1f; blec.ParentLivingEntity = parent;
                }
            }
            else foreach (var cap in Go.GetComponents<CapsuleCollider>()) if (cap != null && !cap.isTrigger) { cap.height = 1.45f; cap.center = new Vector3(0f, 0.75f, 0f); }
            SyncHitboxes();
            if (Index == 0) BotMatch.Log($"hitboxes {made} from bones [{string.Join(", ", bones.Select(kv => kv.Key + "=" + kv.Value.name))}] humanoid {Peer?.Animator?.isHuman}");
        }

        readonly List<(Collider col, float mult, string name)> _parts = new();
        readonly List<(Transform hb, Transform from, Transform to, Vector3 headUp, float trim)> _follow = new();
        public const float HeadUp = 0.09f, HeadRadius = 0.15f;   // 頭の骨（頭蓋の付け根）から頭の中心まで、頭の半径
        // 当たりを骨の今の位置へ
        public void SyncHitboxes()
        {
            foreach (var (hb, from, to, up, trim) in _follow)
            {
                if (hb == null || from == null) continue;
                if (to == null) hb.position = from.position + from.TransformVector(up);
                else
                {
                    var a = from.position; var b = to.position; var d = b - a;
                    hb.position = (a + b) * 0.5f - (d.sqrMagnitude > 1e-6f ? d.normalized * (trim * 0.5f) : Vector3.zero);
                    if (d.sqrMagnitude > 1e-6f) hb.rotation = Quaternion.LookRotation(d.normalized, Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up);
                }
            }
        }
        public IReadOnlyList<(Collider col, float mult, string name)> PartsForTest => _parts;
        // 弾の通り道で当たった部位：
        //   1) 通り道を自分で引き直して、最初に当たる部位
        //   2) どれにも当たらなければ、通り道にいちばん近い部位（頭は 4cm 以内のときだけ。それ以外は胴）
        public (string name, float mult) PartAt(Vector3 p, Vector3 dir)
        {
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
            var from = p - dir * 1.2f;
            string best = null; float mult = 1f, bestT = float.MaxValue;
            foreach (var (col, m, n) in _parts)
            {
                if (col == null || !col.enabled) continue;
                if (col.Raycast(new Ray(from, dir), out var h, 2.4f) && h.distance < bestT) { bestT = h.distance; best = n; mult = m; }
            }
            if (best != null) { PartRayHits++; return (best, mult); }
            float bestD = float.MaxValue;
            foreach (var (col, m, n) in _parts)
            {
                if (col == null || !col.enabled) continue;
                float d = float.MaxValue;
                for (float t = 0.6f; t <= 1.8f; t += 0.03f) { var q = from + dir * t; d = Math.Min(d, (col.ClosestPoint(q) - q).sqrMagnitude); }
                if (m > 1.3f && d > 0.04f * 0.04f) continue;   // 頭は、ほとんど当たっているときだけ
                if (d < bestD) { bestD = d; best = n; mult = m; }
            }
            PartNearHits++;
            if (best == null || bestD > 0.15f * 0.15f) return ("torso (body)", BotMatch.TorsoMultiplier);
            return (best, mult);
        }
        public static int PartRayHits, PartNearHits, ShotMisses, HitboxReenabled, AimSamples, AimHigh; public static double AimPitchErrSum;
        // 光線が最初に当たる部位（無ければ null）
        public (string name, float mult) RayPart(Ray r, float len)
        {
            string best = null; float mult = 0f, bestT = float.MaxValue;
            foreach (var (col, m, n) in _parts)
                if (col != null && col.enabled && col.Raycast(r, out var h, len) && h.distance < bestT) { bestT = h.distance; best = n; mult = m; }
            return (best, mult);
        }
        public Vector3? PartCenter(string name) { foreach (var (col, m, n) in _parts) if (n == name && col != null) return col.bounds.center; return null; }

        // 骨：人型ならその骨、ちがえば名前で探す
        public Dictionary<string, Transform> BonesForTest() => Bones();
        Dictionary<string, Transform> Bones()
        {
            var d = new Dictionary<string, Transform>();
            var an = Peer?.Animator;
            if (an != null && an.isHuman)
            {
                void H(string k, HumanBodyBones hb) { try { var t = an.GetBoneTransform(hb); if (t != null) d[k] = t; } catch { } }
                H("head", HumanBodyBones.Head); H("neck", HumanBodyBones.Neck); H("hips", HumanBodyBones.Hips);
                H("upperarm_l", HumanBodyBones.LeftUpperArm); H("lowerarm_l", HumanBodyBones.LeftLowerArm); H("hand_l", HumanBodyBones.LeftHand);
                H("upperarm_r", HumanBodyBones.RightUpperArm); H("lowerarm_r", HumanBodyBones.RightLowerArm); H("hand_r", HumanBodyBones.RightHand);
                H("thigh_l", HumanBodyBones.LeftUpperLeg); H("calf_l", HumanBodyBones.LeftLowerLeg); H("foot_l", HumanBodyBones.LeftFoot);
                H("thigh_r", HumanBodyBones.RightUpperLeg); H("calf_r", HumanBodyBones.RightLowerLeg); H("foot_r", HumanBodyBones.RightFoot);
            }
            if (d.Count < 10)
            {
                var all = Go.GetComponentsInChildren<Transform>(true);
                Transform N(params string[] names) { foreach (var n in names) foreach (var t in all) if (string.Equals(t.name, n, StringComparison.OrdinalIgnoreCase)) return t; return null; }
                void S(string k, params string[] names) { if (!d.ContainsKey(k)) { var t = N(names); if (t != null) d[k] = t; } }
                S("head", "head", "Head"); S("neck", "neck_01", "neck", "Neck"); S("hips", "pelvis", "hips", "Hips");
                S("upperarm_l", "upperarm_l", "LeftArm"); S("lowerarm_l", "lowerarm_l", "LeftForeArm"); S("hand_l", "hand_l", "LeftHand");
                S("upperarm_r", "upperarm_r", "RightArm"); S("lowerarm_r", "lowerarm_r", "RightForeArm"); S("hand_r", "hand_r", "RightHand");
                S("thigh_l", "thigh_l", "LeftUpLeg"); S("calf_l", "calf_l", "LeftLeg"); S("foot_l", "foot_l", "LeftFoot");
                S("thigh_r", "thigh_r", "RightUpLeg"); S("calf_r", "calf_r", "RightLeg"); S("foot_r", "foot_r", "RightFoot");
                // 頭は首の骨の下にある物（根元にも "Head" という名前の物があり、足元に頭の当たりができていた）
                if (d.TryGetValue("neck", out var neck))
                {
                    Transform hd = null;
                    foreach (var t in neck.GetComponentsInChildren<Transform>(true)) if (t != neck && string.Equals(t.name, "head", StringComparison.OrdinalIgnoreCase)) { hd = t; break; }
                    if (hd != null) d["head"] = hd;
                    else if (d.TryGetValue("head", out var h0) && h0.position.y < neck.position.y) d.Remove("head");
                }
            }
            return d;
        }

        // 壁の向こうへ突き出た手・銃を、向こう側にいるプレイヤーから見えないようにする
        //   胸から手・銃の先までの線が壁（木の板・ゲームの壁）を横切り、プレイヤーがその壁の向こう側にいるとき：
        //   銃を描かない・前腕を縮める（壁のこちら側の体はそのまま見える）。突き出ていなければ元に戻す
        Transform[] _pokeBones, _pokeHands;
        bool _pokeHidden; int _pokeFrame;
        public static int PokeHides, PokeChecks;
        public bool PokeHiddenForTest => _pokeHidden;
        // 見た目の銃の部品（持ち替えるまで同じなので覚えておく。毎フレーム探すとゴミが出て、ときどき固まる）
        GameObject _gunGo; Renderer[] _gunRs = Array.Empty<Renderer>();
        Renderer[] GunRenderers(GameObject g)
        {
            if (g != _gunGo) { _gunGo = g; _gunRs = g.GetComponentsInChildren<Renderer>(true).ToArray(); _gunReach = -1f; }
            return _gunRs;
        }
        static int _wallMask;
        static int WallMask => _wallMask != 0 ? _wallMask : (_wallMask = BotMatch.Mask & ~LayerMask.GetMask("Enemy", "Player"));
        static readonly RaycastHit[] _tuckHits = new RaycastHit[16];

        // 画面に映っているか（胸が画面の少し外まで・80m 以内）。映っていなければ見た目だけの処理を省く
        public static int AnimCulled, OffScreenSkips;
        bool OnScreen()
        {
            var cam = Camera.main;
            if (cam == null) return true;
            var vp = cam.WorldToViewportPoint(Chest);
            return vp.z > 0f && vp.z < 80f && vp.x > -0.2f && vp.x < 1.2f && vp.y > -0.2f && vp.y < 1.2f;
        }
        float _gunReach = -1f;
        void HidePoke()
        {
            if (++_pokeFrame % 3 != 0 && !_pokeHidden) return;
            var cam = Camera.main;
            bool hide = false;
            if (!OnScreen()) { OffScreenSkips++; if (_pokeHidden) SetPoke(false); return; }
            if (cam != null && Go != null && Go.activeInHierarchy && (cam.transform.position - Pos).sqrMagnitude < 60f * 60f)
            {
                PokeChecks++;
                var chest = Chest; var eye = cam.transform.position;
                int mask = WallMask;
                bool Through(Vector3 tip)
                {
                    if (!Physics.Linecast(chest, tip, out var h, mask, QueryTriggerInteraction.Ignore)) return false;
                    if (h.collider.transform.IsChildOf(Go.transform)) return false;
                    // プレイヤーが手・銃の先と同じ側（壁の向こう）にいる
                    return Vector3.Dot(eye - h.point, h.normal) * Vector3.Dot(chest - h.point, h.normal) < 0f;
                }
                foreach (var hnd in _pokeHands) if (!hide && hnd != null && Through(hnd.position)) hide = true;
                var v = Visual();
                if (!hide && v?.Go != null)
                {
                    var f = _view * Vector3.forward;
                    var hand = _pokeHands[1];
                    // 銃の先までの長さ（右手から前へ）：銃を持ち替えたときに 1 回だけ部品の範囲から測る
                    if (_gunReach < 0f || v.Go != _gunGo)
                    {
                        bool any = false; Bounds bb = default;
                        foreach (var r in GunRenderers(v.Go)) { if (r == null) continue; if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
                        var e = bb.extents;
                        _gunReach = any && hand != null ? Mathf.Max(0.2f, Vector3.Dot(bb.center - hand.position, f) + Mathf.Abs(f.x) * e.x + Mathf.Abs(f.y) * e.y + Mathf.Abs(f.z) * e.z) : 0.6f;
                    }
                    if (hand != null) hide = Through(hand.position + f * _gunReach);
                }
            }
            if (hide == _pokeHidden) return;
            SetPoke(hide);
        }
        // 隠した手・銃を戻す（武器の持ち替え・倒れる前。倒れる体は今の体を写すので）
        void Unpoke() { if (_pokeHidden) SetPoke(false); }
        void SetPoke(bool hide)
        {
            _pokeHidden = hide;
            if (hide) PokeHides++;
            foreach (var bn in _pokeBones) if (bn != null) bn.localScale = hide ? Vector3.one * 0.02f : Vector3.one;
            var vw = Visual();
            if (vw?.Go != null) foreach (var r in GunRenderers(vw.Go)) if (r != null) r.forceRenderingOff = hide;
        }

        public static int CoverLogs, BoneLogs;
        CapsuleCollider _block;
        public static int BlockOn;
        // ぶつかる筒：プレイヤーが 1.6 m 以内にいる時だけ
        void UpdateBlock()
        {
            if (_block == null || Go == null) return;
            bool near = false;
            if (Refs.Fps != null && Alive) { var d = Refs.Fps.transform.position - Go.transform.position; d.y = 0f; near = d.sqrMagnitude < 1.6f * 1.6f; }
            if (_block.enabled != near) { _block.enabled = near; if (near) BlockOn++; }
        }
        public static bool OldHitLayer => Environment.GetEnvironmentVariable("FP_BOT_OLDBLOCK") == "1";
        public static bool OldBox => Environment.GetEnvironmentVariable("FP_BOT_OLDBOX") == "1";

        // テスト用：見た目の体の表（カメラ側）の点をねらうと、当たりに当たるか（体の高さで 3 つに分ける）
        public (int[] n, int[] hit) CoverageForTest(Camera cam, int samples)
        {
            var n = new int[3]; var hit = new int[3];
            if (cam == null || Go == null) return (n, hit);
            var vis = Visual()?.Go;
            var eye = cam.transform.position;
            int enemy = LayerMask.GetMask("Enemy");
            var rnd = new System.Random(Index * 7919 + (int)(Time.time * 10f));
            foreach (var smr in Go.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
                if (vis != null && smr.transform.IsChildOf(vis.transform)) continue;
                if (smr.forceRenderingOff || smr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                int n0 = n.Sum(), h0 = hit.Sum();
                var m = new Mesh();
                try { smr.BakeMesh(m, true); } catch { smr.BakeMesh(m); }
                var vs = m.vertices; var ns = m.normals;
                // 焼いた頂点の基準：レンダラーか根元の骨か。見た目の範囲（bounds）の中心にいちばん合う方を使う
                var vmean = Vector3.zero; foreach (var v0 in vs) vmean += v0; vmean /= Math.Max(1, vs.Length);
                var cands = new List<Matrix4x4> { Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one), smr.transform.localToWorldMatrix };
                if (smr.rootBone != null) { cands.Add(Matrix4x4.TRS(smr.rootBone.position, smr.rootBone.rotation, Vector3.one)); cands.Add(smr.rootBone.localToWorldMatrix); }
                var mtx = cands.OrderBy(c => (c.MultiplyPoint3x4(vmean) - smr.bounds.center).sqrMagnitude).First();
                if (CoverLogs < 8) BotMatch.Log($"coverage base for '{smr.name}': {cands.IndexOf(mtx)} off {(mtx.MultiplyPoint3x4(vmean) - smr.bounds.center).magnitude:0.00}m");
                int want = Math.Max(20, samples * vs.Length / 200000);
                for (int k = 0, tries = 0; k < want && tries < want * 20 && vs.Length > 0; tries++)
                {
                    int i = rnd.Next(vs.Length);
                    var p = mtx.MultiplyPoint3x4(vs[i]);
                    var nn = ns.Length > i ? mtx.MultiplyVector(ns[i]) : Vector3.zero;
                    var to = p - eye;
                    if (Vector3.Dot(nn, -to) <= 0.1f * to.magnitude) continue;   // 裏側
                    float h = p.y - Pos.y; int band = h > 1.45f ? 0 : h > 0.85f ? 1 : 2;
                    // 見えている点か（まわりの物にふさがれていない）
                    bool blocked = false, onBot = false; float dist = to.magnitude;
                    foreach (var rh in Physics.RaycastAll(eye, to / dist, dist + 0.12f, BotMatch.Mask | enemy, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
                    {
                        if (rh.collider == null) continue;
                        if (rh.collider.transform.IsChildOf(Go.transform)) { if (rh.collider.name.StartsWith("FPSurvival hit")) { onBot = true; break; } continue; }
                        if (Refs.Fps != null && rh.collider.transform.IsChildOf(Refs.Fps.transform)) continue;
                        if (rh.distance < dist - 0.15f) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    k++; n[band]++; if (onBot) hit[band]++;
                }
                Object.Destroy(m);
                if (smr.name.StartsWith("Pants") && BoneLogs++ < 2)
                {
                    var bs = Bones();
                    var sb = new System.Text.StringBuilder($"pants bones (root bone {smr.rootBone?.name}):");
                    foreach (var bt in smr.bones)
                    {
                        if (bt == null) continue;
                        string nm = bt.name.ToLowerInvariant();
                        if (!(nm.Contains("thigh") || nm.Contains("calf") || nm.Contains("pelvis") || nm.Contains("upleg") || nm.Contains("leg") || nm.Contains("foot"))) continue;
                        sb.Append($" {bt.name}@{bt.position - Pos:F2}");
                    }
                    sb.Append(" | Left_/Right_ bones:");
                    foreach (var tr in Go.GetComponentsInChildren<Transform>(true)) if (tr.name.StartsWith("Left_") || tr.name.StartsWith("Right_")) sb.Append($" {tr.name}@{tr.position - Pos:F2}");
                    sb.Append(" | animator bones:");
                    foreach (var k in new[] { "hips", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r", "neck", "head" }) if (bs.TryGetValue(k, out var bt2)) sb.Append($" {k}={bt2.name}@{bt2.position - Pos:F2}");
                    sb.Append(" | hitboxes:");
                    foreach (var (col, mm, nm2) in _parts) if (col != null && (nm2.StartsWith("thigh") || nm2.StartsWith("calf") || nm2 == "pelvis")) sb.Append($" {nm2}@{col.bounds.center - Pos:F2}");
                    var vsum = Vector3.zero; foreach (var v0 in vs) vsum += mtx.MultiplyPoint3x4(v0); sb.Append($" | pants mesh center {vsum / Math.Max(1, vs.Length) - Pos:F2} bounds center {smr.bounds.center - Pos:F2}");
                    BotMatch.Log(sb.ToString());
                }
                if (CoverLogs++ < 40) BotMatch.Log($"coverage mesh '{smr.name}' verts {vs.Length} scale {smr.transform.lossyScale.x:0.###} bounds {smr.bounds.size:F2}: {hit.Sum() - h0}/{n.Sum() - n0}");
            }
            return (n, hit);
        }

        public readonly List<(BotWeapon Main, BotWeapon Sub)> Kits = new();
        // 全部の組の武器を一度ずつ見せて、アタッチメントを付けておく（試合中に付けると固まる）。最後に今の武器に戻す
        public void Prewarm()
        {
            long t0 = BotMatch.Ticks;
            var keep = Weapon;
            foreach (var (m, s) in Kits)
                foreach (var w in new[] { m, s })
                    if (w != null) { Weapon = w; ShowWeapon(); }
            Weapon = keep;
            ShowWeapon();
            try { EnsureAudio(true); } catch { }
            foreach (var (m, s) in Kits) foreach (var w in new[] { m, s }) if (w != null) { LoadClips(w.FireClips); LoadClips(w.ReloadClips); }
            BotMatch.Prof("prewarm", t0);
        }

        public void ShowWeapon()
        {
            if (Go == null || Weapon == null) return;
            Unpoke();
            _colDone.Clear(); _collisionCheckAt = 0f;   // 持ち替えで銃の衝突の設定が戻ることがあるので、もう一度確かめる
            long t0 = BotMatch.Ticks;
            try { Il2CppCoop.CoopWeapons.Show(Go, Weapon.Prefab); }
            catch (Exception e) { BotMatch.Log($"bot {Index} weapon '{Weapon.Prefab}' failed: {e.Message}"); }
            BotMatch.Prof("w.show", t0); t0 = BotMatch.Ticks;
            Decorate();
            BotMatch.Prof("w.decorate", t0);
        }

        // 見た目の武器にランダムなアタッチメント（武器を持ち直すたびに選び直す。FPCustom が無ければ何もしない）
        readonly Dictionary<IntPtr, int> _decorated = new();
        public string Attachments;
        public int Decorations;
        void Decorate()
        {
            var v = Visual();
            if (v?.Go == null || Weapon?.Item == null) return;
            if (_decorated.TryGetValue(v.Go.Pointer, out var seed) && seed == Weapon.Seed) return;
            _decorated[v.Go.Pointer] = Weapon.Seed;
            var prefab = Weapon.Item.Weapon != null ? Weapon.Item.Weapon.gameObject : null;
            if (prefab == null) return;
            long t0 = BotMatch.Ticks;
            Attachments = FPModOption.Link.Decorate(v.Go, prefab, Weapon.Item.Id, Weapon.Seed);
            BotMatch.Prof("d.link", t0); t0 = BotMatch.Ticks;
            // 見た目の銃・アタッチメントの当たりは止める（照準器の箱の当たりがボットの体の当たりに引っかかり、物の中にいると判定されていた）
            foreach (var col in v.Go.GetComponentsInChildren<Collider>(true)) if (col != null && col.enabled) { col.enabled = false; GunCollidersOff++; }
            BotMatch.Prof("d.colliders", t0);
            if (Attachments != null) Decorations++;
            if (Decorations <= 2 && Index < 2) BotMatch.Log($"{Name} {Weapon.Label} attachments [{Attachments ?? "no FPCustom"}]");
        }

        // 足を本当の床に合わせる（ナビメッシュの高さは床より少し低い所があり、床にめり込んで歩いていた）
        public static int FloorDeepLogs, InsideLogs, GunCollidersOff;
        public static bool OldFace => Environment.GetEnvironmentVariable("FP_BOT_OLDFACE") == "1";
        int _lookSrc; public static readonly int[] OffBySrc = new int[5];   // 0 進む方 1 待つ 2 遮蔽物で警戒 3 警戒 4 よそ見
        public static int OffFaceFast;
        public static int LookClamped, MoveFrames, OffFaceSlide, OffFaceFight, OffFaceRun, OffFaceWalk, OffFaceBackFast;
        public static int FloorSnaps, BlockedSteps, InsideFrames, AliveFrames; public static float FloorSnapMax;
        static readonly float[] TurnTries = { 45f, -45f, 90f, -90f };
        public static bool BodyBlocked(Vector3 p) => Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.1f, 0.18f, BotMatch.Mask, QueryTriggerInteraction.Ignore);
        static Vector3 OnFloor(Vector3 p)
        {
            // 上（2m）から下へ：床が足より最大 1.2m 上・0.6m 下にあり、上向きの面で、その上に人が立てる空きがあればそこに立つ
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var fl, 2.6f, BotMatch.Mask, QueryTriggerInteraction.Ignore)
                && fl.point.y - p.y < 1.2f && p.y - fl.point.y < 0.6f && fl.normal.y > 0.7f
                && !Physics.CheckCapsule(fl.point + Vector3.up * 0.45f, fl.point + Vector3.up * 1.6f, 0.15f, BotMatch.Mask, QueryTriggerInteraction.Ignore))
            {
                if (fl.point.y - p.y > 0.3f && FloorDeepLogs++ < 10) BotMatch.Log($"bot under the floor at {p:F2}: floor {fl.point.y:0.00} on '{fl.collider.name}'");
                float d = fl.point.y - p.y;
                if (Mathf.Abs(d) > 0.02f) { FloorSnaps++; FloorSnapMax = Mathf.Max(FloorSnapMax, Mathf.Abs(d)); }
                p.y = fl.point.y;
            }
            return p;
        }

        public void Place(Vector3 at, Quaternion rot)
        {
            at = OnFloor(at);
            Go.transform.SetPositionAndRotation(at, rot);
            _slideLift = 0f; _lastRootY = at.y;
            _view = rot; _lastPos = at; _vel = Vector3.zero;
            _path.Clear(); _corner = 0; _goal = at;
            _stuckFrom = at; _stuckCheckAt = Time.time + 2f;
            LeaveCover(); _lean = 0f;
        }

        // ---------- 倒れる・復活 ----------
        public void Die()
        {
            long dt0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { DieInner(); } finally { BotMatch.Event($"die({(System.Diagnostics.Stopwatch.GetTimestamp() - dt0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.0}ms)"); }
        }
        void DieInner()
        {
            Unpoke();
            Alive = false; Deaths++;
            Target = null; _seenAt = -1f;
            LeaveCover();
            // 体を作るのは重い（約 35ms）ので、プレイヤーから見える所だけ作る
            if (!SeenByPlayer()) { RagdollsSkipped++; Go.SetActive(false); RespawnAt = Time.time + BotMatch.RespawnSeconds; return; }
            try
            {
                Il2CppCoop.CoopRagdolls.SetEnabled(true);
                int id = _ragdollIds++;
                Il2CppCoop.CoopRagdolls.Spawn(id, Go, Il2CppCoop.CoopWeapons.ShownWeapon(Go), false);
                _corpses.Add((id, Time.time)); _allCorpses.Add((this, id));
                while (_allCorpses.Count > MaxCorpses) { var (o, old) = _allCorpses[0]; _allCorpses.RemoveAt(0); o.RemoveCorpse(old); }
                Corpses = Math.Max(Corpses, _allCorpses.Count);
            }
            catch (Exception e) { BotMatch.Log($"bot {Index} ragdoll failed: {e.Message}"); }
            Go.SetActive(false);
            RespawnAt = Time.time + BotMatch.RespawnSeconds;
        }

        // 倒れる体（ラグドール）は、プレイヤーから見える所だけ作る：画面の中で 60m 以内、目から胸まで遮る物が無い
        public static int RagdollsSkipped;
        bool SeenByPlayer()
        {
            var cam = Camera.main;
            if (cam == null) return true;
            var c = Chest;
            var vp = cam.WorldToViewportPoint(c);
            if (vp.z <= 0f || vp.z > 60f || vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.1f) return false;
            return !Physics.Linecast(cam.transform.position, c, BotMatch.Mask & ~LayerMask.GetMask("Enemy", "Player"), QueryTriggerInteraction.Ignore);
        }

        public void Respawn(Vector3 at, Quaternion rot)
        {
            long t0 = BotMatch.Ticks;
            Go.SetActive(true);
            BotMatch.Prof("r.activate", t0); t0 = BotMatch.Ticks;
            Place(at, rot);
            SyncHitboxes();
            Hp = BotMatch.BotHp; Alive = true;
            // 同じ装備のまま復活（CoD のクラスと同じ）。ときどき持ち替える。弾は満タン
            if (Main == null || UnityEngine.Random.value < BotMatch.LoadoutChange) BotMatch.GiveLoadout(this);
            else BotMatch.Refill(this);
            BotMatch.Prof("r.loadout", t0);
            _reloadUntil = 0f; _switchUntil = 0f; _subSince = -1f; _pendingLoad = 0;
            _lastKnownAt = -99f;
            _slideAt = -99f; _throwAt = -99f; _releaseAt = -1f; _slideLift = 0f;
            _nextGrenade = Time.time + UnityEngine.Random.Range(12f, 25f);
            ShowWeapon();
        }

        public static int Corpses, CorpsesAged;   // 同時に残っていた体の最大数（テスト用）
        public float OldestCorpseAge => _corpses.Count > 0 ? Time.time - _corpses[0].At : -1f;
        void RemoveCorpse(int id)
        {
            try { Il2CppCoop.CoopRagdolls.Remove(id); } catch { }
            _corpses.RemoveAll(c => c.Id == id);
        }

        public void Cleanup(bool all)
        {
            foreach (var (id, at) in _corpses.ToArray())
                if (all || Time.time - at > BotMatch.CorpseSeconds) { if (!all) CorpsesAged++; RemoveCorpse(id); _allCorpses.RemoveAll(c => c.Id == id); }
            if (all && Go != null) { Object.Destroy(Go); Go = null; }
        }

        public void Hurt(float dmg, object by)
        {
            if (!Alive) return;
            Hp -= dmg * (1f - BotMatch.ArmorCut); LastHurtAt = Time.time;
            // 撃たれるとひるむ（狙いがはねる。CoD の「ひるみ」）。反動の制御が上手いほど小さい
            var skf = BotMatch.SkillFor(Team);
            _aimErr += UnityEngine.Random.insideUnitCircle * Mathf.Lerp(5f, 2f, skf.RecoilControl);
            _recoil = Mathf.Min(_recoil + Mathf.Lerp(1.6f, 0.6f, skf.RecoilControl), 6f);
            Flinches++;
            if (ImmortalForTest && Hp < 1f) Hp = BotMatch.BotHp;
            // 撃ってきた相手の方を向く（見えていなくても、いた所へ）
            var p = BotMatch.PosOf(by);
            if (p.HasValue) { _lastKnown = p.Value; _lastKnownAt = Time.time; }
            if (Hp <= 0f) BotMatch.OnKilled(this, by);
        }

        // 足音を聞いた（走っている相手が近い）：その場所を覚える。上手いほど遠くまで聞こえる
        public void HearSteps(Vector3 at)
        {
            if (!Alive || Target != null) return;
            if (Vector3.Distance(at, Pos) > 14f * BotMatch.SkillFor(Team).HearMult) return;
            _lastKnown = at; _lastKnownAt = Time.time; FootstepsHeard++;
        }

        // 銃声を聞いた：その場所を覚える
        public void Hear(Vector3 at)
        {
            if (!Alive || Target != null) return;
            if (Vector3.Distance(at, Pos) > BotMatch.HearRange * BotMatch.SkillFor(Team).HearMult) return;
            _lastKnown = at; _lastKnownAt = Time.time;
        }

        // ---------- 毎フレーム ----------
        // 壁際で銃を上げる仕組み（FPS アニメーションの衝突の層）をボットだけ外す。
        //   ボットの銃先は自分の当たりや近くの物にすぐ触れるため、狙いの角度によって銃が真上近くまで上がっていた。
        //   層の一覧はボットごとの物なので、プレイヤーの銃には影響しない。武器を持ち替えると一覧が作り直されるので、ときどき見直す
        float _collisionCheckAt;
        Component _boneCtl; static Il2CppSystem.Reflection.FieldInfo _layerStatesField;
        readonly HashSet<IntPtr> _colDone = new();
        public int CollisionLayersRemoved;
        void RemoveGunCollisionLayer()
        {
            if (Time.time < _collisionCheckAt || Go == null) return;
            _collisionCheckAt = Time.time + 0.5f;
            try
            {
                // 部品と欄は一度だけ探す（毎回のリフレクションは重く、ごみも出る）。済んだ項目は二度と調べない
                if (_boneCtl == null)
                    foreach (var c0 in Go.GetComponents<Component>())
                        if (c0 != null && c0.GetIl2CppType().Name == "FPSBoneController") { _boneCtl = c0; break; }
                if (_boneCtl == null) return;
                foreach (var c in new[] { _boneCtl })
                {
                    var ty = c.GetIl2CppType();
                    _layerStatesField ??= ty.GetField("_layerStates", Il2CppSystem.Reflection.BindingFlags.Instance | Il2CppSystem.Reflection.BindingFlags.NonPublic | Il2CppSystem.Reflection.BindingFlags.Public);
                    var f = _layerStatesField;
                    var raw = f?.GetValue(c);
                    var list = raw?.TryCast<Il2CppSystem.Collections.IList>();
                    int count = raw?.TryCast<Il2CppSystem.Collections.ICollection>()?.Count ?? 0;
                    if (list == null) return;
                    // 一覧からは外さない（外すとゲームが落ちた）。衝突の層の設定をこのボット専用の複製にして、当たりを調べる層を空にする
                    var BF = Il2CppSystem.Reflection.BindingFlags.Instance | Il2CppSystem.Reflection.BindingFlags.NonPublic | Il2CppSystem.Reflection.BindingFlags.Public;
                    for (int i = 0; i < count; i++)
                    {
                        var e = list[i];
                        if (e == null || _colDone.Contains(e.Pointer)) continue;
                        _colDone.Add(e.Pointer);
                        if (!e.GetIl2CppType().Name.StartsWith("CollisionLayer")) continue;
                        // 状態の側に写してある層の値も空に
                        for (var st0 = e.GetIl2CppType(); st0 != null; st0 = st0.BaseType)
                            foreach (var lf in st0.GetFields(BF))
                                if (lf.FieldType.Name == "LayerMask") lf.SetValue(e, new LayerMask { value = 0 }.BoxIl2CppObject());
                        for (var st = e.GetIl2CppType(); st != null; st = st.BaseType)
                            foreach (var sf in st.GetFields(BF))
                            {
                                var so = sf.GetValue(e)?.TryCast<UnityEngine.Object>();
                                if (so == null || !so.GetIl2CppType().Name.StartsWith("CollisionLayerSettings")) continue;
                                if (so.name.StartsWith("FPSurvival")) continue;   // もう差し替え済み
                                var copy = Object.Instantiate(so); copy.name = "FPSurvival bot collision";
                                bool cleared = false;
                                for (var ct = copy.GetIl2CppType(); ct != null; ct = ct.BaseType)
                                    foreach (var cf in ct.GetFields(BF))
                                        if (cf.FieldType.Name == "LayerMask")   // layerMask：銃先の当たりを調べる層
                                        { cf.SetValue(copy, new LayerMask { value = 0 }.BoxIl2CppObject()); cleared = true; }
                                sf.SetValue(e, copy);
                                CollisionLayersRemoved++;
                                if (CollisionLayersRemoved <= 2 && Index < 2) BotMatch.Log($"bot {Index}: gun collision settings replaced ({sf.Name}, layers cleared {cleared})");
                            }
                    }
                }
            }
            catch (Exception e) { Core.LogOnce("botcollayer", "[bots] gun collision layer: " + e.Message); }
        }

        public void Tick(float dt, BotSkill sk)
        {
            UpdateBlock();
            long q0 = BotMatch.Ticks;
            RemoveGunCollisionLayer();
            BotMatch.Prof("b.collayer", q0); q0 = BotMatch.Ticks;
            SyncHitboxes();
            BotMatch.Prof("b.sync", q0);
            if (!Alive || Go == null) return;
            _sk = sk;
            if (FrozenForTest) { Animate(); return; }
            if (RunForTest != null)
            {
                // テスト：2 点の間を走って往復する（敵は探さない・撃たない）
                Target = null;
                var g = RunForTest[_runIdx];
                if (new Vector2(Pos.x - g.x, Pos.z - g.z).magnitude < 0.9f || _path.Count == 0) { _runIdx ^= 1; RunLegs++; SetGoal(RunForTest[_runIdx], true); }
                Move(dt, sk, Time.time);
                Animate();
                return;
            }
            float now = Time.time;
            if (now - LastHurtAt > BotMatch.RegenDelay && Hp < BotMatch.BotHp) Hp = Math.Min(BotMatch.BotHp, Hp + BotMatch.RegenPerSec * dt);
            Steps();
            CheckRelease(now);
            long p0 = BotMatch.Ticks;
            if (now >= _nextThink) { _nextThink = now + 0.15f; Think(sk); BotMatch.Prof("b.think", p0); p0 = BotMatch.Ticks; }
            Shoot(sk, now); BotMatch.Prof("b.shoot", p0); p0 = BotMatch.Ticks;
            TrySlide(sk, now);
            Move(dt, sk, now); BotMatch.Prof("b.move", p0); p0 = BotMatch.Ticks;
            Animate(); BotMatch.Prof("b.anim", p0); p0 = BotMatch.Ticks;
            HidePoke(); BotMatch.Prof("b.poke", p0);
        }

        void Think(BotSkill sk)
        {
            // いちばん近い、見えている敵
            object best = null; float bestD = float.MaxValue;
            foreach (var (t, chest) in BotMatch.EnemiesOf(Team))
            {
                float d = Vector3.Distance(chest, Eye);
                if (d > BotMatch.ViewRange || d >= bestD) continue;
                // 視野：前方 sk.ViewAngle 度（撃たれた直後と近くは全周）
                var dir = chest - Eye; dir.y = 0f;
                var fwd = _view * Vector3.forward; fwd.y = 0f;
                bool aware = d < 6f || Time.time - LastHurtAt < 2f || (Target == t);
                if (!aware && Vector3.Angle(fwd, dir) > sk.ViewAngle * 0.5f) continue;
                if (!BotMatch.Clear(Eye, chest)) continue;
                best = t; bestD = d;
            }
            if (best != null && !ReferenceEquals(best, Target))
            {
                _seenAt = Time.time;
                _holdUntil = 0f;
                // 人と同じく、見つけた瞬間は狙いが少しずれていて、すぐ合わせる（強いほど小さく速い）。反応も毎回少し違う
                var e = UnityEngine.Random.insideUnitCircle.normalized * sk.Flick * UnityEngine.Random.Range(0.6f, 1.2f);
                _aimErr = new Vector2(e.x, e.y * 0.5f);
                _react = sk.Reaction * UnityEngine.Random.Range(0.8f, 1.3f);
                // 強いボットは撃つ前に一瞬止まる（動きながら撃つとぶれるため）
                if (sk.Strafe >= 0.8f && Moving && !Sliding) { _stopUntil = Time.time + UnityEngine.Random.Range(0.15f, 0.3f); Stops++; }
            }
            // 撃ち合っていた敵が倒れた：強いボットは同じ場所に留まらず移る
            if (best == null && Target != null && !BotMatch.AliveTarget(Target) && Time.time - _lastShotAt < 2f && UnityEngine.Random.value < sk.Relocate)
            {
                var side = Quaternion.Euler(0f, UnityEngine.Random.value < 0.5f ? 90f : -90f, 0f) * (_view * Vector3.forward); side.y = 0f;
                SetGoal(Pos + side.normalized * UnityEngine.Random.Range(4f, 8f) - (_view * Vector3.forward) * 2f, false);
                _nextRepath = Time.time + 2.5f; Relocates++;
            }
            if (best == null && Target != null)
            {
                var p = BotMatch.PosOf(Target);
                if (p.HasValue) { _lastKnown = p.Value; _lastKnownAt = Time.time; }
            }
            Target = best;
            if (Target != null) { var p = BotMatch.PosOf(Target); if (p.HasValue) { _lastKnown = p.Value; _lastKnownAt = Time.time; } }

            if (best == null && TryGrenade()) return;
            if (CoverThink(sk)) return;

            // 見失った敵の居た所まで来て誰もいなければ、そこで立ち止まらず忘れる（次の行き先を選ぶ）
            if (Target == null && Time.time - _lastKnownAt < sk.Memory && !_flanking && Vector3.Distance(_lastKnown, Pos) < 2.5f) _lastKnownAt = -99f;
            // 行き先
            if (Time.time < _nextRepath && _path.Count > 0 && _corner < _path.Count) return;
            if (Target != null)
            {
                // 撃ち合い中：近すぎれば下がる、遠ければ詰める、ほどよければ横へ少し動く
                var tp = BotMatch.PosOf(Target) ?? Pos;
                float d = Vector3.Distance(tp, Pos);
                var away = Pos - tp; away.y = 0f; away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
                var side = Vector3.Cross(Vector3.up, away) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
                // 離れていれば、ときどき止まってしゃがんで撃つ
                if (d > 12f && UnityEngine.Random.value < Mathf.Lerp(0.35f, 0.12f, sk.RecoilControl))
                {
                    _crouchUntil = Time.time + UnityEngine.Random.Range(1.5f, 3f);
                    _path.Clear();
                    _nextRepath = _crouchUntil;
                    return;
                }
                Vector3 want = d > sk.PushRange ? Vector3.Lerp(Pos, tp, 0.4f) : d < 5f ? Pos + away * 3f + side * 2f : Pos + side * UnityEngine.Random.Range(1.5f, 3.5f);
                SetGoal(want, false);
                _nextRepath = Time.time + UnityEngine.Random.Range(0.8f, 1.6f);
            }
            else if (Time.time - _lastKnownAt < sk.Memory)
            {
                // 見失った敵：強いボットは正面から行かず、横へ回り込んでから向かう
                if ((_flankFor - _lastKnown).sqrMagnitude > 9f)
                {
                    _flankFor = _lastKnown; _flanking = false;
                    float d0 = Vector3.Distance(_lastKnown, Pos);
                    if (d0 > 10f && UnityEngine.Random.value < sk.Flank)
                    {
                        var to = _lastKnown - Pos; to.y = 0f;
                        var side = Vector3.Cross(Vector3.up, to.normalized) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
                        var fp = Vector3.Lerp(Pos, _lastKnown, 0.6f) + side * UnityEngine.Random.Range(6f, 10f);
                        if (NavMesh.SamplePosition(fp, out var fh, 3f, NavMesh.AllAreas) && BotArena.Inside(fh.position, 0.5f)) { _flankPoint = fh.position; _flanking = true; Flanks++; }
                    }
                }
                if (_flanking && Vector3.Distance(Pos, _flankPoint) < 2f) _flanking = false;
                // 近くまで来たら、飛び出さずに角で待つこともある（相手が出てくるのを狙う）
                if (!_flanking && Time.time >= _holdUntil + 3f && Vector3.Distance(_lastKnown, Pos) < 14f && UnityEngine.Random.value < sk.Hold)
                {
                    var hd = _lastKnown - Pos; hd.y = 0f;
                    _holdDir = hd.sqrMagnitude > 0.5f ? hd.normalized : _view * Vector3.forward;
                    _holdUntil = Time.time + UnityEngine.Random.Range(1.5f, 3f);
                    _path.Clear(); _nextRepath = _holdUntil; Holds++;
                    return;
                }
                var goal = _flanking ? _flankPoint : _lastKnown;
                // 近くでは走らず歩く（足音を立てず、角を確かめながら）
                bool careful = Vector3.Distance(_lastKnown, Pos) < 16f && UnityEngine.Random.value < sk.Caution;
                _nextRepath = Time.time + (SetGoal(goal, !careful && Vector3.Distance(goal, Pos) > 12f) ? 2f : 0.5f);
            }
            else if (Time.time >= _holdUntil && UnityEngine.Random.value < sk.Hold && _path.Count > 0)
            {
                // 角を見張って少し待つ（敵の来そうな方を向いて）
                var es = BotMatch.EnemySide(Team) - Pos; es.y = 0f;
                _holdDir = es.sqrMagnitude > 1f ? es.normalized : _view * Vector3.forward;
                _holdUntil = Time.time + UnityEngine.Random.Range(2f, 4.5f);
                _path.Clear(); _nextRepath = _holdUntil; Holds++;
            }
            else
            {
                // 行けない所を選んだら、すぐ選び直す（6〜10 秒立ったままにならない）
                _nextRepath = Time.time + (SetGoal(BotMatch.RoamPoint(this), true) ? UnityEngine.Random.Range(6f, 10f) : 0.4f);
            }
        }

        // 道を引く。始点はナビメッシュの上の近い点（ボットは床に合わせて立つので、ナビメッシュから少し浮いている・穴のそばにいることがある）
        public static int PathFails, StillLong, StillMoved;
        int _stillCount; Vector3 _trapFrom;
        static int _pathFailLogs, _stillLogs;
        bool SetGoal(Vector3 want, bool sprint)
        {
            if (!NavMesh.SamplePosition(want, out var hit, 4f, NavMesh.AllAreas)) { PathFail("no navmesh near the goal", want); return false; }
            var from = Pos;
            if (NavMesh.SamplePosition(Pos, out var sh, 2.5f, NavMesh.AllAreas)) from = sh.position;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, hit.position, BotMatch.NavArea, path) || path.status == NavMeshPathStatus.PathInvalid) { PathFail("no path", hit.position); return false; }
            var cs = path.corners;
            if (cs == null || cs.Length < 2) { PathFail("path too short", hit.position); return false; }
            _path.Clear();
            for (int i = 0; i < cs.Length; i++) _path.Add(cs[i]);
            _corner = 1; _goal = hit.position; _sprint = sprint;
            return true;
        }
        void PathFail(string why, Vector3 goal)
        {
            PathFails++;
            if (_pathFailLogs++ < 12) BotMatch.Log($"{Name}: {why} from {Pos:F1} to {goal:F1} (on navmesh {NavMesh.SamplePosition(Pos, out _, 0.6f, NavMesh.AllAreas)})");
        }

        void Move(float dt, BotSkill sk, float now)
        {
            var pos = Pos;
            Vector3 step = Vector3.zero;
            bool engaged = Target != null;
            Vector3 desired = Vector3.zero;
            float speed = _rush ? Sprint * 0.9f : engaged ? Walk * Mathf.Lerp(0.8f, 0.6f, _ads) : _sprint ? Sprint : Walk;   // 構えている間はゆっくり
            // 見失った敵の近くでは、強いボットはゆっくり歩いて角を確かめる
            if (!engaged && !_rush && now - _lastKnownAt < sk.Memory && Vector3.Distance(_lastKnown, pos) < 12f && sk.Caution >= 0.7f) speed = Math.Min(speed, Walk * 0.75f);
            if (_peeking && _cover != null && _cover.Tall) speed = Walk * 0.7f;   // 横へ顔を出すのはゆっくり
            if (Sliding)
            {
                // 滑る：だんだん遅くなる。道の角は気にせず、着いたら道を引き直す
                float k = 1f - (now - _slideAt) / SlideTime;
                step = _slideDir * (Sprint * (0.35f + 0.85f * k) * dt);
                // 遮蔽物に着いたら止まる
                if (_cover != null && new Vector2(pos.x - _coverGoal.x, pos.z - _coverGoal.z).sqrMagnitude < 0.12f) { _slideAt = now - SlideTime; step = Vector3.zero; }
                _nextRepath = 0f;
            }
            else if (Throwing) { _moveVel = Vector3.zero; }
            else
            {
                if (_corner < _path.Count)
                {
                    var c = _path[_corner];
                    var to = c - pos; to.y = 0f;
                    if (to.magnitude < 0.3f) _corner++;
                    // 着く手前でゆっくりに（ぴたっと止まらない）
                    else desired = to.normalized * Mathf.Min(speed, 1.5f + to.magnitude * (_corner == _path.Count - 1 ? 2.5f : 6f));
                }
                // 撃ち合いで遮蔽物にいないとき：左右に動く。強いほど短く細かく（人の撃ち合いの動き）、弱いと立ち止まりがち
                if (engaged && _cover == null && !Crouching && Weapon != null && now - _seenAt > _react * 0.5f)
                {
                    if (now >= _strafeUntil)
                    {
                        _strafeSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                        _strafeUntil = now + Mathf.Lerp(1.2f, 0.25f, sk.Strafe) * UnityEngine.Random.Range(0.7f, 1.4f);
                        if (UnityEngine.Random.value < Mathf.Lerp(0.6f, 0.1f, sk.Strafe)) _strafeSign = 0f;
                    }
                    var tp = BotMatch.PosOf(Target);
                    if (tp.HasValue)
                    {
                        var fwd = tp.Value - pos; fwd.y = 0f;
                        if (fwd.sqrMagnitude > 0.01f) desired += Vector3.Cross(Vector3.up, fwd.normalized) * _strafeSign * Walk * Mathf.Lerp(0.45f, 0.85f, sk.Strafe);
                    }
                }
                // 撃つ前に止まる・角で待つ
                if (now < _stopUntil || (now < _holdUntil && !engaged)) desired = Vector3.zero;
                if (desired.magnitude > speed) desired = desired.normalized * speed;
                // 走るのは前へだけ：向いている方から外れて動くときは歩く速さまで（後ろ向き・横向きに走らない）
                var face = _view * Vector3.forward; face.y = 0f;
                if (desired.magnitude > Walk * 1.05f && face.sqrMagnitude > 0.01f && Vector3.Angle(face, desired) > 35f) desired = desired.normalized * Walk;
                // 向いている方と違う方へは遅く動く（人と同じ）：前はそのまま、真横は 7 割、後ろは 5.5 割。
                //   同じ速さで横・後ろへ動くと、向きと違う方へ走っているように見えていた
                if (!OldFace && !_rush && face.sqrMagnitude > 0.01f && desired.sqrMagnitude > 0.01f)
                {
                    float ang = Vector3.Angle(face, desired);
                    float f = ang <= 45f ? 1f : ang <= 90f ? Mathf.Lerp(1f, 0.7f, (ang - 45f) / 45f) : Mathf.Lerp(0.7f, 0.55f, (ang - 90f) / 90f);
                    float cap = Walk * f;
                    if (ang > 45f && desired.magnitude > cap) desired = desired.normalized * cap;
                }
                // 加速・減速：急に動き出したり止まったりしない
                float acc = desired.sqrMagnitude > _moveVel.sqrMagnitude ? 12f : 16f;
                _moveVel = Vector3.MoveTowards(_moveVel, desired, acc * dt);
                step = _moveVel * dt;
            }
            var next = pos + step;
            if (step != Vector3.zero)
            {
                // ナビメッシュの外（物の中・範囲の外）へは出ない
                if (NavMesh.SamplePosition(next, out var hit, 0.6f, NavMesh.AllAreas) && (new Vector2(hit.position.x - next.x, hit.position.z - next.z)).sqrMagnitude < 0.04f) next = hit.position;
                else if (NavMesh.Raycast(pos, next, out var edge, NavMesh.AllAreas)) { next = edge.position; _moveVel *= 0.3f; }
                else if (NavMesh.SamplePosition(next, out var hit2, 1f, NavMesh.AllAreas)) next = hit2.position;
                if (!BotArena.Inside(next, 0.3f)) { next = pos; _moveVel = Vector3.zero; }
            }
            // 物の中へは入らない（すねから胸までの筒が当たる所）。斜めに当たったら壁沿いに滑る
            if (step != Vector3.zero && BodyBlocked(next) && !BodyBlocked(pos))
            {
                var nx = new Vector3(next.x, next.y, pos.z); var nz = new Vector3(pos.x, next.y, next.z);
                if (!BodyBlocked(nx)) next = nx; else if (!BodyBlocked(nz)) next = nz;
                else
                {
                    // 角に引っかかった：進む向きを 45・90 度ずつ回して、ふさがっていない向きへ少し動く（壁の角を回り込む）
                    next = pos;
                    foreach (var a in TurnTries)
                    {
                        var tryP = pos + Quaternion.Euler(0f, a, 0f) * step;
                        if (!BodyBlocked(tryP) && NavMesh.SamplePosition(tryP, out _, 0.6f, NavMesh.AllAreas)) { next = tryP; break; }
                    }
                    if (next == pos) _moveVel = Vector3.zero;
                }
                BlockedSteps++;
            }
            next = OnFloor(next);
            Go.transform.position = next;
            SlideLift(dt);
            if (BodyBlocked(next))
            {
                InsideFrames++;
                if (InsideLogs++ < 12)
                {
                    var hs = Physics.OverlapCapsule(next + Vector3.up * 0.4f, next + Vector3.up * 1.1f, 0.18f, BotMatch.Mask, QueryTriggerInteraction.Ignore);
                    BotMatch.Log($"{Name} inside at {next:F2} ({(step == Vector3.zero ? "standing" : "moving")}): {string.Join(", ", hs.Take(3).Select(h => $"'{h.name}' parent '{h.transform.parent?.name}' {h.bounds.size:F1}"))}");
                }
            }
            AliveFrames++;
            _vel = Vector3.Lerp(_vel, dt > 0f ? (next - _lastPos) / dt : Vector3.zero, 0.3f);
            _lastPos = next;

            // 向き：敵がいれば敵（少しぶれる）。いなければ、進む方向を中心に、敵の来そうな方や角をときどき見る
            Vector3 look = Vector3.zero; _lookSrc = 0;
            var flat = step; flat.y = 0f;
            bool running = flat.sqrMagnitude > 1e-6f && (_rush || (_sprint && !engaged && !(Time.time - _lastKnownAt < sk.Memory && Vector3.Distance(_lastKnown, pos) < 12f)));
            if (running) look = flat;   // 遮蔽物へ走る・遠くへ走る：進む方を向く（着いてから敵へ向き直る）
            else if (engaged)
            {
                var tp = BotMatch.ChestOf(Target);
                if (tp.HasValue)
                {
                    // 人と同じく、動く相手は少し遅れて追う（反応の遅れ）。左右に素早く動かれるほど狙いが外れ、当たりにくい
                    float sk01 = Mathf.InverseLerp(0.27f, 0.62f, sk.Accuracy);
                    var lagged = tp.Value - BotMatch.VelOf(Target) * Mathf.Lerp(0.24f, 0.08f, sk01);
                    look = lagged + Vector3.up * (sk.AimHeight - 1.35f) * 0.8f - Eye;
                    // 狙いが「ピタッと合う」時と「合わない」時：交互に来る。上手いほど合っている時間が長い
                    if (now >= _aimPhaseUntil)
                    {
                        _aimOn = !_aimOn;
                        _aimPhaseUntil = now + (_aimOn ? UnityEngine.Random.Range(0.5f, 1.4f) * Mathf.Lerp(0.6f, 1.6f, sk01) : UnityEngine.Random.Range(0.25f, 0.8f) * Mathf.Lerp(1.4f, 0.6f, sk01));
                        _aimDrift = _aimOn ? Vector2.zero : UnityEngine.Random.insideUnitCircle.normalized * Mathf.Lerp(4.5f, 2f, sk01);
                        if (_aimOn) AimOnPhases++; else AimOffPhases++;
                    }
                    _driftNow = Vector2.MoveTowards(_driftNow, _aimDrift, 8f * dt);
                    // 狙いの揺れ（強いほど小さい）と、見つけた瞬間のずれ（すぐ合わせる）
                    float wob = (1f - sk.Accuracy) * 2.2f * (_aimOn ? 0.3f : 1.4f);
                    _aimErr *= Mathf.Exp(-dt * sk.TurnSpeed / 70f);
                    // ぶれは狙いの向きを基準に（世界の軸で回すと、向きによって上下のぶれが大きくなり銃が上を向いていた）。上下は横より小さく
                    if (look.sqrMagnitude > 0.0001f)
                        look = Quaternion.LookRotation(look) * Quaternion.Euler(((Mathf.PerlinNoise(now * 0.9f, Index * 3.1f) - 0.5f) * wob + _aimErr.y + _driftNow.y) * 0.5f, (Mathf.PerlinNoise(Index * 1.7f, now * 0.8f) - 0.5f) * wob * 1.6f + _aimErr.x + _driftNow.x, 0f) * Vector3.forward * look.magnitude;
                }
            }
            else if (now < _holdUntil) { look = _holdDir; _lookSrc = 1; }
            else if (_cover != null && Time.time - _lastKnownAt < sk.Memory) { look = _lastKnown + Vector3.up * sk.AimHeight - Eye; _lookSrc = 2; }
            else if (Time.time - _lastKnownAt < sk.Memory) { look = _lastKnown + Vector3.up * sk.AimHeight - Eye; _lookSrc = 3; }
            else
            {
                _lookSrc = 4;
                if (now >= _glanceUntil)
                {
                    _glanceUntil = now + UnityEngine.Random.Range(1.0f, 2.8f);
                    float r = UnityEngine.Random.value;
                    var enemySide = BotMatch.EnemySide(Team) - pos; enemySide.y = 0f;
                    // 強いボットは、次の曲がり角の先を先に狙っておく
                    if (UnityEngine.Random.value < sk.PreAim && _corner + 1 < _path.Count) { var c2 = _path[Math.Min(_corner + 1, _path.Count - 1)] - pos; c2.y = 0f; _glance = c2.sqrMagnitude > 1f ? c2.normalized : Vector3.zero; r = 1f; _glanceUntil = now + UnityEngine.Random.Range(0.6f, 1.4f); }
                    if (r < 0.35f + 0.3f * sk.PreAim && enemySide.sqrMagnitude > 4f) _glance = enemySide.normalized;                                  // 敵の来そうな方
                    else if (r < 0.6f) _glance = Quaternion.Euler(0f, UnityEngine.Random.Range(-55f, 55f), 0f) * (step != Vector3.zero ? step.normalized : _view * Vector3.forward);   // 横の角
                    else _glance = Vector3.zero;                                                                                    // 進む方向
                    _glance.y = 0f;
                }
                look = _glance != Vector3.zero ? _glance : step != Vector3.zero ? step : Vector3.zero;
                // 走っている間は進む方向から大きく外さない
                if (_sprint && step != Vector3.zero && Vector3.Angle(look, step) > 30f) look = step;
            }
            // 歩いている間のよそ見は、進む方向から一定の角度まで（人は進む方を大きく外して歩き続けない）。
            //   撃ち合っていない時は 60 度まで。見失った敵の方を警戒しながらゆっくり歩く時は 100 度まで
            var moveDir = flat; float moveSpeed = dt > 0f ? moveDir.magnitude / dt : 0f;
            if (Sliding && !OldFace) look = _slideDir;
            else if (!OldFace && !engaged && !running && moveSpeed > 0.8f && look.sqrMagnitude > 0.0001f)
            {
                bool wary = now - _lastKnownAt < sk.Memory && moveSpeed < Walk * 0.8f;
                float limit = wary ? 75f : 55f;
                var lf = look; lf.y = 0f;
                float yawOff = Vector3.SignedAngle(moveDir, lf, Vector3.up);
                if (Mathf.Abs(yawOff) > limit)
                {
                    var clamped = Quaternion.Euler(0f, Mathf.Sign(yawOff) * limit, 0f) * moveDir.normalized;
                    look = clamped * lf.magnitude + Vector3.up * look.y;
                    LookClamped++;
                }
            }
            if (look.sqrMagnitude > 0.0001f)
            {
                var want = Quaternion.LookRotation(look.normalized);
                // 速く回すほど、終わりは緩やかに（機械的に一定の速さで回さない）。走っている間は道の曲がりに体が遅れないよう速く回る
                float ang = Quaternion.Angle(_view, want);
                float baseRate = engaged ? sk.TurnSpeed : OldFace ? 220f : running ? 420f : 320f;
                float rate = baseRate * Mathf.Clamp(ang / 25f, 0.25f, 1.4f);
                _view = Quaternion.RotateTowards(_view, want, rate * dt);
            }
            // 計測：動いている方向と体の向きのずれ（60 度より大きいフレーム）を、理由ごとに数える
            if (moveSpeed > 1f)
            {
                MoveFrames++;
                var fwd0 = _view * Vector3.forward; fwd0.y = 0f;
                float off = Vector3.Angle(fwd0, moveDir);
                if (off > 60f)
                {
                    if (Sliding) OffFaceSlide++;
                    else if (engaged) OffFaceFight++;
                    else if (running) OffFaceRun++;
                    else { OffFaceWalk++; OffBySrc[_lookSrc]++; }
                    if (off > 120f && moveSpeed > Walk * 0.8f) OffFaceBackFast++;
                    if (!Sliding && moveSpeed > Walk * 0.85f) OffFaceFast++;
                }
            }
            var yaw = _view.eulerAngles.y;
            Go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            // 計測：撃ち合い中の狙いの上下のずれ（相手の胸に対して）
            if (engaged && Target != null && BotMatch.ChestOf(Target) is Vector3 tc)
            {
                var want = tc - Eye; var have = _view * Vector3.forward;
                float dp = Mathf.Asin(Mathf.Clamp(have.normalized.y, -1f, 1f)) * Mathf.Rad2Deg - Mathf.Asin(Mathf.Clamp(want.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                AimSamples++; AimPitchErrSum += Math.Abs(dp); if (dp > 8f) AimHigh++;
            }

            // 引っかかったら道を引き直す
            if (now >= _stuckCheckAt)
            {
                if (_corner < _path.Count && Vector3.Distance(next, _stuckFrom) < 0.4f) { _path.Clear(); _nextRepath = 0f; }
                _stuckFrom = next; _stuckCheckAt = now + 1.5f;
            }
            // 撃ち合っていないのに 5 秒以上その場から動かない：道を引き直す。ナビメッシュから外れていたら、近いナビメッシュの上へ戻す
            if ((pos - _stillFrom).sqrMagnitude > 0.36f || engaged || now < _holdUntil || Throwing || _cover != null) { _stillFrom = pos; _stillSince = now; }
            else if (now - _stillSince > 5f)
            {
                StillLong++;
                bool onMesh = NavMesh.SamplePosition(pos, out _, 0.6f, NavMesh.AllAreas);
                if (_stillLogs++ < 12) BotMatch.Log($"{Name} stood still {now - _stillSince:0}s at {pos:F1}: path {_path.Count} corners (at {_corner}), goal {_goal:F1}, on navmesh {onMesh}, inside object {BodyBlocked(pos)}");
                _path.Clear(); _nextRepath = 0f;
                if (!onMesh && NavMesh.SamplePosition(pos, out var back, 4f, NavMesh.AllAreas)) Place(back.position, Go.transform.rotation);
                // 3 回続けて（15 秒）抜け出せない：閉じ込められている。自分の側の出現地点へ移す
                else if ((Vector3.Distance(pos, _trapFrom) < 4f ? ++_stillCount : (_stillCount = 1)) >= 3) { BotMatch.BanSpawnsNear(pos); Place(BotMatch.SpawnPoint(Team), Go.transform.rotation); _stillCount = 0; StillMoved++; BotMatch.Log($"{Name} was trapped at {pos:F1}; moved to a spawn point"); }
                if (_stillCount == 1) _trapFrom = pos;
                _stillFrom = Pos; _stillSince = now;
            }
        }

        // テスト用：決まった動きをさせる（向き・速さ・しゃがみ・構え）
        public bool? AimForTest;
        public float? LeanForTest;
        public void DriveForTest(Vector3 vel, Vector3 look, bool crouch, float dt)
        {
            RemoveGunCollisionLayer();
            var p = Pos + vel * dt;
            if (NavMesh.SamplePosition(p, out var hit, 1f, NavMesh.AllAreas)) p = hit.position;
            Go.transform.position = p;
            SlideLift(dt);
            _vel = vel; _lastPos = p;
            if (look.sqrMagnitude > 0.0001f) _view = Quaternion.LookRotation(look.normalized);
            Go.transform.rotation = Quaternion.Euler(0f, _view.eulerAngles.y, 0f);
            _crouchUntil = crouch ? Time.time + 1f : 0f;
            CheckRelease(Time.time);
            Animate();
        }
        // ---------- 音：銃声・リロードは武器の音、足音は co-op の相手の体と同じ処理 ----------
        // 銃声は遠くまで届く。リロードなどの小さな音（near）は近くだけ：2m までそのまま、離れるほど小さく、25m で聞こえない
        void PlaySound(AudioClip[] clips, float vol, bool near = false)
        {
            if (clips == null || clips.Length == 0 || Go == null) return;
            try
            {
                EnsureAudio(near);
                var c = clips[UnityEngine.Random.Range(0, clips.Length)];
                if (c != null) (near ? _nearAudio : _audio).PlayOneShot(c, vol);
            }
            catch (Exception e) { BotMatch.SoundErrors++; Core.LogOnce("botsound", "[bots] sound failed: " + e.Message); }
        }

        // 音源を作る（試合の準備中に作っておく）
        void EnsureAudio(bool near)
        {
                if (_audio == null)
                {
                    _audio = Il2CppCoop.CoopAudio.CreateSfxSource(Go);
                    _audio.playOnAwake = false; _audio.spatialBlend = 1f; _audio.dopplerLevel = 0f;
                    _audio.rolloffMode = AudioRolloffMode.Logarithmic; _audio.minDistance = 6f; _audio.maxDistance = 160f;
                }
                if (near && _nearAudio == null)
                {
                    _nearAudio = Il2CppCoop.CoopAudio.CreateSfxSource(Go);
                    _nearAudio.playOnAwake = false; _nearAudio.spatialBlend = 1f; _nearAudio.dopplerLevel = 0f;
                    _nearAudio.rolloffMode = AudioRolloffMode.Linear; _nearAudio.minDistance = 2f; _nearAudio.maxDistance = 25f;
                }
        }

        // 銃声・リロードの音を読み込んでおく（初めて鳴らした時に 12〜15ms 固まっていた）
        public static int ClipsLoaded;
        static void LoadClips(AudioClip[] clips)
        {
            if (clips == null) return;
            foreach (var c in clips)
                if (c != null && c.loadState != AudioDataLoadState.Loaded) { try { c.LoadAudioData(); ClipsLoaded++; } catch { } }
        }

        void Steps()
        {
            if (Peer == null) return;
            try { Il2CppCoop.CoopPuppet.StepTick(Peer, Pos); }
            catch (Exception e) { BotMatch.SoundErrors++; Core.LogOnce("botsteps", "[bots] footsteps failed: " + e.Message); }
        }

        // CoD のスライディング：全力で走っている時だけ、次の場面で使う
        //   遮蔽物へ滑り込む（走って向かう遮蔽物の手前 2〜4m）
        //   見えなくなった敵のいる方へ走っていて、撃ち合いに飛び込む（6〜16m 先）
        //   走っている最中に撃たれた（体を低くしてかわす）
        //   目の前に敵が見えている時・構えている時・リロード中は使わない。前に滑れる床（約 3m）がある時だけ。続けては使わない
        float _nextSlideTry, _slideReady;
        public static int SlideCover, SlidePush, SlideDodge;
        void TrySlide(BotSkill sk, float now)
        {
            if (!SlidesOn || sk.Slide <= 0f || Sliding || Throwing || now < _reloadUntil || now < _switchUntil || now < _nextSlideTry || now < _slideReady) return;
            _nextSlideTry = now + 0.1f;
            var v = _vel; v.y = 0f;
            if (v.magnitude < Walk * 1.3f) return;
            var dir = v.normalized;
            int why = 0; var to = dir;
            if (_rush && _cover != null)
            {
                var c = _coverGoal - Pos; c.y = 0f; float d = c.magnitude;
                if (d > 2.2f && d < 4.2f && Vector3.Angle(dir, c) < 25f) { why = 1; to = c.normalized; }
            }
            if (why == 0 && Target == null && now - _lastKnownAt < sk.Memory)
            {
                var k = _lastKnown - Pos; k.y = 0f; float d = k.magnitude;
                if (d > 6f && d < 16f && Vector3.Angle(dir, k) < 30f) why = 2;
            }
            if (why == 0 && Target == null && _cover == null && now - LastHurtAt < 0.4f) why = 3;
            if (why == 0) return;
            _slideReady = now + 1f;   // 同じ場面で振り直すのは 1 秒ごと
            float chance = why == 1 ? sk.Slide * 1.3f : why == 2 ? sk.Slide * 0.45f : sk.Slide;
            if (UnityEngine.Random.value >= chance) return;
            var p = Pos;
            if (NavMesh.Raycast(p, p + to * 3.2f, out _, NavMesh.AllAreas) || BodyBlocked(p + to * 1.6f) || BodyBlocked(p + to * 3f)) return;
            StartSlide(to);
            _slideReady = now + UnityEngine.Random.Range(4f, 7f);
            if (why == 1) SlideCover++; else if (why == 2) SlidePush++; else SlideDodge++;
        }

        public void StartSlide(Vector3? dir = null)
        {
            var d = dir ?? _vel; d.y = 0f;
            if (d.sqrMagnitude < 0.5f) d = Quaternion.Euler(0f, _view.eulerAngles.y, 0f) * Vector3.forward;
            _slideDir = d.normalized; _slideAt = Time.time; Slides++;
            // 滑る方向を向く（体の向きと違う方へ滑らない）
            if (!OldFace) { var e0 = _view.eulerAngles; _view = Quaternion.Euler(e0.x, Quaternion.LookRotation(_slideDir).eulerAngles.y, 0f);
            if (Go != null) Go.transform.rotation = Quaternion.Euler(0f, _view.eulerAngles.y, 0f); }
            try { var a = Peer?.Animator; if (a != null && !_slideExit) _preSlideState = a.GetCurrentAnimatorStateInfo(0).fullPathHash; } catch { }
            _slideExit = true;
            PlayAction("slide");
        }

        // 見えなくなった敵がいた所へグレネードを投げる（近くに味方がいる所には投げない）
        static readonly float[] GrenadeChance = { 0f, 0.12f, 0.18f, 0.22f };
        bool TryGrenade()
        {
            float now = Time.time;
            if (now < _nextGrenade || now < _nextGrenadeRoll || Throwing || Sliding || now < _reloadUntil) return false;
            if (now - _lastKnownAt > 5f) return false;
            float d = Vector3.Distance(_lastKnown, Pos);
            if (d < 8f || d > 26f) return false;
            _nextGrenadeRoll = now + 2.5f;
            if (UnityEngine.Random.value >= GrenadeChance[BotMatch.SkillIndex(Team)]) return false;
            foreach (var b in BotMatch.BotsForTest)
                if (b != this && b.Alive && b.Team == Team && Vector3.Distance(b.Pos, _lastKnown) < BotGrenades.Radius) return false;
            if (Team == 0 && Refs.Fps != null && Vector3.Distance(Refs.Fps.transform.position, _lastKnown) < BotGrenades.Radius) return false;
            ThrowAt(_lastKnown);
            return true;
        }
        void CheckRelease(float now)
        {
            if (_releaseAt < 0f || now < _releaseAt) return;
            _releaseAt = -1f;
            var hand = Chest + Vector3.up * 0.35f + (_view * Vector3.forward) * 0.4f;
            if (BotGrenades.Release(this, hand, _throwTo)) { Throws++; BotMatch.Event("grenade"); }
        }
        public void ThrowAt(Vector3 to)
        {
            if (NavMesh.SamplePosition(to, out var hit, 3f, NavMesh.AllAreas)) to = hit.position;
            _throwTo = to; _throwAt = Time.time; _releaseAt = Time.time + 0.55f;
            _nextGrenade = Time.time + UnityEngine.Random.Range(22f, 38f);
            var look = to - Eye; look.y = Mathf.Max(look.y, 0f) + look.magnitude * 0.25f;
            _view = Quaternion.LookRotation(look.normalized);
            _path.Clear();
            PlayAction("grenade");
        }

        // ---------- 動作のアニメーション（co-op の相手の体と同じ呼び方） ----------
        Il2CppCoop.CoopWeapons.VisualWeapon Visual()
        {
            try
            {
                var all = Il2CppCoop.CoopWeapons._puppets;
                if (all == null || Go == null || !all.ContainsKey(Go)) return null;
                var pw = all[Go];
                if (pw?.Shown == null || !pw.ByName.ContainsKey(pw.Shown)) return null;
                return pw.ByName[pw.Shown];
            }
            catch { return null; }
        }
        public string PlayAction(string kind)
        {
            var fa = Peer?.FpsAnimator;
            if (fa == null) return "no animator";
            try
            {
                switch (kind)
                {
                    case "reload":
                    case "reloadempty":
                    {
                        var v = Visual();
                        if (v == null) return "no visual";
                        bool ok = fa.PlayWeaponMechanism(kind == "reload" ? "Reload" : "ReloadEmpty", v.ReloadClip, v.ReloadEmptyClip, v.BoltCycleClip, 0f);
                        return $"{ok} clip {(v.ReloadClip != null)}/{(v.ReloadEmptyClip != null)}";
                    }
                    case "grenade": return fa.PlayGrenadeThrow(0f).ToString();
                    case "melee": return fa.PlayMeleeAttack(0f).ToString();
                    case "heal": return fa.PlayHeal(0f).ToString();
                    case "slide":
                        Peer.Animator?.CrossFade(SlideHash, 0.1f, 0);
                        return "crossfade";
                }
            }
            catch (Exception e) { return "err " + e.Message; }
            return "?";
        }
        static readonly int SlideHash = Animator.StringToHash("Sliding");

        // テスト用：見た目の銃の向き（前・上・右の軸の上下の角度）と、狙いの上下の角度
        static bool _dumpedFps;
        public string GunPitchForTest()
        {
            var v = Visual();
            if (v?.Go == null) return "no gun";
            var g = v.Go.transform;
            static float P(Vector3 d) => Mathf.Asin(Mathf.Clamp(d.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            var fwd = _view * Vector3.forward;
            // 銃身の向き：いちばん長い部品のメッシュの長い軸（前向きに揃える）
            Vector3 barrel = Vector3.zero; float best = 0f; string bn = "";
            foreach (var r in v.Go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh m = r.TryCast<SkinnedMeshRenderer>()?.sharedMesh ?? r.GetComponent<MeshFilter>()?.sharedMesh;
                if (m == null) continue;
                var e = m.bounds.extents; var ls = r.transform.lossyScale;
                var ax = new[] { (Vector3.right, e.x * Mathf.Abs(ls.x)), (Vector3.up, e.y * Mathf.Abs(ls.y)), (Vector3.forward, e.z * Mathf.Abs(ls.z)) };
                foreach (var (dir, len) in ax) if (len > best) { best = len; barrel = r.transform.TransformDirection(dir); bn = r.name; }
            }
            if (Vector3.Dot(barrel, fwd) < 0f) barrel = -barrel;
            return $"view pitch {P(fwd):0} | barrel pitch {P(barrel):0} ('{bn}' {best * 2f:0.00}m) | root fwd {P(g.forward):0}";
        }
        public string AnimParamsForTest()
        {
            var a = Peer?.Animator;
            if (a == null) return "no animator";
            var parts = new List<string>();
            try
            {
                for (int l = 0; l < a.layerCount; l++)
                {
                    var clips = a.GetCurrentAnimatorClipInfo(l);
                    var cs = new List<string>();
                    foreach (var c in clips) cs.Add((c.clip != null ? c.clip.name : "?") + ":" + c.weight.ToString("0.00"));
                    parts.Add($"[{a.GetLayerName(l)} w{a.GetLayerWeight(l):0.00}] " + string.Join(",", cs));
                }
            }
            catch (Exception e) { parts.Add("err " + e.Message); }
            return string.Join(" | ", parts);
        }

        // 壁の近さ：胸から前（狙いの向き・左右 35 度）へ、手と銃が届く長さだけ調べる。近いほど _tuck が 1 に近づく
        //   銃が長いほど早く引く。撃つのは _tuck が小さいときだけ
        const float TuckPitch = 62f;   // 引いたときの銃口の下向きの角度
        float _tuck, _tuckWant; int _tuckFrame;
        float _ads, _recoil;
        public static int HipShots, AdsShots, Flinches, SprintOutWaits, FootstepsHeard, AimOnPhases, AimOffPhases, OnShots, OnHits, OffShots, OffHits, ReloadsCancelled, TacticalReloads;
        bool _aimOn = true; float _aimPhaseUntil; Vector2 _aimDrift, _driftNow;
        int _pendingLoad;   // リロード中：終わったときにマガジンに入る弾
        float _sprintOutUntil; bool _wasSprinting;
        public float AdsForTest => _ads;
        public static int TuckFrames, TuckChecks;
        public float TuckForTest => _tuck;
        float Reach => Weapon != null && Weapon == Sub ? 0.75f : 1.05f;
        void Tuck()
        {
            if (++_tuckFrame % 3 == 0 && Go != null)
            {
                TuckChecks++;
                int mask = WallMask;
                var o = Chest + Vector3.up * 0.08f;
                var f = _view * Vector3.forward;
                float near = Reach, reach = Reach;
                // 横の向き：戦っていない・顔を出していないときだけ（遮蔽物の角から撃つときに引いてしまわないように）
                bool sides = Target == null && !Peeking && OnScreen();   // 横は見た目のためだけなので、映っている時だけ
                foreach (var yaw in TuckYaws)
                {
                    if (yaw != 0f && !sides) continue;
                    var d = Quaternion.AngleAxis(yaw, Vector3.up) * f;
                    float len = yaw == 0f ? reach : reach * 0.7f;
                    int nh = Physics.SphereCastNonAlloc(o, 0.07f, d, _tuckHits, len, mask, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < nh; k++)
                    {
                        var h = _tuckHits[k];
                        if (h.collider == null || h.collider.transform.IsChildOf(Go.transform) || BotMatch.IsPerson(h.collider)) continue;
                        float dist = h.distance <= 0f ? 0f : h.distance / (len / reach);
                        if (dist < near) near = dist;
                    }
                }
                // 届く長さの 9 割より近いと引き始め、3 割で引き切る
                _tuckWant = Mathf.Clamp01(Mathf.InverseLerp(reach * 0.9f, reach * 0.3f, near));
            }
            _tuck = Mathf.MoveTowards(_tuck, _tuckWant, (_tuckWant > _tuck ? 7f : 3.5f) * Time.deltaTime);
            if (_tuck > 0.35f) TuckFrames++;
        }
        static readonly float[] TuckYaws = { 0f, 35f, -35f };

        void Animate()
        {
            var fa = Peer?.FpsAnimator;
            if (fa == null) return;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, _view.eulerAngles.y, 0f)) * _vel;
            float mx = Mathf.Clamp(local.x / Walk, -1f, 1f), my = Mathf.Clamp(local.z / Walk, -1f, 1f);
            // スライディングの状態は自分では抜けないので、終わったら元の動きに戻す
            if (_slideExit && !Sliding)
            {
                _slideExit = false;
                try { if (_preSlideState != 0) Peer?.Animator?.CrossFade(_preSlideState, 0.15f, 0); } catch { }
            }
            bool busy = Sliding || Throwing || Time.time < _reloadUntil || _rush;
            Tuck();
            // 構える（ADS）か腰だめか：相手が近い・動き回っている間は腰だめ。遠ければ構える（エルゴが高いほど速く構えられる）
            float tdist = Target != null && BotMatch.ChestOf(Target) is Vector3 tcp ? Vector3.Distance(tcp, Eye) : 999f;
            bool wantAds = !busy && _tuck < 0.35f && (Target != null ? tdist > (Weapon?.HipRange ?? 6f) : Peeking || Time.time - _lastKnownAt < 2f);
            float adsT = Mathf.Max(0.08f, Weapon?.AdsTime ?? 0.3f);
            _ads = Mathf.MoveTowards(_ads, wantAds ? 1f : 0f, Time.deltaTime / (wantAds ? adsT : adsT * 0.7f));
            // 反動は撃ち止めると戻る（反動の制御が上手いほど速く）
            var skr = BotMatch.SkillFor(Team);
            _recoil = Mathf.MoveTowards(_recoil, 0f, (4f + 9f * skr.RecoilControl) * Time.deltaTime);
            // 体の構え：相手がいる・顔を出している間は銃を相手に向ける（ゲームの「構えていない」姿勢は近いと銃が上を向く）。
            //   腰だめか ADS かは、弾の散らばり・歩く速さだけに効く
            bool aiming = AimForTest ?? ((Target != null || Peeking) && !busy);
            // 走り終わってから銃を構え直すまでの間（エルゴが高いほど短い）。この間は撃てない
            bool runNow = !Sliding && !Throwing && _vel.magnitude > Walk * 1.15f;
            if (_wasSprinting && !runNow) _sprintOutUntil = Time.time + Mathf.Lerp(0.32f, 0.14f, Mathf.Clamp01((Weapon?.Ergo ?? 50f) / 100f));
            _wasSprinting = runNow;
            bool sprinting = !aiming && !Sliding && !Throwing && _vel.magnitude > Walk * 1.15f && local.z > 0.8f * local.magnitude;
            // 傾ける：高い物の横から顔を出している間（テストでは LeanForTest）
            float wantLean = LeanForTest ?? (Peeking && _cover.Tall ? _peekLean * LeanDegrees : 0f);
            _lean = Mathf.MoveTowards(_lean, wantLean, 110f * Time.deltaTime);
            // 計測：速く動いているのに前へ進んでいない（後ろ向き・横向きに走る）
            if (_vel.magnitude > Walk * 1.15f && local.z < 0.5f * local.magnitude && !Sliding) FastSideways++;
            if (sprinting || _vel.magnitude > Walk * 1.15f) FastFrames++;
            // 壁が近いとき：銃口を下げて腕を体に引き寄せる（AAA の「銃を引く」動き）。手・銃が壁の中へ入らない
            if (_tuck > 0.35f) aiming = false;
            var shown = _view;
            if (_tuck > 0.001f || _recoil > 0.01f)
            {
                var e = _view.eulerAngles; float pitch = e.x > 180f ? e.x - 360f : e.x;
                pitch -= _recoil * 0.6f;   // 撃つと銃口が上へ跳ねる
                shown = Quaternion.Euler(Mathf.Lerp(pitch, TuckPitch, _tuck), e.y, 0f);
            }
            try { fa.SetView(shown, mx, my, sprinting, _lean, 0f, aiming); } catch { }
            // 体のアニメーション：co-op の相手の体と同じ値を入れる（Flags 1 動いている 2 空中 4 しゃがみ 8 伏せ。走りは Sprint の値）
            var a = Peer?.Animator;
            if (a != null)
            {
                int flags = (_vel.magnitude > 0.3f ? 1 : 0) | (Crouching ? 4 : 0);
                var st = new Il2CppCoop.CoopPuppet.AnimState { MoveX = mx, MoveY = my, Sprint = sprinting ? 1f : 0f, Flags = flags };
                try { Peer.Anim = st; Peer.HasAnim = true; } catch { }
                try { Il2CppCoop.CoopPuppet.ApplyAnim(a, st); } catch (Exception e) { Core.LogOnce("botanim", "[bots] anim failed: " + e.Message); }
            }
        }

        void Shoot(BotSkill sk, float now)
        {
            if (Weapon == null) return;
            FinishReload();
            if (now < _reloadUntil || now < _switchUntil || Throwing) return;
            var other = Weapon == Main ? Sub : Main;
            // サブで戦った後、敵がいなくなったらメインに戻す
            if (Weapon == Sub && Target == null && _subSince > 0f && now - _subSince > 3f && Main != null && Main.Rounds > 0) { SwitchTo(Main); return; }
            // 敵が見えない間に、弾倉が半分を切っていれば先にリロードしておく（隠れているときも）
            if (Target == null && now - _seenAt > 2f && Weapon.Loaded > 0 && Weapon.Loaded < Weapon.Mag / 2 && Weapon.Reserve > 0 && !Sliding)
            {
                StartReload(sk, now, false);
                return;
            }
            if (Weapon.Loaded <= 0)
            {
                var tp = Target != null ? BotMatch.PosOf(Target) : null;
                bool close = tp.HasValue && Vector3.Distance(tp.Value, Pos) < 12f;
                // 弾が尽きた、または近くの敵と撃ち合っていて弾倉が空：もう一方に持ち替える（リロードより速い）
                if (other != null && other.Loaded > 0 && (Weapon.Reserve <= 0 || (Weapon == Main && close && UnityEngine.Random.value < 0.6f))) { SwitchTo(other); return; }
                if (Weapon.Reserve <= 0)
                {
                    if (other != null && other.Rounds > 0) SwitchTo(other);
                    return;
                }
                StartReload(sk, now, true);
                return;
            }
            if (Sliding && now - _slideAt < SlideTime * 0.5f) return;
            if (_rush) return;   // 遮蔽物へ走っている間は撃たない
            if (_tuck > 0.35f) return;   // 壁際で銃を引いている間は撃たない
            if (now < _sprintOutUntil) { SprintOutWaits++; return; }   // 走った直後は構え直すまで撃てない
            if (Target == null || now < _nextShot) return;
            if (now - _seenAt < _react) return;
            var tc = BotMatch.ChestOf(Target);
            if (!tc.HasValue) return;
            // 狙いが向いていないうちは撃たない
            var dir = tc.Value - Eye;
            float aimErr = Vector3.Angle(_view * Vector3.forward, dir);
            bool hip = _ads < 0.5f;
            // 狙いが合わない時も人は撃つ（ずれたまま撃ち始める）。その代わり当たりにくい
            if (aimErr > (hip ? 10f : 5f) * (_aimOn ? 1f : 1.8f)) return;
            float d = dir.magnitude;
            if (d > Weapon.Range * 1.2f) return;
            // 反動：撃ち続けるほど狙いがずれる。反動の制御（RecoilControl）が上手いほど抑えられ、武器の反動（Kick：ゲームのコントロールの値から）が大きいほどずれる
            if (now - _lastShotAt > 0.3f) _burst = 0;
            _burst++;
            Weapon.Loaded--; Shots++; _lastShotAt = now;
            if (hip) HipShots++; else AdsShots++;
            // 散らばり：腰だめは大きく、構えるほど小さい（構えている途中はその間）。動きながらは少し大きい。反動の分も足す
            float spread = Mathf.Lerp(Weapon.HipSpread, 0.35f, _ads) * (Moving ? 1.25f : 1f) + _recoil * 0.5f;
            _recoil = Mathf.Min(_recoil + Weapon.KickDeg * (1f - 0.6f * sk.RecoilControl) * (hip ? 1.3f : 1f), 6f);
            _nextShot = now + 60f / Math.Max(60f, Math.Min(Weapon.Rpm, sk.MaxRpm)) * (Weapon.Semi ? sk.SemiDelay : 1f);
            // 指切り：遠い相手には短く切って撃つ（上手いほど短く、反動が戻るまで少し待つ）。下手だと撃ちっぱなし
            if (!Weapon.Semi && _burst >= _burstLen)
            {
                bool far = d > 25f;
                _burstLen = sk.RecoilControl >= 0.6f ? (d > 12f ? UnityEngine.Random.Range(far ? 3 : 5, far ? 6 : 10) : 99) : UnityEngine.Random.Range(12, 31);
                if (_burst > 1 && d > 12f && sk.RecoilControl >= 0.6f) { _nextShot = now + UnityEngine.Random.Range(0.12f, 0.25f); _burst = 0; Bursts++; }
            }
            long s0 = BotMatch.Ticks;
            try { Il2CppCoop.CoopWeapons.QueueShotEffects(PeerId, Go, Weapon.Prefab); Il2CppCoop.CoopWeapons.PlayPendingShotEffects(Go); } catch { }
            BotMatch.Prof("s.fx", s0); s0 = BotMatch.Ticks;
            PlaySound(Weapon.FireClips, 1f);
            BotMatch.Prof("s.sound", s0); s0 = BotMatch.Ticks;
            BotMatch.OnGunshot(this);
            BotMatch.Prof("s.heard", s0);
            // 当たるか
            // 上手いほど遠くまで当たり、動きながら・動く相手でも外しにくい
            float skill01 = Mathf.InverseLerp(0.27f, 0.62f, sk.Accuracy);
            // 距離：近い所はほぼそのまま、遠いほど大きく下がる（上手くても遠くの相手にはなかなか当たらない）
            float p = sk.Accuracy * Mathf.Clamp01(1f - d / (Weapon.Range * (1.1f + 0.5f * skill01)));
            if (d > 15f) p *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((d - 15f) / 30f));
            // 当たりやすさ：相手の大きさ（見える角度）と、散らばり＋狙いのずれの比。散弾は粒が広がるので大きく取る
            float size = Mathf.Atan2(Weapon.Kind == "shotgun" ? 0.9f : 0.32f, Math.Max(1f, d)) * Mathf.Rad2Deg;
            p *= Mathf.Clamp01(1.5f * size / (spread + aimErr * (_aimOn ? 0.5f : 1.1f) + 0.05f));
            if (Moving) p *= Mathf.Lerp(0.65f, 0.9f, skill01);
            if (BotMatch.TargetMoving(Target)) p *= Mathf.Lerp(0.88f, 0.96f, skill01);   // 主な差は狙いの遅れ（当たりやすさが狙いのずれで決まる）
            float sinceSeen = now - _seenAt - _react;
            if (sinceSeen < 0.6f) p *= Mathf.Lerp(0.5f, 0.85f, skill01);   // 撃ち始めはぶれる
            bool on = _aimOn;
            p *= on ? 1.05f : 0.6f;   // 合っている時は当たりやすく、合わない時は近くても外しやすい（近距離は散らばりより的が大きく、ずれが効きにくいため）
            if (on) OnShots++; else OffShots++;
            if (UnityEngine.Random.value > p) return;
            if (on) OnHits++; else OffHits++;
            // 当たった部位：狙った所（ふだんは胸。腕の立つボットほど頭も狙う）から、腕前に応じてぶれた所に当たる。体から外れれば外れ
            bool aimHead = UnityEngine.Random.value < sk.HeadChance * 1.8f;
            float sigma = Mathf.Lerp(0.30f, 0.15f, Mathf.InverseLerp(0.27f, 0.62f, sk.Accuracy));
            var (part, mult) = BotMatch.PartHit(Target, Eye, aimHead, sigma);
            if (part == null) { ShotMisses++; return; }
            ShotHits++;
            // 遠いほど弾の威力が落ちる（射程の 4 割から下がり始め、いちばん遠くで 6 割）
            float fall = Mathf.Lerp(1f, 0.6f, Mathf.Clamp01((d - Weapon.Range * 0.4f) / (Weapon.Range * 0.9f)));
            s0 = BotMatch.Ticks; bool atBot = Target is Bot;
            BotMatch.Hit(this, Target, Weapon.Damage * mult * fall, part == "head");
            BotMatch.Prof(atBot ? "s.hitbot" : "s.hitplayer", s0);
        }

        // リロードを終える：弾をマガジンへ。途中で持ち替えたら取りやめ（弾は予備に戻る）
        void FinishReload()
        {
            if (_pendingLoad > 0 && Weapon != null && Time.time >= _reloadUntil) { Weapon.Loaded += _pendingLoad; _pendingLoad = 0; }
        }
        void CancelReload()
        {
            if (_pendingLoad > 0 && Weapon != null && Time.time < _reloadUntil) { Weapon.Reserve += _pendingLoad; ReloadsCancelled++; }
            else if (_pendingLoad > 0 && Weapon != null) Weapon.Loaded += _pendingLoad;
            _pendingLoad = 0; _reloadUntil = 0f;
        }

        void StartReload(BotSkill sk, float now, bool empty)
        {
            if (_pendingLoad > 0) return;
            // 弾倉を替える：弾が残っていれば薬室の 1 発が残る（マガジン＋1。散弾・ボルトの銃は除く）。弾が入るのは替え終わったとき
            bool chamber = !empty && Weapon.Kind != "shotgun" && Weapon.Kind != "sniper";
            int cap = Weapon.Mag + (chamber ? 1 : 0);
            int n = Math.Min(cap - Weapon.Loaded, Weapon.Reserve);
            if (n <= 0) return;
            Weapon.Reserve -= n; _pendingLoad = n;
            if (chamber) TacticalReloads++;
            long r0 = BotMatch.Ticks;
            // 空からは遅い（ボルトを引く分）
            _reloadUntil = now + Weapon.Reload * sk.ReloadMult * (empty ? 1.15f : 0.85f);
            PlayAction(empty ? "reloadempty" : "reload");
            BotMatch.Prof("s.reloadanim", r0); r0 = BotMatch.Ticks;
            PlaySound(Weapon.ReloadClips, 0.8f, near: true);
            BotMatch.Prof("s.reloadsound", r0);
            Reloads++;
            if (_cover != null) { CoverReloads++; _peeking = false; _coverGoal = _cover.Pos; _phaseUntil = _reloadUntil + 0.2f; }
            else _nextCoverTry = 0f;   // 次の判断で隠れ場所を探す
        }

        // ---------- 遮蔽物 ----------
        void TakeCover(BotArena.Spot s, Vector3 peek, float lean)
        {
            LeaveCover();
            _cover = s; s.TakenBy = this; s.TakenUntil = Time.time + 25f;
            _peekPos = peek; _peekLean = lean;
            _peeking = false; _coverGoal = s.Pos; _phaseUntil = 0f; _rush = true;
            _cycles = 0; _cyclesMax = UnityEngine.Random.Range(2, 5);
            CoverMoves++;
        }

        void LeaveCover()
        {
            if (_cover != null && _cover.TakenBy == this) _cover.TakenBy = null;
            _cover = null; _peeking = false; _rush = false;
        }

        // 撃ち合いのときの動き：隠れ場所に入り、隠れる・顔を出すを繰り返す。true = 行き先を決めた
        bool CoverThink(BotSkill sk)
        {
            float now = Time.time;
            bool threat = Target != null || now - _lastKnownAt < 6f;
            if (!threat || !BotArena.Active) { LeaveCover(); return false; }
            Vector3 tEye = (Target != null ? BotMatch.ChestOf(Target) : null) ?? _lastKnown + Vector3.up * 1.35f;
            bool reloading = now < _reloadUntil || (Weapon != null && Weapon.Loaded <= 0);
            bool hurt = Hp < BotMatch.BotHp * sk.Retreat && now - LastHurtAt < BotMatch.RegenDelay + 2f;
            if (hurt && _cover == null && now >= _nextCoverTry) Retreats++;
            bool needHide = reloading || hurt;
            if (_cover == null)
            {
                if (now < _nextCoverTry) return false;
                _nextCoverTry = now + (needHide ? 0.6f : 1.8f);
                // 撃ち合いになったら、強さで決まる割合で隠れ場所へ。リロード中・体力が少ないときは必ず探す
                if (!needHide && (Target == null || UnityEngine.Random.value > sk.CoverChance)) return false;
                var s = BotArena.FindCover(this, tEye, needHide ? 13f : 10f, out var pk, out var ln);
                if (s == null) return false;
                TakeCover(s, pk, ln);
            }
            // 隠れ場所が脅威から見えてしまった（回り込まれた）：出て、次の判断で別の場所を探す
            if (!BotArena.Hidden(_cover, tEye) && !_peeking && AtCoverGoal)
            {
                LeaveCover(); _nextCoverTry = 0f;
                return false;
            }
            if (!AtCoverGoal)
            {
                // 向かう：道が無い・違う所へ向かっていれば引き直す
                if (_path.Count == 0 || _corner >= _path.Count || (_goal - _coverGoal).sqrMagnitude > 0.25f)
                {
                    SetGoal(_coverGoal, false);
                    if (_path.Count == 0 || (_goal - _coverGoal).sqrMagnitude > 1f) { LeaveCover(); _nextCoverTry = now + 1f; return false; }
                }
                _phaseUntil = Math.Max(_phaseUntil, now + 0.25f);
                return true;
            }
            _rush = false;
            _path.Clear();
            if (needHide && _peeking) { _peeking = false; _coverGoal = _cover.Pos; _phaseUntil = now + 0.5f; return true; }
            if (now < _phaseUntil) return true;
            if (_peeking || needHide || _peekPos == Vector3.zero)
            {
                // 隠れる
                bool wasPeeking = _peeking;
                _peeking = false; _coverGoal = _cover.Pos;
                _phaseUntil = now + (needHide ? (hurt ? 1.5f : 0.4f) : UnityEngine.Random.Range(0.6f, 1.5f));
                if (wasPeeking && ++_cycles >= _cyclesMax)
                {
                    // 何回か顔を出したら場所を変える（前へ詰める・回り込む）
                    LeaveCover(); _nextCoverTry = now + UnityEngine.Random.Range(2.5f, 4.5f);
                    return false;
                }
            }
            else
            {
                // 顔を出して撃つ
                _peeking = true; _coverGoal = _peekPos; Peeks++;
                if (_cover.Tall) LeanPeeks++;
                _phaseUntil = now + UnityEngine.Random.Range(1.3f, 2.8f);
            }
            return true;
        }

        public string Describe() => $"{Name} team {Team} hp {Hp:0} {(Alive ? "alive" : "dead")}{(Crouching ? " crouching" : "")}{(_cover != null ? (_peeking ? " peeking" : " in cover") : "")} at {Pos:F1} target {BotMatch.NameOf(Target)} weapon {Weapon?.Label} {Weapon?.TierLabel} {Weapon?.Loaded}+{Weapon?.Reserve} (main {Main?.Label} {Main?.TierLabel}, sub {Sub?.Label} {Sub?.TierLabel}) k/d {Kills}/{Deaths}";

        void SwitchTo(BotWeapon w)
        {
            if (w == null || w == Weapon) return;
            CancelReload();
            Weapon = w; Switches++;
            _switchUntil = Time.time + 0.7f;
            _subSince = w == Sub ? Time.time : -1f;
            long w0 = BotMatch.Ticks;
            ShowWeapon();
            BotMatch.Prof("s.switchshow", w0); w0 = BotMatch.Ticks;
            try
            {
                var v = Visual();
                if (v != null && Peer?.FpsAnimator != null) Peer.FpsAnimator.PlayWeaponChange(v.EquipMotion, v.EquipClip, 0f);
            }
            catch { }
            BotMatch.Prof("s.switchanim", w0);
        }
        public int Shots, Switches, Bursts, FastSideways, FastFrames, ShotHits;
        int _burst, _burstLen = 6;
    }

    public sealed class BotWeapon
    {
        public string Prefab;      // 武器の元データの名前（co-op の武器表示に渡す）
        public string Label;
        public float Damage, Rpm, Range, Reload;
        public float Kick = 0.07f;   // 撃ち続けたときのずれやすさ（ゲームのコントロールの値から。大きいほどずれる）
        // 構え（プレイヤーと同じ考え方）：
        //   Ergo（エルゴノミクス）が高いほど構える（ADS）のが速い。近い相手には構えずに腰だめで撃つ（HipRange より近い）
        //   HipSpread：腰だめの弾の散らばり（度）。KickDeg：1 発ごとに銃口が跳ね上がる角度（コントロールから）
        public float Ergo = 50f, AdsTime = 0.3f, HipRange = 6f, HipSpread = 4f, KickDeg = 0.5f;
        public string Kind = "rifle";
        public int Mag;
        public bool Semi, IsSub;
        public Il2Cpp.WeaponItem Item;
        public AudioClip[] FireClips, ReloadClips;
        // ボットが持つ 1 本（出現ごと）：レアリティと残りの弾
        public Tier? Tier;
        public int Loaded, Reserve;
        public int Seed;   // アタッチメントの選び方
        public int Rounds => Loaded + Reserve;
        public string TierLabel => Tier?.ToString() ?? "vanilla";

        public BotWeapon Instance(Tier? tier, int reserve)
        {
            var w = (BotWeapon)MemberwiseClone();
            w.Tier = tier;
            if (tier != null)
            {
                var s = FPModOption.Link.StatsOfTier(Item, tier.Value);
                if (s != null)
                {
                    w.Damage = Damage * s.Value.Damage;
                    w.Rpm = Rpm * s.Value.FireRate;
                    w.Reload = Reload / Math.Max(0.5f, s.Value.Reload);
                }
                else w.Tier = null;
            }
            w.Loaded = Mag; w.Reserve = reserve;
            w.Seed = UnityEngine.Random.Range(1, int.MaxValue);
            return w;
        }
    }

    public sealed class BotSkill
    {
        public float Reaction, Accuracy, HeadChance, TurnSpeed, ViewAngle, PushRange, MaxRpm, SemiDelay, ReloadMult, DamageToPlayer, CoverChance;
        // 立ち回り（強さで変わる）
        //   Memory：見失った敵を追う秒数。Flank：見失った敵へ回り込む割合。PreAim：角・敵の来そうな方へ先に狙いを置く割合
        //   AimHeight：狙いの高さ（胸 1.35 〜 頭 1.6）。Strafe：撃ち合いで左右に動く強さ。Retreat：この体力の割合を切ったら下がって回復
        //   Hold：敵を探す途中で角を見張って待つ割合。Caution：敵の近くでは走らず歩く割合。HearMult：銃声が聞こえる距離の倍率
        //   Flick：敵を見つけた瞬間の狙いのずれ（度）。Slide：走っていて敵を見つけたときのスライディングの割合。Relocate：倒した後に場所を変える割合
        public float Speed = 1f, RecoilControl = 0.5f;   // 移動の速さの倍率、反動の制御（0〜1）
        public float Memory = 6f, Flank, PreAim, AimHeight = 1.35f, Strafe = 0.5f, Retreat = 0.45f, Hold, Caution, HearMult = 1f, Flick = 12f, Slide = 0.2f, Relocate;
    }
}
