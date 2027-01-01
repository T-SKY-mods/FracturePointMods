using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FPModOption;

namespace FPCustom
{
    // 武器の種類（WeaponId）ごとの解放・装着。レアリティ違いは共通。UserData/FPCustom/custom.json に保存し、ゲームのセーブには書かない
    public static class Store
    {
        public sealed class Entry
        {
            public List<string> Unlocked { get; set; } = new();
            public Dictionary<string, string> Equipped { get; set; } = new();   // カテゴリ → アタッチメント（"" は外している）。無いカテゴリは最初の状態
        }

        public const int UnlockCost = 20;
        static Dictionary<int, Entry> _data = new();
        public static int Version;   // 付け外し・読み込みのたびに増える（効果の合計の覚えを捨てる目印）
        static string FilePath => Path.Combine(Main.Dir, "custom.json");

        public static void Load()
        {
            try
            {
                Version++;
                _data = SafeFile.Load(FilePath, t => JsonSerializer.Deserialize<Dictionary<int, Entry>>(t), m => Main.Log("[store] " + m)) ?? new();
                // PD-90 の最初のサプレッサーは「サプレッサー」から「PD-90サプレッサー」に変わった（2026-12-22）：前のセーブで付けていた物はそのまま最初の部品に
                if (_data.TryGetValue(34, out var pd) && pd.Equipped.TryGetValue("Muzzle", out var pm) && pm == "suppressor" && !pd.Unlocked.Contains("suppressor")) pd.Equipped["Muzzle"] = "pd90_supp";
                Main.Log($"[store] loaded {_data.Count} weapons");
            }
            catch (Exception e) { Main.Log("[store] load failed: " + e.Message); _data = new(); }
        }

        static void Save()
        {
            try
            {
                SafeFile.Save(FilePath, JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) { Main.Log("[store] save failed: " + e.Message); }
        }

        static Entry Get(int id, bool create)
        {
            if (_data.TryGetValue(id, out var e)) return e;
            if (!create) return null;
            return _data[id] = new Entry();
        }

        public static bool CanEdit => Core.Scene == Core.HubScene;

        public static bool Unlocked(int id, Att a) => a != null && (DebugMode.On || Catalog.IsFactory(a, id) || (Get(id, false)?.Unlocked.Contains(a.Id) ?? false));

        // 毎フレーム何度も聞かれるので、付け外しのたびに作り直す覚えから答える
        static readonly Dictionary<(int, Cat), Att> _equipped = new();
        static int _equippedVersion = -1;

        // ボットの武器の見た目用：この間だけ、決めた装着で答える（プレイヤーの装着・セーブには触れない）
        internal static Dictionary<Cat, Att> Override;

        public static Att Equipped(int id, Cat cat)
        {
            if (Override != null) return Override.TryGetValue(cat, out var o) ? o : null;
            if (_equippedVersion != Version) { _equipped.Clear(); _equippedVersion = Version; }
            if (_equipped.TryGetValue((id, cat), out var known)) return known;
            var e = Get(id, false);
            Att att;
            if (e != null && e.Equipped.TryGetValue(cat.ToString(), out var v)) att = string.IsNullOrEmpty(v) ? null : Catalog.Get(v);
            else att = Catalog.For(id, cat).FirstOrDefault(a => Catalog.IsFactory(a, id));   // 最初から付いている部品
            if (att == null && cat == Cat.Stock && !Catalog.CanRemove(id, cat)) att = Catalog.For(id, cat).FirstOrDefault(a => Catalog.IsFactory(a, id));
            // この武器に無くなった部品（例：Double-12 のサイトは 2026-12-18 にやめた）は付けない
            if (att != null && !Catalog.Allowed(id, att)) att = Catalog.For(id, cat).FirstOrDefault(a => Catalog.IsFactory(a, id));   // 最初から付いている部品があればそれに戻す（ACE-31 のスコープ、2026-12-31）
            return _equipped[(id, cat)] = att;
        }

        public static int UnlockedCount(int id) => Catalog.CatsFor(id).Sum(c => Catalog.For(id, c).Count(a => Unlocked(id, a)));
        public static int TotalCount(int id) => Catalog.CatsFor(id).Sum(c => Catalog.For(id, c).Count);

        public static bool Unlock(int id, Att a)
        {
            if (a == null || !CanEdit || Unlocked(id, a)) return false;
            if (!Parts.Take(UnlockCost)) return false;
            Get(id, true).Unlocked.Add(a.Id);
            Save();
            Main.Log($"[store] unlocked {a.Id} for {Tracker.NameOf(id)} (parts left {Parts.Count()})");
            return true;
        }

        public static bool Equip(int id, Cat cat, Att a)
        {
            if (!CanEdit || (a != null && (!Unlocked(id, a) || a.Cat != cat)) || (a == null && !Catalog.CanRemove(id, cat))) return false;
            Get(id, true).Equipped[cat.ToString()] = a?.Id ?? "";
            Version++;
            Save();
            Main.Log($"[store] {Tracker.NameOf(id)} {cat} = {a?.Id ?? "none"}");
            return true;
        }

        // テスト用：今の状態をファイルに書く（保存と読み込みの確認）
        internal static void SaveForTest() => Save();

        // テスト用：部品を使わずに解放する・解放を戻す
        internal static void UnlockForTest(int id, string attId, bool on = true) { var u = Get(id, true).Unlocked; if (on) { if (!u.Contains(attId)) u.Add(attId); } else u.Remove(attId); }

        // テスト用：解放・部屋の確認なしで装着状態を決める（null = 最初の状態に戻す、"" = 外す）
        internal static void SetForTest(int id, Cat cat, string attId)
        {
            Version++;
            if (attId == null) Get(id, true).Equipped.Remove(cat.ToString());
            else Get(id, true).Equipped[cat.ToString()] = attId;
        }

        public static string Describe(int id) => string.Join(", ", Catalog.CatsFor(id).Select(c => $"{c}={Equipped(id, c)?.Id ?? "none"}"));
    }
}
