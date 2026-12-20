using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;

using FPModOption;

namespace FPRarity
{
    // 保管庫の武器を並べる（2026-12-20 ユーザー指定）：名前の昇順 → レアリティの低い順 → 入れた順（安定な並べ替え）。
    //   ゲームは保管庫の一覧を saveData.Weapons の順に作るので、そのリスト自体を並べ替える（セーブもこの順になる）。
    //   レアリティの記録（Tracker.Stash）は並び順でゲームのリストと対応しているので、必ず同じ順に並べ替える。
    //   並べ替えるのは一覧を作り直す直前（SaveBag.UpdateUI の前）だけ。武器を入れたときはゲームが末尾に足した直後なので、
    //   作りかけの一覧（非同期）を壊す心配はバニラの追加と同じ。すでに並んでいれば何もしない。
    public static class StashSort
    {
        static bool _loggedSkip;

        public static void Apply(SaveBag bag)
        {
            if (CoopGuard.Off || bag == null) return;
            var list = bag.saveData?.Weapons;
            if (list == null || list.Count < 2) return;

            int n = list.Count;
            // 武器を入れた直後（MoveWeaponToStash の中）は、記録の突き合わせを先に済ませて、入れた武器のレアリティも分かるようにする
            //   （後で EndMoveToStash が同じ突き合わせをもう一度するが、揃っていれば何もしない）
            if (Tracker.Outgoing == Tracker.Dest.Stash && Tracker.Stash.Count < n)
            {
                Tracker.ReconcileHeld("stash sort");
                // 入れた武器のロールが手持ちから外れたのを確かめてから（無いまま突き合わせると、レアリティの無い武器として記録してしまう）
                if (Tracker.PendingToStash >= n - Tracker.Stash.Count) Tracker.ReconcileStash("stash sort");
            }
            var entries = new WeaponStashEntry[n];
            var keys = new string[n];
            for (int i = 0; i < n; i++)
            {
                entries[i] = list[i];
                keys[i] = entries[i] == null ? "\uffff" : Key(Tracker.NameOf(entries[i].weaponId));
            }
            // レアリティの記録が揃っていないと並べ替えない（並べ替えると記録と武器の対応がずれる）
            var rolls = Tracker.Stash;
            bool aligned = rolls.Count == n;
            for (int i = 0; aligned && i < n; i++) aligned = entries[i] != null && rolls[i].WeaponId == entries[i].weaponId;
            if (!aligned)
            {
                if (!_loggedSkip) { _loggedSkip = true; Main.Log($"[stashsort] skipped: rarity records ({rolls.Count}) do not match the stash ({n})"); }
                return;
            }
            // 安定な並べ替え：名前 → レアリティ（低い順。レアリティmod の機能がオフならバニラのレアリティ）→ 元の順＝入れた順
            var tiers = new int[n];
            for (int i = 0; i < n; i++) tiers[i] = (int)(Features.View(rolls[i])?.Tier ?? Tier.Common);
            var order = Enumerable.Range(0, n).OrderBy(i => keys[i], NameComparer.Instance).ThenBy(i => tiers[i]).ThenBy(i => i).ToArray();
            bool sorted = true;
            for (int i = 0; i < n; i++) if (order[i] != i) { sorted = false; break; }
            if (sorted) return;

            list.Clear();
            var next = new List<WeaponRoll>(n);
            foreach (var i in order) { list.Add(entries[i]); next.Add(rolls[i]); }
            Tracker.Stash = next;
            Main.Log($"[stashsort] sorted {n} weapons by name");
        }

        // テスト用：今のゲームのリストが名前順か、レアリティの記録と揃っているか
        public static string Problems(SaveBag bag)
        {
            var list = bag?.saveData?.Weapons;
            if (list == null) return "no stash";
            var errs = new List<string>();
            for (int i = 1; i < list.Count; i++)
            {
                int c = NameComparer.Instance.Compare(Key(Tracker.NameOf(list[i - 1].weaponId)), Key(Tracker.NameOf(list[i].weaponId)));
                if (c > 0) errs.Add($"#{i - 1} {Tracker.NameOf(list[i - 1].weaponId)} > #{i} {Tracker.NameOf(list[i].weaponId)}");
                else if (c == 0 && i < Tracker.Stash.Count && Features.View(Tracker.Stash[i - 1]).Tier > Features.View(Tracker.Stash[i]).Tier)
                    errs.Add($"#{i - 1} {Tracker.NameOf(list[i].weaponId)} {Features.View(Tracker.Stash[i - 1]).Tier} before {Features.View(Tracker.Stash[i]).Tier}");
            }
            if (Tracker.Stash.Count != list.Count) errs.Add($"records {Tracker.Stash.Count} != stash {list.Count}");
            for (int i = 0; i < list.Count && i < Tracker.Stash.Count; i++)
                if (Tracker.Stash[i].WeaponId != list[i].weaponId) { errs.Add($"#{i} record {Tracker.Stash[i].WeaponId} != stash {list[i].weaponId}"); break; }
            return string.Join("; ", errs);
        }

        // 並べるときの名前：前後の空白と、先頭の記号（"Beater" の引用符など）を除く
        static string Key(string name)
        {
            var s = (name ?? "").Trim();
            int k = 0;
            while (k < s.Length && !char.IsLetterOrDigit(s[k])) k++;
            return s.Substring(k);
        }

        // 大文字小文字を区別せず、数字の並びは数として比べる（Hunter-12 < Hunter-32、SR-3 < SR-20）
        sealed class NameComparer : IComparer<string>
        {
            public static readonly NameComparer Instance = new();
            public int Compare(string a, string b)
            {
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                    {
                        int si = i, sj = j;
                        while (i < a.Length && char.IsDigit(a[i])) i++;
                        while (j < b.Length && char.IsDigit(b[j])) j++;
                        var da = a.Substring(si, i - si).TrimStart('0');
                        var db = b.Substring(sj, j - sj).TrimStart('0');
                        if (da.Length != db.Length) return da.Length.CompareTo(db.Length);
                        int c = string.CompareOrdinal(da, db);
                        if (c != 0) return c;
                        continue;
                    }
                    int d = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (d != 0) return d;
                    i++; j++;
                }
                return (a.Length - i).CompareTo(b.Length - j);
            }
        }
    }
}
