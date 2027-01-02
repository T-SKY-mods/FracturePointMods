using System;
using System.Collections.Generic;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Plan = FPModOption.ReloadSpeed.TacticalPlan;

namespace FPCustom
{
    // マガジンに弾が残っているときのリロード：薬室に弾を送る動作（コッキング・ボルトリリース・スライド）を省く。
    //   バニラは、ほとんどの武器で残弾があっても空のときの動きを使う（2026-12-22 ユーザー依頼）。
    //   マガジンを入れた後、薬室に弾を送る所だけを飛ばし、元の動きの終わり（手を戻して構え直す所）につなぐ（2026-12-22 直し：すぐ構えに戻すと手が一瞬で動いて不自然だった）。空のときのリロードは変えない。
    //   時刻はリロードの動きの中の秒（research/newweapon/reload_parts.txt と tacreload の測定で決めた）。
    //   対象外：PK-Prime（30。元から分かれている）、Double-12（31）、RPG（26）
    public static class TacReload
    {
        public sealed class Group { public string Name; public float Length; public Plan P; }   // Length：この表を作ったときの腕の動きの長さ。違えば（アップデートで変わったら）使わない

        static readonly Group Ak = new() { Name = "ak", Length = 4.467f, P = new Plan { Cut = 2.12f, Tail = 3.42f, Blend = 0.70f, Done = 2.62f, SoundEnd = 2.35f, Hold = new[] { "Charge" } } };
        static readonly Group Ar = new() { Name = "ar", Length = 2.85f, P = new Plan { Cut = 1.42f, Tail = 2.36f, Blend = 0.45f, Done = 1.88f, SoundEnd = 1.50f, Still = true, Hold = new[] { "Bolt", "BoltRelease" } } };   // Still：2026-12-23 終わり際に銃を傾ける動きが残っていた（ユーザー指摘）
        static readonly Group Pistol = new() { Name = "pistol", Length = 2.8f, P = new Plan { Cut = 1.62f, Blend = 0.65f, Done = 2.10f, SoundEnd = 1.95f, Hold = new[] { "Slider" } } };
        static readonly Group Mps = new() { Name = "mps", Length = 4.467f, P = new Plan { Start = 0.75f, Cut = 2.86f, Tail = 3.88f, Blend = 0.60f, Done = 3.27f, SoundEnd = 2.95f, Hold = new[] { "bolt" } } };
        static readonly Group Mp9 = new() { Name = "mp9", Length = 4.083f, P = new Plan { Cut = 2.36f, Tail = 3.44f, Blend = 0.45f, Done = 2.75f, SoundEnd = 2.50f, Hold = new[] { "Bolt", "Charging Handle" } } };
        static readonly Group Pp41 = new() { Name = "pp41", Length = 3.96f, P = new Plan { Cut = 2.40f, Blend = 0.45f, Done = 2.70f, SoundEnd = 2.38f, Hold = new[] { "slide" }, EaseHold = true } };
        static readonly Group Pd90 = new() { Name = "pd90", Length = 3.067f, P = new Plan { Cut = 1.85f, Tail = 2.54f, Blend = 0.40f, Done = 2.19f, SoundEnd = 2.20f, Hold = new[] { "slide" } } };
        // AR75（新武器mod）：動きは FPNewWeapon の Pd90Reload が作る。弾倉を押し込んだ所（Cut）から同じ時間（Blend）で構えへ
        static readonly Group Ar75 = new() { Name = "ar75", Length = 3.067f, P = new Plan { Cut = 1.85f, Blend = 0.50f, Done = 2.19f, SoundEnd = 2.20f } };
        // FAMS（新武器mod）：動きは FPNewWeapon の FamsReload が作る
        static readonly Group Fams = new() { Name = "fams", Length = 4.467f, P = new Plan { Cut = 2.12f, Blend = 0.55f, Done = 2.62f, SoundEnd = 2.35f } };
        static readonly Group Sr20 = new() { Name = "sr20", Length = 4.033f, P = new Plan { Cut = 2.02f, Tail = 3.45f, Blend = 0.45f, Done = 2.40f, SoundEnd = 2.10f, Hold = new[] { "Bolt", "Bolt_Rear" } } };

        public static readonly Dictionary<int, Group> Of = new();
        static TacReload()
        {
            void Add(Group g, params int[] ids) { foreach (var i in ids) Of[i] = g; }
            Add(Ak, 0, 2, 3, 4, 11, 12, 14, 16, 17, 18, 19, 90002, 90004, 90007, 90011);
            Add(Ar, 10, 15, 20, 21, 36, 90008, 90009);
            Add(Pistol, 1, 5, 6, 7, 8, 9, 13, 22, 23, 24, 25, 37);
            Add(Mps, 27, 28, 29, 90001, 90010); Add(Mp9, 32); Add(Pp41, 33); Add(Pd90, 34); Add(Ar75, 90003); Add(Fams, 90005, 90006, 90012, 90013); Add(Sr20, 35);
        }

        public static bool OffForTest;
        public static void Install() { ReloadSpeed.Tactical = PlanFor; ReloadSpeed.OnReturn = StartGrip; ReloadSpeed.SteadyFor = w => Stance.HurryOn && !CoopGuard.Off; }

        static Plan PlanFor(DemoWeapon w)
        {
            if (OffForTest || CoopGuard.Off) return null;
            int id = Weapons.IdOf(w);
            if (!Of.TryGetValue(id, out var g)) return null;
            float len = w.reloadClip?.clip?.length ?? 0f;
            if (Math.Abs(len - g.Length) > 0.05f) { Core.LogOnce("tac" + id, $"[cust] [tac] [{id}] reload is {len:0.000}s, expected {g.Length:0.000}s: vanilla reload kept"); return null; }
            if (!ReloadShape.Same(id)) return null;   // 長さは同じでも中身が変わった：ゲームのリロードのまま
            Rest(w, id);
            return g.P;
        }

        // ---- 銃の本体が骨ごと動く武器（MP-9C・PP-41・PD-90・SR-20S）：つなぐ間、銃を右手に付けたままにする ----
        //   腕の動きと銃の動きは別々に混ざるので、そのままだと右手が銃から離れて見える
        sealed class Grip { public DemoWeapon W; public Transform Body, Hand; public Vector3 P0, PA; public Quaternion R0, RA; public float T0 = -1f, Blend; }
        static Grip _grip;
        static Transform _hand;   // 見えている腕の右手

        static Transform RightHand(DemoWeapon w)
        {
            if (_hand != null && _hand.gameObject.activeInHierarchy) return _hand;
            var fps = w.GetComponentInParent<Il2CppDemo.Scripts.Runtime.Character.FPSController>();
            if (fps == null) return null;
            foreach (var sm in fps.transform.root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (sm.enabled && sm.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly && sm.bones is { } bs)
                    foreach (var b in bs) if (b != null && b.name == "hand_r") return _hand = b;
            return null;
        }

        // リロードを始めるとき：握っている形（右手から見た銃の本体の位置）
        static void Rest(DemoWeapon w, int id)
        {
            _grip = null;
            if (!BodyFollow.Bones.TryGetValue(id, out var path)) return;
            var body = w.transform.Find(path); var hand = RightHand(w);
            if (body == null || hand == null) return;
            var inv = Quaternion.Inverse(hand.rotation);
            _grip = new Grip { W = w, Body = body, Hand = hand, P0 = inv * (body.position - hand.position), R0 = inv * body.rotation };
        }

        static void StartGrip(DemoWeapon w, Plan p)
        {
            var g = _grip;
            if (g == null || g.W.Pointer != w.Pointer || g.Body == null || g.Hand == null) return;
            g.T0 = Time.time; g.Blend = p.Blend / Mathf.Max(0.1f, ReloadSpeed.LastForTest.speed);
        }

        // 毎フレーム、アニメーションの後・部品を本体に合わせる（BodyFollow）前
        public static void LateTick()
        {
            var g = _grip;
            if (g == null) return;
            if (g.W == null || g.Body == null || g.Hand == null || !g.W.isActiveAndEnabled) { _grip = null; return; }
            var inv = Quaternion.Inverse(g.Hand.rotation);
            var p = inv * (g.Body.position - g.Hand.position); var r = inv * g.Body.rotation;
            if (g.T0 < 0f) { g.PA = p; g.RA = r; return; }   // 戻り始める直前の形
            float u = (Time.time - g.T0) / g.Blend, k = Mathf.SmoothStep(0f, 1f, u), back = Mathf.SmoothStep(0f, 1f, (u - 1f) / 0.6f);
            if (u >= 1.6f) { _grip = null; return; }
            var wp = Vector3.Lerp(Vector3.Lerp(g.PA, g.P0, k), p, back); var wr = Quaternion.Slerp(Quaternion.Slerp(g.RA, g.R0, k), r, back);
            g.Body.SetPositionAndRotation(g.Hand.position + g.Hand.rotation * wp, g.Hand.rotation * wr);
        }
    }
}
