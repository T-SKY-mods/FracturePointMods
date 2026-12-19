using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace FPMall
{
    // 2026-12-17：UnityEngine.Mathf・Vector3 の計算は、mod からは 1 回ごとに本編の側（IL2CPP）を呼ぶので遅い。同じ名前・同じ式をこちらに置く。
    //   この名前空間の中の Mathf はこれになる（using より先に見つかる）。式は Unity の物と同じ＝結果は変わらない
    internal static class Mathf
    {
        public const float PI = (float)Math.PI, Deg2Rad = PI * 2f / 360f, Rad2Deg = 1f / Deg2Rad;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Max(float a, float b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Min(float a, float b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Max(int a, int b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Min(int a, int b) => a < b ? a : b;
        public static float Max(params float[] v) { if (v.Length == 0) return 0f; float m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] > m) m = v[i]; return m; }
        public static float Min(params float[] v) { if (v.Length == 0) return 0f; float m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] < m) m = v[i]; return m; }
        public static int Max(params int[] v) { if (v.Length == 0) return 0; int m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] > m) m = v[i]; return m; }
        public static int Min(params int[] v) { if (v.Length == 0) return 0; int m = v[0]; for (int i = 1; i < v.Length; i++) if (v[i] < m) m = v[i]; return m; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Abs(float f) => Math.Abs(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Abs(int f) => Math.Abs(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        public static float Floor(float f) => (float)Math.Floor(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float SmoothStep(float from, float to, float t) { t = Clamp01(t); t = -2f * t * t * t + 3f * t * t; return to * t + from * (1f - t); }
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);
        public static float DeltaAngle(float a, float b) { float n = Repeat(b - a, 360f); if (n > 180f) n -= 360f; return n; }
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Pow(float a, float b) => (float)Math.Pow(a, b);
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Atan2(float a, float b) => (float)Math.Atan2(a, b);
    }

    // 箱（外形）の角 8 つを別の座標で囲み直す計算。元の式（MultiplyPoint3x4 と Bounds.Encapsulate）と、端数の丸め方まで同じ順で計算する
    //   （端数が変わると、升目の境目ちょうどの物の判定が変わり、小物の置き場所が変わってしまう）
    internal struct Box8
    {
        Vector3 _c, _e; public bool Any;
        public void Add(in Matrix4x4 m, in Bounds b)
        {
            var c = b.m_Center; var e = b.m_Extents;
            for (int k = 0; k < 8; k++)
            {
                float x = c.x + e.x * ((k & 1) == 0 ? -1f : 1f), y = c.y + e.y * ((k & 2) == 0 ? -1f : 1f), z = c.z + e.z * ((k & 4) == 0 ? -1f : 1f);
                float wx = m.m00 * x + m.m01 * y + m.m02 * z + m.m03, wy = m.m10 * x + m.m11 * y + m.m12 * z + m.m13, wz = m.m20 * x + m.m21 * y + m.m22 * z + m.m23;
                if (!Any) { _c.x = wx; _c.y = wy; _c.z = wz; _e = default; Any = true; continue; }
                One(ref _c.x, ref _e.x, wx); One(ref _c.y, ref _e.y, wy); One(ref _c.z, ref _e.z, wz);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] static void One(ref float c, ref float e, float p) { float lo = c - e, hi = c + e; if (p < lo) lo = p; if (p > hi) hi = p; e = (hi - lo) * 0.5f; c = lo + e; }
        // a * b（Unity の Matrix4x4 の掛け算と同じ式。下の段は 0,0,0,1）
        public static Matrix4x4 Mul(in Matrix4x4 a, in Matrix4x4 b)
        {
            Matrix4x4 r = default;
            r.m00 = a.m00 * b.m00 + a.m01 * b.m10 + a.m02 * b.m20 + a.m03 * b.m30; r.m01 = a.m00 * b.m01 + a.m01 * b.m11 + a.m02 * b.m21 + a.m03 * b.m31; r.m02 = a.m00 * b.m02 + a.m01 * b.m12 + a.m02 * b.m22 + a.m03 * b.m32; r.m03 = a.m00 * b.m03 + a.m01 * b.m13 + a.m02 * b.m23 + a.m03 * b.m33;
            r.m10 = a.m10 * b.m00 + a.m11 * b.m10 + a.m12 * b.m20 + a.m13 * b.m30; r.m11 = a.m10 * b.m01 + a.m11 * b.m11 + a.m12 * b.m21 + a.m13 * b.m31; r.m12 = a.m10 * b.m02 + a.m11 * b.m12 + a.m12 * b.m22 + a.m13 * b.m32; r.m13 = a.m10 * b.m03 + a.m11 * b.m13 + a.m12 * b.m23 + a.m13 * b.m33;
            r.m20 = a.m20 * b.m00 + a.m21 * b.m10 + a.m22 * b.m20 + a.m23 * b.m30; r.m21 = a.m20 * b.m01 + a.m21 * b.m11 + a.m22 * b.m21 + a.m23 * b.m31; r.m22 = a.m20 * b.m02 + a.m21 * b.m12 + a.m22 * b.m22 + a.m23 * b.m32; r.m23 = a.m20 * b.m03 + a.m21 * b.m13 + a.m22 * b.m23 + a.m23 * b.m33;
            r.m33 = 1f; return r;
        }
        public Bounds Bounds() { var b = default(Bounds); b.m_Center = _c; b.m_Extents = _e; return b; }
    }
    // おおよその外形（端数は元と違ってよい所だけ）
    internal struct Rough
    {
        public float X0, X1, Y0, Y1, Z0, Z1;
        public Rough(in Matrix4x4 m, in Bounds b)
        {
            X0 = Y0 = Z0 = 1e9f; X1 = Y1 = Z1 = -1e9f; var c = b.m_Center; var e = b.m_Extents;
            for (int k = 0; k < 8; k++)
            {
                float x = (k & 1) == 0 ? c.x - e.x : c.x + e.x, y = (k & 2) == 0 ? c.y - e.y : c.y + e.y, z = (k & 4) == 0 ? c.z - e.z : c.z + e.z;
                float wx = m.m00 * x + m.m01 * y + m.m02 * z + m.m03, wy = m.m10 * x + m.m11 * y + m.m12 * z + m.m13, wz = m.m20 * x + m.m21 * y + m.m22 * z + m.m23;
                if (wx < X0) X0 = wx; if (wx > X1) X1 = wx; if (wy < Y0) Y0 = wy; if (wy > Y1) Y1 = wy; if (wz < Z0) Z0 = wz; if (wz > Z1) Z1 = wz;
            }
        }
    }
}
