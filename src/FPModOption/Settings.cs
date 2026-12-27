using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MelonLoader;

namespace FPModOption
{
    // 設定画面の「MOD」タブに並べる Mod
    public sealed class ModEntry
    {
        public string Id, NameJa, NameEn, DescJa, DescEn;
        public string Parent;   // Mod の中の機能（親の Mod の下に並べる。親がオフなら機能もオフ）
        public string Dll;      // 別の Mod の DLL に入っている Mod（その DLL があれば入っている扱い）
        public bool OffAtFirst;   // 初めての起動ではオフ（自分でオンにする Mod）
        public string Name => Core.Ja ? NameJa : NameEn;
        public string Desc => Core.Ja ? DescJa : DescEn;
    }

    // Mod ごとのオン/オフ（UserData/FPModOption/settings.json）。
    //   切り替えはすぐ保存し、次の起動から反映する（起動中のオン/オフは起動時の値のまま）。
    //   初めての起動ではすべてオン（OffAtFirst の Mod だけオフ。自動テストではオン）。オフにしても各 Mod のデータ（ロール・熟練度・アタッチメント）は消さない
    public static class Settings
    {
        public static readonly ModEntry[] Known =
        {
            new() { Id = "FPRarity", NameJa = "レアリティmod", NameEn = "Rarity mod",
                    DescJa = "武器のレアリティ・武器熟練度・エンドレスのボスフロア。オンにすると、機能ごとにもオン/オフできる。",
                    DescEn = "Weapon rarity, weapon mastery and endless boss floors. When on, each feature can also be turned on or off." },
            new() { Id = "FPRarity.Rarity", Parent = "FPRarity", NameJa = "レアリティ", NameEn = "Rarity",
                    DescJa = "拾った武器にレアリティが付き、性能が変わる。オフの間はバニラの性能で、付いたレアリティはオンに戻すと戻る。",
                    DescEn = "Weapons you pick up get a rarity that changes their stats. While off, weapons use vanilla stats; their rarity comes back when turned on." },
            new() { Id = "FPRarity.Mastery", Parent = "FPRarity", NameJa = "武器熟練度", NameEn = "Weapon mastery",
                    DescJa = "敵を倒すと武器の熟練度が上がり、強化ポイントで武器を強くできる。オフの間はキルを数えず、強化も効かない。",
                    DescEn = "Kills level up your weapons and upgrade points make them stronger. While off, kills are not counted and upgrades do nothing." },
            new() { Id = "FPRarity.Boss", Parent = "FPRarity", NameJa = "ボスフロア", NameEn = "Boss floors",
                    DescJa = "エンドレスモードの階が、ときどきボス部屋になる。",
                    DescEn = "Endless mode floors are sometimes boss rooms." },
            new() { Id = "FPCustom", NameJa = "武器カスタマイズmod", NameEn = "Weapon customization mod",
                    DescJa = "壊れた武器部品でアタッチメントを解放し、保管庫で武器に付け外しできる。スライディングの調整も追加。",
                    DescEn = "Unlock attachments with broken weapon parts and fit them to your weapons at the stash. Also adds slide changes." },
            new() { Id = "FPNewWeapon", NameJa = "新武器mod", NameEn = "New weapon mod",
                    DescJa = "新しい武器を追加する（UNP45、Vityag、AR75、SG 552、FAMS、PM40）。店で買えて、床にも落ちている。オフの間は手持ちと保管庫から消えるが、オンに戻すと返る。",
                    DescEn = "Adds new weapons (UNP45, Vityag, AR75, SG 552, FAMS, PM40). Buy them in the shop or find them on the floor. While off they disappear from your hands and stash, and come back when turned on." },
            new() { Id = "FPSurvival", NameJa = "サバイバルモードmod", NameEn = "Survival mode mod",
                    DescJa = "エンドレス端末から、屋上で敵のウェーブを倒し続けるサバイバルモードを遊べる。途中でやめた回の預かり品は、オフにしても消えず、オンに戻して拠点に入ると返る。",
                    DescEn = "Play survival from the endless terminal: fight waves of enemies on the rooftop. Items kept from an unfinished run are not lost when turned off: turn it on and enter your room to get them back." },
            new() { Id = "FPBots", Dll = "FPSurvival", NameJa = "ボット戦mod", NameEn = "Bot match mod",
                    DescJa = "エンドレス端末から、屋上でボットとのチームデスマッチを遊べる。",
                    DescEn = "Play a team deathmatch against bots on the rooftop from the endless terminal." },
            new() { Id = "FPEndless", NameJa = "エンドレス調節mod", NameEn = "Endless tuning mod",
                    DescJa = "エンドレス端末に調節を追加する。敵の強さ・数・体力を上げるほど、武器と戦利品のレアリティが上がり、参加費も高くなる。",
                    DescEn = "Adds tuning to the endless terminal. The stronger, more numerous and tougher the enemies, the higher the rarity of weapons and loot, and the higher the entry fee." },
            new() { Id = "FPExtraMaps", NameJa = "マップ追加mod", NameEn = "Extra maps mod",
                    DescJa = "エンドレスモードに新しいマップを追加する（改装中の閉店したショッピングモール）。エンドレスの階がときどきこのマップになる。",
                    DescEn = "Adds a new map to endless mode (a closed shopping mall under renovation). Endless floors are sometimes this map." },
            new() { Id = "FPHitMarker", OffAtFirst = true, NameJa = "ヒットマーカーmod", NameEn = "Hit marker mod",
                    DescJa = "敵に弾が当たると、画面の中央に印を出す。頭は二重、倒すと赤、ダメージが減る腕や手は青。",
                    DescEn = "Shows a marker in the middle of the screen when your bullets hit an enemy. Double for headshots, red for kills, blue for arms and hands that take less damage." },
            new() { Id = "FPRange", NameJa = "射撃場マネキンmod", NameEn = "Range dummy mod",
                    DescJa = "拠点の射撃場の右側 3 レーンに、敵のマネキン（右から特殊部隊・美術館の警備・警備員）を置く。撃つと、当たった所の横にダメージが出る。",
                    DescEn = "Adds enemy mannequins to the three right lanes of the shooting range at your base (from the right: special forces, gallery security, office security). Shoot them to see the damage next to where you hit." },
            new() { Id = "FPOptimize", NameJa = "最適化mod", NameEn = "Optimization mod",
                    DescJa = "ゲームの動きは変えずに、無駄な処理を減らして動作を軽くする。",
                    DescEn = "Cuts wasted work to make the game run smoother without changing how it plays." },
        };

        static readonly (string from, string to)[] Renamed = { ("FPMall", "FPExtraMaps") };
        static string FilePath => Path.Combine(Core.Dir, "settings.json");
        static Dictionary<string, bool> _saved = new();     // 保存してある値（次の起動で使う）
        static readonly Dictionary<string, bool> _atStart = new();   // この起動で使っている値
        static readonly HashSet<string> _testOff = new();   // 自動テストで一時的にオフにする Mod（保存しない）

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    _saved = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(FilePath)) ?? new();
            }
            catch (Exception e) { Core.Log("[settings] read failed (all mods on): " + e.Message); _saved = new(); }
            // 名前を変えた Mod：前の名前で保存したスイッチを引き継ぐ（FPMall → FPExtraMaps、2026-12-14）
            foreach (var (from, to) in Renamed) if (_saved.TryGetValue(from, out var was)) { if (!_saved.ContainsKey(to)) _saved[to] = was; _saved.Remove(from); }
            foreach (var m in Known) _atStart[m.Id] = Wanted(m.Id);
            foreach (var id in TestMode.ModsOff) { _testOff.Add(id); _atStart[id] = false; }
            Core.Log("[settings] " + string.Join(", ", Known.Select(m => $"{m.Id}={(Enabled(m.Id) ? "on" : "off")}{(Installed(m.Id) ? "" : "(not installed)")}"))
                     + (_testOff.Count > 0 ? $" (test off: {string.Join(",", _testOff)})" : ""));
        }

        // この起動でその Mod（機能）を動かすか（すべての Mod が止まっているときは false。機能は親の Mod がオフならオフ）
        public static bool Enabled(string id)
        {
            if (GameVersion.Disabled) return false;
            var parent = Known.FirstOrDefault(m => m.Id == id)?.Parent;
            if (parent != null && !Enabled(parent)) return false;
            return _atStart.TryGetValue(id, out var on) ? on : OnAtFirst(id);
        }

        // 次の起動での値（タブのスイッチの状態）
        public static bool Wanted(string id) => _saved.TryGetValue(id, out var on) ? on : OnAtFirst(id);

        // まだ切り替えていない Mod の値
        public static bool OnAtFirst(string id) => TestMode.Active || OnAtFirstForPlayers(id);
        public static bool OnAtFirstForPlayers(string id) => Known.FirstOrDefault(m => m.Id == id)?.OffAtFirst != true;

        public static void Set(string id, bool on)
        {
            _saved[id] = on;
            Save();
            Core.Log($"[settings] {id} -> {(on ? "on" : "off")} (after restart)");
        }

        // 起動し直すと変わるものがあるか
        public static bool RestartNeeded => Known.Any(m => !_testOff.Contains(m.Id) && Wanted(m.Id) != _atStart[m.Id]);

        // Mods フォルダに入っているか
        public static bool Installed(string id)
        {
            var e = Known.FirstOrDefault(m => m.Id == id);
            if (e?.Parent != null) return Installed(e.Parent);
            if (e?.Dll != null) return Installed(e.Dll);
            foreach (var m in MelonMod.RegisteredMelons) if (m.Info.Name == id) return true;
            if (TestMode.Active && TestMode.FakeInstalled.Contains(id)) return true;
            return false;
        }

        public static void Save()
        {
            try
            {
                var all = new Dictionary<string, bool>();
                foreach (var m in Known) all[m.Id] = Wanted(m.Id);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) { Core.Log("[settings] save failed: " + e.Message); }
        }
    }
}
