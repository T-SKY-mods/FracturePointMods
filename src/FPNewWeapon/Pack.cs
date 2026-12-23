using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using FPModOption;

namespace FPNewWeapon
{
    // 新武器の模型（有料アセット KK Models が元）。暗号化して DLL に埋め込み、メモリの中だけで戻す（FPCustom の KkPack と同じ方式）
    //   鍵（KkKey.private.cs）と中身は配布のソースに入れない → 公開のソースから作った DLL では新武器が出ない
    static partial class KkPack
    {
        public static bool Load()
        {
#if KKPACK
            using var s = typeof(KkPack).Assembly.GetManifestResourceStream("FPNewWeapon.pack.bin");
            if (s == null) return false;
            var all = new byte[s.Length]; int got = 0; while (got < all.Length) { int k = s.Read(all, got, all.Length - got); if (k <= 0) break; got += k; }
            byte[] packed;
            using (var aes = Aes.Create())
            {
                aes.Key = Key(); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                var iv = new byte[16]; Array.Copy(all, iv, 16); aes.IV = iv;
                packed = aes.CreateDecryptor().TransformFinalBlock(all, 16, all.Length - 16);
            }
            using var ds = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var br = new BinaryReader(ds, System.Text.Encoding.UTF8);
            if (new string(br.ReadChars(4)) != "KKP1") return false;
            int n = br.ReadInt32();
            for (int i = 0; i < n; i++) { string name = br.ReadString(); int len = br.ReadInt32(); ModelLoader.AddPacked(name, br.ReadBytes(len)); }
            return n > 0;
#else
            return false;
#endif
        }
    }
}
