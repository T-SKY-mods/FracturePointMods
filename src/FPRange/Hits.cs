using System;
using System.Collections.Generic;
using FPModOption;
using HarmonyLib;
using Il2CppBallistics;
using UnityEngine;

namespace FPRange
{
    // BulletHandler.BulletHit の前後でマネキンの体力の減りを読む（ダメージの計算はすべてゲームと他の MOD のまま）
    public static class Hits
    {
        static Dummy _dummy; static string _part; static bool _marker, _pierced;
        static readonly Dictionary<IntPtr, (bool Armor, bool Body)> _bullets = new();   // 弾ごと。弾が消えたら消す
        static bool _body, _armor, _noBlood;
        static IntPtr _key; static bool _pellets; static Vector3 _at; static float _mult; static bool _head;
        // IL2CPP：ゲームに渡す配列はゲーム側の型で持つ
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _buf = new(8);
        public static readonly List<(string Part, float Damage, float Speed, bool Armor)> LogForTest = new();
        public static bool RecordForTest; public static int MarkersForTest; public static string LastMarkerForTest;

        public static bool Install(HarmonyLib.Harmony h)
        {
            var m = AccessTools.Method(typeof(BulletHandler), "BulletHit");
            if (m == null) { Core.Log("[range] BulletHandler.BulletHit not found"); return false; }
            // 武器カスタマイズ mod が部位の倍率や弾速を変える前処理より後、戻す後処理より前
            h.Patch(m, CoopGuard.Hm(new HarmonyMethod(typeof(Hits), nameof(Pre)) { priority = Priority.Last }), CoopGuard.Hm(new HarmonyMethod(typeof(Hits), nameof(Post)) { priority = Priority.First }));
            SafePatcher.Patch(h, typeof(BulletHandler), "DeactivateBullet", null, nameof(Gone), null, typeof(Hits));
            // マネキンから血を出さない（失敗しても機能には関係しない）
            SafePatcher.Patch(h, typeof(BulletHandler), "SpawnBloodDecals", null, nameof(Blood_Pre), null, typeof(Hits));
            SafePatcher.Patch(h, typeof(HitEffectPool), "Spawn", null, nameof(Effect_Pre), null, typeof(Hits));
            return true;
        }

        public static void Clear() { _body = _armor = _noBlood = false; _bullets.Clear(); _wood = null; _gun = IntPtr.Zero; }

        static void Pre(BulletData bullet, LivingEntityCollider hitEntity, Vector3 hitPoint)
        {
            _body = _armor = _noBlood = false;
            if (Dummies.All.Count == 0 || bullet == null) return;
            try
            {
                var d = hitEntity != null ? Dummies.Of(hitEntity.ParentLivingEntity) : Dummies.Near(hitPoint);
                if (d == null) return;
                if (!Mine(bullet)) { _noBlood = hitEntity != null; return; }
                if (hitEntity == null)
                {
                    if (!OnArmor(d, hitPoint)) return;
                    _armor = true; _part = null;
                }
                else
                {
                    _body = _noBlood = true; _mult = hitEntity.DamageMultiplier; _part = hitEntity.name; _head = _part == "head";
                    _dummy = d; d.Refill();
                }
                // 散弾は 1 射ぶんをまとめる（弾ではなく武器で見分ける）
                _pellets = bullet.NormalizeDamage;
                _key = _pellets && bullet.parentWeapon != null ? bullet.parentWeapon.Pointer : bullet.Pointer;
                _at = hitPoint;
                // ヒットマーカー mod の印：本物の敵と同じ決まり（防具を貫いた弾は体の印＋斜線の盾、体のあとの背中側の板では出さない）
                _bullets.TryGetValue(bullet.Pointer, out var st); _marker = !(_armor && st.Body); _pierced = _body && st.Armor;
                _bullets[bullet.Pointer] = (st.Armor || _armor, st.Body || _body);
                if (RecordForTest) LogForTest.Add((hitEntity != null ? hitEntity.name : "armor", 0f, bullet.Speed, hitEntity == null));
            }
            catch (Exception e) { _body = _armor = false; Core.LogOnce("range-pre", "[range] hit failed: " + e.Message); }
        }

        // 自分が構えている武器の弾だけを数える（射撃場では拠点の兵士も撃っている）
        static bool Mine(BulletData b)
        {
            var w = b.parentWeapon; if (w == null) return false;
            if (w.Pointer == _gun) return true;
            var it = Refs.Fps?.GetActiveItem(); if (it == null) return false;
            var g = it.gameObject.GetComponentInChildren<Weapon>(true); if (g == null || g.Pointer != w.Pointer) return false;
            _gun = w.Pointer; return true;
        }
        static IntPtr _gun;

        static void Post()
        {
            try
            {
                if ((_armor || _body) && _marker) { MarkersForTest++; LastMarkerForTest = (_part ?? "armor") + (_pierced ? "+pierced" : ""); Link.TargetHit?.Invoke(_part, _mult, _pierced); }
                if (_armor) Popups.Add(_key, _pellets, _at, 0f, 0f, false, true);
                else if (_body)
                {
                    float d = Dummy.Hp - _dummy.Entity.myHealth;
                    _dummy.Refill();
                    if (RecordForTest && LogForTest.Count > 0) { var l = LogForTest[^1]; l.Damage = d; LogForTest[^1] = l; }
                    Popups.Add(_key, _pellets, _at, d, _mult, _head, false);
                }
            }
            catch (Exception e) { Core.LogOnce("range-post", "[range] read failed: " + e.Message); }
            _body = _armor = _noBlood = false;
        }

        static void Gone(BulletData bullet) { try { if (bullet == null || Dummies.All.Count == 0) return; _bullets.Remove(bullet.Pointer); Popups.Release(bullet.Pointer); } catch { } }

        static bool OnArmor(Dummy d, Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.02f, _buf, 1 << 2, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++) if (_buf[i] != null && d.Armor.Contains(_buf[i].Pointer)) return true;
            return false;
        }

        static bool Blood_Pre() => !_noBlood;

        // 体（血しぶき）の着弾の絵を、木の着弾の絵に替える
        static ImpactObject _wood, _flesh;
        static void Effect_Pre(ref ImpactObject prefab, Vector3 position)
        {
            if (Dummies.All.Count == 0) return;
            try
            {
                if (prefab == null || Dummies.Near(position) == null) return;
                if (_wood == null)
                {
                    var d = BulletHandler.instance?.Settings?.MaterialData; if (d == null) return;
                    for (int i = 0; i < d.Count; i++) { var m = d[i]; if (m.Name == "Wood") _wood = m.impactObject; else if (m.Name == "Target 2") _flesh = m.impactObject; }
                }
                if (_wood != null && _flesh != null && prefab.Pointer == _flesh.Pointer) prefab = _wood;
            }
            catch (Exception e) { Core.LogOnce("range-fx", "[range] effect swap failed: " + e.Message); }
        }
    }
}
