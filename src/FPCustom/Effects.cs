using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using HarmonyLib;
using Il2CppKINEMATION.FPSAnimationFramework.Runtime.Recoil;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Stat = FPModOption.WeaponStat;

namespace FPCustom
{
    // アタッチメントを付けたときの効果（どれにもプラスとマイナスがある）。
    //   数値の効果（コントロール・エルゴ）は Att.Effects、それ以外は Att.Notes（画面の表示用）。実際の効果はここで武器・動きに当てる
    //
    // ゲームの仕組み（調査結果、build 25787540）
    //   ・発砲炎：Weapon.OnFire が毎発 fireParticlesEffect を SetActive(false→true) する
    //   ・発砲音で敵に気付かれる範囲：Weapon.OnFire → AlertManagement.RootAlertNearby(半径 = customAlertDistance、0 なら 21m)
    //   ・被弾時の手ぶれ：PlayerHealthManager.Update が手ぶれの層（_tremorSettings）の強さを (50 - 体力) / 35 にする（体力 50 未満で揺れ始める）
    //   ・連射：OnFire の最後で、_fireMode が Auto なら fireRate の間隔で OnFire を呼び直す
    //   ・反動：RecoilPattern は毎発、設定（RecoilPatternSettings）の横・縦の範囲を読む（OnFireStart は OnFire に埋め込まれている）
    //   ・弾込め：保管庫（MagUI）とラン中のボタン（AmmoButtonLoader）のコルーチンが「弾数 × 1発の時間」を total に入れて進める
    public static class Effects
    {
        public const float SuppressedAlert = 0.5f;   // サプレッサー：敵が気付く銃声の範囲の倍率（半分）
        public const float DefaultAlert = 21f;       // customAlertDistance が 0 の武器の範囲（ゲームの定数）
        public static readonly float VgripPerShot = StatScale.FromOld(2f);   // バーティカルグリップ：連射 1 発ごとのコントロール（反動 -2% ずつ）
        public const float StockRpm = 500f;          // M93R ストック：フルオートの連射速度（G-18C 以外）
        public const float G18Rate = 0.5f;           // M93R ストック：G-18C（もともとフルオート）は連射速度が半分になり、コントロール +50
        public static readonly float G18Control = Old(50f);
        const int G18C = 13;
        const int StockRecoil = 9;                   // M93R ストックのハンドガンの反動の見本：SP-320
        public const float MagMult = 1.5f;           // 拡張マガジン：容量
        public const float LoadSpeed = 0.85f;        // 拡張マガジン・ファストマグ：弾込め速度
        public const float FastReload = 1.5f; /* 2026-12-31 ユーザー指定（全武器） */       // ファストマグ：リロード速度
        public const float ChestMult = 2f;           // スイスのスコープ：胸の倍率を 2 倍に（敵の胸は 1.3〜1.8 倍。頭は 55 倍が大半）
        public const int CompShots = 5;              // コンペンセイター：引き金を引いてから何発目までコントロールが上がるか
        public static readonly float CompBonus = Old(20f);   // コンペンセイター：その間のコントロール（7）
        public const float BipodControl = 15f;       // バイポッド：しゃがんでいる間のコントロール
        // ワイヤーストック：ポイントエイム（構えてからホイールのクリックで切り替える 2 つ目の照準＝Weapon._scopeIndex が 0 以外）と通常のエイム
        public const float PointControl = 20f, PointErgo = 25f, NormalControl = -15f, NormalErgo = -20f;
        // PD-90 サプレッサー：防具（BallisticObject）で失う速さは、材質の値 × 厚み ÷ 弾のエネルギー（質量 × 速さ² ÷ 2）なので、貫ける深さは速さの 2 乗に比例する。
        //   貫通力 +40% ＝ 弾速 √1.4 倍。ダメージは「当たったときの速さ ÷ MaxBulletSpeed」なので、そのままなら速さでは変わらないが、
        //   体を突き抜けた弾は「体の中で失った速さ」だけがダメージになるので、速い弾ほど弱くなる（M16 で防具ごしのダメージが 53 → 35 に下がった。2026-12-22 測定）。PenHit で直す
        public const float PenPower = 1.4f, PenDamage = -15f, PenControl = -5f;   // コントロール-5：ユーザー指定 2026-12-22
        public static readonly float PenSpeed = MathF.Sqrt(PenPower);
        public const float NoSightErgo = 6f;   // サイトを付けていないとき（ユーザー指定 2026-12-22）
        public static bool IsPd90Supp(Att a) => a?.Id is "pd90_supp" or "p_pd90_supp";
        // GL-COREストック：ダッシュの速さ
        public const float GlCoreSprint = 1.05f;
        public const float BoosterRate = 1.15f;      // フラッシュコーン：連射速度
        public const float LinCompDamage = 15f;      // リニアコンペンセイター：ダメージ +15（固定値）
        public const float LegMult = 0.5f;   // アローヘッドブレーキ：敵の腕（肩〜手。ゲームは 0.1〜0.4 倍）は胴体と同じ 1 倍に（ArmFull）、脚（1 倍）は 0.5 倍に
        // メイン武器のストック
        public const float PrsStillControl = 10f;    // PRS：止まっている間のコントロール
        public const float PrsMoveSpeed = 0.9f;      // PRS：移動速度
        public const float Sba3LeanControl = 7f;     // SBA3：リーン中のコントロール（2026-11-24 ユーザー指定）
        public const float Sba3MoveSpeed = 0.93f;    // SBA3：移動速度
        public const float McxReload = 1.15f;        // MCX：リロード速度
        public const float MoeReload = 0.9f;         // MOE：リロード速度
        public const float MoeTime = 10f, MoeControl = 5f, MoeErgo = 7f;   // MOE：リロードを終えてから MoeTime 秒のコントロール・エルゴ
        static readonly string[] SlowLoadStocks = { "stock_mcx", "stock_moe" };   // 弾込めのキーの弾込め速度 -20%（インベントリはゲームのまま。2027-01-01 ユーザー指定。前は -80%）
        public const float StockLoadSpeed = 0.8f;   // MCX・MOE：弾込め速度 -20%
        // 2026-12-26 ユーザー指定：Fortis SHIFT（移動中のコントロール）、RK-6（縦の反動 -27%・横 +7%）、BCM（横 -38%・縦 +7%）。その向きだけコントロール +10・+15 相当（2026-12-29 ユーザー指定。前は両方 -15%）
        public const float ShiftMoveControl = 10f, AxisCutV = 0.73f, AxisCutH = 0.62f, AxisRise = 1.07f;   // AxisRise：マイナス側はどちらも +7%（2026-12-29 ユーザー指定。+10% を試して戻した）
        // VR-05T：ダメージ +10%（メイン武器は連射速度 -10%）。チョーク：散弾を 1 発にまとめる
        public const float HeavyDamage = 1.10f, HeavyRate = 0.90f;
        public static float DamageMult(int id) => Has(id, "vr05t", "p_tjs") ? HeavyDamage : 1f;
        static float HeavyRateOf(int id) => Has(id, "vr05t") ? HeavyRate : 1f;
        // 縦・横の反動だけに掛ける倍率（コントロールとは別）
        static string AxisText(float m) => ((m - 1f) * 100f).ToString("+0;-0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        public static (float V, float H) AxisOf(int id) => Has(id, "rk6_grip") ? (AxisCutV, AxisRise) : Has(id, "bcm_grip") ? (AxisRise, AxisCutH) : (1f, 1f);
        // 散弾を撃つ武器（ゲームの値。Double-12 は部品を付けない武器：Catalog.Realistic）
        public static bool IsShotgun(int id) => Tracker.ItemById(id)?.Weapon?.gameObject?.GetComponentInChildren<Il2CppBallistics.Weapon>(true)?.firePellets == true;
        // 撃っている間・動きに合わせて反動を毎フレーム変えるもの（武器ごとの専用の複製を使う）
        static readonly string[] LiveAtts = { "vertical_grip", "p_compensator", "muzzle_brake", "bipod", "p_wood_stock", "p_frame_stock", "kac_grip", "stock_prs", "stock_sba3", "stock_moe", "shift_grip", "p_flux_stock" };
        // ポイントエイムで強く、通常のエイムで弱いもの（ワイヤーストック・KAC グリップ）
        static readonly string[] PointAtts = { "p_frame_stock", "kac_grip" };

        // 以前の単位（+1 = 反動 -1%）で決めた値を、表示の単位（StatScale）の整数に直す
        static float Old(float oldPoints) => MathF.Round(StatScale.FromOld(oldPoints));

        // ---------- 効果の一覧 ----------

        public static void Define()
        {
            void D(string id, (Stat, float)[] stats, params (string Ja, string En, bool Plus)[] notes)
            {
                var a = Catalog.Get(id);
                if (a == null) return;
                a.Effects.Clear(); a.Effects.AddRange(stats);
                a.Notes.Clear(); a.Notes.AddRange(notes);
            }
            var none = Array.Empty<(Stat, float)>();
            foreach (var id in new[] { "suppressor", "p_suppressor" })
                D(id, new[] { (Stat.Ergo, -3f) }, ("発砲炎なし", "No muzzle flash", true), ("敵が気付く銃声音範囲半減", "Enemy hearing range halved", true));
            foreach (var id in new[] { "pd90_supp", "p_pd90_supp" })
                D(id, new[] { (Stat.Damage, PenDamage), (Stat.Control, PenControl) }, ($"防具貫通力+{(PenPower - 1f) * 100f:0}%", $"Armor penetration +{(PenPower - 1f) * 100f:0}%", true), ("発砲炎なし", "No muzzle flash", true));
            D("stock_glcore", new[] { (Stat.Ergo, 5f), (Stat.Control, -8f) }, ($"ダッシュ時移動速度+{(GlCoreSprint - 1f) * 100f:0}%", $"Sprint speed +{(GlCoreSprint - 1f) * 100f:0}%", true));
            foreach (var id in new[] { "muzzle_brake", "p_compensator" })
                D(id, new[] { (Stat.Control, Old(-10f)) }, ($"最初の{CompShots}発はコントロール+{CompBonus:0}", $"Control +{CompBonus:0} for the first {CompShots} shots", true));
            D("vertical_grip", new[] { (Stat.Control, Old(-8f)) }, ("連射中1発ごとに反動-2%", "Recoil -2% per shot while firing", true));
            D("angled_grip", new[] { (Stat.Ergo, -5f) }, ("スライディング後の硬直なし", "No stiffness after sliding", true), ("ダッシュ中とスライディング中にエイム射撃", "Aim and fire while sprinting or sliding", true));
            D("p_stock", none, ("フルオート500RPM", "Full auto 500 RPM", true), ("移動速度-5%", "Move speed -5%", false), ("スライディング後に硬直", "Stiffness after sliding", false), ("ダッシュ中とスライディング中のエイム射撃不可", "No aiming while sprinting or sliding", false));
            // VP70 ストック：M16 の 3 点バースト。マイナスは M93R ストックと同じ（ハンドガンの動きを取り除く）
            D("p_poly_stock", new[] { (Stat.Control, 3f) }, ("3点バースト", "3-round burst", true), ("移動速度-5%", "Move speed -5%", false), ("スライディング後に硬直", "Stiffness after sliding", false), ("ダッシュ中とスライディング中のエイム射撃不可", "No aiming while sprinting or sliding", false));
            // ワイヤーストック・KAC グリップ：ポイントエイムで強く、通常のエイムで弱い（腰だめは変わらない）
            foreach (var id in PointAtts)
                D(id, none,
                    ($"ポイントエイム時コントロール+{PointControl:0}", $"Control +{PointControl:0} when point aiming", true),
                    ($"ポイントエイム時エルゴノミクス+{PointErgo:0}", $"Ergonomics +{PointErgo:0} when point aiming", true),
                    ($"通常エイム時コントロール{NormalControl:0}", $"Control {NormalControl:0} when aiming normally", false),
                    ($"通常エイム時エルゴノミクス{NormalErgo:0}", $"Ergonomics {NormalErgo:0} when aiming normally", false));
            // ウッドストック：バイポッドと同じ（しゃがみ中コントロール +15）
            D("p_wood_stock", new[] { (Stat.Control, -5f) }, ($"しゃがみ中コントロール+{BipodControl:0}", $"Control +{BipodControl:0} while crouching", true));
            foreach (var id in new[] { "ext_mag", "p_ext_mag" })
                D(id, new[] { (Stat.Control, Old(5f)) }, ("マガジン容量1.5倍", "Magazine capacity x1.5", true), ("弾込め速度-15%", "Loading speed -15%", false));
            foreach (var id in new[] { "fast_mag", "p_fast_mag" })
                D(id, new[] { (Stat.Ergo, 8f) }, ($"リロード速度+{(FastReload - 1f) * 100f:0}%", $"Reload speed +{(FastReload - 1f) * 100f:0}%", true), ("弾込め速度-15%", "Loading speed -15%", false));
            if (Catalog.NoSight.Effects.Count == 0) Catalog.NoSight.Effects.Add((Stat.Ergo, NoSightErgo));
            D("swiss_scope", new[] { (Stat.Ergo, -20f) }, ("胸の倍率アップ", "Chest multiplier up", true));
            D("bipod", new[] { (Stat.Control, -5f) }, ($"しゃがみ中コントロール+{BipodControl:0}", $"Control +{BipodControl:0} while crouching", true));
            D("stubby_grip", new[] { (Stat.Ergo, -5f) }, ($"移動中エルゴノミクス+{StubbyMoveErgo:0}", $"Ergonomics +{StubbyMoveErgo:0} while moving", true));
            foreach (var id in new[] { "arrowhead", "p_arrowhead" })
                D(id, none, ("腕へのダメージ1倍", "Arm damage x1", true), ($"脚へのダメージ{LegMult:0.#}倍", $"Leg damage x{LegMult:0.#}", false));
            foreach (var id in new[] { "flash_hider", "p_flash_hider" })
                D(id, new[] { (Stat.Ergo, 3f), (Stat.Control, -2f) }, ("発砲炎なし", "No muzzle flash", true));
            D("shift_grip", new[] { (Stat.Control, -3f), (Stat.Ergo, -4f) }, ($"移動中コントロール+{ShiftMoveControl:0}", $"Control +{ShiftMoveControl:0} while moving", true));
            // FLUX ストックは SHIFT グリップと同じ効果（2026-12-29 ユーザー指定）＋視点ブレ軽減（2026-12-30 ユーザー指定。反動・撃ったときの揺れは変えない）
            D("p_flux_stock", new[] { (Stat.Control, -3f), (Stat.Ergo, -4f) }, ($"移動中コントロール+{ShiftMoveControl:0}", $"Control +{ShiftMoveControl:0} while moving", true), ("視点ブレ軽減", "Reduced view sway", true));
            D("rk6_grip", new[] { (Stat.Ergo, -3f) }, ($"縦反動{AxisText(AxisCutV)}", $"Vertical recoil {AxisText(AxisCutV)}", true), ($"横反動{AxisText(AxisRise)}", $"Horizontal recoil {AxisText(AxisRise)}", false));
            D("bcm_grip", new[] { (Stat.Ergo, -3f) }, ($"横反動{AxisText(AxisCutH)}", $"Horizontal recoil {AxisText(AxisCutH)}", true), ($"縦反動{AxisText(AxisRise)}", $"Vertical recoil {AxisText(AxisRise)}", false));
            D("vr05t", new[] { (Stat.Control, -10f) }, ("ダメージ+10%", "Damage +10%", true), ("連射速度-10%", "Fire rate -10%", false));
            D("p_tjs", new[] { (Stat.Control, -10f) }, ("ダメージ+10%", "Damage +10%", true));
            D("choke", new[] { (Stat.Control, -10f) }, ("拡散なし（散弾を1発にまとめる）", "No spread (all pellets in one shot)", true));
            D("flash_cone", new[] { (Stat.Control, -7f) }, ($"連射速度+{(BoosterRate - 1f) * 100f:0}%", $"Fire rate +{(BoosterRate - 1f) * 100f:0}%", true));
            D("p_linear_comp", new[] { (Stat.Damage, LinCompDamage), (Stat.Control, -10f) });
            foreach (var id in new[] { "laser", "p_laser" }) D(id, new[] { (Stat.Control, 2f), (Stat.Ergo, -4f) });
            // メイン武器のストック（元のストックと差し替える。2026-11-22 ユーザー指定）
            D("stock_prs", none, ($"静止時コントロール+{PrsStillControl:0}", $"Control +{PrsStillControl:0} while standing still", true),
                ($"移動速度-{(1f - PrsMoveSpeed) * 100f:0}%", $"Move speed -{(1f - PrsMoveSpeed) * 100f:0}%", false));
            D("stock_sba3", none, ($"リーン時コントロール+{Sba3LeanControl:0}", $"Control +{Sba3LeanControl:0} while leaning", true),
                ($"移動速度-{(1f - Sba3MoveSpeed) * 100f:0}%", $"Move speed -{(1f - Sba3MoveSpeed) * 100f:0}%", false));
        string StockLoadJa = $"弾込め速度-{(1f - StockLoadSpeed) * 100f:0}%", StockLoadEn = $"Loading speed -{(1f - StockLoadSpeed) * 100f:0}%";
            D("stock_mcx", none, ("ダッシュ中にリロード可能", "Reload while sprinting", true),
                ($"リロード速度+{(McxReload - 1f) * 100f:0}%", $"Reload speed +{(McxReload - 1f) * 100f:0}%", true), (StockLoadJa, StockLoadEn, false));
            D("stock_moe", none, ($"リロード後{MoeTime:0}秒間コントロール+{MoeControl:0}", $"Control +{MoeControl:0} for {MoeTime:0}s after reloading", true),
                ($"リロード後{MoeTime:0}秒間エルゴノミクス+{MoeErgo:0}", $"Ergonomics +{MoeErgo:0} for {MoeTime:0}s after reloading", true),
                ($"リロード速度-{(1f - MoeReload) * 100f:0}%", $"Reload speed -{(1f - MoeReload) * 100f:0}%", false), (StockLoadJa, StockLoadEn, false));
            foreach (var id in new[] { "laser_blue", "p_laser_blue" }) D(id, new[] { (Stat.Ergo, 4f), (Stat.Control, -2f) });
            foreach (var id in new[] { "laser_green", "p_laser_green" }) D(id, new[] { (Stat.Control, 1f), (Stat.Ergo, 2f) });
        }

        // 武器ごとの違い：G-18C の M93R ストックはフルオート 500RPM の代わりに、連射速度 -50%・コントロール +50（マイナスの効果は同じ）
        // リーン中の手ぶれ・揺れなし：今は付けているものなし（2026-11-15 に KAC グリップ・ワイヤーストックから外した。仕組みは残す）
        static readonly string[] Lean = { };
        // 視点ブレ軽減：歩いたときの視点の揺れを半分に（ViewSteady）、構えて歩くときの銃の揺れを 0 に。撃ったときの反動と画面の揺れには触らない
        public static bool NoSwayOn = true;   // テスト用
        public static bool NoSway(int id) => NoSwayOn && id >= 0 && Has(id, "p_flux_stock");
        // VP70 ストックの 3 点バースト：M16 のバーストを使う
        const int M16Id = 10;
        static bool Burst(int id) => Has(id, "p_poly_stock") && Catalog.IsPistol(id);
        static DemoWeapon M16() => Tracker.ItemById(M16Id)?.Weapon?.gameObject?.GetComponent<DemoWeapon>();
        public static string BurstForTest(DemoWeapon w) => w == null ? "" : $"mode={w._fireMode} burst={w.supportsBurst}x{w.burstLength} rpm={w.fireRate:0} m16={M16()?.supportsBurst}x{M16()?.burstLength}@{M16()?.fireRate:0}";

        // STN（セミオートだけ）のフラッシュコーン：連射速度アップの代わりにフルオート 500RPM（2026-12-31 ユーザー指定）
        static bool SemiOnly(int id) => id is 90009 or 90012;   // STN・RFV（RFV も同じ効果に。2026-12-31 ユーザー指定）
        static bool ConeAuto(int id) => SemiOnly(id) && Has(id, "flash_cone");

        static bool G18Stock(Att a, int weaponId) => a?.Id == "p_stock" && weaponId == G18C;

        public static IEnumerable<(Stat Stat, float Value)> Stats(Att a, int weaponId)
        {
            if (a == null) return Enumerable.Empty<(Stat, float)>();
            return G18Stock(a, weaponId) ? a.Effects.Append((Stat.Control, G18Control)) : a.Effects;
        }

        public static IEnumerable<(string Ja, string En, bool Plus)> Notes(Att a, int weaponId)
        {
            if (a == null) yield break;
            if (a.Id == "arrowhead" && weaponId == SniperArrow) yield return ("胸へのダメージはヘッドショットと同じ倍率", "Chest damage same as headshot", true);
            if (a.Id == "flash_cone" && SemiOnly(weaponId)) { yield return ("フルオート500RPM", "Full auto 500 RPM", true); yield break; }
            foreach (var n in a.Notes)
                yield return G18Stock(a, weaponId) && n.En.StartsWith("Full auto") ? ("連射速度-50%", "Fire rate -50%", true) : n;
        }

        // ---------- 付けているか ----------

        static bool Has(int id, params string[] atts)
        {
            if (id < 0) return false;
            foreach (var s in atts)
            {
                var a = Catalog.Get(s);
                if (a != null && Store.Equipped(id, a.Cat)?.Id == s) return true;
            }
            return false;
        }

        // 説明の表示（1 フレームに何度も聞かれる）用に、付け外しがあるまで覚えておく
        static readonly Dictionary<int, (float Control, float Ergo)> _deltas = new();
        static int _deltasVersion = -1;
        static (float Control, float Ergo) Deltas(int id)
        {
            if (_deltasVersion != Store.Version) { _deltas.Clear(); _deltasVersion = Store.Version; }
            if (!_deltas.TryGetValue(id, out var d)) _deltas[id] = d = (Points(id, Stat.Control), Points(id, Stat.Ergo));
            return d;
        }

        internal static float PointsForTest(int id, Stat s) => Points(id, s);
        static float Points(int id, Stat s)
        {
            float v = 0f;
            foreach (var c in Catalog.CatsFor(id))
                if ((Store.Equipped(id, c) ?? (c == Cat.Sight && Catalog.NoSightOk(id) ? Catalog.NoSight : null)) is { } a) v += Stats(a, id).Where(e => e.Stat == s).Sum(e => e.Value);
            return v;
        }

        // 手に持っている武器（1 フレームに何度も聞かれるので、フレームごとに覚えておく）
        static int _frame = -1, _activeId = -1;
        static DemoWeapon _active;
        static IntPtr _activeItem;
        static IntPtr _mobileItem;
        static int _mobileVersion = -1, _mobileFrame = -1000;
        static bool? _mobile;

        static DemoWeapon Active(out int id)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                try
                {
                    // 持ち替えたときだけ調べ直す（武器の名前から種類を探すので毎フレームは重い）
                    var item = Refs.Fps?.GetActiveItem();
                    var ptr = item == null ? IntPtr.Zero : item.Pointer;
                    if (ptr != _activeItem || _active == null)
                    {
                        _activeItem = ptr;
                        _active = item?.gameObject?.GetComponent<DemoWeapon>();
                        _activeId = Weapons.IdOf(_active);
                    }
                }
                catch { _active = null; _activeId = -1; _activeItem = IntPtr.Zero; }
            }
            id = _activeId;
            return _active;
        }

        // ---------- 取り付け ----------

        public static void Install(HarmonyLib.Harmony h)
        {
            Define();
            // 武器のステータス画面・比較のポップアップ（FPRarity）にアタッチメントの値を足す
            Link.ExtraDelta = Deltas;
            AdsSpeed.ExtraErgo = id => Deltas(id).Ergo + (Has(id, "stubby_grip") && Moving() ? StubbyMoveErgo : 0f)   // スタビーグリップ：歩く・走る・スライディング中は構えが速い
                + (Has(id, PointAtts) ? (PointTarget(id) ? PointErgo : NormalErgo) : 0f)                        // ワイヤーストック：構える先（ポイントエイム・通常のエイム）で
                + (MoeOn(id) ? MoeErgo : 0f);                                                                      // MOE：リロードの後
            Link.RpmShown = (id, rpm) => (Has(id, "p_stock") && Catalog.IsPistol(id) ? (id == G18C ? rpm * G18Rate : StockRpm) : Burst(id) && M16() is { } m16 ? m16.fireRate : ConeAuto(id) ? StockRpm : rpm) * (Has(id, "flash_cone") && !ConeAuto(id) ? BoosterRate : 1f) * HeavyRateOf(id);
            Link.DamageShown = (id, dmg) => (dmg + DamageAdd(id)) * DamageMult(id);
            Link.SyncMags = SyncMags;
            Link.ExtMagsForTest = on =>
            {
                for (int i = 0; i < 64; i++)
                    if (Tracker.ItemById(i) != null && Catalog.Eligible(Tracker.ItemById(i))) Store.SetForTest(i, Cat.Mag, on ? (Catalog.IsPistol(i) ? "p_ext_mag" : "ext_mag") : null);
                SyncMags();
            };
            Link.MobileOverride = () =>
            {
                // 毎フレーム聞かれるので、持ち替え・付け外しがあったとき（念のため 30 フレームごとにも）だけ調べ直す
                var item = Refs.Fps?.GetActiveItem();
                var ptr = item != null ? item.Pointer : IntPtr.Zero;
                if (ptr == _mobileItem && _mobileVersion == Store.Version && Time.frameCount - _mobileFrame < 30) return _mobile;
                _mobileItem = ptr; _mobileVersion = Store.Version; _mobileFrame = Time.frameCount;
                Active(out int id);
                if (Has(id, "p_stock", "p_poly_stock")) _mobile = false;           // ハンドガンの動きを取り除く
                else if (Has(id, "angled_grip")) _mobile = true;   // メイン武器でもハンドガンの動き（移動速度は変わらない）
                else _mobile = null;
                return _mobile;
            };
            ReloadSpeed.ExtraMult = w =>
            {
                int id = Weapons.IdOf(w);
                return (Has(id, "fast_mag", "p_fast_mag") ? FastReload : 1f) * (Has(id, "stock_mcx") ? McxReload : 1f) * (Has(id, "stock_moe") ? MoeReload : 1f);
            };
            Link.MoveSpeedMult = () => { Active(out int id); return (Has(id, "stock_prs") ? PrsMoveSpeed : 1f) * (Has(id, "stock_sba3") ? Sba3MoveSpeed : 1f); };
            Link.SprintSpeedMult = () => { Active(out int id); return Has(id, "stock_glcore") ? GlCoreSprint : 1f; };
            // MCX：ダッシュ中のリロードの間は走る構えにしない（リロードのアニメーションが見える。走る速さ・画面の揺れはそのまま）
            Slide.HoldPoseWhileSprinting = () => { Active(out int id); return Reloading() && Has(id, "stock_mcx"); };
            // MOE：リロードの終わり（武器の OnActionEnded。FPRarity のリロード速度もこれを呼び直す）から MoeTime 秒
            Patch(h, typeof(DemoWeapon), "OnReload", null, nameof(Reload_Post));
            Patch(h, typeof(DemoWeapon), "OnActionEnded", null, nameof(ActionEnded_Post));
            // MCX：ダッシュ中にリロードを始められる（ゲームは走っている間はリロードを受け付けない）、リロード中も走り続けられる（走る条件＝何もしていない）
            SprintReloadPatched = Patch(h, typeof(Il2CppDemo.Scripts.Runtime.Character.FPSController), "OnReload", nameof(FpsReload_Pre), nameof(FpsReload_Post));
            // MCX・MOE の弾込めのキーは止めない（2026-11-23：遅くなるだけ。ButtonLoad_Post が時間を延ばす）

            Patch(h, typeof(DemoWeapon), "OnEquip", null, nameof(OnEquip_Post));
            HitPatched = Patch(h, typeof(Il2CppBallistics.BulletHandler), "BulletHit", nameof(BulletHit_Pre), nameof(BulletHit_Post));
            // 使っている部品が無いときは入れない（build 26773098 ではエンドレスで元の Update が毎フレーム例外を出す。パッチがあるとそれが MelonLoader のログに毎フレーム書かれて重くなる）
            TremorPatched = Lean.Length == 0 || Patch(h, typeof(Il2Cpp.PlayerHealthManager), "Update", null, nameof(HealthUpdate_Post));
            // 弾込めが遅いのはラン中のボタンだけ（保管庫で弾を入れるのはそのまま）
            if (FindLoader() && Patch(h, _loaderType, "MoveNext", null, nameof(ButtonLoad_Post))) LoadPatchesForTest++;
            // 発砲炎：ゲームは撃つたびに MuzzleFlashPlayback.Replay で火を出す（build 27479962 から）。サプレッサー・フラッシュハイダーの武器では出さない
            FlashPatched = Patch(h, typeof(Il2CppDemo.Scripts.Runtime.Item.MuzzleFlashPlayback), "Replay", nameof(Replay_Pre), null);
            Lens.Patch(h);   // スコープを外した武器では画面のレンズを出さない
            // MCX・MOE もインベントリ（MagUI）での弾込めはゲームのまま（2026-11-23 ユーザー指定）
            // 拡張マガジン：セーブには元のマガジンの大きさで書く（Mod を外すと元の大きさ、余った弾は消える）
            SavePatched = Patch(h, typeof(Il2Cpp.SavesManager), "EncryptSaveJson", nameof(Encrypt_Pre), null)
                        & Patch(h, typeof(Il2Cpp.SavesManager), "Load", null, nameof(SaveLoad_Post))
                        & Patch(h, typeof(Il2Cpp.SaveBag), "MoveWeaponToStash", nameof(ToStash_Pre), null);
            _restorePending = true;   // ゲームの起動時の読み込みが Mod より先なら、最初のマガジンの同期で戻す
        }

        public static int LoadPatchesForTest;
        public static bool SprintReloadPatched;
        public static bool HitPatched, SavePatched, TremorPatched;

        static bool Patch(HarmonyLib.Harmony h, Type t, string name, string pre, string post)
        {
            try
            {
                var m = AccessTools.Method(t, name);
                if (m == null) { Main.Log($"[effect] {t.Name}.{name} not found"); FPModOption.SafePatcher.Track("FPCustom", $"{t.Name}.{name}", "not found"); return false; }
                return FPModOption.SafePatcher.Raw(h, m, pre == null ? null : FPModOption.CoopGuard.Hm(typeof(Effects), pre), post == null ? null : FPModOption.CoopGuard.Hm(typeof(Effects), post), "FPCustom", $"{t.Name}.{name}");
            }
            catch (Exception e) { Main.Log($"[effect] patch {t.Name}.{name} failed: {e.Message}"); FPModOption.SafePatcher.Track("FPCustom", $"{t.Name}.{name}", e.GetType().Name); return false; }
        }

        // ---------- 武器に当てる（ゲームの値に戻し、レアリティmod が性能を当てた後。持ち替え・付け外しのたび） ----------

        public static void Apply(GameObject inst, GameObject prefab, int id)
        {
            var dw = inst.GetComponent<DemoWeapon>();
            var pdw = prefab.GetComponent<DemoWeapon>();
            if (dw == null || pdw == null) return;
            string key = Link.Key(dw, id);   // 反動の複製を分ける単位（レアリティのロールごと。無ければ武器の種類ごと）

            // M93R ストック：フルオート 500RPM（もともとフルオートの G-18C は連射速度が半分）。外したら元の撃ち方に戻す
            bool stock = Has(id, "p_stock");
            Stance.Apply(dw, id);
            bool cone = ConeAuto(id);
            dw.supportsAuto = pdw.supportsAuto || stock || cone;
            if (stock) dw.fireRate = id == G18C ? dw.fireRate * G18Rate : StockRpm;
            if (cone) dw.fireRate = StockRpm;
            if (stock || cone) dw._fireMode = FireMode.Auto;
            // VP70 ストック：M16 の 3 点バースト（発数・連射速度を M16 から）。外したらゲームの値に
            bool burst = Burst(id);
            dw.supportsBurst = pdw.supportsBurst || burst;
            dw.burstLength = pdw.burstLength;
            if (burst && M16() is { } m16)
            {
                dw.burstLength = m16.burstLength > 0 ? m16.burstLength : 3;
                dw.fireRate = m16.fireRate;
                dw._fireMode = FireMode.Burst;
            }
            else if (!dw.supportsBurst && dw._fireMode == FireMode.Burst) dw._fireMode = FireMode.Semi;
            if (Has(id, "flash_cone") && !cone) dw.fireRate *= BoosterRate;
            dw.fireRate *= HeavyRateOf(id);
            // ダメージ（リニアコンペンセイター）：レアリティmod が当てた値に掛ける
            if (inst.GetComponentInChildren<Il2CppBallistics.Weapon>(true) is { } bw)
            {
                if (DamageAdd(id) != 0f) bw.MuzzleDamage = Mathf.Max(1f, bw.MuzzleDamage + DamageAdd(id));
                if (DamageMult(id) != 1f) bw.MuzzleDamage *= DamageMult(id);
                // チョーク：散弾を 1 発にまとめる（MuzzleDamage は 1 射の合計なので、合計のダメージは同じ。広がり 0 でまっすぐ飛ぶ）。外したらゲームの値
                if (prefab.GetComponentInChildren<Il2CppBallistics.Weapon>(true) is { firePellets: true } sbw)
                {
                    bool choke = Has(id, "choke");
                    bw.pelletCount = choke ? 1 : sbw.pelletCount; bw.pelletSpreadAngle = choke ? 0f : sbw.pelletSpreadAngle;
                }
                // PD-90 サプレッサー：弾速（いつもゲームの値から掛ける。外したら元の速さ）
                if (prefab.GetComponentInChildren<Il2CppBallistics.Weapon>(true) is { } pbw) bw.MaxBulletSpeed = pbw.MaxBulletSpeed * (Has(id, "pd90_supp", "p_pd90_supp") ? PenSpeed : 1f);
            }
            // フルオートできない銃（M93R ストックを外した）はセミに戻す。前は上の「ダメージ」の else になっていて、
            //   リニアコンペンセイター以外の銃口だと M93R ストックのフルオートまでセミに戻していた（イーグルなどがフルオートにならない）
            if (!dw.supportsAuto && dw._fireMode == FireMode.Auto) dw._fireMode = FireMode.Semi;

            // コントロール（熟練度・レアリティの値に足す。単位は同じ。レアリティmod が無ければ 0）
            var rd = Link.Recoil(dw);
            float ctlBase = rd?.Control ?? 0f;
            float ctl = Points(id, Stat.Control);
            // M93R ストックでフルオートにしたハンドガン：反動はその銃のものを元に、SP-320（見本）に寄せる（StockRecoilOf）
            var basePat = pdw.recoilPatternSettings; var baseAnim = pdw.recoilData;
            bool swap = false;
            if ((stock || burst) && !pdw.supportsAuto && Tracker.ItemById(StockRecoil)?.Weapon?.gameObject?.GetComponent<DemoWeapon>() is { } sp && sp != pdw)
            {
                (basePat, baseAnim) = StockRecoilOf(id, pdw, sp);
                swap = true;
            }
            var axis = AxisOf(id);
            // 銃の跳ね上がりもコントロールで（エルゴは構える速さ。FPModOption.AdsSpeed が手に持っている武器に当てる）
            if (Has(id, LiveAtts) && Live(key, id, basePat, baseAnim, ctlBase + ctl) is { } live)
            {
                dw.recoilPatternSettings = live.Clone;
                if (live.AnimClone != null) dw.recoilData = live.AnimClone;
            }
            else
            {
                if (ctl != 0f || swap || axis != (1f, 1f)) dw.recoilPatternSettings = Pattern(key, basePat, Scale(ctlBase + ctl), axis);
                if (ctl != 0f || swap || axis != (1f, 1f)) dw.recoilData = Anim(key, baseAnim, Scale(ctlBase + ctl), axis);
            }
            AdsSpeed.Refresh();
            var rp = dw._recoilPattern;
            // 視点の跳ね上がり（RecoilPattern）もプレイヤーに 1 つだけ。手に持っていない 2 丁目まで渡すと、持っている銃がもう 1 丁の反動になり、持ち替えるまで戻らない（ユーザー指摘 2026-12-23）
            bool inHands = Refs.Fps?.GetActiveItem()?.Pointer == dw.Pointer;
            if (rp != null && inHands && dw.recoilPatternSettings != null) rp.Init(dw.recoilPatternSettings);
            // 連射するかはプレイヤー側の RecoilAnimation.fireMode で決まる（装備のときに武器から写される）。
            // 手に持ったまま付け替えたときは、ここで渡し直す（装備のときは OnEquip が渡す）
            var ra = dw._recoilAnimation;
            if (ra != null && inHands && dw.recoilData != null) ra.Init(dw.recoilData, dw.fireRate, dw._fireMode);

            // サプレッサー：発砲炎を出さない（空の物に差し替える）、気付かれる範囲を狭く
            bool sup = Has(id, "suppressor", "p_suppressor");
            // 最初から付いているサプレッサー（CV-1）は発砲炎も範囲もゲームのまま。付けていないときは Sound が決めた範囲（CV-1 から外したら G-18C と同じ）
            bool factorySup = sup && Catalog.IsFactory(Store.Equipped(id, Cat.Muzzle), id);
            bool pd90 = Has(id, "pd90_supp", "p_pd90_supp") && id != 34;   // PD-90 サプレッサー（ほかの武器）：見た目の火は PD-90 と同じ弱い火。気付かれる範囲はその銃のまま
            Flash(dw, (sup && !factorySup) || pd90 || Has(id, "flash_hider", "p_flash_hider"));   // フラッシュハイダーも発砲炎なし
            float alert = pdw.customAlertDistance != 0f ? pdw.customAlertDistance : DefaultAlert;
            if (sup && !factorySup) dw.customAlertDistance = alert * SuppressedAlert;
            else if (factorySup || pd90) dw.customAlertDistance = pdw.customAlertDistance;
        }

        // 発砲炎を出さない武器（サプレッサー・フラッシュハイダー）。火の物そのものは全武器共通なので差し替えない
        static void Flash(DemoWeapon dw, bool none)
        {
            if (!none) { _noFlash.Remove(dw.Pointer); return; }
            if (_noFlash.Count > 64) _noFlash.Clear();
            _noFlash.Add(dw.Pointer);
        }

        // ゲームのサプレッサー付きの武器（VAL など）と同じ出し方にする：火の部品を出さず、光を弱める。
        //   火の物（場面の "MuzzleFlash10"）そのものを消してはいけない：持ち替えのたびにゲームが GameObject.Find で探すので、
        //   消えていると見つからず装備（Weapon.OnEquip）が途中で止まる（build 27479962 で確認）
        const int SuppressedFlashId = 14;   // VAL（ゲームが火を弱める武器）
        // 最初からサプレッサーの武器（ゲームが火を弱める）→ 外したときのふつうの火：PD-90 → MP-9C、F-57 → G-18C
        static readonly Dictionary<int, int> LoudFlash = new() { [34] = 32, [37] = 13 };
        static void Replay_Pre(Il2CppDemo.Scripts.Runtime.Item.MuzzleFlashPlayback __instance, ref int itemId)
        {
            try
            {
                // PD-90（最初からサプレッサー＝ゲームが火を弱める武器）のサプレッサーを外したときは、ふつうの火（MP-9C と同じ）に
                if (LoudFlash.TryGetValue(itemId, out var loud) && !Sound.FactorySuppressorOn(itemId) && Weapons.Active() is { } pw && pw.fireParticlesEffect?.Pointer == __instance.Pointer && !_noFlash.Contains(pw.Pointer))
                    itemId = loud;
                if (_noFlash.Count == 0) return;
                var dw = Weapons.Active();
                // ほかの人の武器（co-op の見た目やボット）の火は別の物なので、そのまま
                if (dw == null || !_noFlash.Contains(dw.Pointer) || dw.fireParticlesEffect?.Pointer != __instance.Pointer) return;
                itemId = SuppressedFlashId;
            }
            catch { }
        }

        // テスト用：撃ったときと同じ呼び方をして、火が出るか
        public static bool FlashShownForTest(DemoWeapon dw)
        {
            var f = dw.fireParticlesEffect;
            if (f == null) return false;
            f.Replay(Weapons.IdOf(dw));
            return f.gameObject.activeSelf && !f.suppressed;   // 火の部品を出したか（弱めた火は出していない扱い）
        }

        static void OnEquip_Post(DemoWeapon __instance)
        {
            try
            {
                int id = Weapons.IdOf(__instance);
                if (id >= 0) Flash(__instance, (Has(id, "suppressor", "p_suppressor") && !Catalog.IsFactory(Store.Equipped(id, Cat.Muzzle), id)) || (Has(id, "pd90_supp", "p_pd90_supp") && id != 34) || Has(id, "flash_hider", "p_flash_hider"));
                // 装備のときゲームは武器ごとに覚えた撃ち方（PlayerPrefs「名前+FireMode」）に戻す（CV-1 は "semi" が残っている）。
                // M93R ストックならフルオートに。フルオートの無い武器に "auto" が残っていたらセミに
                bool stock = id >= 0 && (Has(id, "p_stock") || ConeAuto(id));
                var want = stock ? FireMode.Auto : id >= 0 && Burst(id) ? FireMode.Burst
                    : !__instance.supportsAuto && __instance._fireMode == FireMode.Auto ? FireMode.Semi
                    : !__instance.supportsBurst && __instance._fireMode == FireMode.Burst ? FireMode.Semi : __instance._fireMode;
                if (__instance._fireMode != want)
                {
                    __instance._fireMode = want;
                    var ra = __instance._recoilAnimation;
                    if (ra != null && __instance.recoilData != null) ra.Init(__instance.recoilData, __instance.fireRate, __instance._fireMode);
                }
            }
            catch (Exception e) { Main.Log("[effect] flash on equip failed: " + e.Message); }
        }

        static readonly HashSet<IntPtr> _noFlash = new();
        public static bool FlashPatched;

        // 反動の倍率の範囲（レアリティmod と同じ）
        const float MinRecoilScale = 0f;
        static float Scale(float points) => Mathf.Max(MinRecoilScale, StatScale.RecoilMult(points));

        // ---------- M93R ストックのハンドガンの反動 ----------
        // ハンドガンの反動の動き（RecoilAnimData.recoilCurves）にはフルオートで続けて撃つときの形が無く、2 発目で RecoilAnimation.Play が
        // 例外で止まる（Eagle：KCurves.GetCurveLength の IndexOutOfRange）。動きの形は SP-320 のものを使う。
        // 大きさはその銃のものを残しつつ、SP-320 より大きい分だけ寄せる（跳ね上がりすぎて照準の中心に弾が行かない）：
        //   大きさ = 自分^(1-StockPull) × SP-320^StockPull（SP-320 以下ならそのまま）
        const float StockPull = 0.75f;
        static readonly Dictionary<int, (RecoilPatternSettings, RecoilAnimData)> _stockRecoil = new();

        static (RecoilPatternSettings, RecoilAnimData) StockRecoilOf(int id, DemoWeapon pdw, DemoWeapon sp)
        {
            if (_stockRecoil.TryGetValue(id, out var r) && r.Item1 != null && r.Item2 != null) return r;
            RecoilPatternSettings pat = pdw.recoilPatternSettings;
            if (pat != null && sp.recoilPatternSettings != null)
            {
                pat = UnityEngine.Object.Instantiate(pdw.recoilPatternSettings).Cast<RecoilPatternSettings>();
                pat.name = pdw.recoilPatternSettings.name + "_stock"; pat.hideFlags = HideFlags.DontUnloadUnusedAsset;
                pat.verticalRecoil = Pull(pat.verticalRecoil, sp.recoilPatternSettings.verticalRecoil);
                pat.horizontalRecoil = Pull(pat.horizontalRecoil, sp.recoilPatternSettings.horizontalRecoil);
            }
            RecoilAnimData anim = pdw.recoilData;
            if (anim != null && sp.recoilData != null)
            {
                var s = sp.recoilData;
                anim = UnityEngine.Object.Instantiate(pdw.recoilData).Cast<RecoilAnimData>();
                anim.name = pdw.recoilData.name + "_stock"; anim.hideFlags = HideFlags.DontUnloadUnusedAsset;
                anim.recoilCurves = s.recoilCurves;
                anim.pitch = Pull(anim.pitch, s.pitch); anim.roll = Pull(anim.roll, s.roll); anim.yaw = Pull(anim.yaw, s.yaw);
                anim.kickback = Pull(anim.kickback, s.kickback); anim.kickUp = Pull(anim.kickUp, s.kickUp); anim.kickRight = Pull(anim.kickRight, s.kickRight);
            }
            Main.Log($"[effect] stock recoil {Tracker.NameOf(id)}: pattern v={pat?.verticalRecoil} anim pitch={anim?.pitch} (own v={pdw.recoilPatternSettings?.verticalRecoil} pitch={pdw.recoilData?.pitch})");
            return _stockRecoil[id] = (pat, anim);
        }

        static float PullK(float own, float sp) => own <= sp || own <= 0f ? 1f : Mathf.Pow(sp / own, StockPull);
        static Vector2 Pull(Vector2 own, Vector2 sp) => own * PullK(own.magnitude, sp.magnitude);
        static Vector4 Pull(Vector4 own, Vector4 sp) => own * PullK(own.magnitude, sp.magnitude);

        // 反動データ（共有アセット）の複製。ロールと倍率ごとに使い回す
        static readonly Dictionary<string, RecoilPatternSettings> _patterns = new();
        static readonly Dictionary<string, RecoilAnimData> _anims = new();

        static RecoilPatternSettings Pattern(string uid, RecoilPatternSettings original, float s, (float V, float H) ax)
        {
            if (original == null) return null;
            var key = $"{uid}|{original.name}|{s:0.000}|{ax.V:0.00}|{ax.H:0.00}";
            if (_patterns.TryGetValue(key, out var c) && c != null) return c;
            c = UnityEngine.Object.Instantiate(original).Cast<RecoilPatternSettings>();
            c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            c.horizontalRecoil = original.horizontalRecoil * (s * ax.H);
            c.verticalRecoil = original.verticalRecoil * (s * ax.V);
            return _patterns[key] = c;
        }

        static RecoilAnimData Anim(string uid, RecoilAnimData original, float s, (float V, float H) ax)
        {
            if (original == null) return null;
            var key = $"{uid}|{original.name}|{s:0.000}|{ax.V:0.00}|{ax.H:0.00}";
            if (_anims.TryGetValue(key, out var c) && c != null) return c;
            c = UnityEngine.Object.Instantiate(original).Cast<RecoilAnimData>();
            c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            c.pitch = original.pitch * (s * ax.V); c.roll = original.roll * s; c.yaw = original.yaw * (s * ax.H);
            c.kickback = original.kickback * s; c.kickUp = original.kickUp * (s * ax.V); c.kickRight = original.kickRight * (s * ax.H);
            c.noiseScalar = original.noiseScalar * s; c.pushAmount = original.pushAmount * s;   // 撃ったときの小刻みな揺れ・押し込み（0 倍で無ブレ）
            return _anims[key] = c;
        }

        // ---------- バーティカルグリップ：撃ち続けるほどコントロールが上がり、指を離すと戻る ----------
        // ---------- コンペンセイター・マズルブレーキ：引き金を引いてから CompShots 発目まではコントロール +CompBonus（指を離すと最初から） ----------
        // 武器ごとに専用の複製（視点の持ち上がり＝RecoilPatternSettings と、銃の跳ね上がり＝RecoilAnimData）を持ち、
        // 撃った弾数に合わせて毎フレーム書き換える（どちらも毎発その場で読むので、次の 1 発から効く）。
        // 撃った弾数は弾の減りで数える（キーの割り当て・パッドに関係なく）。次の弾が来ないまま連射の間隔の 2 倍がたったら、指を離した扱い

        sealed class LiveRecoil { public RecoilPatternSettings Clone, Original; public RecoilAnimData AnimClone, AnimOriginal; public float Points; public bool Vgrip, Comp, Bipod, Wire, Prs, Sba3, Moe, Shift; public (float V, float H) Axis = (1f, 1f); }
        static readonly Dictionary<string, LiveRecoil> _live = new();
        static int _shots, _lastAmmo;
        static float _lastShotAt;
        static IntPtr _shotWeapon;

        static LiveRecoil Live(string key, int id, RecoilPatternSettings original, RecoilAnimData anim, float points)
        {
            if (original == null) return null;
            if (!_live.TryGetValue(key, out var l) || l.Clone == null || (anim != null && l.AnimClone == null))
            {
                var c = UnityEngine.Object.Instantiate(original).Cast<RecoilPatternSettings>();
                c.hideFlags = HideFlags.DontUnloadUnusedAsset;
                RecoilAnimData ac = null;
                if (anim != null) { ac = UnityEngine.Object.Instantiate(anim).Cast<RecoilAnimData>(); ac.hideFlags = HideFlags.DontUnloadUnusedAsset; }
                _live[key] = l = new LiveRecoil { Clone = c, AnimClone = ac };
            }
            l.Original = original;
            l.AnimOriginal = anim;
            l.Points = points;
            l.Vgrip = Has(id, "vertical_grip");
            l.Comp = Has(id, "p_compensator", "muzzle_brake");
            l.Bipod = Has(id, "bipod", "p_wood_stock");
            l.Wire = Has(id, PointAtts);
            l.Prs = Has(id, "stock_prs");
            l.Sba3 = Has(id, "stock_sba3");
            l.Moe = Has(id, "stock_moe");
            l.Shift = Has(id, "shift_grip", "p_flux_stock");
            l.Axis = AxisOf(id);
            SetLive(l, 0);
            return l;
        }

        // バーティカルグリップ：撃ち始めは普通の倍率。撃つほど小さくなり、最後は反動なし（倍率 0）まで。
        // コンペンセイター：撃った弾が CompShots 発より少ない間（次の弾が最初の CompShots 発のうち）は +CompBonus
        static float LiveScale(LiveRecoil l, int shots)
        {
            float points = l.Points + (l.Comp && shots < CompShots ? CompBonus : 0f) + (l.Bipod && Crouching ? BipodControl : 0f)
                + (l.Wire ? Aim switch { AimKind.Point => PointControl, AimKind.Normal => NormalControl, _ => 0f } : 0f)
                + (l.Prs && Still ? PrsStillControl : 0f) + (l.Sba3 && Leaning ? Sba3LeanControl : 0f) + (l.Moe && MoeNow ? MoeControl : 0f) + (l.Shift && MovingNow ? ShiftMoveControl : 0f);
            if (!l.Vgrip || shots <= 0) return Scale(points);
            return Mathf.Min(Scale(points), StatScale.RecoilMult(points + VgripPerShot * shots));
        }

        static void SetLive(LiveRecoil l, int shots)
        {
            float s = LiveScale(l, shots);
            float sv = s * l.Axis.V, sh = s * l.Axis.H;
            l.Clone.horizontalRecoil = l.Original.horizontalRecoil * sh;
            l.Clone.verticalRecoil = l.Original.verticalRecoil * sv;
            var a = l.AnimClone; var o = l.AnimOriginal;
            if (a != null && o != null)
            {
                a.pitch = o.pitch * sv; a.roll = o.roll * s; a.yaw = o.yaw * sh;
                a.kickback = o.kickback * s; a.kickUp = o.kickUp * sv; a.kickRight = o.kickRight * sh;
                a.noiseScalar = o.noiseScalar * s; a.pushAmount = o.pushAmount * s;
            }
        }

        // ---------- メイン武器のストック ----------
        // PRS：止まっている間（歩く・走る・スライディング・空中でない）
        static bool Still, MoeNow, Leaning, MovingNow;   // Leaning：SBA3（リーン中）
        public static bool? StillOverrideForTest;
        static bool IsStill() => Refs.Fps?._movementComponent?.MovementState == Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Idle;

        // MOE：リロードを終えた武器と時刻
        static IntPtr _reloadWeapon, _moeWeapon;
        static float _moeUntil;
        public static float MoeLeftForTest => _moeUntil - Time.time;
        static bool MoeOn(int id)
        {
            if (!Has(id, "stock_moe") || Time.time >= _moeUntil) return false;
            var dw = Active(out int aid);
            return dw != null && aid == id && dw.Pointer == _moeWeapon;
        }

        // リロード中（持ち替え・中断で終わりの合図が来なかったときに残らないよう、ゲームの動作中の印も見る）
        static bool Reloading() => _reloadWeapon != IntPtr.Zero && Refs.Fps != null && (int)Refs.Fps._actionState != 0 && Active(out _)?.Pointer == _reloadWeapon;

        static void Reload_Post(DemoWeapon __instance, bool __result)
        {
            if (__result) { _reloadWeapon = __instance.Pointer; AllowSprint(__instance); }
        }

        static void ActionEnded_Post(DemoWeapon __instance)
        {
            try
            {
                if (__instance.Pointer != _reloadWeapon) return;
                _reloadWeapon = IntPtr.Zero;
                int id = Weapons.IdOf(__instance);
                if (id >= 0 && Has(id, "stock_moe")) { _moeWeapon = __instance.Pointer; _moeUntil = Time.time + MoeTime; Main.Log($"[effect] MOE stock: bonus for {MoeTime:0}s"); }
            }
            catch { }
        }

        // MCX：走っている間のリロード。ゲームの OnReload は「走っている」状態なら何もしないので、その間だけ「歩いている」に見せる
        static bool _sprintFaked;
        public static int SprintReloadsForTest;
        static void FpsReload_Pre(Il2CppDemo.Scripts.Runtime.Character.FPSController __instance)
        {
            _sprintFaked = false;
            try
            {
                var mv = __instance._movementComponent;
                if (mv == null || mv.MovementState != Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Sprinting) return;
                Active(out int id);
                if (!Has(id, "stock_mcx")) return;
                mv._MovementState_k__BackingField = Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Walking;
                _sprintFaked = true;
            }
            catch (Exception e) { Core.LogOnce("mcxreload", "[effect] MCX sprint reload failed: " + e.Message); }
        }

        static void FpsReload_Post(Il2CppDemo.Scripts.Runtime.Character.FPSController __instance)
        {
            if (!_sprintFaked) return;
            _sprintFaked = false;
            try
            {
                __instance._movementComponent._MovementState_k__BackingField = Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Sprinting;
                if (__instance._actionState != 0) SprintReloadsForTest++;
            }
            catch { }
        }

        // 走る条件（ゲーム：何もしていないとき）。MCX のリロード中は走ってよい。
        //   ゲームが条件を入れておく項目（_sprintActionCondition）を、同じ条件＋MCX の物に替える。前は自動で付いた名前の関数（b__68_4）を差し替えていて、
        //   伏せる・滑るの条件と本体が同じで一緒に変わる恐れがあり、更新で名前も変わりやすかった（2026-12-31）
        static Il2CppDemo.Scripts.Runtime.Character.FPSMovement.ActionConditionDelegate _sprintOk; static IntPtr _sprintOf;
        static void AllowSprint(DemoWeapon w)
        {
            try
            {
                var mv = Refs.Fps?._movementComponent; if (mv == null || _sprintOf == mv.Pointer && _sprintOk != null && mv._sprintActionCondition?.Pointer == _sprintOk.Pointer || !Has(Weapons.IdOf(w), "stock_mcx")) return;
                var old = mv._sprintActionCondition; if (old == null) return;
                _sprintOk = (Func<bool>)(() => old.Invoke() || SprintAnyway()); _sprintOf = mv.Pointer; mv._sprintActionCondition = _sprintOk;
            }
            catch (Exception e) { Core.LogOnce("mcxsprint", "[effect] MCX sprint condition failed: " + e.Message); }
        }
        static bool SprintAnyway() { try { if (FPModOption.CoopGuard.Off) return false; Active(out int id); return Has(id, "stock_mcx") && Reloading(); } catch { return false; } }

        // ---------- バイポッド：しゃがんでいる間 ----------
        static bool Crouching;
        // ---------- ワイヤーストック：腰だめ・通常のエイム・ポイントエイム ----------
        public enum AimKind { Hip, Normal, Point }
        static AimKind Aim;
        public static AimKind? AimOverrideForTest;
        public static AimKind AimForTest => Aim;
        public static float ScaleForTest(float points) => Scale(points);
        // テスト：反動の複製の元のコントロール（熟練度・レアリティ・ほかのアタッチメントの合計）
        public static float LivePointsForTest(DemoWeapon dw, int id) => dw != null && _live.TryGetValue(Link.Key(dw, id), out var l) ? l.Points : float.NaN;
        static AimKind AimNow(DemoWeapon dw)
        {
            if (AimOverrideForTest is { } t) return t;
            if (Refs.Fps == null || Refs.Fps._aimState != Il2CppDemo.Scripts.Runtime.Character.FPSAimState.Aiming) return AimKind.Hip;
            return dw != null && dw._scopeIndex != 0 ? AimKind.Point : AimKind.Normal;
        }
        // 構える先がポイントエイムか（エルゴは構える速さ。腰だめのときは、次に構える照準で決める）
        static bool PointTarget(int id)
        {
            if (AimOverrideForTest is { } t) return t == AimKind.Point;
            var dw = Active(out int aid);
            return dw != null && aid == id && dw._scopeIndex != 0;
        }
        public static bool? CrouchOverrideForTest;
        public static float DamageAdd(int id) => Has(id, "p_linear_comp") ? LinCompDamage : Has(id, "pd90_supp", "p_pd90_supp") ? PenDamage : 0f;

        // スタビーグリップ：移動中のエルゴ
        public const float StubbyMoveErgo = 15f;
        public static bool? MovingOverrideForTest;
        static bool Moving()
        {
            if (MovingOverrideForTest is { } t) return t;
            var s = Refs.Fps?._movementComponent?.MovementState;
            return s == Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Walking || s == Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Sprinting
                || s == Il2CppDemo.Scripts.Runtime.Character.FPSMovementState.Sliding;
        }
        static bool IsCrouching()
        {
            var mv = Refs.Fps?.GetComponent<Il2CppDemo.Scripts.Runtime.Character.FPSMovement>();
            return mv != null && mv.PoseState != Il2CppDemo.Scripts.Runtime.Character.FPSPoseState.Standing;   // しゃがみ（伏せも）
        }

        // ---------- KAC グリップ：リーン中は被弾時の手ぶれ（体力が減ったときの揺れ）を 0 に（移動による揺れは TickKacSway） ----------
        // PlayerHealthManager.Update が毎フレーム手ぶれの層の強さ（alpha）を決めるので、その後で 0 にする
        public static bool? LeanOverrideForTest;
        static void HealthUpdate_Post(Il2Cpp.PlayerHealthManager __instance)
        {
            try
            {
                Active(out int id);
                if (id < 0 || !Has(id, Lean)) return;
                bool lean = LeanOverrideForTest ?? (Refs.Fps != null && Refs.Fps._isLeaning);
                if (lean && __instance._tremorSettings != null) __instance._tremorSettings.alpha = 0f;
            }
            catch (Exception e) { Core.LogOnce("kacgrip", "[effect] KAC grip failed: " + e.Message); }
        }
        // KAC グリップ：リーン中は移動による揺れ（SwayLayer の Move Sway。歩く・走ると武器と視点が揺れる）と、
        //   構えたときの歩きのアニメーションの揺れ（AdditiveLayer の adsScalar。歩くとサイトがゆらゆらする）も 0 に。
        //   設定は同じ種類の武器で共有なので、効かせている間だけ 0 にして、外れたら元の値に戻す
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings _kacSway;
        static Vector3 _kacPos, _kacRot;
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AdditiveLayer.AdditiveLayerSettings _kacAdd;
        static float _kacAds;
        public static bool KacSwayOffForTest => _kacSway != null;
        static void TickKacSway()
        {
            var dw = Active(out int id);
            bool on = dw != null && id >= 0 && (NoSway(id) || Has(id, Lean) && (LeanOverrideForTest ?? (Refs.Fps != null && Refs.Fps._isLeaning)));
            var s = on ? LayerOf<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings>(dw) : null;
            if (_kacSway != null && (s == null || s.Pointer != _kacSway.Pointer)) { SetSwayScale(_kacSway, _kacPos, _kacRot); _kacSway = null; }
            if (s != null && _kacSway == null)
            {
                _kacSway = s; _kacPos = s.moveSwayPositionSpring.scale; _kacRot = s.moveSwayRotationSpring.scale;
                SetSwayScale(s, Vector3.zero, Vector3.zero);
            }
            var a = on ? LayerOf<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AdditiveLayer.AdditiveLayerSettings>(dw) : null;
            if (_kacAdd != null && (a == null || a.Pointer != _kacAdd.Pointer)) { _kacAdd.adsScalar = _kacAds; _kacAdd = null; }
            if (a != null && _kacAdd == null) { _kacAdd = a; _kacAds = a.adsScalar; a.adsScalar = 0f; }
        }
        static void SetSwayScale(Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings s, Vector3 pos, Vector3 rot)
        {
            var p = s.moveSwayPositionSpring; p.scale = pos; s.moveSwayPositionSpring = p;
            var r = s.moveSwayRotationSpring; r.scale = rot; s.moveSwayRotationSpring = r;
        }
        internal static T LayerOf<T>(DemoWeapon w) where T : Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorLayerSettings
        {
            var prof = w?.GetComponent<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorEntity>()?.animatorProfile;
            if (prof?.settings == null) return null;
            foreach (var x in prof.settings) { var a = x?.TryCast<T>(); if (a != null) return a; }
            return null;
        }
        public static Vector3 MoveSwayScaleForTest(DemoWeapon w) => LayerOf<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings>(w)?.moveSwayPositionSpring.scale ?? -Vector3.one;
        public static float AdsBobForTest(DemoWeapon w) => LayerOf<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AdditiveLayer.AdditiveLayerSettings>(w)?.adsScalar ?? -1f;

        public static float TremorForTest => UnityEngine.Object.FindObjectOfType<Il2Cpp.PlayerHealthManager>()?._tremorSettings?.alpha ?? -1f;

        public static int ShotsForTest => _shots;
        public static float LiveScaleForTest(string uid) => _live.TryGetValue(uid, out var l) ? LiveScale(l, _shots) : -1f;
        public static int? ShotsOverrideForTest;   // テスト：撃った弾数の代わり（指を離した扱いは -1）

        // テスト：手に持っている武器の今の倍率と、ゲームが実際に使っている反動のデータがその倍率の複製か
        public static bool LiveUsedForTest(DemoWeapon dw, int id, out float scale)
        {
            scale = -1f;
            if (dw == null || !_live.TryGetValue(Link.Key(dw, id), out var l) || l.Clone == null) return false;
            scale = LiveScale(l, _shots);
            var pat = dw._recoilPattern?.recoilSettings; var ra = dw._recoilAnimation?.RecoilData;
            bool patOk = pat != null && pat.Pointer == l.Clone.Pointer && Mathf.Abs(l.Clone.verticalRecoil.y - l.Original.verticalRecoil.y * scale * l.Axis.V) < 1e-4f;
            bool animOk = l.AnimClone == null || (ra != null && ra.Pointer == l.AnimClone.Pointer && Mathf.Abs(l.AnimClone.kickUp.x - l.AnimOriginal.kickUp.x * scale * l.Axis.V) < 1e-4f);
            return patOk && animOk;
        }

        static void TickVgrip()
        {
            var dw = Active(out int id);
            if (dw == null || id < 0 || !Has(id, LiveAtts) || !_live.TryGetValue(Link.Key(dw, id), out var l) || l.Clone == null || l.Original == null) { _shots = 0; return; }
            Crouching = CrouchOverrideForTest ?? IsCrouching();
            Still = StillOverrideForTest ?? IsStill();
            Leaning = LeanOverrideForTest ?? (Refs.Fps != null && Refs.Fps._isLeaning);
            MoeNow = MoeOn(id);
            MovingNow = l.Shift && Moving();
            Aim = AimNow(dw);
            int ammo = dw.SelectedMag?.AmmoCount ?? 0;
            float gap = Mathf.Max(0.25f, 2f * 60f / Mathf.Max(60f, dw.fireRate));
            if (dw.Pointer != _shotWeapon) { _shotWeapon = dw.Pointer; _shots = 0; }
            else if (ammo < _lastAmmo) { _shots += _lastAmmo - ammo; _lastShotAt = Time.unscaledTime; }
            else if (_shots > 0 && Time.unscaledTime - _lastShotAt > gap) _shots = 0;   // 撃ち止めた
            if (ShotsOverrideForTest is int t) _shots = Math.Max(0, t);
            _lastAmmo = ammo;
            SetLive(l, _shots);
        }

        // ---------- スイスのスコープ：胸の倍率を ChestMult 倍に ----------
        // プレイヤーの弾が敵に当たると BulletHandler.BulletHit が「当たった部位の倍率（LivingEntityCollider.DamageMultiplier）」をかける。
        // その 1 発の間だけ倍率を変えて、終わったら戻す。胸＝spine_02（敵の頭は 55 倍が大半、胸は 1.3〜1.8 倍）

        static Il2CppBallistics.LivingEntityCollider _hit;
        static float _hitMult;

        // build 27479962 から最初の引数は武器ではなく弾（BulletData）。撃った武器は弾が持っている
        static void BulletHit_Pre(Il2CppBallistics.BulletData bullet, Il2CppBallistics.LivingEntityCollider hitEntity, Vector3 hitPoint, ref float bSpeed)
        {
            _hit = null;
            try { PenHit(bullet, hitEntity, hitPoint, ref bSpeed); } catch { }
            try { HitScale(bullet?.parentWeapon, hitEntity); } catch { }
        }

        // PD-90 サプレッサーの弾：弾速を上げた分だけ体を突き抜けやすくなってダメージが減るのを補う。
        //   防具を抜けていない弾：体で失う速さ × 1.4（元の弾速で当たったときと同じ割合。基礎ダメージの -15 だけが効く）
        //   防具を抜けた弾：× 2.4（もともと抜けていた武器も、防具ごしのダメージが上がる）。どちらも当たる前の速さが上限（止まった弾はそのまま）
        const float PenBody = PenPower, PenBodyArmor = 2.4f;
        static readonly Dictionary<IntPtr, (float At, bool Hard)> _penArmor = new();   // 防具に当たった弾 → 時刻・ハンドガンの弾が止まる防具か
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> _penBuf = new(8);
        static void PenHit(Il2CppBallistics.BulletData bullet, Il2CppBallistics.LivingEntityCollider hitEntity, Vector3 hitPoint, ref float bSpeed)
        {
            var bw = bullet?.parentWeapon;
            if (bw == null) return;
            var dw = Active(out int id);
            if (dw == null || !Has(id, "pd90_supp", "p_pd90_supp") || !bw.transform.IsChildOf(dw.transform)) return;
            if (hitEntity == null)
            {
                int k = ArmorAt(hitPoint); if (k > 0) { if (_penArmor.Count > 64) _penArmor.Clear(); _penArmor[bullet.Pointer] = (Time.time, k == 2 || _penArmor.TryGetValue(bullet.Pointer, out var o) && o.Hard && Time.time - o.At < 3f); }
                return;
            }
            if (bullet.NormalizeDamage || hitEntity.ParentLivingEntity?.PlayerHealthManager != null) return;   // 散弾は失った速さで決まらない
            float left = bullet.Speed;
            if (Mathf.Abs(left - bSpeed) < 0.01f) return;   // 体の中で止まった弾：当たる前の速さが全部ダメージになっている
            bool armor = _penArmor.TryGetValue(bullet.Pointer, out var at) && Time.time - at.At < 3f;
            if (FPModOption.Link.BodyDamageSet == bullet.Pointer) { if (armor && at.Hard) bSpeed *= PenBodyArmor / PenBody; return; }   // イーグル：弾速ぶんは決め直し済み。防具ごしの上乗せだけ
            //   （III 級のベスト＝美術館の警備は、もともと防具なしと同じ割合で入るので上乗せしない。防具なしの胸より痛くなってしまう。2026-12-27 ユーザー承認）
            bSpeed = Mathf.Min(left + bSpeed, bSpeed * (armor ? PenBodyArmor : PenBody));
        }
        static int ArmorAt(Vector3 p)   // 0 = 防具ではない、1 = III 級（ハンドガンの弾でも貫ける）、2 = IV 級・ヘルメット
        {
            var data = Il2CppBallistics.BulletHandler.instance?.Settings?.MaterialData;
            if (data == null) return 0;
            int n = Physics.OverlapSphereNonAlloc(p, 0.03f, _penBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var bo = _penBuf[i]?.GetComponent<Il2CppBallistics.BallisticObject>();
                if (bo == null || bo.MatID < 0 || bo.MatID >= data.Count) continue;
                var m = data[bo.MatID].Name; if (m == "III Class") return 1; if (m is "IV Class" or "Helmet") return 2;
            }
            return 0;
        }

        static void HitScale(Il2CppBallistics.Weapon weapon, Il2CppBallistics.LivingEntityCollider hitEntity)
        {
            {
                if (hitEntity == null || weapon == null) return;
                float mult = PartMult(hitEntity, weapon);
                if (mult == 1f) return;
                _hit = hitEntity;
                _hitMult = hitEntity.DamageMultiplier;
                hitEntity.DamageMultiplier = _hitMult * mult;
                if (IsChest(hitEntity)) ChestHitsForTest++;
            }
        }

        // 手に持っている武器の弾が当たった部位にかける倍率（1 なら何もしない）
        static float PartMult(Il2CppBallistics.LivingEntityCollider c, Il2CppBallistics.Weapon weapon)
        {
            if (c.ParentLivingEntity?.PlayerHealthManager != null) return 1f;   // プレイヤーへの弾は対象外
            var dw = Active(out int id);
            if (dw == null || !weapon.transform.IsChildOf(dw.transform)) return 1f;
            if (IsChest(c) && Has(id, "swiss_scope")) return ChestMult;
            if (id == SniperArrow && IsChest(c) && Has(id, "arrowhead")) return HeadOverChest(c);
            if (Has(id, "arrowhead", "p_arrowhead")) return IsArm(c) ? ArmFull(c) : IsLeg(c) ? LegMult : 1f;
            return 1f;
        }

        // SR-20S のアローヘッドブレーキ：胸をその敵の頭と同じ倍率にする（2026-12-26 ユーザー指定。ボスは頭の上限も同じになる）
        const int SniperArrow = 35;
        static float HeadOverChest(Il2CppBallistics.LivingEntityCollider c)
        {
            // 敵の中には骨組みが 2 組ある（頭 55 倍と 7 倍など）。胸から上へたどり、最初に見つかった頭＝同じ体の頭に合わせる
            float head = 0f;
            for (var t = c.transform; t != null && head == 0f; t = t.parent)
                foreach (var x in t.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true))
                    if (x.gameObject.name.ToLowerInvariant().StartsWith("head")) { head = x.DamageMultiplier; break; }
            return Mathf.Max(1f, head / Mathf.Max(c.DamageMultiplier, 0.01f));
        }

        // 腕のダメージを胴体と同じ 1 倍にする倍率（もともと 1 倍以上なら変えない）
        static float ArmFull(Il2CppBallistics.LivingEntityCollider c) => Mathf.Max(1f, 1f / Mathf.Max(c.DamageMultiplier, 0.01f));

        // 敵の部位の名前：腕＝upperarm・lowerarm・hand、脚＝thigh・calf・foot（左右 _l・_r）
        static bool IsArm(Il2CppBallistics.LivingEntityCollider c) { var n = c.gameObject.name.ToLowerInvariant(); return n.StartsWith("upperarm") || n.StartsWith("lowerarm") || n.StartsWith("hand"); }
        static bool IsLeg(Il2CppBallistics.LivingEntityCollider c) { var n = c.gameObject.name.ToLowerInvariant(); return n.StartsWith("thigh") || n.StartsWith("calf") || n.StartsWith("foot"); }
        public static float PartMultForTest(Il2CppBallistics.LivingEntityCollider c, Il2CppBallistics.Weapon w) => PartMult(c, w);

        static bool IsChest(Il2CppBallistics.LivingEntityCollider c)
        {
            var n = c.gameObject.name.ToLowerInvariant();
            return n == "spine_02" || n.Contains("chest");
        }

        static void BulletHit_Post()
        {
            try { if (_hit != null) _hit.DamageMultiplier = _hitMult; } catch { }
            _hit = null;
        }

        public static int ChestHitsForTest;
        public static float ChestTargetForTest(Il2CppBallistics.LivingEntityCollider c) => IsChest(c) ? c.DamageMultiplier * ChestMult : -1f;
        public static void BulletHitForTest(Il2CppBallistics.Weapon w, Il2CppBallistics.LivingEntityCollider c, out float during)
        {
            _hit = null; HitScale(w, c);
            during = c.DamageMultiplier;
            BulletHit_Post();
        }

        // ---------- 拡張マガジン・ファストマグ：ラン中のボタンでの弾込めが遅い ----------
        // ゲームは毎フレーム経過時間を足し、次の 1 発の時刻になったら 1 発入れる（build 27479962 から。最初の 5 発は 0.12 秒、その後は 0.16 秒ずつ）。
        // 足された分だけを遅くする。コルーチンの型と中の変数の名前はビルドごとに変わるので、名前の頭だけで探す

        static Type _loaderType;
        static System.Reflection.PropertyInfo _loadMag, _loadElapsed;
        static readonly Dictionary<IntPtr, float> _loadAt = new();

        static bool FindLoader()
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            _loaderType = typeof(Il2Cpp.AmmoButtonLoader).GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).FirstOrDefault(t => t.Name.StartsWith("_LoadMagsSequentially_d__"));
            _loadMag = _loaderType?.GetProperties(F).FirstOrDefault(p => p.Name.StartsWith("_mag_5__"));
            _loadElapsed = _loaderType?.GetProperties(F).FirstOrDefault(p => p.Name.StartsWith("_elapsedTime_5__"));
            if (_loadMag != null && _loadElapsed != null) return true;
            Main.Log("[effect] button loader not found: loading speed stays vanilla");
            return false;
        }

        static bool SlowLoad(string weaponName) => Has(IdByName(weaponName), "ext_mag", "p_ext_mag", "fast_mag", "p_fast_mag");

        public static float ButtonLoadScaleForTest(string weaponName) => 1f / ButtonSpeed(weaponName);
        // 弾込めのキーの速さ（1 = ゲームのまま）：拡張マガジン・ファストマグと、MCX・MOE のストックを掛ける。インベントリはゲームのまま
        static float ButtonSpeed(string weaponName) => (SlowLoad(weaponName) ? LoadSpeed : 1f) * (Has(IdByName(weaponName), SlowLoadStocks) ? StockLoadSpeed : 1f);

        static void ButtonLoad_Post(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase __instance, bool __result)
        {
            try
            {
                var p = __instance.Pointer;
                if (!__result) { _loadAt.Remove(p); return; }
                if (_loadMag.GetValue(__instance) is not Il2Cpp.Mag mag) return;
                float sp = ButtonSpeed(mag.WeaponName);
                if (sp >= 1f) return;
                float now = (float)_loadElapsed.GetValue(__instance);
                if (!_loadAt.TryGetValue(p, out var last) || now < last) last = 0f;   // 次のマガジンに移ると 0 から
                if (now > last) { now = last + (now - last) * sp; _loadElapsed.SetValue(__instance, now); }
                if (_loadAt.Count > 64) _loadAt.Clear();
                _loadAt[p] = now;
            }
            catch { }
        }

        // ---------- 拡張マガジン：容量 1.5 倍 ----------
        // 持っているマガジン（Inventory.MagStored）の最大弾数を、その武器に拡張マガジンを付けているかに合わせる。
        // 外したときに入りきらない弾は弾薬に戻す

        static Dictionary<string, int> _idByName;

        static int IdByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            if (_idByName == null || !_idByName.ContainsKey(name))
            {
                _idByName = new Dictionary<string, int>();
                var ws = Refs.Inv?.WeaponData?.Weapons;   // 一覧から：新武器mod の番号（90001〜）も入る（番号 0〜63 だけ見ていて、新武器に弾込め・容量の効果が届いていなかった。2026-12-23）
                for (int i = 0; ws != null && i < ws.Count; i++) if (ws[i] != null) _idByName[ws[i].GetName()] = ws[i].Id;
            }
            return _idByName.TryGetValue(name, out var id) ? id : -1;
        }

        public static int Capacity(int baseCap, int weaponId) => Has(weaponId, "ext_mag", "p_ext_mag") ? Mathf.RoundToInt(baseCap * MagMult) : baseCap;

        // ゲームのマガジンの元の大きさ（MagData の同じ番号）
        static int BaseCap(int index)
        {
            var data = Refs.Inv?.MagData?.Mags;
            if (data == null) return 0;
            for (int k = 0; k < data.Count; k++) if (data[k] != null && data[k].Index == index) return data[k].MaxAmmoCount;
            return 0;
        }

        static float _nextSync;

        public static void SyncMags()
        {
            var inv = Refs.Inv;
            var mags = inv?.MagStored;
            if (mags == null || inv.MagData?.Mags == null) return;
            // 拠点でもランの中でも、セーブを読み込んだ後に余りの弾を戻す（ランに出るときもセーブを読み直す。以前は拠点だけで、ランでは弾が減っていた）
            if (_restorePending) RestoreExtra(mags);
            for (int i = 0; i < mags.Count; i++)
            {
                var m = mags[i];
                if (m == null) continue;
                int baseCap = BaseCap(m.Index);
                if (baseCap <= 0) continue;
                int want = Capacity(baseCap, IdByName(m.WeaponName));
                if (m.MaxAmmoCount == want) continue;
                if (m.AmmoCount > want)
                {
                    int extra = m.AmmoCount - want;
                    m.AmmoCount = want;
                    inv.AddAmmo(m.Caliber, extra);
                }
                Main.Log($"[effect] mag {m.WeaponName} capacity {m.MaxAmmoCount} -> {want}");
                m.MaxAmmoCount = want;
            }
        }

        // ---------- 拡張マガジンとセーブ ----------
        // ゲームのセーブ（暗号化の直前の JSON）では、持っているマガジン（MagStored）を元の大きさ・元の大きさまでの弾数に書き換える。
        // 余った弾は UserData/FPCustom/mag_extra.json に覚えておき、Mod があれば読み込みの後で戻す（Mod を外すとその弾は消える）。
        // 保管庫へ移す武器のマガジンは、移す前に元の大きさにして余った弾を弾薬に戻す（保管庫のセーブは別のファイル）

        public sealed class Extra { public int Slot { get; set; } public string Weapon { get; set; } public int Ammo { get; set; } }
        static string ExtraPath => System.IO.Path.Combine(Main.Dir, "mag_extra.json");
        static bool _restorePending;
        public static bool RestorePendingForTest => _restorePending;

        static readonly System.Text.RegularExpressions.Regex MagRx = new(@"\{[^{}]*\}");

        public static string CleanSaveJson(string json, List<Extra> extras)
        {
            int start = json.IndexOf("\"MagStored\"", StringComparison.Ordinal);
            if (start < 0) return json;
            int open = json.IndexOf('[', start), close = open < 0 ? -1 : json.IndexOf(']', open);
            if (open < 0 || close < 0) return json;
            string part = json.Substring(open, close - open);
            var sb = new System.Text.StringBuilder();
            int slot = 0, at = 0;
            for (var mt = MagRx.Match(part); mt.Success; mt = mt.NextMatch(), slot++)
            {
                sb.Append(part, at, mt.Index - at);
                at = mt.Index + mt.Length;
                string o = mt.Value;
                int idx = Int(o, "Index"), ammo = Int(o, "AmmoCount"), max = Int(o, "MaxAmmoCount");
                int baseCap = idx >= 0 ? BaseCap(idx) : 0;
                if (baseCap > 0 && ammo >= 0 && max >= 0 && (max > baseCap || ammo > baseCap))
                {
                    if (ammo > baseCap) extras.Add(new Extra { Slot = slot, Weapon = Str(o, "WeaponName"), Ammo = ammo - baseCap });
                    o = SetInt(SetInt(o, "AmmoCount", Math.Min(ammo, baseCap)), "MaxAmmoCount", baseCap);
                }
                sb.Append(o);
            }
            sb.Append(part, at, part.Length - at);
            return json.Substring(0, open) + sb + json.Substring(close);
        }

        static int Int(string o, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(o, $"\"{key}\"\\s*:\\s*(-?\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }
        static string Str(string o, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(o, $"\"{key}\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }
        static string SetInt(string o, string key, int v)
        {
            var m = System.Text.RegularExpressions.Regex.Match(o, $"(\"{key}\"\\s*:\\s*)(-?\\d+)");
            return m.Success ? o.Substring(0, m.Groups[2].Index) + v + o.Substring(m.Groups[2].Index + m.Groups[2].Length) : o;
        }

        static void Encrypt_Pre(ref string json)
        {
            try
            {
                var extras = new List<Extra>();
                json = CleanSaveJson(json, extras);
                // 読み込んだ後、まだ余りの弾を戻していない間は、覚えている余りの弾をそのまま残す（上書きすると弾が消える）
                if (_restorePending && System.IO.File.Exists(ExtraPath)) { Main.Log("[effect] save before the extra rounds were restored: kept mag_extra.json"); return; }
                System.IO.File.WriteAllText(ExtraPath, System.Text.Json.JsonSerializer.Serialize(extras));
                if (extras.Count > 0) Main.Log($"[effect] save: {extras.Count} extended mags written at normal size ({extras.Sum(e => e.Ammo)} extra rounds kept by the mod)");
            }
            catch (Exception e) { Main.Log("[effect] save clean failed: " + e.Message); }
        }

        static void SaveLoad_Post() => _restorePending = true;

        // Mod をオフにしたとき：覚えておいた余りの弾を消す
        public static void DropExtraRounds()
        {
            try
            {
                if (!System.IO.File.Exists(ExtraPath)) return;
                var extras = System.Text.Json.JsonSerializer.Deserialize<List<Extra>>(System.IO.File.ReadAllText(ExtraPath)) ?? new List<Extra>();
                System.IO.File.Delete(ExtraPath);
                Main.Log($"[effect] mod off: dropped {extras.Sum(e => e.Ammo)} extra rounds of {extras.Count} extended mags");
            }
            catch (Exception e) { Main.Log("[effect] drop extra rounds failed: " + e.Message); }
        }

        // 読み込んだセーブのマガジン（元の大きさで満タン）に、覚えておいた余りの弾を戻す
        public static void RestoreExtra(Il2CppSystem.Collections.Generic.List<Il2Cpp.Mag> mags)
        {
            _restorePending = false;
            try
            {
                if (!System.IO.File.Exists(ExtraPath)) return;
                var extras = System.Text.Json.JsonSerializer.Deserialize<List<Extra>>(System.IO.File.ReadAllText(ExtraPath)) ?? new List<Extra>();
                int n = 0;
                foreach (var e in extras)
                {
                    if (e.Slot < 0 || e.Slot >= mags.Count) continue;
                    var m = mags[e.Slot];
                    int baseCap = m != null ? BaseCap(m.Index) : 0;
                    if (m == null || m.WeaponName != e.Weapon || baseCap <= 0 || m.MaxAmmoCount != baseCap || m.AmmoCount != baseCap) continue;
                    int cap = Capacity(baseCap, IdByName(m.WeaponName));
                    m.MaxAmmoCount = cap;
                    m.AmmoCount = Math.Min(cap, baseCap + e.Ammo);
                    n++;
                }
                System.IO.File.Delete(ExtraPath);
                if (n > 0) Main.Log($"[effect] restored extra rounds to {n} extended mags");
            }
            catch (Exception e) { Main.Log("[effect] restore extra rounds failed: " + e.Message); }
        }

        static void ToStash_Pre(Il2Cpp.WeaponItem weaponItem)
        {
            try
            {
                var inv = Refs.Inv;
                var mags = inv?.MagStored;
                string name = weaponItem?.GetName();
                if (mags == null || name == null) return;
                foreach (var m in mags)
                {
                    int baseCap = m != null && m.WeaponName == name ? BaseCap(m.Index) : 0;
                    if (baseCap <= 0 || m.MaxAmmoCount <= baseCap) continue;
                    if (m.AmmoCount > baseCap) { inv.AddAmmo(m.Caliber, m.AmmoCount - baseCap); m.AmmoCount = baseCap; }
                    m.MaxAmmoCount = baseCap;
                }
            }
            catch (Exception e) { Main.Log("[effect] stash mags failed: " + e.Message); }
        }

        public static bool TickOffForTest;   // 測定用
        public static void Tick()
        {
            if (TickOffForTest) return;
            try { TickVgrip(); } catch (Exception e) { Main.Log("[effect] vertical grip failed: " + e.Message); }
            try { TickKacSway(); } catch (Exception e) { Core.LogOnce("kacsway", "[effect] KAC sway failed: " + e.Message); }
            try { Active(out int aid); LaserLab.TickDot(aid); } catch (Exception e) { Core.LogOnce("laserdot", "[effect] laser dot color failed: " + e.Message); }
            if (Time.unscaledTime < _nextSync) return;
            _nextSync = Time.unscaledTime + 0.5f;
            try { SyncMags(); } catch (Exception e) { Main.Log("[effect] mag sync failed: " + e.Message); }
        }
    }
}
