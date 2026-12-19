using System;
using System.Collections.Generic;
using Il2Cpp;

namespace FPModOption
{
    // 戦利品の表（LootDrop）の ItemIndex は、一覧の中の順番ではなく「アイテムの番号（Id）」（本編の SpawnableLoot.GetItemRarity と同じ引き方）。
    //   2026-12-17：順番で引いていたため、隣のアイテムのレアリティを見ていた（アイテムの番号は 1 から、一覧は 0 から）→ 運を上げても高レアが増えなかった
    public static class LootIds
    {
        static readonly Dictionary<IntPtr, (int n, Dictionary<int, LootItem> map)> _items = new();
        static readonly Dictionary<IntPtr, (int n, Dictionary<int, WeaponItem> map)> _weapons = new();
        public static LootItem Item(LootData data, int id)
        {
            var l = data?.Loot; if (l == null) return null;
            if (!_items.TryGetValue(data.Pointer, out var c) || c.n != l.Count) { var m = new Dictionary<int, LootItem>(); for (int i = 0; i < l.Count; i++) { var x = l[i]; if (x != null) m.TryAdd(x.Id, x); } _items[data.Pointer] = c = (l.Count, m); }
            return c.map.TryGetValue(id, out var r) ? r : null;
        }
        public static WeaponItem Weapon(WeaponsData data, int id)
        {
            var l = data?.Weapons; if (l == null) return null;
            if (!_weapons.TryGetValue(data.Pointer, out var c) || c.n != l.Count) { var m = new Dictionary<int, WeaponItem>(); for (int i = 0; i < l.Count; i++) { var x = l[i]; if (x != null) m.TryAdd(x.Id, x); } _weapons[data.Pointer] = c = (l.Count, m); }
            return c.map.TryGetValue(id, out var r) ? r : null;
        }
        // 0 Common … 4 Legendary。分からなければ 0
        public static int Rarity(SpawnableLoot t, LootDrop d)
        {
            try
            {
                if (d.dropType == LootDrop.DropType.Item) { var i = Item(t.LootData, d.ItemIndex); if (i != null) return (int)i.GetRarity(); }
                else if (d.dropType == LootDrop.DropType.Weapon) { var w = Weapon(t.WeaponData, d.ItemIndex); if (w != null) return (int)w.GetRarity(); }
            }
            catch { }
            return 0;
        }
        public static void Clear() { _items.Clear(); _weapons.Clear(); }
    }
}
