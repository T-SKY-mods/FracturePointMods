using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace FPModOption
{
    // ゲームのアップデート検知と、Mod の有効/無効状態の通知（すべての Mod で共通。Disabled ならどの Mod も何もしない）
    public static class GameVersion
    {
        public static string BuildGuid { get; private set; } = "?";
        public static bool Untested { get; private set; }
        public static string DisabledReason { get; private set; }
        public static bool Disabled => DisabledReason != null;
        public static bool Simulated { get; private set; }
        static bool _notified;

        // アップデートで一部の機能だけ動かなくなったもの（Mod 全体は動く）。画面に一度知らせる
        static readonly System.Collections.Generic.List<string> _degraded = new();
        static int _degradedNotified;
        public static System.Collections.Generic.IReadOnlyList<string> Degraded => _degraded;
        public static int DegradedNotified => _degradedNotified;

        public static void AddDegraded(string feature)
        {
            if (_degraded.Contains(feature)) return;
            _degraded.Add(feature);
            Core.Log("[version] FEATURE DISABLED: " + feature);
        }

        public static void Check()
        {
            try
            {
                var boot = Path.Combine(Application.dataPath, "boot.config");
                var line = File.ReadAllLines(boot).FirstOrDefault(l => l.StartsWith("build-guid="));
                BuildGuid = line?.Substring("build-guid=".Length).Trim() ?? "?";
            }
            catch (Exception e) { Core.Log("[version] read failed: " + e.Message); }

            Simulated = TestMode.Active && Environment.GetEnvironmentVariable("FP_SIM_UPDATE") == "1";   // テスト：ゲームが更新された直後のふりをする
            if (Simulated) { BuildGuid = "simulated-update"; Core.Log("[test] simulating a game update"); }
            Untested = BuildGuid != TestedVersion.BuildGuid;
            Core.Log($"[version] game build-guid={BuildGuid} tested={TestedVersion.BuildGuid} ({(Untested ? "UNTESTED" : "ok")})");
            try { BackupOnUpdate(); } catch (Exception e) { Core.Log("[version] backup failed: " + e.Message); }

        }

        // ゲームのビルドが前回と変わっていたら、どの Mod も書き込む前に、全 Mod の記録（UserData/FP*/ のすぐ下の json）をまとめて控える。
        //   UserData/FPModOption/update_backup/<日時>_<前のビルド>/<Mod>/…（新しい方から 10 回分だけ残す）
        const int KeepBackups = 10;
        static void BackupOnUpdate()
        {
            if (BuildGuid == "?") return;
            var seen = Path.Combine(Core.Dir, "last_game_build.txt"); var last = File.Exists(seen) ? File.ReadAllText(seen).Trim() : null; if (Simulated) last = "previous";
            if (last == BuildGuid) return;
            if (last != null)
            {
                var root = Path.Combine(Core.Dir, "update_backup"); var to = Path.Combine(root, $"{DateTime.Now:yyyyMMdd_HHmmss}_{(last.Length > 8 ? last[..8] : last)}"); int n = 0;
                foreach (var d in Directory.GetDirectories(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FP*"))
                    foreach (var f in Directory.GetFiles(d, "*.json"))
                    {
                        if (new FileInfo(f).Length > 4_000_000) continue;
                        var dst = Path.Combine(to, Path.GetFileName(d)); Directory.CreateDirectory(dst); File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true); n++;
                    }
                Core.Log($"[version] GAME UPDATED {last} -> {BuildGuid}: {n} mod save files backed up to {Path.GetFileName(to)}");
                foreach (var old in Directory.GetDirectories(root).OrderByDescending(x => Path.GetFileName(x), StringComparer.Ordinal).Skip(KeepBackups)) try { Directory.Delete(old, true); } catch { }
            }
            if (!Simulated) File.WriteAllText(seen, BuildGuid);
        }

        // compat.txt に後から分かったことを足す
        static readonly List<string> _notes = new();
        public static void Note(string s) { if (_notes.Contains(s)) return; _notes.Add(s); if (_reported) try { File.AppendAllLines(Path.Combine(Core.Dir, "compat.txt"), new[] { s }); } catch { } }
        // Mod がまるごと止まった（登録の失敗・例外）。必ず画面で知らせる
        public static void ModOff(string id, string why) { Core.Log($"[version] {id} OFF: {why}"); SafePatcher.Track(id, "whole mod", why); AddDegraded(id); }
        // 確認済みのビルドでも入らない差し替え（前からの既知）
        static readonly HashSet<string> KnownMissing = new() { "FPController.OnChangeWeapon", "FPController.OnNextWeapon", "FPController.OnCrouch", "FPSController.OnChangeWeapon", "FPSController.OnNextWeapon", "FPSController.OnCrouch" };
        static string ModName(string id, bool ja) { var m = Settings.Known.FirstOrDefault(x => x.Id == id); return m == null ? null : ja ? m.NameJa : m.NameEn; }

        // 全 Mod の準備が終わったら一度だけ、動かなくなった所を UserData/FPModOption/compat.txt に書く（更新の対応で最初に見るファイル）
        static bool _reported;
        public static void WriteReport()
        {
            if (_reported) return; _reported = true;
            // 初めてのビルド：使っている物が無くなっていないかを調べ、何かが入らなかった Mod の名前を画面でも知らせる
            if (Untested && !Disabled)
            {
                try { CompatScan.Run(); } catch (Exception e) { Core.Log("[compat] scan failed: " + e.Message); }
                foreach (var g in SafePatcher.Failed.Where(f => !KnownMissing.Contains(f.Name)).GroupBy(f => f.Mod)) if (ModName(g.Key, true) != null) AddDegraded(g.Key);
            }
            try
            {
                var l = new List<string>
                {
                    $"game build {BuildGuid} / mods checked with {TestedVersion.BuildGuid} (Steam {TestedVersion.SteamBuildId}): {(Untested ? "UNTESTED" : "same")}",
                    Disabled ? "ALL MODS OFF: " + DisabledReason : "mods on", $"game functions hooked: {SafePatcher.Installed}, not hooked: {SafePatcher.Failed.Count}",
                };
                l.AddRange(SafePatcher.Failed.Select(f => $"  {f.Mod}: {f.Name} ({f.Why})")); l.AddRange(_degraded.Select(d => "feature off: " + English(d))); l.AddRange(_notes);
                File.WriteAllLines(Path.Combine(Core.Dir, "compat.txt"), l); Core.Log("[compat] " + string.Join(" | ", l.Take(3)));
            }
            catch (Exception e) { Core.Log("[compat] report failed: " + e.Message); }
        }

        public static void Disable(string reason)
        {
            DisabledReason ??= reason;
            Core.Log("[version] ALL MODS DISABLED: " + reason);
        }

        // 停止した機能の名前（記録は日本語）を、日本語以外の言語では英語で出す
        static readonly Dictionary<string, string> EnglishNames = new()
        {
            ["武器庫カードキー"] = "armory keycard",
            ["マップ追加（モール）"] = "extra maps (mall)",
            ["エンドレスのボス部屋"] = "endless boss floors", ["サイト"] = "optics", ["ホロサイト"] = "holo sight",
            ["スライディングの調整"] = "slide changes", ["ハンドガンの動き"] = "handgun movement", ["売値の補正"] = "sell price", ["拾う時の性能表示"] = "stats on pickup",
            ["熟練度のキル計測"] = "mastery kill counting", ["熟練度画面"] = "mastery page", ["熟練度画面の Esc で戻る"] = "Esc on the mastery page",
            ["リロード速度"] = "reload speed", ["リロードの動き"] = "reload shortcuts", ["武器の性能の反映"] = "weapon stats", ["レアリティmod"] = "rarity mod", ["ヒットマーカー"] = "hit marker", ["射撃場のマネキン"] = "range mannequins", ["イーグルのダメージ補正"] = "Eagle damage fix",
            ["テスト用の模擬停止"] = "simulated failure (test)", ["保管庫・インベントリの性能表示"] = "stats popup on the stash / inventory screen",
        };

        static string English(string name)
        {
            if (ModName(name, false) is { } mn) return mn;
            if (EnglishNames.TryGetValue(name, out var en)) return en;
            if (name.StartsWith("サイト（")) return "optics (" + name.Substring(4).TrimEnd('）').Replace("、", ", ") + ")";   // 武器名はそのまま
            return name.Any(c => c >= 0x3040) ? "other features" : name;   // 英語名の無いもの（日本語のまま出さない）
        }

        // 拠点・ダンジョンに入ったら一度だけ画面に知らせる
        public static void NotifyIfNeeded(string scene)
        {
            if (!Disabled && _degradedNotified < _degraded.Count && scene != "MainMenu")
            {
                var dn = Refs.Inv?.NotificationsManager;
                if (dn != null)
                {
                    _degradedNotified = _degraded.Count;
                    var msg = Core.Ja
                        ? "MOD: ゲーム更新の影響で一部機能が停止中（" + string.Join("、", _degraded.Select(d => ModName(d, true) ?? d)) + "）"
                        : "MOD: some features are off after a game update (" + string.Join(", ", _degraded.Select(English)) + ")";
                    try { dn.NotifyWithColor(msg, new Color(1f, 0.6f, 0.2f)); } catch { }
                }
            }
            if (_notified || scene == "MainMenu" || (!Disabled && !Untested)) return;
            var nm = Refs.Inv?.NotificationsManager;
            if (nm == null) return;
            _notified = true;
            try
            {
                if (Disabled) nm.NotifyError(Core.Ja ? "MOD: ゲーム更新に未対応のため無効化中（バニラで動作）"
                                                                 : "MOD: turned off - not compatible with this game update (playing vanilla)");
                else nm.NotifyWithColor(Core.Ja ? "MOD: 未検証のゲームバージョンで動作中"
                                                           : "MOD: running on an untested game version", new Color(1f, 0.8f, 0.2f));
            }
            catch { }
        }
    }
}
