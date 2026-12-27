using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Quaternion = System.Numerics.Quaternion;
using Vector3 = System.Numerics.Vector3;

namespace FPRange
{
    // ゲームのデータファイル（Unity 2023.2 の SerializedFile、版 22）から、名前で選んだメッシュと画像だけを読む。
    //   遊ぶ人の PC にあるファイルを読むだけで、書き込みも、mod への同梱もしない。Unity の機能を使わないので別スレッドで動かせる
    public sealed class GameFile : IDisposable
    {
        readonly string _dir, _name; readonly FileStream _f; readonly BinaryReader _r;
        readonly List<(long At, int Size, int Class)> _obj = new(); readonly Dictionary<long, int> _byId = new(); readonly List<string> _ext = new();

        public GameFile(string dir, string name)
        {
            _dir = dir; _name = name; _f = new FileStream(Path.Combine(dir, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 14); _r = new BinaryReader(_f);
            _f.Position = 8; if (Be32() != 22) throw new InvalidDataException("unknown file version");
            _f.Position = 20; int meta = (int)Be32(); _f.Position = 32; long data = ((long)Be32() << 32) | Be32();
            _f.Position = 48; var m = _r.ReadBytes(meta); int p = 0;
            while (m[p] != 0) p++; p += 5;                                   // 版の文字列と対象の機種
            if (m[p++] != 0) throw new InvalidDataException("type trees present");
            int n = BitConverter.ToInt32(m, p); p += 4; var cls = new int[n];
            for (int i = 0; i < n; i++) { int c = BitConverter.ToInt32(m, p); short sc = BitConverter.ToInt16(m, p + 5); p += 7; if (c == 114 || sc >= 0) p += 16; p += 16; cls[i] = c; }
            n = BitConverter.ToInt32(m, p); p += 4;
            for (int i = 0; i < n; i++) { p = (p + 3) & ~3; int c = cls[BitConverter.ToInt32(m, p + 20)]; if (c is 43 or 28 or 21) _byId[BitConverter.ToInt64(m, p)] = _obj.Count; if (c is 43 or 28 or 21) _obj.Add((BitConverter.ToInt64(m, p + 8) + data, BitConverter.ToInt32(m, p + 16), c)); p += 24; }
            // 参照する別ファイルの名前（材質 → 画像をたどるため）
            n = BitConverter.ToInt32(m, p); p += 4; for (int i = 0; i < n; i++) { p = (p + 3) & ~3; p += 12; }
            n = BitConverter.ToInt32(m, p); p += 4;
            for (int i = 0; i < n; i++) { while (m[p] != 0) p++; p += 1 + 16 + 4; int e = p; while (m[e] != 0) e++; _ext.Add(Path.GetFileName(Encoding.UTF8.GetString(m, p, e - p))); p = e + 1; }
        }

        // 材質の画像の項目 → どのファイルの何番か
        public (string File, long Id)? TexOf(long at, int size, string prop)
        {
            var b = Body(at, size); var key = Encoding.ASCII.GetBytes(prop);
            for (int i = 0; i + 4 + key.Length + 12 < b.Length; i += 4)
            {
                if (BitConverter.ToInt32(b, i) != key.Length || !b.AsSpan(i + 4, key.Length).SequenceEqual(key)) continue;
                int q = i + 4 + ((key.Length + 3) & ~3), f = BitConverter.ToInt32(b, q); long id = BitConverter.ToInt64(b, q + 4);
                return id == 0 || f > _ext.Count ? null : (f == 0 ? _name : _ext[f - 1], id);
            }
            return null;
        }
        public (long At, int Size)? ById(long id, int cls) => _byId.TryGetValue(id, out var i) && _obj[i].Class == cls ? (_obj[i].At, _obj[i].Size) : null;
        uint Be32() { var b = _r.ReadBytes(4); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        public void Dispose() { _r.Dispose(); _f.Dispose(); }

        // 同じ名前が複数あることがある（頂点の数で選ぶ）
        public IEnumerable<(int Class, string Name, long At, int Size)> Find(HashSet<string> want)
        {
            foreach (var (at, size, c) in _obj)
            {
                _f.Position = at; int n = _r.ReadInt32(); if (n <= 0 || n > 120) continue;
                var s = Encoding.UTF8.GetString(_r.ReadBytes(n)); if (want.Contains(s)) yield return (c, s, at, size);
            }
        }
        byte[] Body(long at, int size) { _f.Position = at; var b = _r.ReadBytes(size); if (b.Length != size) throw new EndOfStreamException(); return b; }

        // 終わりにある「別ファイルの場所」（offset 8・size 4・ファイル名）
        byte[] Stream(byte[] b, long skip, int take)
        {
            int e = b.Length; while (e > 0 && b[e - 1] == 0) e--;
            int s = e; while (s > 0 && b[s - 1] >= 32 && b[s - 1] < 127) s--;
            // 長さの 4 バイトの下位が印字できる文字のときに備えて、長さが合う所を探す
            for (; s < e; s++) if (s >= 16 && BitConverter.ToInt32(b, s - 4) == e - s) break;
            if (s >= e) throw new InvalidDataException("no stream data");
            long off = BitConverter.ToInt64(b, s - 16); int size = BitConverter.ToInt32(b, s - 8);
            if (take < 0) take = size; if (skip + take > size) throw new InvalidDataException("stream too short");
            using var f = File.OpenRead(Path.Combine(_dir, Path.GetFileName(Encoding.ASCII.GetString(b, s, e - s))));
            f.Position = off + skip; var r = new byte[take]; int g = 0; while (g < take) { int k = f.Read(r, g, take - g); if (k <= 0) throw new EndOfStreamException(); g += k; }
            return r;
        }

        // 画像の中身：別ファイルにあるか、このデータの終わりにそのまま入っているか（場所の欄が空 = 終わりの 16 バイトが 0）
        byte[] Data(byte[] b, int whole, long skip, int take)
        {
            bool inside = b.Length > whole + 16; for (int i = 1; i <= 16 && inside; i++) inside = b[^i] == 0;
            if (!inside) return Stream(b, skip, take);
            var r = new byte[take]; Buffer.BlockCopy(b, b.Length - 16 - whole + (int)skip, r, 0, take); return r;
        }

        // ---------- 画像 ----------
        public sealed class Tex { public string Name; public int W, H, Format, Mips; public byte[] Data; }
        static int Bytes(int w, int h, int fmt) => fmt switch { 10 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 8, 12 or 25 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 16, 4 => w * h * 4, _ => throw new InvalidDataException("texture format " + fmt) };
        public Tex ReadTex(long at, int size, string name, int maxSize)
        {
            var b = Body(at, size); int p = 4 + ((BitConverter.ToInt32(b, 0) + 3) & ~3);
            p += 4;   // 先頭の印（4 バイトにそろえる）
            int w = BitConverter.ToInt32(b, p), h = BitConverter.ToInt32(b, p + 4), fmt = BitConverter.ToInt32(b, p + 16), mips = BitConverter.ToInt32(b, p + 20);
            if (w is < 4 or > 8192 || h is < 4 or > 8192 || mips is < 1 or > 14) throw new InvalidDataException($"texture {name} {w}x{h} mips {mips}");
            long skip = 0; while (Math.Max(w, h) > maxSize && mips > 1) { skip += Bytes(w, h, fmt); w /= 2; h /= 2; mips--; }
            int take = 0; for (int i = 0, x = w, y = h; i < mips; i++, x = Math.Max(1, x / 2), y = Math.Max(1, y / 2)) take += Bytes(x, y, fmt);
            return new Tex { Name = name, W = w, H = h, Format = fmt, Mips = mips, Data = Data(b, BitConverter.ToInt32(b, p + 8), skip, take) };
        }

        // ---------- メッシュ（骨で立ち姿に固めた形） ----------
        public sealed class Geo { public string Name; public float[] Pos, Nrm, Tan, Uv; public int[][] Tris; public int Count => Pos.Length / 3; }
        static (int Verts, int Bones) Shape(byte[] b) { try { var r = new Raw(b); return (r.Verts, r.Bind.Length); } catch (InvalidDataException) { return (-1, 0); } }   // 同じ名前の別のメッシュは読めなくてもよい

        sealed class Raw
        {
            public readonly (int First, int Count, int Base)[] Subs; public readonly Matrix4x4[] Bind; public readonly bool Wide; public readonly int IdxAt, Verts, DataAt, DataSize; public readonly byte[] Ch;
            public Raw(byte[] b)
            {
                int p = 4 + ((BitConverter.ToInt32(b, 0) + 3) & ~3); int I(int q) => BitConverter.ToInt32(b, q); int Len(int max) { int n = I(p); p += 4; if (n < 0 || n > max) throw new InvalidDataException("mesh layout"); return n; }
                int n = Len(64); Subs = new (int, int, int)[n]; for (int i = 0; i < n; i++, p += 48) Subs[i] = (I(p), I(p + 4), I(p + 12));
                n = Len(1 << 24); p += n * 40; if (Len(1 << 20) != 0) throw new InvalidDataException("blend shapes"); if (Len(1 << 20) != 0) throw new InvalidDataException("blend shapes"); n = Len(1 << 20); p += n * 4;
                n = Len(1024); Bind = new Matrix4x4[n];
                for (int i = 0; i < n; i++, p += 64) { float F(int k) => BitConverter.ToSingle(b, p + k * 4); Bind[i] = new Matrix4x4(F(0), F(4), F(8), F(12), F(1), F(5), F(9), F(13), F(2), F(6), F(10), F(14), F(3), F(7), F(11), F(15)); }   // System.Numerics は行ベクトル
                n = Len(1024); p += n * 4; p += 4; n = Len(1024); p += n * 24; n = Len(1 << 24); p += n * 4;
                if (b[p] != 0) throw new InvalidDataException("compressed mesh"); p += 4;
                Wide = I(p) == 1; p += 4; n = Len(1 << 28); IdxAt = p; p += (n + 3) & ~3;
                Verts = I(p); p += 4; n = Len(32); Ch = new byte[n * 4]; Buffer.BlockCopy(b, p, Ch, 0, n * 4); p += n * 4; DataSize = Len(1 << 28); DataAt = p;
            }
        }
        static int SizeOf(int fmt) => fmt switch { 0 => 4, 1 => 2, 2 or 3 => 1, 4 or 5 => 2, 6 or 7 => 1, 8 or 9 => 2, 10 or 11 => 4, _ => throw new InvalidDataException("vertex format " + fmt) };

        public Geo ReadMesh(byte[] b, string name, Matrix4x4[] bones, bool[] useSub)
        {
            var m = new Raw(b); byte[] v; int vAt;
            if (m.DataSize > 0) { v = b; vAt = m.DataAt; } else { v = Stream(b, 0, -1); vAt = 0; }
            int chs = m.Ch.Length / 4; var stride = new int[4]; var start = new int[4];
            for (int i = 0; i < chs; i++) { int d = m.Ch[i * 4 + 3] & 15; if (d > 0) { int s = m.Ch[i * 4]; stride[s] = Math.Max(stride[s], m.Ch[i * 4 + 1] + ((d * SizeOf(m.Ch[i * 4 + 2]) + 3) & ~3)); } }
            for (int s = 1; s < 4; s++) start[s] = (start[s - 1] + stride[s - 1] * m.Verts + 15) & ~15;
            int Dim(int c) => c < chs ? m.Ch[c * 4 + 3] & 15 : 0;
            int At(int c, int i, int k) => vAt + start[m.Ch[c * 4]] + stride[m.Ch[c * 4]] * i + m.Ch[c * 4 + 1] + k * SizeOf(m.Ch[c * 4 + 2]);
            float Fl(int c, int i, int k) => k >= Dim(c) ? 0f : m.Ch[c * 4 + 2] == 0 ? BitConverter.ToSingle(v, At(c, i, k)) : m.Ch[c * 4 + 2] == 1 ? (float)BitConverter.ToHalf(v, At(c, i, k)) : throw new InvalidDataException("vertex float format");
            int In(int c, int i, int k) => m.Ch[c * 4 + 2] switch { 10 or 11 => BitConverter.ToInt32(v, At(c, i, k)), 8 or 9 => BitConverter.ToUInt16(v, At(c, i, k)), _ => v[At(c, i, k)] };
            bool skin = m.Bind.Length > 0 && Dim(13) > 0;
            if (skin && m.Bind.Length != bones.Length) throw new InvalidDataException($"bones {m.Bind.Length} / {bones.Length}");
            var mats = new Matrix4x4[bones.Length]; for (int i = 0; i < bones.Length; i++) mats[i] = skin ? m.Bind[i] * bones[i] : bones[i];
            var subs = new List<int[]>(); var map = new int[m.Verts]; Array.Fill(map, -1); int used = 0;
            for (int s = 0; s < m.Subs.Length; s++)
            {
                if (s >= useSub.Length || !useSub[s]) continue;
                var (first, count, bas) = m.Subs[s]; var t = new int[count];
                for (int i = 0; i < count; i++) { int x = bas + (m.Wide ? BitConverter.ToInt32(b, m.IdxAt + first + i * 4) : BitConverter.ToUInt16(b, m.IdxAt + first + i * 2)); if (map[x] < 0) map[x] = used++; t[i] = map[x]; }
                subs.Add(t);
            }
            var g = new Geo { Name = name, Pos = new float[used * 3], Nrm = new float[used * 3], Tan = new float[used * 4], Uv = new float[used * 2], Tris = subs.ToArray() };
            for (int i = 0; i < m.Verts; i++)
            {
                int o = map[i]; if (o < 0) continue;
                Matrix4x4 a;
                if (!skin) a = mats[0];
                else
                {
                    a = default; int d = Dim(13), wd = Dim(12);
                    if (wd == 0) a = mats[In(13, i, 0)];
                    else for (int k = 0; k < d; k++) { float w = Fl(12, i, k); if (w > 0f) a += mats[In(13, i, k)] * w; }
                }
                var p = Vector3.Transform(new Vector3(Fl(0, i, 0), Fl(0, i, 1), Fl(0, i, 2)), a);
                var n = Vector3.Normalize(Vector3.TransformNormal(new Vector3(Fl(1, i, 0), Fl(1, i, 1), Fl(1, i, 2)), a));
                var t = Vector3.Normalize(Vector3.TransformNormal(new Vector3(Fl(2, i, 0), Fl(2, i, 1), Fl(2, i, 2)), a));
                (g.Pos[o * 3], g.Pos[o * 3 + 1], g.Pos[o * 3 + 2]) = (p.X, p.Y, p.Z); (g.Nrm[o * 3], g.Nrm[o * 3 + 1], g.Nrm[o * 3 + 2]) = (n.X, n.Y, n.Z);
                (g.Tan[o * 4], g.Tan[o * 4 + 1], g.Tan[o * 4 + 2], g.Tan[o * 4 + 3]) = (t.X, t.Y, t.Z, Fl(2, i, 3)); (g.Uv[o * 2], g.Uv[o * 2 + 1]) = (Fl(4, i, 0), Fl(4, i, 1));
            }
            return g;
        }

        // ---------- 敵の一式 ----------
        public sealed class Look { public readonly Dictionary<string, List<(Geo Geo, string[] Mats)>> Parts = new(); public readonly Dictionary<string, Tex> Tex = new(); public readonly List<string> Problems = new(); }
        // 敵ごとに読む。どれかが見つからないときは、その敵だけをあきらめる（Problems に理由）
        public static Look Load(string dir)
        {
            var l = new Look(); var files = new[] { "sharedassets1.assets", "sharedassets0.assets" };
            // fine = 色と凹凸の画像（細かく残す）。ほかは 512 まで
            var got = new Dictionary<(Kind, int), Geo>(); var want = new HashSet<string>(); var texs = new HashSet<string>(); var fine = new HashSet<string>(); var via = new Dictionary<string, (string File, long Id)>();
            foreach (var k in Kinds.All)
            {
                foreach (var p in k.Parts) want.Add(p.Mesh);
                foreach (var m in k.Mats.Values) foreach (var (t, _) in m.Tex()) { texs.Add(t); if (t == m.Base || t == m.Normal) fine.Add(t); want.Add(t[0] == '@' ? t[1..t.IndexOf('|')] : t); }
            }
            foreach (var file in files)
            {
                using var f = new GameFile(dir, file);
                foreach (var (c, name, at, size) in new List<(int, string, long, int)>(f.Find(want)))
                {
                    if (c == 28) { if (texs.Contains(name) && !l.Tex.ContainsKey(name)) l.Tex[name] = f.ReadTex(at, size, name, fine.Contains(name) ? 1024 : 512); continue; }
                    if (c == 21) { foreach (var t in texs) if (t.StartsWith("@" + name + "|") && !via.ContainsKey(t) && f.TexOf(at, size, t[(t.IndexOf('|') + 1)..]) is { } r) via[t] = r; continue; }
                    byte[] body = null; (int Verts, int Bones) sh = default;
                    foreach (var k in Kinds.All) for (int i = 0; i < k.Parts.Length; i++)
                    {
                        if (k.Parts[i].Mesh != name || got.ContainsKey((k, i))) continue;
                        if (body == null) { body = f.Body(at, size); sh = Shape(body); }
                        if (sh.Verts != k.Parts[i].Verts || (sh.Bones > 0 && sh.Bones != k.Parts[i].Bones.Length)) continue;
                        var bones = Array.ConvertAll(k.Parts[i].Bones, n => { var v = k.Bones[n]; return Matrix4x4.CreateScale(v[7], v[8], v[9]) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(new Quaternion(v[3], v[4], v[5], v[6]))) * Matrix4x4.CreateTranslation(v[0], v[1], v[2]); });
                        got[(k, i)] = f.ReadMesh(body, name, bones, Array.ConvertAll(k.Parts[i].Mats, x => x != null));
                    }
                }
            }
            foreach (var file in files) { using var f = new GameFile(dir, file); foreach (var (t, r) in via) if (r.File == file && f.ById(r.Id, 28) is { } o) l.Tex[t] = f.ReadTex(o.At, o.Size, t, 512); }
            foreach (var k in Kinds.All)
            {
                string bad = null; var list = new List<(Geo, string[])>();
                for (int i = 0; i < k.Parts.Length; i++) { if (got.TryGetValue((k, i), out var g)) list.Add((g, Array.FindAll(k.Parts[i].Mats, x => x != null))); else bad ??= "mesh " + k.Parts[i].Mesh; }
                foreach (var m in k.Mats.Values) foreach (var (t, _) in m.Tex()) if (!l.Tex.ContainsKey(t)) bad ??= "texture " + t;
                if (bad == null) l.Parts[k.Id] = list; else l.Problems.Add($"{k.Id}: {bad} not found");
            }
            return l;
        }
    }
}
