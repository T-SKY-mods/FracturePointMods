using System;
using System.Collections.Generic;
using FPModOption;
using HarmonyLib;
using Il2CppBallistics;
using UnityEngine;

namespace FPRarity
{
    // イーグルの弾が体に入れるダメージを、ほかの武器と同じ割合にする（2026-12-27 ユーザー指摘：表示は 300 なのに当てると異様に低い）
    //   ゲームのダメージ = 表示のダメージ × 部位の倍率 ×（100 ÷ 弾速（700 まで）＋ 体の中で失った速さ ÷ 弾速）
    //   体の中で失う速さ = 通った長さで決まる量 ÷（弾の重さ × 当たる前の速さ）。止まるまでの長さを超えたら全部
    //   イーグルは、弾の重さがほかのハンドガンと同じなのに弾速だけ 1300（ほかは 270）。ほとんど減速せずに突き抜けるので、胴で表示の約 15% しか入らない（ほかのハンドガンは約 82%）
    //   直し方：弾の飛び方・貫通・表示はそのまま。体に当たった 1 発の「失った速さ」だけを、同じ所に当たった
    //     ・防具なし・ハンドガンでも貫ける防具 → ほかのハンドガンの弾、 ・防具を貫いたあと → ライフルの弾（ハンドガンの弾は防具で止まるので）
    //   と同じダメージになる値に置き換える
    // 防具に当たって 0 ダメージで終わらせない（2026-12-27 ユーザー指定）：ヘルメットの縁などでは、弾が防具を貫いても体に触れずに抜けて 0 になる（136 発中 87 発）。
    //   防具に当たった弾が、同じ相手の体に当たらないまま消えるか 1m 以上離れたら、当たった所に一番近い部位へ、失った速さ 0 の分（100 ÷ 700 = 約 14% × 部位の倍率）だけ入れる
    public static class BodyDamage
    {
        const int Eagle = 5;
        const float PistolSpeed = 270f, RifleSpeed = 900f, RifleMass = 0.0034f, FlatMax = 700f;
        sealed class Shot { public BulletData Bullet; public bool Hard; public LivingEntityCollider Part; public IntPtr Entity; public Vector3 At, Dir; public float Time; }
        static readonly Dictionary<IntPtr, Shot> _shots = new();   // 防具に当たった弾。弾が消えたら消す
        static readonly HashSet<IntPtr> _body = new();             // 体に当たった弾（背中側の板では上乗せしない）
        static readonly List<IntPtr> _done = new();
        static bool _graze;
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _near = new(64);
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _buf = new(8);
        public static bool OffForTest;

        public static void Install(HarmonyLib.Harmony h)
        {
            var m = AccessTools.Method(typeof(BulletHandler), "BulletHit");
            if (m == null) { Main.Log("[body] BulletHandler.BulletHit not found: Eagle damage stays as in the game"); SafePatcher.Track("FPRarity", "BulletHandler.BulletHit", "not found"); GameVersion.AddDegraded("イーグルのダメージ補正"); return; }
            // 武器カスタマイズ mod の PD90 サプレッサー（同じ値を後から掛ける）より先
            try { h.Patch(m, CoopGuard.Hm(new HarmonyMethod(typeof(BodyDamage), nameof(Pre)) { priority = Priority.First })); }
            catch (Exception e) { Main.Log("[body] patch failed: " + e.Message); return; }
            // 弾が消える直前。ヒットマーカーとマネキンが弾の記録を消す前に
            var g = AccessTools.Method(typeof(BulletHandler), "DeactivateBullet");
            try { if (g != null) h.Patch(g, CoopGuard.Hm(new HarmonyMethod(typeof(BodyDamage), nameof(Gone)) { priority = Priority.First })); }
            catch (Exception e) { Main.Log("[body] patch failed: " + e.Message); }
        }

        static void Gone(BulletData bullet)
        {
            if (_shots.Count == 0 && _body.Count == 0 || bullet == null) return;
            var p = bullet.Pointer; _body.Remove(p);
            if (_shots.Remove(p, out var s)) Graze(s);
        }

        // 毎フレーム（待っている弾があるときだけ）
        public static void Tick()
        {
            if (_shots.Count == 0) return;
            _done.Clear();
            try { foreach (var kv in _shots) { var s = kv.Value; if (s.Part != null && (Time.time - s.Time > 2f || (s.Bullet.bulletPos - s.At).sqrMagnitude > 1f)) _done.Add(kv.Key); } }
            catch { _shots.Clear(); return; }
            foreach (var k in _done) if (_shots.TryGetValue(k, out var s)) Graze(s);
        }

        // 防具に当たったのに体に触れなかった弾の、最低限のダメージ。ゲームの当たりの処理をそのまま通す（血・印・倒れ方も同じ）
        static void Graze(Shot s)
        {
            var part = s.Part; s.Part = null; if (part == null || OffForTest) return;
            try
            {
                _graze = true;
                BulletHandler.instance.BulletHit(s.Bullet, part, part.GetComponent<Collider>()?.attachedRigidbody, s.Dir, s.At, 0f, 0f);
            }
            catch (Exception e) { Core.LogOnce("body-graze", "[body] " + e.Message); }
            finally { _graze = false; }
        }

        static LivingEntityCollider NearestPart(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.3f, _near, ~0, QueryTriggerInteraction.Collide);
            LivingEntityCollider best = null; float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var lec = _near[i]?.GetComponent<LivingEntityCollider>(); if (lec == null) continue;
                var le = lec.ParentLivingEntity; if (le == null || le.PlayerHealthManager != null) continue;
                float d = (_near[i].ClosestPoint(p) - p).sqrMagnitude; if (d < bd) { bd = d; best = lec; }
            }
            return best;
        }

        static void Pre(BulletData bullet, LivingEntityCollider hitEntity, Vector3 bDir, Vector3 hitPoint, ref float bSpeed)
        {
            Link.BodyDamageSet = IntPtr.Zero;
            try
            {
                if (_graze) { bSpeed = 0f; Link.BodyDamageSet = bullet.Pointer; return; }
                var bw = bullet?.parentWeapon; if (bw == null || bullet.NormalizeDamage || OffForTest) return;
                var dw = Weapons.Active(); if (dw == null || !bw.transform.IsChildOf(dw.transform) || Weapons.IdOf(dw) != Eagle) return;
                if (hitEntity == null)
                {
                    int armor = ArmorAt(hitPoint); if (armor == 0) return;
                    if (_shots.TryGetValue(bullet.Pointer, out var old)) { old.Hard |= armor == 2; return; }
                    if (_shots.Count > 64) _shots.Clear();
                    var near = _body.Contains(bullet.Pointer) ? null : NearestPart(hitPoint);
                    _shots[bullet.Pointer] = new Shot { Bullet = bullet, Hard = armor == 2, Part = near, Entity = near?.ParentLivingEntity?.Pointer ?? IntPtr.Zero, At = hitPoint, Dir = bDir, Time = Time.time };
                    return;
                }
                if (hitEntity.ParentLivingEntity?.PlayerHealthManager != null) return;
                if (_body.Count > 64) _body.Clear(); _body.Add(bullet.Pointer);
                bool pierced = false;
                if (_shots.TryGetValue(bullet.Pointer, out var shot)) { pierced = shot.Hard; if (shot.Entity == hitEntity.ParentLivingEntity?.Pointer) shot.Part = null; }
                float max = bw.MaxBulletSpeed, left = bullet.Speed; if (max < 1f) return;
                bool stopped = Mathf.Abs(left - bSpeed) < 0.01f;   // 体の中で止まった弾は、当たる前の速さがそのまま来る
                bSpeed = Lost(max, bw.BulletMass, left, bSpeed, stopped, pierced);
                Link.BodyDamageSet = bullet.Pointer;
            }
            catch (Exception e) { Core.LogOnce("body-damage", "[body] " + e.Message); }
        }

        // 同じ所に当たった普通の弾と同じダメージになる「失った速さ」
        public static float Lost(float max, float mass, float left, float lost, bool stopped, bool pierced)
        {
            float speed = pierced ? RifleSpeed : PistolSpeed, before = stopped ? lost : left + lost;
            float v0 = Mathf.Min(1f, before / max) * speed;                      // 離れて遅くなった割合は同じ
            float drop = stopped ? v0 : lost * before / v0 * (pierced ? mass / RifleMass : 1f);   // 同じ長さを通ったとき、その弾が失う速さ（ハンドガンどうしは同じ重さ）
            float share = 100f / Mathf.Min(FlatMax, speed) + Mathf.Min(v0, drop) / speed;   // 表示のダメージのうち入る割合
            return Mathf.Max(0f, (share - 100f / Mathf.Min(FlatMax, max)) * max);
        }

        // ふつうのハンドガンの弾が止まる防具（特殊部隊のベスト・ヘルメット）。III 級のベスト（美術館の警備）はハンドガンの弾でも貫けるので、防具なしと同じに扱う
        static int ArmorAt(Vector3 p)   // 0 = 防具ではない、1 = ハンドガンの弾でも貫ける、2 = 止まる
        {
            var data = BulletHandler.instance?.Settings?.MaterialData; if (data == null) return 0;
            int n = Physics.OverlapSphereNonAlloc(p, 0.03f, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var bo = _buf[i]?.GetComponent<BallisticObject>();
                if (bo == null || bo.MatID < 0 || bo.MatID >= data.Count) continue;
                var m = data[bo.MatID].Name; if (m == "III Class") return 1; if (m is "IV Class" or "Helmet") return 2;
            }
            return 0;
        }
    }
}
