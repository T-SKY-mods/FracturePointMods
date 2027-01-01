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
        public sealed class Tone { public float Pitch, Low, Thump, ThumpHz, Cut, Clack1, Clack2, Clack; public int Seed, From = -1;
            // 重ねる作り方（PM40）：本編の 2 丁の銃声（From と With）だけを、削って・低くして・余韻を切って重ねる。合成の音は使わない
            public int With = -1; public Layer[] Mix; public float Len = 0.9f, Loud /* 撃った直後 0.15 秒の大きさ。0＝From の録音に合わせる */; }   // From＝元の音の武器（-1 は同じ弾の武器）
        // Src 0＝From・1＝With、Gain＝大きさ、Lo〜Hi＝残す高さ（0 は切らない）、At＝置く時刻、A〜B＝使う区間（発射から秒）、Hold の後 Tau で Floor まで下げる
        public sealed class Layer { public int Src; public float Gain, Pitch, Lo, Hi, At, A, B = 9f, Hold, Tau, Floor = 1f; }
        sealed class Job { public Gun G; public Il2CppSystem.Collections.Generic.List<AudioClip> List, Src, Src2; public int I, Wait, Made; public string Report = ""; }
        static readonly List<Job> _jobs = new(); static int _at;
        public static int Made, Total; public static bool Done => _at >= _jobs.Count;

        public static void Add(Gun g, DemoWeapon w, DemoWeapon like, DemoWeapon with)
        {
            var src = like.fireClips; if (src == null) return;
            var j = new Job { G = g, Src = src, Src2 = with?.fireClips, List = new() }; for (int i = 0; i < src.Count; i++) { j.List.Add(src[i]); if (src[i] != null && src[i].loadState == AudioDataLoadState.Unloaded) src[i].LoadAudioData(); }
            for (int i = 0; i < (j.Src2?.Count ?? 0); i++) if (j.Src2[i] != null && j.Src2[i].loadState == AudioDataLoadState.Unloaded) j.Src2[i].LoadAudioData();
            w.fireClips = j.List; Total += src.Count; _jobs.Add(j);
        }

        // 1 つ作ったら true
        public static bool Tick()
        {
            if (Done) return false; var j = _jobs[_at];
            if (j.I >= j.Src.Count) { _at++; Core.Log($"[nw] fire sound {j.G.Name}: {j.Made}/{j.Src.Count} made{j.Report}"); return false; }
            var c = j.Src[j.I]; var c2 = j.G.Tone.Mix != null && j.Src2?.Count > 0 ? j.Src2[j.I % j.Src2.Count] : null;
            if ((c != null && c.loadState == AudioDataLoadState.Loading || c2 != null && c2.loadState == AudioDataLoadState.Loading) && j.Wait++ < 600) return false;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); int ch = c.channels, hz = c.frequency; var d = ReloadSound.Read(c); var d2 = c2 != null ? ReloadSound.Read(c2) : null;
                if (d == null || j.G.Tone.Mix != null && d2 == null) j.Report += $" | {c.name}: can't be read ({c.loadType}, {c.loadState})";
                else
                {
                    var o = ReloadSound.Make(j.G.Prefix + "_fire" + (j.I + 1), j.G.Tone.Mix != null ? Blend(d, ch, hz, d2, c2.channels, c2.frequency, j.I, j.G.Tone) : Shape(d, ch, hz, j.I, j.G.Tone), ch, hz);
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
            var clack = new float[m]; foreach (var (t, g, f1, f2, tau, noise) in new[] { (o.Clack1, 0.10f * o.Clack, 2300f, 3900f, 0.007f, 0.5f), (o.Clack2, 0.13f * o.Clack, 1750f, 3100f, 0.007f, 0.5f) })
            {
                int a = at + (int)((t + 0.0015f * (float)rnd.NextDouble()) * hz); float p1 = (float)rnd.NextDouble() * 6f;
                for (int i = 0; i < hz * 0.05f && a + i < m; i++) { float u = i / (float)hz, e = MathF.Exp(-u / tau) * MathF.Min(1f, u / 0.0004f); clack[a + i] += g * peak * e * (0.45f * MathF.Sin(6.2832f * f1 * u + p1) + 0.3f * MathF.Sin(6.2832f * f2 * u) + noise * ((float)rnd.NextDouble() * 2f - 1f)); }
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
                    float u = (i - at) / (float)hz;
                    if (u >= 0f && u < 0.35f) y += o.Thump * peak * MathF.Exp(-u / 0.055f) * MathF.Min(1f, u / 0.002f) * MathF.Sin(6.2832f * (o.ThumpHz * u + 62f * 0.03f * (1f - MathF.Exp(-u / 0.03f))));
                    d[i * ch + c] = MathF.Tanh(1.25f * (y + clack[i]) / peak);
                }
            }
            // 撃った直後 0.15 秒の大きさを元の音にそろえる。最大値も元を超えない
            double Rms(float[] q, int from) { double v = 0; int z = 0; for (int i = from * ch; i < Math.Min(q.Length, (from + hz * 15 / 100) * ch); i++) { v += q[i] * q[i]; z++; } return Math.Sqrt(v / Math.Max(1, z)); }
            float gain = (float)(Rms(s, on) / Math.Max(1e-6, Rms(d, at))), pk = 0f; foreach (var x in d) pk = MathF.Max(pk, MathF.Abs(x)); gain = MathF.Min(gain, peak / pk);
            int fade = Math.Min(m, hz / 25); for (int i = 0; i < m; i++) { float g = gain * MathF.Min(1f, (m - i) / (float)fade); for (int c = 0; c < ch; c++) d[i * ch + c] *= g; }
            return d;
        }

        // 2 丁の録音を重ねる。出来上がりは 1 つ目の録音の形（チャンネル数・周波数）で Tone.Len 秒
        static float[] Blend(float[] s0, int ch0, int hz0, float[] s1, int ch1, int hz1, int k, Tone tone)
        {
            const float Pre = 0.004f, Drive = 1.25f; float Len = tone.Len; var mix = tone.Mix;
            int m = (int)(Len * hz0); var o = new float[m * ch0]; float K(float f) => 1f - MathF.Exp(-6.2832f * f / hz0);
            foreach (var l in mix)
            {
                var s = l.Src == 0 ? s0 : s1; int ch = l.Src == 0 ? ch0 : ch1, hz = l.Src == 0 ? hz0 : hz1, n = s.Length / ch; float peak = 0f; foreach (var x in s) peak = MathF.Max(peak, MathF.Abs(x)); if (peak <= 0f) continue;
                int on = 0; while (on < n - 1 && MathF.Abs(s[on * ch]) < peak * 0.15f) on++; float t0 = on / (float)hz, pitch = l.Pitch + 0.01f * (k % 4 - 1.5f), g = l.Gain / peak, kh = K(l.Hi), kl = K(l.Lo);
                for (int c = 0; c < ch0; c++)
                {
                    float h1 = 0f, h2 = 0f, l1 = 0f, l2 = 0f; int sc = Math.Min(c, ch - 1);
                    for (int i = 0; i < m; i++)
                    {
                        float u = i / (float)hz0 - Pre - l.At, ts = t0 + l.A + u * pitch, p = ts * hz; int q = (int)p; float x = p >= 0f && q < n - 1 ? s[q * ch + sc] + (p - q) * (s[(q + 1) * ch + sc] - s[q * ch + sc]) : 0f;
                        if (l.Hi > 0f) { h1 += kh * (x - h1); x = h1; } if (l.Lo > 0f) { l1 += kl * (x - l1); x -= l1; }
                        if (l.Hi > 0f) { h2 += kh * (x - h2); x = h2; } if (l.Lo > 0f) { l2 += kl * (x - l2); x -= l2; }
                        float left = t0 + l.B - ts; if (u < (l.A == 0f ? -Pre : 0f) || left <= 0f) continue;
                        float w = l.A > 0f ? MathF.Min(1f, u / 0.001f) * MathF.Min(1f, left / 0.006f) : 1f;
                        o[i * ch0 + c] += g * x * w * (l.Floor + (1f - l.Floor) * MathF.Exp(-MathF.Max(0f, u - l.Hold) / l.Tau));
                    }
                }
            }
            float pk = 0f; for (int i = 0; i < o.Length; i++) { o[i] = MathF.Tanh(Drive * o[i]); pk = MathF.Max(pk, MathF.Abs(o[i])); }
            int at = 0; while (at < m - 1 && MathF.Abs(o[at * ch0]) < pk * 0.15f) at++;
            double Rms(float[] q, int from) { double v = 0; int z = 0; for (int i = from * ch0; i < Math.Min(q.Length, (from + hz0 * 15 / 100) * ch0); i++) { v += q[i] * q[i]; z++; } return Math.Sqrt(v / Math.Max(1, z)); }
            float loud = tone.Loud; if (loud <= 0f) { float p0 = 0f; foreach (var x in s0) p0 = MathF.Max(p0, MathF.Abs(x)); int a0 = 0, n0 = s0.Length / ch0; while (a0 < n0 - 1 && MathF.Abs(s0[a0 * ch0]) < p0 * 0.15f) a0++; loud = (float)Rms(s0, a0); }
            float gain = MathF.Min((float)(loud / Math.Max(1e-6, Rms(o, at))), 0.98f / MathF.Max(1e-6f, pk)); int fade = hz0 / 25;
            for (int i = 0; i < m; i++) { float g = gain * MathF.Min(1f, (m - 1 - i) / (float)fade); for (int c = 0; c < ch0; c++) o[i * ch0 + c] *= g; }
            return o;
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
