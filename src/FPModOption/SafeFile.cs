using System;
using System.IO;
using System.Threading;

namespace FPModOption
{
    // Mod の記録（JSON）の読み書き。1 つ前の控え（.bak）を残し、壊れていたら自動で戻す（2027-01-01）。
    //   保存：別の名前に書いてから、名前の付け替えで入れ替える（途中で止まっても、元のファイルは半端にならない）。
    //   控え：入れ替えられる方が 30 秒より前に書かれた物のときだけ、それを控えにする（確実にディスクに書き終わった物だけを残す。続けて保存している間は前の控えのまま）。
    //   付け替えだけなので、プレイ中の保存は重くならない（ディスクへの書き込み待ちはしない）。
    public static class SafeFile
    {
        const double SettledSeconds = 30;
        static string Bak(string path) => path + ".bak";

        public static void Save(string path, string text)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalSeconds > SettledSeconds)
            {
                try { File.Replace(tmp, path, Bak(path), true); return; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is PlatformNotSupportedException)
                {
                    if (!File.Exists(tmp)) File.WriteAllText(tmp, text);
                    if (File.Exists(path)) File.Copy(path, Bak(path), true);
                }
            }
            File.Move(tmp, path, true);
        }

        // 無ければ null（初めて）。壊れていたら、壊れた物を .broken_日時 に残して控えから読む。控えも読めなければ null
        public static T Load<T>(string path, Func<string, T> parse, Action<string> log) where T : class
        {
            if (!File.Exists(path)) return null;
            if (Try(path, parse, log, out var v)) return v;
            try { File.Move(path, path + $".broken_{DateTime.Now:yyyyMMdd_HHmmss}", true); } catch (Exception e) { log("could not keep the broken file: " + e.Message); }
            if (!File.Exists(Bak(path)) || !Try(Bak(path), parse, log, out v)) { log(Path.GetFileName(path) + " could not be read and there is no good copy: starting empty"); return null; }
            try { File.Copy(Bak(path), path, true); } catch (Exception e) { log("could not put the copy back: " + e.Message); }
            log($"RESTORED {Path.GetFileName(path)} from the copy of {File.GetLastWriteTime(Bak(path)):yyyy-MM-dd HH:mm:ss}");
            return v;
        }

        static bool Try<T>(string path, Func<string, T> parse, Action<string> log, out T v) where T : class
        {
            v = null;
            for (int i = 0; ; i++)
                try { v = parse(File.ReadAllText(path)); if (v == null) log(Path.GetFileName(path) + " is empty"); return v != null; }
                catch (IOException e) when (i < 4) { log($"{Path.GetFileName(path)} is in use, trying again: {e.Message}"); Thread.Sleep(50); }   // ウイルス対策などが開いているとき
                catch (Exception e) { log($"{Path.GetFileName(path)} is broken: {e.Message}"); return false; }
        }
    }
}
