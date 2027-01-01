using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Il2Cpp;
using Il2CppTMPro;
using UnityEngine;

using FPModOption;

namespace FPRarity
{
    // お店の武器カードの数値を、買って届く銃（デフォルトのレアリティの平均の個体）の数値にそろえる（2026-12-31 ユーザー報告）。
    //   ゲームは武器データの元の値をそのまま出すので、レアリティ・熟練度・アタッチメントの分だけ、届いた銃の表示とずれていた。
    //   計算はインベントリの詳細欄（UiPatches）と同じ関数を使う。
    public static class ShopStats
    {
        class Card { public ItemUiController Ui; public WeaponItem Item; public Dictionary<IntPtr, (TMP_Text t, string raw)> Raw = new(); }
        static readonly Dictionary<IntPtr, Card> _cards = new();
        static readonly Dictionary<int, WeaponRoll> _rolls = new();
        static readonly Regex Colored = new(@"<color=#[0-9A-Fa-f]*>(?<n>-?\d+(\.\d+)?)</color>", RegexOptions.Compiled);
        static readonly Regex Number = new(@"\d+", RegexOptions.Compiled);

        public static void Install(HarmonyLib.Harmony h)
        {
            var c = typeof(ShopStats);
            SafePatcher.Patch(h, typeof(ItemUiController), "SetWeaponDetails", null, null, nameof(SetWeaponDetails_Post), c);
            SafePatcher.Patch(h, typeof(ItemUiController), "BuildExtraPanel", null, null, nameof(BuildExtraPanel_Post), c);
            SafePatcher.Patch(h, typeof(Store), "Interact", null, nameof(Interact_Pre), null, c);
        }

        static void SetWeaponDetails_Post(ItemUiController __instance, WeaponItem weapon) => Safe("card", () =>
        {
            if (weapon?.Weapon == null) return;
            foreach (var k in _cards.Where(p => !Refs.Alive(p.Value.Ui)).Select(p => p.Key).ToList()) _cards.Remove(k);
            Paint(_cards[__instance.Pointer] = new Card { Ui = __instance, Item = weapon });
        });
        static void BuildExtraPanel_Post(ItemUiController __instance) => Safe("panel", () => { if (_cards.TryGetValue(__instance.Pointer, out var c)) Paint(c); });
        // カードは品ぞろえが変わったときしか作り直されないので、開くたびに今の熟練度・アタッチメントで計算し直す
        static void Interact_Pre() => Safe("open", () => { foreach (var c in _cards.Values.ToList()) if (Refs.Alive(c.Ui)) Paint(c); });

        static WeaponRoll RollOf(WeaponItem wi)
        {
            if (!_rolls.TryGetValue(wi.Id, out var r)) _rolls[wi.Id] = r = RarityTable.ShopRoll(wi, Tracker.BaseTier(wi));
            return Features.View(r);
        }

        public static (int dmg, int ctl, int erg, int rpm) Shown(WeaponItem wi, WeaponRoll r)
        {
            var bw = wi.Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
            return ((int)MathF.Round(Mastery.ShownDamage(r, (bw != null ? bw.MuzzleDamage : 0) * Mastery.DamageMult(r))), Math.Max(0, wi.Control + Mastery.ShownControlDelta(r)),
                    Math.Max(0, wi.Ergonomic + Mastery.ShownErgoDelta(r)), (int)MathF.Round(Mastery.ShownRpm(r, wi.Weapon.fireRate * Mastery.FireRateMult(r))));
        }

        static void Paint(Card c)
        {
            var r = RollOf(c.Item); if (r == null) return;
            var (dmg, ctl, erg, rpm) = Shown(c.Item, r); var store = c.Ui.GetComponentInParent<Store>(true);
            int rate = Mathf.RoundToInt(c.Item.Weapon.fireRate), k = 0;
            foreach (var t in c.Ui.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t == null || t.Pointer == c.Ui.Name?.Pointer || t.Pointer == c.Ui.Price?.Pointer) continue;
                if (!c.Raw.TryGetValue(t.Pointer, out var o)) c.Raw[t.Pointer] = o = (t, t.text ?? "");
                string s = o.raw;
                // 色付きの数値は、ゲームが コントロール → エルゴ → ダメージ の順に作る（名前は言語で変わるので順番で見分ける）
                foreach (Match m in Colored.Matches(o.raw).Cast<Match>().Reverse().ToList())
                {
                    int i = k + CountBefore(o.raw, m.Index); if (i > 2) continue; int v = i == 0 ? ctl : i == 1 ? erg : dmg;
                    string old = m.Groups["n"].Value, hex = store == null ? null : i == 2 ? store.GetDamageColor(v) : store.GetHexColorByValue(v, 100);
                    s = s.Substring(0, m.Index) + (hex == null ? m.Value.Replace(">" + old + "<", ">" + v + "<") : $"<color=#{hex}>{v}</color>") + s.Substring(m.Index + m.Length);
                }
                k += Colored.Matches(o.raw).Count;
                // 詳細欄の「Rate: 550 RPM」
                if (s.Contains("RPM")) { var m = Number.Match(s); if (m.Success && m.Value == rate.ToString()) s = s.Substring(0, m.Index) + rpm + s.Substring(m.Index + m.Length); }
                if (s != t.text) t.text = s;
            }
        }

        static int CountBefore(string s, int at) => Colored.Matches(s.Substring(0, at)).Count;

        static readonly HashSet<string> _logged = new();
        static void Safe(string where, Action a) { try { a(); } catch (Exception e) { if (_logged.Add(where)) Main.Log($"[shop:{where}] ERROR {e}"); } }
    }
}
