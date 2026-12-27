using System.Linq;
using System;
using System.Collections.Generic;
using FPModOption;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(FPHitMarker.Main), "FPHitMarker", "1.0.0", "Claude")]
[assembly: MelonGame("Kyrylo Burlaka", "Fracture Point Release")]

namespace FPHitMarker
{
    // ヒットマーカー：自分の弾が敵に当たると画面の中央に斜めの十字を出す。
    //   ふつうは白、頭は二重の十字、倒した弾は赤、倍率が 1 倍未満の部位（腕・手）は青。ログは共通の fpmod.log（[hit]）
    public class Main : MelonMod
    {
        public static bool Active;
        static bool _linkUsed;   // ボット戦から出した（MOD タブでオフでも、ボット戦ではヒットマーカーを出す）

        public override void OnInitializeMelon()
        {
            try
            {
                if (GameVersion.Disabled) { Core.Log("[hit] all mods are disabled: hit marker OFF"); return; }
                Link.HitMarker = k => { if (CoopGuard.Off) return; _linkUsed = true; Marker.Show((Kind)k); };
                if (!Settings.Enabled("FPHitMarker")) { Core.Log("[hit] turned off in the MOD tab"); return; }
                Active = Hits.Install(HarmonyInstance);
                if (!Active) { SafePatcher.Track("FPHitMarker", "BulletHandler.BulletHit", "not found"); GameVersion.AddDegraded("ヒットマーカー"); }
                if (Active) Link.TargetHit = (part, mult, pierced) => { if (!CoopGuard.Off) Marker.Show(part == null ? Kind.Armor : Hits.Classify(part, mult, false), pierced); };
                CoopGuard.Entered += Marker.Hide;   // co-op に入ったら出ている印を消す
                HitTest.Register();
                Core.Log($"[hit] hit marker {(Active ? "on" : "OFF (patch failed)")}");
            }
            catch (Exception e) { Active = false; Core.Log("[hit] init failed: " + e); }
        }

        public override void OnUpdate()
        {
            if (!(Active || _linkUsed) || CoopGuard.Off) return;
            try { Marker.Tick(); } catch (Exception e) { Core.LogOnce("hitmarker", "[hit] draw failed: " + e.Message); }
        }
    }

    public enum Kind { Normal, Weak, Head, Kill, HeadKill, Armor }

    // BulletHandler.BulletHit（弾が当たった部位ごとに体力を減らす）の前後で、当たった部位・倒したかを見る
    public static class Hits
    {
        static Il2CppBallistics.LivingEntity _target;
        static bool _wasAlive;
        static float _mult;
        static string _part;

        public static bool Install(HarmonyLib.Harmony h)
        {
            var m = AccessTools.Method(typeof(Il2CppBallistics.BulletHandler), "BulletHit");
            if (m == null) { Core.Log("[hit] BulletHandler.BulletHit not found"); return false; }
            // 武器カスタマイズmod が部位の倍率を変える前処理より後に見る（効いている倍率で青を決める）
            h.Patch(m, CoopGuard.Hm(new HarmonyMethod(typeof(Hits), nameof(Pre)) { priority = Priority.Last }), CoopGuard.Hm(new HarmonyMethod(typeof(Hits), nameof(Post)) { priority = Priority.First }));
            var d = AccessTools.Method(typeof(Il2CppBallistics.BulletHandler), "DeactivateBullet");
            if (d != null) h.Patch(d, CoopGuard.Hm(new HarmonyMethod(typeof(Hits), nameof(Gone))));
            return true;
        }

        static void Pre(Il2CppBallistics.BulletData bullet, Il2CppBallistics.LivingEntityCollider hitEntity, Vector3 hitPoint)
        {
            _target = null; _armorHit = false;
            try
            {
                var weapon = bullet?.parentWeapon;   // build 27479962 から、渡されるのは武器ではなく弾
                if (weapon == null) return;
                if (hitEntity == null)
                {
                    // 敵の防具（特殊部隊・ビクターなどのベストやヘルメットの板。ゲームでは弾が止まり、ダメージは入らない）に当たったか
                    if (FromPlayer(weapon) && Armor.EnemyAt(hitPoint) is { } eh && eh.health > 0f)
                    {
                        _bullets.TryGetValue(bullet.Pointer, out var st);
                        if (st.Body) return;   // 体にダメージを入れたあと、背中側の板で止まった：マーカーは体のままにする
                        _bullets[bullet.Pointer] = (true, false, Time.unscaledTime);
                        _armorHit = true;
                    }
                    return;
                }
                var le = hitEntity.ParentLivingEntity;
                if (le == null || le.PlayerHealthManager != null || le.EnemyHealth == null) return;   // 敵に当たったときだけ
                if (!FromPlayer(weapon)) return;
                _target = le;
                // 同じ弾が先に防具に当たって貫いていた（遅くなった弾は何フレームもかけて体に届くので、弾ごとに覚えておく）
                _pierced = _bullets.TryGetValue(bullet.Pointer, out var st2) && st2.Armor;
                _bullets[bullet.Pointer] = (_pierced, true, Time.unscaledTime);
                if (_bullets.Count > 64) Prune();
                _wasAlive = Alive(le);
                _mult = hitEntity.DamageMultiplier;
                _part = hitEntity.gameObject.name;
            }
            catch { _target = null; }
        }

        static bool _armorHit, _pierced;
        // 弾ごと：防具に当たったか・体に当たったか。弾が消えたら消す（同じ番地は次の弾に使い回される）
        static readonly Dictionary<IntPtr, (bool Armor, bool Body, float At)> _bullets = new();
        static void Gone(Il2CppBallistics.BulletData bullet) { if (bullet != null && _bullets.Count > 0) _bullets.Remove(bullet.Pointer); }
        static void Prune()
        {
            float now = Time.unscaledTime;
            foreach (var k in _bullets.Where(kv => now - kv.Value.At > 5f).Select(kv => kv.Key).ToList()) _bullets.Remove(k);
        }
        static void Post()
        {
            try
            {
                if (_armorHit) { _armorHit = false; Marker.Show(Kind.Armor); return; }
                if (_target == null || !_wasAlive) return;
                // 防具を貫いてダメージが入った弾：体のマーカー（色は部位の倍率）＋斜線の入った盾（2026-12-21 ユーザー）
                Marker.Show(Classify(_part, _mult, !Alive(_target)), _pierced);
            }
            catch { }
            _target = null;
        }

        // 敵の体力は 2 つある（当たり判定側と敵側）。倒れるのは敵側が 0 になったときだけで、当たり判定側が先に 0 になっても動き続ける
        //   （特殊部隊やボス：当たり判定側 100 に対して、敵側は 300〜2000）
        public static bool Alive(Il2CppBallistics.LivingEntity le) => le.EnemyHealth != null ? le.EnemyHealth.health > 0f : !le.IsDead && le.Health > 0f;

        public static Kind Classify(string part, float mult, bool kill)
        {
            bool head = part != null && part.ToLowerInvariant().StartsWith("head");
            if (kill) return head ? Kind.HeadKill : Kind.Kill;
            if (head) return Kind.Head;
            return mult < 1f ? Kind.Weak : Kind.Normal;
        }

        // 自分の持っている武器の弾か（敵の弾は撃った敵の武器）
        static bool FromPlayer(Il2CppBallistics.Weapon weapon)
        {
            var item = Refs.Fps?.GetActiveItem();
            return item != null && weapon.transform.IsChildOf(item.transform);
        }
    }

    // 敵の防具の当たり判定：ゲームの敵は「(敵の入れ物)/Armor/GameObject/armor (n)」の箱を持つ（EnemyHealth.Armor が "Armor"）。
    //   体の当たり判定ではないので弾が当たっても BulletHit に部位が来ない。当たった点に防具の箱があれば、その持ち主の敵を返す
    public static class Armor
    {
        static readonly Dictionary<IntPtr, Il2CppEnemyAI.EnemyHealth> _owner = new();   // 防具（EnemyHealth.Armor）→ 敵
        static float _builtAt = -10f;
        // IL2CPP：ゲームに渡す配列はゲーム側の型で持つ（C# の配列だと写しが渡され、結果が戻らない）
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _buf = new(8);

        public static Il2CppEnemyAI.EnemyHealth EnemyAt(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.03f, _buf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var c = _buf[i];
                if (c == null || !c.name.StartsWith("armor", StringComparison.OrdinalIgnoreCase)) continue;
                var e = OwnerOf(c.transform);
                if (e != null) return e;
            }
            return null;
        }

        public static string NearForTest(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.03f, _buf, ~0, QueryTriggerInteraction.Collide);
            var l = new List<string>();
            for (int i = 0; i < n; i++) if (_buf[i] != null) l.Add(_buf[i].name + (OwnerOf(_buf[i].transform) != null ? "(enemy)" : ""));
            return string.Join(",", l);
        }

        static Il2CppEnemyAI.EnemyHealth OwnerOf(Transform t)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (var a = t; a != null; a = a.parent)
                    if (_owner.TryGetValue(a.gameObject.Pointer, out var e) && e != null) return e;
                // 表に無い：防具の板の上の「Armor」と同じ入れ物にいる敵を直接さがして覚える（出たばかりの敵でもすぐ分かる）
                if (pass == 0)
                    for (var a = t; a != null; a = a.parent)
                        if (a.name == "Armor" && a.parent != null)
                        {
                            var e = a.parent.GetComponentInChildren<Il2CppEnemyAI.EnemyHealth>();
                            if (e != null && e.Armor != null && e.Armor.Pointer == a.gameObject.Pointer) { _owner[a.gameObject.Pointer] = e; return e; }
                            break;
                        }
                // 新しい敵が出たかもしれない：表を作り直す（数秒に1回まで）
                if (Time.realtimeSinceStartup - _builtAt < 3f) return null;
                _builtAt = Time.realtimeSinceStartup; _owner.Clear();
                foreach (var e in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>())
                    if (e != null && e.Armor != null) _owner[e.Armor.Pointer] = e;
            }
            return null;
        }
    }
}
