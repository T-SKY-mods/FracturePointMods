using System;
using System.Collections.Generic;
using System.IO;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // 新武器の銃声：近い種類の弾の武器の音をゲームの中で読み、加工して別の音にする（音声ファイルは持たない）。
    //   高さを変える → 低音を足して高音の角を丸める → 胴鳴り（合成）とボルトの金属音（合成）を重ねる → 元の音量に合わせる。
    //   メニューにいる間に 1 フレームに 1 つずつ作る。読めなければ元の音のまま
    public static class FireSound
    {
        public sealed class Tone { public float Pitch, Low, Thump, ThumpHz, Cut, Clack1, Clack2, Clack; public int Seed, From = -1; }   // From＝元の音の武器（-1 は同じ弾の武器）
        sealed class Job { public Gun G; public Il2CppSystem.Collections.Generic.List<AudioClip> List, Src; public int I, Wait, Made; public string Report = ""; }
        static readonly List<Job> _jobs = new(); static int _at;
        public static int Made, Total; public static bool Done => _at >= _jobs.Count;

        public static void Add(Gun g, DemoWeapon w, DemoWeapon like)
        {
            var src = like.fireClips; if (src == null) return;
            var j = new Job { G = g, Src = src, List = new() }; for (int i = 0; i < src.Count; i++) { j.List.Add(src[i]); if (src[i] != null && src[i].loadState == AudioDataLoadState.Unloaded) src[i].LoadAudioData(); }
            w.fireClips = j.List; Total += src.Count; _jobs.Add(j);
        }

        // 1 つ作ったら true
        public static bool Tick()
        {
            if (Done) return false; var j = _jobs[_at];
            if (j.I >= j.Src.Count) { _at++; Core.Log($"[nw] fire sound {j.G.Name}: {j.Made}/{j.Src.Count} made{j.Report}"); return false; }
            var c = j.Src[j.I]; if (c != null && c.loadState == AudioDataLoadState.Loading && j.Wait++ < 600) return false;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); int ch = c.channels, hz = c.frequency; var d = ReloadSound.Read(c);
                if (d == null) j.Report += $" | {c.name}: can't be read ({c.loadType}, {c.loadState})";
                else
                {
                    var o = ReloadSound.Make(j.G.Prefix + "_fire" + (j.I + 1), Shape(d, ch, hz, j.I, j.G.Tone), ch, hz);
                    if (o != null) { j.List[j.I] = o; j.Made++; Made++; j.Report += $" | {c.name} {c.length:0.00}s -> {o.length:0.00}s {sw.Elapsed.TotalMilliseconds:0} ms"; }
                }
            }
            catch (Exception e) { j.Report += " | " + e.Message; }
            j.I++; return true;
        }

        static float[] Shape(float[] s, int ch, int hz, int k, Tone o)
        {
            float ratio = o.Pitch + 0.012f * (k % 4 - 1.5f); int n = s.Length / ch, m = (int)(n / ratio); var d = new float[m * ch]; var rnd = new System.Random(o.Seed + k);
            float peak = 0f; foreach (var x in s) peak = MathF.Max(peak, MathF.Abs(x)); if (peak <= 0f) return s;
            int on = 0; while (on < n - 1 && MathF.Abs(s[on * ch]) < peak * 0.15f) on++;
            int at = (int)(on / ratio);
            // 金属音：ボルトが下がりきる・戻る（連射の 1 周の中）
            var clack = new float[m]; foreach (var (t, g, f1, f2) in new[] { (o.Clack1, 0.10f * o.Clack, 2300f, 3900f), (o.Clack2, 0.13f * o.Clack, 1750f, 3100f) })
            {
                int a = at + (int)((t + 0.0015f * (float)rnd.NextDouble()) * hz); float p1 = (float)rnd.NextDouble() * 6f;
                for (int i = 0; i < hz * 0.05f && a + i < m; i++) { float u = i / (float)hz, e = MathF.Exp(-u / 0.007f) * MathF.Min(1f, u / 0.0004f); clack[a + i] += g * peak * e * (0.45f * MathF.Sin(6.2832f * f1 * u + p1) + 0.3f * MathF.Sin(6.2832f * f2 * u) + 0.5f * ((float)rnd.NextDouble() * 2f - 1f)); }
            }
            for (int c = 0; c < ch; c++)
            {
                float lo = 0f, hi = 0f, md = 0f, kl = 1f - MathF.Exp(-6.2832f * 170f / hz), kh = 1f - MathF.Exp(-6.2832f * o.Cut / hz), km = 1f - MathF.Exp(-6.2832f * 1500f / hz);
                for (int i = 0; i < m; i++)
                {
                    float p = i * ratio; int j = Math.Min((int)p, n - 1), j1 = Math.Min(j + 1, n - 1), j0 = Math.Max(j - 1, 0), j2 = Math.Min(j + 2, n - 1); float t = p - j;
                    float a = s[j0 * ch + c], b = s[j * ch + c], e = s[j1 * ch + c], f = s[j2 * ch + c];
                    float x = b + 0.5f * t * (e - a + t * (2f * a - 5f * b + 4f * e - f + t * (3f * (b - e) + f - a)));
                    lo += kl * (x - lo); hi += kh * (x - hi); md += km * (x - md);
                    float y = hi + 0.45f * (x - hi) + o.Low * lo - 0.12f * (md - lo);
                    float u = (i - at) / (float)hz; if (u >= 0f && u < 0.35f) y += o.Thump * peak * MathF.Exp(-u / 0.055f) * MathF.Min(1f, u / 0.002f) * MathF.Sin(6.2832f * (o.ThumpHz * u + 62f * 0.03f * (1f - MathF.Exp(-u / 0.03f))));
                    d[i * ch + c] = MathF.Tanh(1.25f * (y + clack[i]) / peak);
                }
            }
            // 撃った直後 0.15 秒の大きさを元の音にそろえる。最大値も元を超えない
            double Rms(float[] q, int from) { double v = 0; int z = 0; for (int i = from * ch; i < Math.Min(q.Length, (from + hz * 15 / 100) * ch); i++) { v += q[i] * q[i]; z++; } return Math.Sqrt(v / Math.Max(1, z)); }
            float gain = (float)(Rms(s, on) / Math.Max(1e-6, Rms(d, at))), pk = 0f; foreach (var x in d) pk = MathF.Max(pk, MathF.Abs(x)); gain = MathF.Min(gain, peak / pk);
            int fade = Math.Min(m, hz / 25); for (int i = 0; i < m; i++) { float g = gain * MathF.Min(1f, (m - i) / (float)fade); for (int c = 0; c < ch; c++) d[i * ch + c] *= g; }
            return d;
        }

        // 確認用：元の音と作った音を wav に書き出す（手元だけ）
        public static void Dump(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var j in _jobs) for (int i = 0; i < j.Src.Count; i++) foreach (var (c, n) in new[] { (j.Src[i], j.G.Key + "_orig"), (j.List[i], j.G.Key) })
            {
                var d = ReloadSound.Read(c); if (d == null) continue; using var w = new BinaryWriter(File.Create(Path.Combine(dir, $"{n}_{i + 1}.wav"))); int by = d.Length * 2;
                w.Write("RIFF"u8.ToArray()); w.Write(36 + by); w.Write("WAVEfmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)c.channels); w.Write(c.frequency); w.Write(c.frequency * c.channels * 2); w.Write((short)(c.channels * 2)); w.Write((short)16); w.Write("data"u8.ToArray()); w.Write(by);
                foreach (var x in d) w.Write((short)(Math.Clamp(x, -1f, 1f) * 32767f));
            }
        }
    }
}
