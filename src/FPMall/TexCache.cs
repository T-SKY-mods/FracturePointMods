using System;
using System.IO;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FPMall
{
    // 2026-12-16：画像の展開と圧縮し直しで、最初のランの開始が約 18 秒長かった → 変換した後の形を UserData/FPExtraMaps/texcache に保存して、次の起動からは読むだけにする。
    //   消しても作り直されるだけ。暗号化した素材（MallPack）は書き出さない決まりなので、呼ぶ側で対象から外す
    static class TexCache
    {
        const int Magic = 0x31435446, Version = 1;
        public static int Hits, Writes, Bad; public static long Bytes;
        static string _root; static bool _off = Environment.GetEnvironmentVariable("FP_MALL_NOTEXCACHE") == "1";
        static string Root { get { if (_root == null) { _root = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPExtraMaps", "texcache"); Directory.CreateDirectory(_root); } return _root; } }
        static string FileOf(string src, bool linear)
        {
            var fi = new FileInfo(src); ulong h = 1469598103934665603;
            foreach (var c in $"{src.Replace('\\', '/').ToLowerInvariant()}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}|{linear}|{Version}") h = unchecked((h ^ c) * 1099511628211);
            return Path.Combine(Root, h.ToString("x16") + ".bin");
        }
        public static Texture2D Load(string src, bool linear)
        {
            if (_off) return null;
            string f = null;
            try
            {
                Sweep();
                f = FileOf(src, linear); if (!File.Exists(f)) return null;
                var all = File.ReadAllBytes(f); if (all.Length < 28) throw new Exception("short file");
                int w = BitConverter.ToInt32(all, 4), hgt = BitConverter.ToInt32(all, 8), fmt = BitConverter.ToInt32(all, 12), mips = BitConverter.ToInt32(all, 16), len = BitConverter.ToInt32(all, 20);
                if (BitConverter.ToInt32(all, 0) != Magic || len != all.Length - 28 || Sum(all, 28) != BitConverter.ToUInt32(all, 24)) throw new Exception("bad header or data");
                var t = new Texture2D(w, hgt, (TextureFormat)fmt, mips, linear);
                var raw = new Il2CppStructArray<byte>(len); System.Runtime.InteropServices.Marshal.Copy(all, 28, IntPtr.Add(raw.Pointer, IntPtr.Size * 4), len);
                t.LoadRawTextureData(raw); Hits++; Bytes += len; return t;
            }
            catch (Exception e) { Bad++; if (Bad <= 3) Main.Log("[texcache] not used " + Path.GetFileName(src) + ": " + e.Message); try { if (f != null) File.Delete(f); } catch { } return null; }
        }
        // 素材を入れ替えると、前の素材のキャッシュが使われないまま残る（2026-12-27：0.8 GB）→ 起動ごとに 1 回、裏で、今の素材のどれにも当たらない物だけ消す
        static int _swept;
        static void Sweep()
        {
            if (System.Threading.Interlocked.Exchange(ref _swept, 1) != 0) return;
            Task.Run(() =>
            {
                try
                {
                    var models = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPExtraMaps", "models"); if (!Directory.Exists(models)) return;
                    var live = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in Directory.EnumerateFiles(models, "*.*", SearchOption.AllDirectories))
                        if (f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) { live.Add(Path.GetFileName(FileOf(f, true))); live.Add(Path.GetFileName(FileOf(f, false))); }
                    var have = Directory.GetFiles(Root, "*.bin"); int used = 0; foreach (var h in have) if (live.Contains(Path.GetFileName(h))) used++;
                    if (used == 0) return;   // 1 つも当たらないのは調べ方がおかしいとき。何も消さない
                    int n = 0; long size = 0;
                    foreach (var h in have) if (!live.Contains(Path.GetFileName(h))) { var z = new FileInfo(h).Length; try { File.Delete(h); n++; size += z; } catch { } }
                    if (n > 0) Main.Log($"[texcache] removed {n} files of replaced images ({size / 1000000} MB), kept {used}");
                }
                catch (Exception e) { Main.Log("[texcache] sweep: " + e.Message); }
            });
        }
        static uint Sum(byte[] a, int from) { uint h = 2166136261; for (int i = from; i + 4 <= a.Length; i += 4) h = unchecked((h ^ BitConverter.ToUInt32(a, i)) * 16777619); return h; }
        // 圧縮した後、読めなくする前に呼ぶ。書き込みは裏で（途中で切れても壊れたファイルを残さないよう、別名で書いてから名前を変える）
        public static void Store(string src, Texture2D t, bool linear)
        {
            if (_off) return;
            try
            {
                string f = FileOf(src, linear); int rn = (int)t.GetRawImageDataSize(); var rp = t.GetWritableImageData(0); if (rn <= 0 || rp == IntPtr.Zero) return; var raw = new byte[rn]; System.Runtime.InteropServices.Marshal.Copy(rp, raw, 0, rn); var all = new byte[raw.Length + 28];
                void I(int at, int v) => BitConverter.GetBytes(v).CopyTo(all, at);
                I(0, Magic); I(4, t.width); I(8, t.height); I(12, (int)t.format); I(16, t.mipmapCount); I(20, raw.Length); Buffer.BlockCopy(raw, 0, all, 28, raw.Length);
                Writes++;
                Task.Run(() => { try { BitConverter.GetBytes(Sum(all, 28)).CopyTo(all, 24); var tmp = f + ".tmp"; File.WriteAllBytes(tmp, all); File.Move(tmp, f, true); } catch { } });
            }
            catch (Exception e) { if (Bad++ < 3) Main.Log("[texcache] not stored: " + e.Message); }
        }
    }
}
