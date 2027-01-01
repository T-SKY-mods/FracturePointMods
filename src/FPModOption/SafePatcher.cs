using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace FPModOption
{
    // Harmony パッチの登録。IL2CPP 特有の「同一実体に畳まれた関数」を避けて安全に差し替える
    public static class SafePatcher
    {
        static Dictionary<IntPtr, int> _ptrCount;

        // 入らなかった差し替え（Mod・関数・理由）。GameVersion.WriteReport が compat.txt に書く
        public static readonly List<(string Mod, string Name, string Why)> Failed = new();
        public static int Installed;
        public static void Track(string mod, string name, string why) { if (!Failed.Contains((mod, name, why))) Failed.Add((mod, name, why)); }

        // 関数の本体（機械語）が読んでいる小数の定数を、出てくる順に返す。op：0x10 = 読む、0x59 = 掛ける。
        //   ゲームの更新で置き場所が変わっても、使っている関数から探せる
        public static List<float> CodeFloats(Type type, string method, byte op, int max = 0x2000)
        {
            var l = new List<float>();
            var m = AccessTools.Method(type, method); if (m == null) return l;
            var field = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            var p = field == null ? IntPtr.Zero : ReadNativePtr(field); if (p == IntPtr.Zero) return l;
            var mod = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>().FirstOrDefault(x => string.Equals(x.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase));
            if (mod == null) return l;
            long lo = mod.BaseAddress.ToInt64(), hi = lo + mod.ModuleMemorySize, at = p.ToInt64(); if (at < lo || at + max + 8 > hi) return l;
            var b = new byte[max]; System.Runtime.InteropServices.Marshal.Copy(p, b, 0, max);
            for (int i = 0; i + 8 <= max; i++)
            {
                if (i > 32 && b[i] == 0xCC && b[i + 1] == 0xCC && b[i + 2] == 0xCC) break;   // 関数の終わり（詰め物）
                if (b[i] != 0xF3 || b[i + 1] != 0x0F || b[i + 2] != op || (b[i + 3] & 0xC7) != 0x05) continue;
                long t = at + i + 8 + BitConverter.ToInt32(b, i + 4); if (t < lo || t + 4 > hi) continue;
                l.Add(BitConverter.Int32BitsToSingle(System.Runtime.InteropServices.Marshal.ReadInt32(new IntPtr(t)))); i += 7;
            }
            return l;
        }

        static void BuildIndex()
        {
            _ptrCount = new Dictionary<IntPtr, int>();
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()
                         .Where(a => a.GetName().Name is "Assembly-CSharp" or "Il2CppFPLeaderboard.Client")) Index(a, _ptrCount);
        }
        static void Index(Assembly a, Dictionary<IntPtr, int> to)
        {
            {
                Type[] types;
                try { types = a.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                {
                    FieldInfo[] fields;
                    try { fields = t.GetFields(BindingFlags.Static | BindingFlags.NonPublic); } catch { continue; }
                    foreach (var f in fields)
                    {
                        if (!f.Name.StartsWith("NativeMethodInfoPtr_") || f.FieldType != typeof(IntPtr)) continue;
                        var p = ReadNativePtr(f);
                        if (p != IntPtr.Zero) to[p] = to.TryGetValue(p, out var c) ? c + 1 : 1;
                    }
                }
            }
        }

        static IntPtr ReadNativePtr(FieldInfo f)
        {
            try
            {
                var info = (IntPtr)f.GetValue(null);
                return info == IntPtr.Zero ? IntPtr.Zero : System.Runtime.InteropServices.Marshal.ReadIntPtr(info);
            }
            catch { return IntPtr.Zero; }
        }

        // 差し替えの前処理・後処理を自分で用意する所（優先度つき等）のための安全な入口。関数が無い・例外は false。
        //   初めてのビルドでは、ほかの関数と本体を共有しているもの（差し替えると無関係な処理まで変わって落ちる）も入れない
        static readonly HashSet<string> _indexed = new() { "Assembly-CSharp", "Il2CppFPLeaderboard.Client" }; static readonly Dictionary<IntPtr, int> _more = new();
        public static bool Raw(HarmonyLib.Harmony h, MethodBase m, HarmonyMethod pre, HarmonyMethod post, string mod, string name)
        {
            if (m == null) { Core.Log($"[patch] NOT FOUND {name}"); Track(mod, name, "not found"); return false; }
            try
            {
                if (GameVersion.Untested)
                {
                    if (_ptrCount == null) BuildIndex();
                    var a = m.DeclaringType.Assembly; if (_indexed.Add(a.GetName().Name)) Index(a, _more);
                    var f = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m); var p = f == null ? IntPtr.Zero : ReadNativePtr(f);
                    if (f != null && p == IntPtr.Zero) { Core.Log($"[patch] no native ptr {name}"); Track(mod, name, "no native code"); return false; }
                    if (p != IntPtr.Zero && Math.Max(_ptrCount.GetValueOrDefault(p), _more.GetValueOrDefault(p)) > 1) { Core.Log($"[patch] SHARED native body, skipped {name}"); Track(mod, name, "shared code"); return false; }
                }
                h.Patch(m, pre, post); Installed++; return true;
            }
            catch (Exception e) { Core.Log($"[patch] FAIL {name}: {e}"); Track(mod, name, e.GetType().Name); return false; }
        }

        // 調査用：差し替え可能か（共有実体でないか）を文字列で返す
        public static string Describe(Type type, string method)
        {
            if (_ptrCount == null) BuildIndex();
            var m = AccessTools.Method(type, method);
            if (m == null) return "NOT FOUND";
            var field = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            var ptr = field == null ? IntPtr.Zero : ReadNativePtr(field);
            if (ptr == IntPtr.Zero) return "no native ptr";
            _ptrCount.TryGetValue(ptr, out var cnt);
            return cnt > 1 ? $"SHARED x{cnt} @0x{ptr.ToInt64():X}" : $"unique @0x{ptr.ToInt64():X}";
        }

        // 成功したら true。共有実体・未発見なら false（ログに理由を残す）
        public static bool Patch(HarmonyLib.Harmony h, Type type, string method, Type[] args,
                                 string prefix = null, string postfix = null, Type patchClass = null, bool gate = true)
        {
            if (_ptrCount == null) BuildIndex();
            var name = $"{type.Name}.{method}"; var who = patchClass?.Assembly.GetName().Name ?? "?";
            var m = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
            if (m == null) { Core.Log($"[patch] NOT FOUND {name}"); Track(who, name, "not found"); return false; }

            var field = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            var ptr = field == null ? IntPtr.Zero : ReadNativePtr(field);
            if (ptr == IntPtr.Zero) { Core.Log($"[patch] no native ptr {name}"); Track(who, name, "no native code"); return false; }
            if (_ptrCount.TryGetValue(ptr, out var cnt) && cnt > 1)
            {
                Core.Log($"[patch] SHARED native body, skipped {name} @0x{ptr.ToInt64():X} (x{cnt})");
                Track(who, name, "shared code");
                return false;
            }

            if (patchClass == null) { Core.Log($"[patch] no patch class for {name}"); return false; }
            // co-op の間は中身を呼ばない（CoopGuard.Wrap）。リーダーボード送信の停止など co-op でも続けるものは gate: false
            HarmonyMethod Hm(string n) => n == null ? null : new HarmonyMethod(gate ? CoopGuard.Wrap(AccessTools.Method(patchClass, n)) : AccessTools.Method(patchClass, n));
            try
            {
                h.Patch(m, Hm(prefix), Hm(postfix));
                Core.Log($"[patch] ok {name}"); Installed++;
                return true;
            }
            catch (Exception e)
            {
                Core.Log($"[patch] FAIL {name}: {e}"); Track(who, name, e.GetType().Name);
                return false;
            }
        }
    }
}
