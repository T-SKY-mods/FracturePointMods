using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;

namespace FPSurvival
{
    // 拠点の端末（2 ページ目）から始める処理：持ち物の確認 → 預かり → 弾とマガジンの支給 → ゲームのエンドレス開始を呼ぶ
    public static class Survival
    {
        public const int StartMags = 5;
        public const int StartAmmo = 250;
        internal static bool Bypass;   // ゲームのエンドレス開始をそのまま通す

        // 手持ちの武器とそのレアリティ（レアリティmod が無い・オフなら null）
        public class HeldWeapon { public WeaponItem Item; public Tier? Tier; }

        public static List<HeldWeapon> Held(Inventory inv)
        {
            var list = new List<HeldWeapon>();
            var prefabs = inv?.WeaponsList?.weaponPrefabs;
            if (prefabs == null) return list;
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (prefabs[i] == null) continue;
                var wi = Weapons.ItemByPrefab(prefabs[i].name);
                if (wi == null) continue;
                list.Add(new HeldWeapon { Item = wi, Tier = Link.HeldTierAt(i, prefabs[i].name) });
            }
            return list;
        }

        public static string Label(HeldWeapon w) =>
            w == null ? "-" : w.Tier != null ? $"{w.Item.GetName()} ({Link.NameOfTier(w.Tier.Value)})" : w.Item.GetName();

        // 記録に残す形（武器名|レアリティ）。表示はそのときの言語で Show が作る
        public static string RecordKey(HeldWeapon w) =>
            w == null ? null : w.Tier != null ? $"{w.Item.GetName()}|{(int)w.Tier.Value}" : w.Item.GetName();

        public static string Show(string key)
        {
            if (string.IsNullOrEmpty(key)) return "-";
            int bar = key.LastIndexOf('|');
            if (bar > 0 && int.TryParse(key.Substring(bar + 1), out var t)) return $"{key.Substring(0, bar)} ({Link.NameOfTier((Tier)t)})";
            // 以前の記録は「武器名 (レアリティ名)」をその時の言語で残している
            foreach (Tier tier in Enum.GetValues(typeof(Tier)))
                foreach (var n in new[] { tier.ToString(), JaTier(tier) })
                    if (n != null && key.EndsWith($" ({n})")) return $"{key.Substring(0, key.Length - n.Length - 3)} ({Link.NameOfTier(tier)})";
            return key;
        }

        static string JaTier(Tier t)
        {
            try { return Il2CppGameLocalization.LocManager.GetCatalog("ja")?.Translate(t.ToString()); } catch { return null; }
        }

        // メイン（大きい武器）・サブ（小さい武器）がそれぞれ 1 本までか。問題があれば理由を返す
        public static string CheckLoadout(List<HeldWeapon> held)
        {
            int big = held.Count(w => w.Item.Type == WeaponItem.SlotType.Big);
            int small = held.Count(w => w.Item.Type == WeaponItem.SlotType.Small);
            if (big > 1 || small > 1) return Main.T("大型武器と小型武器は 1 つずつまでです。残りは保管庫にしまってください", "Bring at most one big and one small weapon. Put the rest in your stash");
            if (big + small == 0) return Main.T("武器を持っていません", "You have no weapon");
            return null;
        }

        // 縛りのポイント（Waves.WeaponPoints / ArmorPoints の合計）。大型・小型それぞれ、持っている中でいちばん良い武器で数える
        public static int HandicapPoints(Inventory inv, out string detail)
        {
            var held = Held(inv);
            int W(WeaponItem.SlotType slot)
            {
                var ws = held.Where(w => w.Item.Type == slot).ToList();
                return ws.Count == 0 ? Waves.WeaponPoints(null, false) : ws.Min(w => Waves.WeaponPoints(w.Tier, true));
            }
            int? R(Armor a) { if (a == null) return null; try { return (int)a.GetRarity(); } catch { return 4; } }
            int big = W(WeaponItem.SlotType.Big), small = W(WeaponItem.SlotType.Small);
            int helmet = Waves.ArmorPoints(R(inv?.HelmetEquipped)), vest = Waves.ArmorPoints(R(inv?.VestEquipped));
            detail = $"big {big} small {small} helmet {helmet} vest {vest}";
            return big + small + helmet + vest;
        }

        public static float CaliberOf(Inventory inv, WeaponItem wi)
        {
            if (inv == null || wi == null) return 0f;
            var name = wi.GetName();
            foreach (var m in inv.MagData.Mags) if (m != null && m.WeaponName == name) return m.Caliber;
            var fps = Refs.Fps;
            if (fps?.InstantiatedWeapons != null)
                foreach (var item in fps.InstantiatedWeapons)
                {
                    var w = item?.TryCast<Il2CppDemo.Scripts.Runtime.Item.Weapon>();
                    if (w != null && w.WeaponItem != null && w.WeaponItem.Id == wi.Id && w.SelectedMag != null) return w.SelectedMag.Caliber;
                }
            return 0f;
        }

        public static void Start(ButtonStartEndlessMode button, bool hard, int botSkill = -1, string botMap = null)
        {
            var inv = Refs.Inv;
            if (inv == null) return;
            if (Stash.Pending != null) { Main.Notify(Main.T("前回のサバイバルの預かり品を返却中です。少し待ってください", "Still returning items from the last survival run"), true); return; }
            var held = Held(inv);
            var err = CheckLoadout(held);
            if (err != null) { Main.Notify(err, true); Main.Log("[start] refused: " + err); return; }
            var main = held.FirstOrDefault(w => w.Item.Type == WeaponItem.SlotType.Big);
            var sub = held.FirstOrDefault(w => w.Item.Type == WeaponItem.SlotType.Small);

            Stash.Begin(inv, RecordKey(main), RecordKey(sub));
            Stash.Pending.Hard = hard && botSkill < 0;
            if (botSkill >= 0) { Stash.Pending.Mode = "bots"; Stash.Pending.BotSkill = botSkill; Stash.Pending.BotMap = botMap ?? "roof"; Stash.Pending.BotTeam = Tablet.EnemiesPicked; Stash.Pending.BotAllySkill = Tablet.AllySkillPicked; Stash.Pending.BotAllies = Tablet.AlliesPicked; Stash.Pending.BotEnemies = Tablet.EnemiesPicked; Stash.Pending.BotScore = Tablet.ScorePicked; Stash.Pending.BotMinutes = Tablet.MinutesPicked; }
            Stash.SavePending();
            GiveLoadout(inv, held, botSkill >= 0 ? BotMatch.Ammo : StartAmmo);
            if (botSkill >= 0) { ResetAmmo(inv, BotMatch.Ammo); LendArmor(inv); }
            Stash.UpdateHandicap(inv);
            // ゲームのエンドレス開始は $500 を引く。サバイバルは無料なので、引かれる分だけ置いておく
            inv.DollarsCount = 500f;
            Main.Log($"[start] {(botSkill >= 0 ? $"bot match on {botMap} skill " + botSkill : "survival" + (hard ? " hard" : ""))}: main={Label(main)} sub={Label(sub)}");
            Bypass = true;
            Arena.StopLuckyCat();
            try { button.StartEndlessRun(); }
            finally { Bypass = false; }
        }

        // 武器ごとにマガジン 5 本（弾は満タン）と予備の弾（サバイバル 250 発、ボット戦 200 発）
        static void GiveLoadout(Inventory inv, List<HeldWeapon> held, int ammo)
        {
            foreach (var w in held)
            {
                for (int i = 0; i < StartMags; i++) inv.AddMag(w.Item.Id);
                var cal = CaliberOf(inv, w.Item);
                if (cal > 0f) inv.AddAmmo(cal, ammo);
                else Main.Log($"[start] caliber unknown for {w.Item.GetName()}");
            }
            // 拡張マガジンを付けた武器は、マガジンを大きくしてから満タンにする（先に満たすと元の大きさの弾数のまま始まる）
            try { Link.SyncMags?.Invoke(); } catch (System.Exception e) { Main.Log("[start] mag sync failed: " + e.Message); }
            foreach (var m in inv.MagStored) if (m != null) m.AmmoCount = m.MaxAmmoCount;
            Main.Log("[start] loadout: " + Stash.Describe(Stash.Take(inv)));
        }

        // ボット戦で復活したとき：持っている武器の予備の弾を ammo 発に戻す
        public static void ResetAmmo(Inventory inv, int ammo)
        {
            if (inv == null) return;
            try
            {
                var cals = new HashSet<float>();
                foreach (var w in Held(inv)) { var c = CaliberOf(inv, w.Item); if (c > 0f) cals.Add(c); }
                foreach (var c in cals)
                {
                    int have = 0;
                    foreach (var kv in inv.AmmoStored) if (kv.Key != null && Math.Abs(kv.Key.Caliber - c) < 0.001f) have += kv.Value;
                    if (have > ammo) inv.DeleteAmmo(c, have - ammo);
                    else if (have < ammo) inv.AddAmmo(c, ammo - have);
                }
            }
            catch (Exception e) { Main.Log("[bots] ammo reset failed: " + e.Message); }
        }

        // グレネード：持っている種類と数（GrenadeData の番号ごと）
        public static List<(int Id, int Count)> Grenades(Inventory inv)
        {
            var r = new List<(int, int)>();
            try
            {
                if (inv?.GrenadeItems == null) return r;
                foreach (var kv in inv.GrenadeItems) if (kv.Key != null && kv.Value > 0) r.Add((kv.Key.Id, kv.Value));
            }
            catch (Exception e) { Main.Log("[bots] grenade read failed: " + e.Message); }
            return r;
        }
        public static string GrenadeText(Inventory inv) { var g = Grenades(inv); return g.Count == 0 ? "none" : string.Join(", ", g.Select(x => $"{x.Id}x{x.Count}")); }
        public static int GrenadeCount(Inventory inv) => Grenades(inv).Sum(x => x.Count);
        // 種類ごとの数をそろえる（無い種類は 0 個）
        public static void SetGrenades(Inventory inv, Dictionary<int, int> want)
        {
            if (inv?.GrenadeData?.Grenades == null) return;
            try
            {
                var have = Grenades(inv).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
                var data = inv.GrenadeData.Grenades;
                for (int i = 0; i < data.Count; i++)
                {
                    var g = data[i]; if (g == null) continue;
                    int h = have.TryGetValue(g.Id, out var hv) ? hv : 0, w = want.TryGetValue(g.Id, out var wv) ? wv : 0;
                    if (w > h) inv.AddGrenade(i, w - h);
                    else if (h > w) inv.DeleteGrenade(i, h - w);
                }
            }
            catch (Exception e) { Main.Log("[bots] grenade set failed: " + e.Message); }
        }
        // ボット戦：破片グレネード（いちばん目の種類）を 2 個だけ持たせる
        public static void GiveBotGrenades(Inventory inv)
        {
            var g = inv?.GrenadeData?.Grenades;
            if (g == null || g.Count == 0 || g[0] == null) return;
            SetGrenades(inv, new Dictionary<int, int> { [g[0].Id] = BotMatch.PlayerGrenades });
        }

        // ボット戦の間だけ、レジェンダリーのヘルメットとボディアーマーを着せる。ここでは元の装備を pending.json に記録するだけ
        //（試合の場面に入るとゲームが持ち物を読み直すので、着せるのは BotMatch.Setup。拠点に戻ったら Stash が元に戻す）
        static void LendArmor(Inventory inv)
        {
            var run = Stash.Pending;
            if (run == null) return;
            run.OwnHelmet = inv.HelmetEquipped != null ? inv.HelmetEquipped.Id : -1;
            run.OwnVest = inv.VestEquipped != null ? inv.VestEquipped.Id : -1;
            run.ArmorLent = true;
            run.OwnGrenades = new List<int>();
            foreach (var (id, n) in Grenades(inv)) { run.OwnGrenades.Add(id); run.OwnGrenades.Add(n); }
            Stash.SavePending();
            Main.Log("[start] own grenades recorded: " + GrenadeText(inv));
            Main.Log($"[start] own armor recorded: helmet {run.OwnHelmet} vest {run.OwnVest}");
        }
    }
}
