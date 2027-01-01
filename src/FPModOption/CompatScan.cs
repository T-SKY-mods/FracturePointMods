using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace FPModOption
{
    // 初めてのビルドでだけ：全 Mod の関数を起動時に一度用意してみて、使っているゲームの部品（関数・項目・型）が無くなっていないかを調べる。
    //   無いまま遊ぶと、その場面に来たときに初めて失敗する。先に分かれば compat.txt に名前が残る
    public static class CompatScan
    {
        static readonly Regex Skip = new("(Test|Probe|Lab|Audit|Prof|Check|Gallery|Sampler)");
        public static (int Methods, int Missing, double Ms) LastForTest;
        public static void Run()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0, bad = 0;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name is { } s && s.StartsWith("FP") && s != "FPNwTest" && !s.StartsWith("FPLeader")))
            {
                string mod = a.GetName().Name; Type[] types; try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); Miss(mod, "types", e.LoaderExceptions.FirstOrDefault(x => x != null)); }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters || Skip.IsMatch(t.FullName ?? "")) continue;
                    MethodInfo[] ms; try { ms = t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); } catch (Exception e) { Miss(mod, t.Name, e); continue; }
                    foreach (var m in ms)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null) continue; n++;
                        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); } catch (Exception e) { Miss(mod, $"{t.Name}.{m.Name}", e); }
                    }
                }
            }
            LastForTest = (n, bad, sw.Elapsed.TotalMilliseconds); Core.Log($"[compat] {n} mod functions checked in {sw.ElapsedMilliseconds} ms, {bad} use something the game no longer has");
            void Miss(string mod, string where, Exception e) { bad++; SafePatcher.Track(mod, where, (e?.Message ?? "?").Split('\n')[0].Trim()); }
        }
    }
}
