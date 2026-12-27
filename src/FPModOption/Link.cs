using System;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPModOption
{
    // Mod どうしの連携。それぞれの Mod が自分の分を入れる。入っていなければ（その Mod が無い・オフ）バニラの値になる
    public static class Link
    {
        // 拠点の端末の開始ボタンの、ゲームが出している元の文字。複数の Mod が同じ文字を書き換えるので、最初に見た文字をみんなで使う
        static readonly System.Collections.Generic.Dictionary<int, string> _buttonText = new();
        public static string OriginalText(Il2CppTMPro.TMP_Text t)
        {
            int id = t.GetInstanceID();
            if (!_buttonText.TryGetValue(id, out var s)) { _buttonText[id] = s = t.text; Core.Log($"[link] button text '{s}'"); }
            return s;
        }

        // ---------- FPRarity が入れる ----------

        public static bool RarityActive;      // レアリティの機能が動いている（MOD タブで機能ごとにオフにできる）
        public static bool MasteryActive;     // 武器熟練度（保管庫の熟練度ページ）が動いている
        public static bool BossFloorsActive;  // エンドレスの階を FPRarity が作っている（FloorOverride はそこから呼ばれる）

        // その実体 1 本を見分ける名前（レアリティのロールごと）。無ければ武器の種類ごと
        public static Func<DemoWeapon, string> KeyOf;
        public static string Key(DemoWeapon w, int weaponId)
        {
            try { var k = KeyOf?.Invoke(w); if (k != null) return k; } catch { }
            return "w" + weaponId;
        }

        // レアリティ・熟練度による反動の補正（コントロール・エルゴの点数）。null なら反動はゲームのまま（Mod 導入前の武器など）
        public static Func<DemoWeapon, (float Control, float Ergo)?> RecoilDelta;
        public static (float Control, float Ergo)? Recoil(DemoWeapon w)
        {
            try { return RecoilDelta == null ? null : RecoilDelta(w); } catch { return null; }
        }

        // レアリティ・熟練度の連射倍率（テストの期待値用）
        public static Func<DemoWeapon, float> FireRateMult;
        public static float FireMult(DemoWeapon w) { try { return FireRateMult?.Invoke(w) ?? 1f; } catch { return 1f; } }
        // ハンドガンの動き（Slide。武器カスタマイズmod が使う）
        public static bool IsMobile() { try { return Slide.Mobile(); } catch { return false; } }
        public static bool IsPistolActive() { try { return Slide.PistolActive(); } catch { return false; } }

        // 保管庫の熟練度ページ
        public static Action<bool> ShowMastery;
        public static Func<bool> MasteryOpen;
        public static Func<GameObject> MasteryOpenButtonForTest;

        // 武器のレアリティの名前と色（FPSurvival の記録・通知で使う）
        public static Func<Tier, string> TierName;
        public static Func<Tier, Color> TierColor;
        public static string NameOfTier(Tier t) { try { return TierName?.Invoke(t) ?? t.ToString(); } catch { return t.ToString(); } }

        // ヒットマーカー mod がオンのときだけ入る：敵の代わりの物（射撃場のマネキン）に当たったときの印。part = 部位の名前、null = 防具で止まった
        public static Action<string, float, bool> TargetHit;

        // FPRarity が体へのダメージを決め直した弾（イーグル）。弾速の違いはもう織り込んであるので、武器カスタマイズ mod の PD90 サプレッサーは弾速ぶんの補いを掛けない
        public static IntPtr BodyDamageSet;

        // 手持ちの slot 番目の武器（prefab の名前）のレアリティ（記録が無ければ null）
        public static Func<int, string, Tier?> HeldTier;
        public static Tier? HeldTierAt(int slot, string prefab) { try { return HeldTier?.Invoke(slot, prefab); } catch { return null; } }

        // テスト用：武器を手持ちに入れたときのゲームの通知と色
        public static Func<System.Collections.Generic.List<(string text, Color color)>> NoticesForTest;

        // これから手持ちに入る武器を、このレアリティにする（FPSurvival の武器箱。通知はゲームの通知だけ）。入れられたら true
        public static Func<Il2Cpp.WeaponItem, Tier, bool> ExpectIncoming;

        // 武器 1 丁を、このレアリティで保管庫へ直接入れる（デバッグモードだけが使う。手持ちは動かさない）。入れられたら true
        public static Func<Il2Cpp.WeaponItem, Tier, bool> GiveToStash;

        // 地面に置いた武器 1 つを、このレアリティにする（FPExtraMaps の武器部屋）。決められたら true
        public static Func<Il2Cpp.LootableItem, Tier, bool> SetGroundTier;
        // 地面の武器のレアリティ（テスト用）
        public static Func<Il2Cpp.LootableItem, Tier?> GroundTier;

        // エンドレスのボスのバーを隠す（FPSurvival が出したボス）
        public static Action HideBossBars;

        // ---------- FPCustom が入れる ----------

        // アタッチメントによるコントロール・エルゴ（武器の種類ごと）。ステータス画面・比較の表示に足す
        public static Func<int, (float Control, float Ergo)> ExtraDelta;
        // 表示する連射速度（M93R ストックのフルオートなど）
        public static Func<int, float, float> RpmShown;
        // 表示するダメージ（リニアコンペンセイターの +15% など）。武器 ID, 元の値 → 表示する値
        public static Func<int, float, float> DamageShown;
        // マガジンの大きさを付けているアタッチメント（拡張マガジン）に合わせる。サバイバルで渡したマガジンを満タンにする前に呼ぶ
        public static Action SyncMags;
        // テスト用：持っている全武器に拡張マガジンを付ける（true）／外す（false）
        public static Action<bool> ExtMagsForTest;
        // ハンドガンの動きを付ける（true）・外す（false）・そのまま（null）
        public static Func<bool?> MobileOverride;
        // 移動速度の倍率（アタッチメント。PRS ストックは 0.9）。null なら 1
        public static Func<float> MoveSpeedMult;
        // ダッシュの速さだけの倍率（アタッチメント。GL-COREストックは 1.05）。null なら 1
        public static Func<float> SprintSpeedMult;
        // カスタマイズの画面が開いているか（開いている間は保管庫の性能のポップアップを出さない）
        public static Func<bool> CustomPageOpen;
        // サイトをアタッチメントで選ぶので、熟練度のサイトは載せない
        public static bool CustomSights;

        // ---------- FPSurvival が入れる ----------

        // エンドレスの階の作り方を差し替える。true なら差し替えた（FPRarity のボス部屋も作らない）
        public static Func<Il2Cpp.LevelElevator, int, bool> FloorOverride;
        // 端末で開いているページ（0 = エンドレス、1 = サバイバル）
        public static Func<int> SurvivalTabletPage;
        public static Action<int> SetSurvivalTabletPage;   // テスト用：端末のページを開く（0 = エンドレス）
        // サバイバルを始めているところ・サバイバル中（エンドレスの調整を効かせない）
        public static Func<bool> SurvivalBusy;
        public static bool SurvivalPageOpen() { try { return SurvivalTabletPage?.Invoke() == 1; } catch { return false; } }
        public static bool InSurvival() { try { return SurvivalBusy?.Invoke() == true; } catch { return false; } }

        // ---------- FPEndless が入れる（エンドレスの調整。調整したランの間だけ 1 以外） ----------

        // 運（武器・戦利品のレアリティを上げる）。FPRarity の武器のレアリティの抽選が使う
        public static Func<float> EndlessLuck;
        public static float Luck() { try { return EndlessLuck?.Invoke() ?? 1f; } catch { return 1f; } }
        // 敵の数の倍率。FPRarity のボス部屋で増やす雑魚の数が使う
        public static Func<float> EndlessCount;
        // FPRarity が今の階をボス部屋にした（その階の敵の数は FPRarity が増やす）
        public static Func<bool> EndlessBossFloor;
        public static bool IsEndlessBossFloor() { try { return EndlessBossFloor?.Invoke() == true; } catch { return false; } }
        public static float CountMult() { try { return EndlessCount?.Invoke() ?? 1f; } catch { return 1f; } }

        // エンドレスに出るマップの選択（FPEndless）。これから作る階の種類：-1 選択なし、0 オフィス、1 ギャラリー、2 駐車場、3 監獄、4 モール、5 ボス部屋
        public static Func<Il2Cpp.LevelElevator, int> EndlessPick;
        public static int PickEndless(Il2Cpp.LevelElevator el) { try { return EndlessPick?.Invoke(el) ?? -1; } catch { return -1; } }
        // このランではモールを出さない（部品も作らなくてよい）
        public static Func<bool> EndlessMallOff;
        public static bool IsMallOff() { try { return EndlessMallOff?.Invoke() == true; } catch { return false; } }
        // ---------- FPExtraMaps が入れる ----------
        // モールの出る割合（0〜1）。作れないときは負
        public static Func<float> MallChance;

        // ---------- FPRarity が入れる（FPSurvival のボット戦：ボットの武器の性能） ----------
        // その武器・レアリティの平均的な個体の倍率（ダメージ・連射・リロードの速さ）。レアリティがオフなら null
        public static Func<Il2Cpp.WeaponItem, Tier, (float Damage, float FireRate, float Reload)?> TierStats;
        // ---------- FPHitMarker が入れる（FPSurvival のボット戦：ボットに当てたときのヒットマーカー） ----------
        // 0 ふつう / 2 頭 / 3 倒した / 4 頭で倒した（FPHitMarker の Kind と同じ番号）
        public static Action<int> HitMarker;
        // ボット戦でプレイヤーがボットを倒した：持っている武器の熟練度に 1 キル足す（FPRarity）
        public static Action BotKill;
        public static void AddBotKill() { try { BotKill?.Invoke(); } catch { } }
        // ---------- FPCustom が入れる（FPSurvival のボット戦：ボットの武器の見た目にランダムなアタッチメント） ----------
        // (見た目の武器, 武器の元のプレハブ, 武器 id, 乱数の種) → 付けた物の説明（失敗は null）
        public static Func<UnityEngine.GameObject, UnityEngine.GameObject, int, int, string> DecorateWeapon;
        public static string Decorate(UnityEngine.GameObject inst, UnityEngine.GameObject prefab, int id, int seed) { try { return DecorateWeapon?.Invoke(inst, prefab, id, seed); } catch (Exception e) { return "error " + e.Message; } }
        public static void ShowHitMarker(int kind) { try { HitMarker?.Invoke(kind); } catch { } }

        public static (float Damage, float FireRate, float Reload)? StatsOfTier(Il2Cpp.WeaponItem wi, Tier t) { try { return TierStats?.Invoke(wi, t); } catch { return null; } }
    }
}
