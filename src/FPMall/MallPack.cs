using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace FPMall
{
    // 再配布できない無料素材（Fab の Megascans・Unity Asset Store の無料素材）：暗号化して DLL に埋め込む（tools\pack_mall.ps1）。
    //   起動時にメモリの中で戻して Lib に渡す。模型・画像のファイルはどこにも書き出さない。
    //   鍵（MallKey.private.cs）と元の素材（assets\mall\restricted）は配布のソース・GitHub に入れない
    //   → 鍵の無いビルドでは "ms_" の部品が無く、置き換えの次の候補（CC0・ゲームの小物）になる
    static partial class MallPack
    {
        const string Resource = "FPMall.mallpack.bin";
        public static int Loaded { get; private set; }

        public static void Load()
        {
#if MALLPACK
            if (Loaded > 0) return;
            try
            {
                using var s = typeof(MallPack).Assembly.GetManifestResourceStream(Resource);
                if (s == null) { Main.Log("[mallpack] not embedded"); return; }
                var all = new byte[s.Length]; int got = 0; while (got < all.Length) { int r = s.Read(all, got, all.Length - got); if (r <= 0) break; got += r; }
                byte[] packed;
                using (var aes = Aes.Create())
                {
                    aes.Key = Key(); aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                    var iv = new byte[16]; Array.Copy(all, iv, 16); aes.IV = iv;
                    packed = aes.CreateDecryptor().TransformFinalBlock(all, 16, all.Length - 16);
                }
                using var ds = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
                using var br = new BinaryReader(ds, System.Text.Encoding.UTF8);
                if (new string(br.ReadChars(4)) != "FMP1") { Main.Log("[mallpack] bad data"); return; }
                int n = br.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    string name = br.ReadString(); int len = br.ReadInt32();
                    Lib.AddPacked(name, br.ReadBytes(len));
                }
                Loaded = n;
                Main.Log($"[mallpack] {n} files in memory");
            }
            catch (Exception e) { Main.Log("[mallpack] failed: " + e.Message); }
#else
            Main.Log("[mallpack] this build has no packed assets (CC0 and game props are used instead)");
#endif
        }
    }
}
