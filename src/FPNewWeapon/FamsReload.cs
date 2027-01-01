using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // FAMS のリロード（自作の動き。2026-12-23）：弾倉がグリップの後ろにある銃は本編に無いので、銃の傾き・弾倉・左手の道筋をここで決める。
    //   指の曲げ方だけ、元の武器（AKSU）のリロードで弾倉をつかむ所を実行中に読む。時間・音は AKSU のリロードの物。右手はグリップを握ったまま
    public static class FamsReload
    {
        public sealed class Key { public float T; public Vector3 P, R; public Key(float t, float x, float y, float z, float rx = 0f, float ry = 0f, float rz = 0f) { T = t; P = new(x, y, z); R = new(rx, ry, rz); } }
        const float Len = 4.467f, Cut = 2.12f, Back = 0.55f, End = 3.75f;   // Cut：弾が残っているときは、弾倉を押し込んだ所から Back 秒で構えへ
        // 銃（構えからのずれ。グリップを中心に回す。x 右・y 上・z 前、m・度）
        static Key[] _gun = { new(0f, 0f, 0f, 0f), new(0.40f, -0.03f, 0.17f, 0.08f, -22f, -12f, -45f), new(0.51f, -0.03f, 0.17f, 0.08f, -22f, -12f, -46f), new(0.63f, -0.03f, 0.18f, 0.08f, -24f, -12f, -45f), new(1.3f, -0.03f, 0.172f, 0.08f, -22f, -12f, -46f), new(1.9f, -0.03f, 0.17f, 0.08f, -22f, -12f, -45f), new(2.04f, -0.03f, 0.184f, 0.078f, -24f, -12f, -45f), new(2.16f, -0.03f, 0.17f, 0.08f, -22f, -12f, -45f), new(2.73f, 0.01f, -0.01f, 0.06f, -8f, -4f, -14f), new(2.85f, 0.01f, -0.01f, 0.06f, -8f, -4f, -14f), new(3.00f, 0.01f, -0.014f, 0.04f, -10f, -4f, -14f), new(3.11f, 0.01f, -0.01f, 0.062f, -7f, -4f, -13f), new(3.66f, 0f, 0f, 0f) };
        // 弾倉（差さった位置からのずれ。銃から見て）
        static Key[] _magK = { new(0.48f, 0f, 0f, 0f), new(0.59f, -0.006f, -0.05f, 0.004f, 0f, 0f, -3f), new(0.77f, -0.075f, -0.19f, 0f, 8f, 0f, -16f), new(1.02f, -0.19f, -0.42f, -0.06f, 20f, 0f, -34f), new(1.34f, -0.19f, -0.42f, -0.04f, 20f, 0f, -34f), new(1.66f, -0.05f, -0.13f, 0.006f, 5f, 0f, -12f), new(1.82f, -0.008f, -0.062f, 0.003f, 0f, 0f, -3f), new(1.94f, 0f, -0.018f, 0f), new(2.04f, 0f, 0f, 0f) };
        // ---- 躍動感のある動き（2026-12-25 ユーザー指摘「全ての動きが一定で人間味を感じない」）----
        //   前の動きは、銃の傾く速さが本編の半分以下で、39% の時間ほぼ止まっていた（AKSU 9%・M16 0%。research/fmot/an.py）。
        //   銃：振り上げの行き過ぎ・弾倉を抜くときに引かれる・差し込み口をのぞく・押し込みで跳ねる・レバーで引かれて前へ戻る、を付ける。弾倉と手の、銃から見た道筋はほぼ前のまま（めり込みを増やさない）
        //   戻すには：UserData\FPNewWeapon\fams_reload_old.txt を置く（次のリロードから前の動き）か、Lively の既定を false にする
        public static bool Lively = true; static bool _live = true; static float _amp = 1f, _phase;
        static readonly Key[] _gunL = { new(0f, 0f, 0f, 0f), new(0.07f, 0.004f, -0.007f, -0.004f, 1.6f, 0.5f, 2.5f), new(0.30f, -0.034f, 0.180f, 0.080f, -26f, -14f, -53f), new(0.43f, -0.028f, 0.163f, 0.080f, -19f, -10f, -42f), new(0.50f, -0.029f, 0.167f, 0.080f, -21f, -11f, -44f),
            new(0.61f, -0.040f, 0.148f, 0.082f, -14f, -15f, -35f), new(0.76f, -0.024f, 0.180f, 0.076f, -27f, -8f, -52f), new(0.98f, -0.031f, 0.164f, 0.082f, -20f, -12f, -40f), new(1.22f, -0.022f, 0.156f, 0.086f, -17f, -6f, -33f), new(1.50f, -0.036f, 0.176f, 0.077f, -25f, -17f, -55f), new(1.72f, -0.030f, 0.166f, 0.080f, -20f, -13f, -47f),
            new(1.93f, -0.032f, 0.158f, 0.082f, -17f, -14f, -50f), new(2.05f, -0.025f, 0.184f, 0.075f, -28f, -9f, -40f), new(2.17f, -0.031f, 0.163f, 0.081f, -18f, -12f, -47f), new(2.27f, -0.026f, 0.160f, 0.080f, -21f, -10f, -43f),
            new(2.60f, 0.014f, -0.018f, 0.064f, -3f, -1f, -5f), new(2.78f, 0.009f, -0.006f, 0.058f, -10f, -5f, -17f), new(2.99f, 0.013f, -0.020f, 0.032f, -14f, -9f, -23f), new(3.05f, 0.013f, -0.019f, 0.034f, -13f, -8f, -22f), new(3.13f, 0.007f, -0.002f, 0.071f, -3f, -1f, -7f), new(3.24f, 0.010f, -0.010f, 0.050f, -9f, -4f, -13f),
            new(3.52f, -0.002f, -0.010f, -0.004f, 2.4f, 1f, 4f), new(3.64f, 0.001f, 0.002f, 0.002f, -0.7f, 0f, -1f), new(3.75f, 0f, 0f, 0f) };
        // 弾倉：こじってから一気に抜く。新しい弾倉は速く持ってきて、口の手前で一度合わせ、ためてから押し込む（入り口より中の道筋は前と同じ、まっすぐ）
        static readonly Key[] _magL = { new(0.46f, 0f, 0f, 0f), new(0.54f, -0.001f, -0.012f, 0.001f, 0f, 0f, -0.5f), new(0.62f, -0.008f, -0.062f, 0.004f, 0f, 0f, -4f), new(0.74f, -0.078f, -0.195f, 0f, 9f, 0f, -17f), new(0.95f, -0.19f, -0.42f, -0.06f, 22f, 0f, -36f), new(1.30f, -0.19f, -0.42f, -0.04f, 20f, 0f, -36f),
            new(1.55f, -0.052f, -0.135f, 0.006f, 7f, 0f, -14f), new(1.68f, -0.020f, -0.088f, 0.004f, 1f, 0f, -4f), new(1.80f, -0.007f, -0.060f, 0.003f, 0f, 0f, -3f), new(1.89f, 0f, -0.026f, 0f), new(1.97f, 0f, -0.021f, 0f), new(2.04f, 0f, 0f, 0f) };
        // 当たったときの揺れ（弾倉が抜ける・入る・レバーが戻る）：すぐ消える振動。t0・強さ（度）
        static readonly (float t, float a)[] _hits = { (0.60f, 1.3f), (2.04f, 2.2f), (3.10f, 1.9f) };
        // 出だしが速く、終わりに落ち着く緩急
        internal static float Snap(float t, float a, float b) { float u = Mathf.Clamp01((t - a) / (b - a)); u = 1f - Mathf.Pow(1f - u, 1.45f); return Mathf.SmoothStep(0f, 1f, u); }
        // Snap で動く手が、前の緩急（Ease a0〜b0）のどの時刻と同じ所にいるか
        static float Old(float t, float a, float b, float a0, float b0) { float u = Mathf.Clamp01((t - a) / (b - a)); return a0 + (b0 - a0) * (1f - Mathf.Pow(1f - u, 1.45f)); }
        static float Bump(float t, float a, float m, float b) => t < m ? Mathf.SmoothStep(0f, 1f, (t - a) / (m - a)) : 1f - Mathf.SmoothStep(0f, 1f, (t - m) / (b - m));
        // 弾倉をつかむ直前・離した直後・構えに戻る直前の一瞬だけ、かすめる指を開く（持っている間の形は変えない。research/fmot/open.py で計算）
        static void Clear(float t)
        {
            float i0 = Bump(t, 0.28f, 0.335f, 0.43f), th = Bump(t, 0.25f, 0.32f, 0.40f), i1 = _tac ? 0f : Bump(t, 2.14f, 2.19f, 2.28f), i2 = _tac ? Bump(t, 2.10f, 2.165f, 2.25f) : 0f, h = _tac ? 0f : Bump(t, 3.34f, 3.42f, 3.50f);
            if (i0 + th + i1 + i2 + h <= 0f) return; float a = -10f * i1, b = -14f * i0 - 20f * i1 - 34f * i2;
            Curl(f => f == 0 ? (a, b, 0.7f * b) : f == 4 ? (-9f * h, 18f * th, 18f * th) : (0f, 0f, 0f));
        }
        static void Life(float t, float end, ref Vector3 p, ref Quaternion r)
        {
            float shake = 0f; foreach (var h in _hits) if (t > h.t) { float x = t - h.t; shake += h.a * Mathf.Exp(-13f * x) * Mathf.Sin(58f * x); }
            // 支える腕の小さな揺れ（毎回少し違う）。始めと終わりは 0
            float w = Mathf.SmoothStep(0f, 1f, t / 0.35f) * Mathf.SmoothStep(0f, 1f, (end - t) / 0.45f), a = Mathf.Sin(7.3f * t + _phase), b = Mathf.Sin(11.9f * t + 1.7f * _phase), c = Mathf.Sin(5.1f * t + 2.3f * _phase);
            r = r * Quaternion.Euler(shake + w * (0.9f * a + 0.4f * b), w * 0.7f * c, -0.7f * shake + w * (1.2f * c - 0.5f * b)); p += new Vector3(0.0012f * c, 0.0015f * a, -0.0006f * shake) * w;
        }

        // 左手：弾倉をつかむ位置（弾倉の中心から手首まで。銃から見て）、レバーに掛ける位置（レバーから手首まで）と手の向き
        static Vector3 _grab = new(-0.05f, -0.08f, -0.008f), _grabTurn = new(0f, 20f, 0f), _hook = new(-0.124f, 0.01f, -0.0627f), _hookY = new(0.7392f, -0.0925f, 0.6671f), _hookX = new(-0.5843f, 0.4043f, 0.7036f), _elbow = new(-0.14f, -0.22f, -0.10f);
        static float _pull = 0.085f;
        // 左手の通り道と指の開き（2026-12-23 ユーザー指摘のめり込み直し）：手と銃の形から計算した値（research/fams の hook.py・hold.py・path.py）。手の平の骨の位置を 3 次のベジェ曲線で動かす。
        //   A・B：両端からの制御点のずれ、R0・R1：手首を回す区間、Open：途中で指を開く角度（度）
        public sealed class Way { public Vector3 A, B; public float R0, R1, Open, F0 = 0.35f, F1 = 0.72f; public Way(float ax, float ay, float az, float bx, float by, float bz, float r0, float r1, float o) { A = new(ax, ay, az); B = new(bx, by, bz); R0 = r0; R1 = r1; Open = o; } }
        static Way _in = new(-0.0546f, -0.1375f, -0.0793f, -0.0537f, -0.0721f, 0.0892f, 0.2839f, 0.9874f, 0f) { F0 = 0.338f, F1 = 0.565f },
            _up2 = new(-0.1414f, 0.0320f, 0.0520f, -0.0864f, -0.0684f, -0.0617f, 0.2538f, 1.0000f, 0f) { F0 = 0.450f, F1 = 0.682f },
            _home = new(-0.0538f, 0.0021f, 0.0026f, -0.0325f, -0.0295f, -0.0278f, 0.0000f, 0.6570f, 0f) { F0 = 0.363f, F1 = 0.658f },
            _back = new(-0.1439f, -0.0064f, 0.0669f, -0.0886f, -0.1361f, -0.1140f, 0.1023f, 1.0000f, 0f) { F0 = 0.394f, F1 = 0.803f };   // 握りとレバーの形を直したので計算し直し（research/fb1 の fpath.py。銃に触れる深さ 1.2mm 以下）
        static readonly Vector3 ThumbAxis = new(-0.0976f, -0.6345f, 0.7667f);
        static readonly Vector3 Palm = new(-0.0066f, -0.0170f, 0.0033f);   // 手首の骨から、皮膚が付いている手の骨まで
        // 指の曲げ足し（度。人差し指・中指・薬指・小指の 付け根,中。親指。＋で曲げる）
        static float[] _hookC = { 13.8161f, -34.534f, 6.9781f, -4.9857f, 11.6964f, 1.0487f, 10.3408f, 0.6773f, 0f, 0f }, _holdC = { -5.0115f, -3.8912f, -8.1775f, -6.1952f, -3.1691f, -0.8829f, -3.4095f, -1.5012f, -4.3953f, -3.2339f },
            _angC = { -12.02f, -9.22f, -9.15f, 0.52f, -8.95f, -2.37f, 0.64f, 0.52f, -6.95f, 0.14f };
        static Vector3 _holdP = new(-0.0015f, -0.0065f, -0.0012f), _holdR = new(6.6028f, 1.1648f, -4.5973f);   // 2026-12-23 手が前すぎた（ユーザー指摘）→ 6.5cm 後ろの位置で計算し直し（research/fams の hold6.py・path7.py）。   // 構え（グリップなし）：手の平のずれと回転（回転ベクトル、度）
        static float[] _openC = { -20f, -22f, -26f, -24f, -28f, -24f, -26f, -20f, -14f, -4f }, _grabC = new float[10], _fk = { 0.35f, 0.72f };   // 開いた手・弾倉をつかむ手の、元の形からの曲げ足し。_fk：開き終わり・閉じ始め
        static Quaternion[] _hookF, _openF; static Quaternion _lastSet; static readonly string[] Names = { "Index", "Middle", "Ring", "Pinky", "Thumb" }; static Transform[][] _joints; static IntPtr _jointsOf;
        internal static Transform[] Joints(int f)
        {
            if (_joints == null || _jointsOf != Hands.Left.Hand.Pointer) { _jointsOf = Hands.Left.Hand.Pointer; _joints = Names.Select(n => new[] { "Proximal", "Intermediate", "Distal" }.Select(k => Hands.Left.Fingers.FirstOrDefault(t => t.name == "Left_" + n + k)).ToArray()).ToArray(); }
            return _joints[f];
        }
        // 指を、いまの曲がりの面の中で曲げ足す
        internal static void Curl(Func<int, (float a, float b, float c)> deg)
        {
            for (int f = 0; f < 5; f++)
            {
                var j = Joints(f); if (j.Any(x => x == null)) continue; var ax = f == 4 ? Hands.Left.Hand.rotation * ThumbAxis : Vector3.Cross(j[1].position - j[0].position, j[2].position - j[1].position);   // 親指はほぼまっすぐで、曲がりの面が定まらない
                if (ax.sqrMagnitude < 1e-12f) continue; ax.Normalize();
                var d = deg(f); j[0].rotation = Quaternion.AngleAxis(d.a, ax) * j[0].rotation; j[1].rotation = Quaternion.AngleAxis(d.b, ax) * j[1].rotation; j[2].rotation = Quaternion.AngleAxis(d.c, ax) * j[2].rotation;
            }
        }
        internal static (float, float, float) Of(float[] c, int f, float k) => f == 4 ? (c[8] * k, c[9] * k, c[9] * k) : (c[f * 2] * k, c[f * 2 + 1] * k, c[f * 2 + 1] * 0.7f * k);
        static (Vector3 p, Quaternion r) Along(Way w, Vector3 p0, Quaternion r0, Vector3 p3, Quaternion r3, float k)
        {
            Vector3 a = p0 + r0 * Palm, d = p3 + r3 * Palm; float u = 1f - k; var q = u * u * u * a + 3f * u * u * k * (a + w.A) + 3f * u * k * k * (d + w.B) + k * k * k * d; var r = Quaternion.Slerp(r0, r3, Ease(k, w.R0, w.R1)); return (q - r * Palm, r);
        }
        static readonly Vector3 Pivot = new(0f, -0.080f, -0.150f), MagAt = new(0f, -0.083f, -0.265f), LeverAt = new(0f, 0.062f, -0.012f);

        public static bool Ready; static AnimationClip _arm; static Quaternion _gripRot; static Quaternion[] _fingers;
        // 弾倉の握り：手のひらを左の面に当て、4 本の指が前から右の面へ回り、親指が後ろから挟む形（差さった弾倉から見た手首と、手から見た指の骨の向き。research/fb1 の fgrip.py・fabs.py で計算）
        //   AKSU の握りのままだと、広い弾倉に指が届かず、手の甲が横に当たっているだけだった（ユーザー指摘 2026-12-23）
        static readonly Vector3 GripP = new(-0.06071f, -0.19309f, -0.26620f); static readonly Quaternion GripR = new(-0.17303f, -0.79437f, -0.41364f, 0.40980f);
        static readonly Quaternion[] GripF =   // 人差し指・中指・薬指・小指・親指 × 付け根・中・先
        {
            new(0.85582f, -0.47500f, 0.20377f, 0.02080f),
            new(0.97620f, 0.17832f, -0.12322f, 0.00700f),
            new(0.93002f, 0.32243f, -0.17626f, 0.00537f),
            new(0.86847f, -0.46168f, 0.11326f, 0.14064f),
            new(0.73522f, 0.62445f, -0.25088f, 0.08110f),
            new(-0.20593f, -0.92323f, 0.32289f, 0.03140f),
            new(0.83751f, -0.52707f, 0.02224f, 0.14238f),
            new(0.73349f, 0.63353f, -0.24352f, 0.03638f),
            new(-0.19705f, -0.95502f, 0.22116f, 0.01384f),
            new(0.84846f, -0.50605f, -0.01043f, 0.15468f),
            new(0.83103f, 0.45452f, -0.32057f, -0.00530f),
            new(0.18199f, 0.92780f, -0.30594f, -0.11168f),
            new(-0.44366f, 0.65403f, 0.03043f, 0.61195f),
            new(0.45710f, 0.00841f, 0.11089f, -0.88244f),
            new(-0.41769f, -0.23742f, -0.45465f, 0.74998f),
        };
        // レバーを引く手：手首をまっすぐにして、人差し指だけをレバーの前に掛ける形（銃から見た手首・手から見た指の骨・銃から見た肘。research/fb1 の fhook.py・fabs2.py で計算）
        //   前の形は、手首が 60 度以上折れて手の甲がかぶさり、不自然だった（ユーザー指摘 2026-12-23）
        static readonly Vector3 HookP = new(-0.10341f, -0.01153f, -0.05029f), HookElbow = new(-0.16871f, -0.17047f, -0.25015f); static readonly Quaternion HookR = new(0.16580f, 0.86716f, 0.42771f, -0.19391f);
        internal static readonly Quaternion[] HookF =
        {
            new(0.85864f, -0.47086f, 0.20113f, 0.02376f),
            new(0.99723f, -0.07228f, 0.00302f, 0.01710f),
            new(0.99348f, -0.10491f, 0.03175f, 0.03145f),
            new(0.87159f, -0.45601f, 0.11052f, 0.14206f),
            new(0.93676f, 0.28496f, -0.15179f, 0.13505f),
            new(0.80597f, 0.53993f, -0.22604f, 0.08835f),
            new(-0.91010f, 0.38698f, 0.03661f, -0.14362f),
            new(0.85686f, 0.44365f, -0.23831f, 0.11031f),
            new(-0.60702f, -0.72201f, 0.31411f, -0.10753f),
            new(0.90798f, -0.38673f, -0.07240f, 0.14412f),
            new(0.91901f, 0.25289f, -0.28916f, 0.08867f),
            new(-0.66047f, -0.62039f, 0.42048f, -0.04566f),
            new(0.29667f, -0.71590f, 0.23665f, -0.58607f),
            new(-0.49611f, 0.11536f, -0.41171f, 0.75569f),
            new(-0.51829f, -0.12459f, -0.67517f, 0.50991f),
        };
        static bool _solid;
        static float Rate = 1f;   // 借りている元のリロードの長さが変わったら、動き全体をその長さに合わせる
        public static void Setup(DemoWeapon dw)
        {
            Ready = false; if (!Hands.Hooked) return; var clip = dw.reloadClip?.clip;
            Rate = ReloadShape.Rate(clip, Len); if (Rate <= 0f) { Core.Log($"[nw] FAMS: the donor's reload changed ({clip?.length}), it is kept"); return; }
            _arm = clip;
            // 腕には流さない（入り方の時間をとても長くした複製。重みはほぼ 0 のまま）：AR75 と同じ
            Asset Quiet(Asset src) { var a = UnityEngine.Object.Instantiate(src); a.name = src.name + "_FAMS"; a.hideFlags = HideFlags.DontUnloadUnusedAsset; var b = a.blendTime; b.blendInTime = 1e9f; a.blendTime = b; a.curves = new Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.AnimCurve>(); return a; }
            var e = dw.reloadEmptyClip ?? dw.reloadClip; dw.reloadClip = Quiet(dw.reloadClip); dw.reloadEmptyClip = Quiet(e); Ready = true;
        }

        static float Ease(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, (t - a) / (b - a));
        // キーの間を、行き過ぎの無い 3 次の曲線でつなぐ
        static float Cubic(Key[] k, int i, float t, Func<Key, float> f)
        {
            float S(int j) => (f(k[j + 1]) - f(k[j])) / (k[j + 1].T - k[j].T);
            float Tan(int j) { if (j == 0 || j == k.Length - 1) return 0f; float a = S(j - 1), b = S(j); return a * b <= 0f ? 0f : 2f * a * b / (a + b); }
            float h = k[i + 1].T - k[i].T, u = (t - k[i].T) / h, u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * f(k[i]) + (u3 - 2 * u2 + u) * h * Tan(i) + (3 * u2 - 2 * u3) * f(k[i + 1]) + (u3 - u2) * h * Tan(i + 1);
        }
        internal static (Vector3 p, Quaternion r) At(Key[] k, float t)
        {
            if (t <= k[0].T) return (k[0].P, Quaternion.Euler(k[0].R)); if (t >= k[^1].T) return (k[^1].P, Quaternion.Euler(k[^1].R)); int i = 0; while (t > k[i + 1].T) i++;
            return (new(Cubic(k, i, t, x => x.P.x), Cubic(k, i, t, x => x.P.y), Cubic(k, i, t, x => x.P.z)), Quaternion.Euler(Cubic(k, i, t, x => x.R.x), Cubic(k, i, t, x => x.R.y), Cubic(k, i, t, x => x.R.z)));
        }

        static DemoWeapon _w; static float _t = -1f; static bool _tac, _first, _moved, _quit; static Transform _mag, _handle; static Vector3 _p0; static Quaternion _r0;
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController _pc; static AnimationClip _clip;
        public static bool Running => _t >= 0f; public static float TimeForTest => _t; public static float GripGap, ReachForTest, FreezeForTest = -1f; public static bool TacForTest;
        public static void Start(DemoWeapon w)
        {
            if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip;
            _live = Lively && !File.Exists(Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPNewWeapon", "fams_reload_old.txt")); _amp = UnityEngine.Random.Range(0.92f, 1.08f); _phase = UnityEngine.Random.Range(0f, 6.28f);
            _t = 0f; _first = true; _tac = false; ReachForTest = 0f; GripGap = 0f; _mag = w.transform.Find("FAMS_mag"); _handle = w.transform.Find("FAMS_handle");
        }
        // 右手：弾倉がグリップのすぐ後ろにあるので、手首を外へ少し回し、ひじを右へ開いて、前腕を弾倉の右横に通す（構え・照準・リロードの全部）
        static Transform _up; static Vector3 _up0, _shoulder = new(0.32f, -0.06f, 0.1f); static float _yaw = -20f; static Vector3 _open = new(0.26f, -0.1f, 0f); static readonly Vector3 GripAt = new(0f, -0.085f, -0.125f);
        public static void Hold(DemoWeapon w) { HoldRight(w); HoldLeft(w); }
        public static void HoldRight(DemoWeapon w)
        {
            var h = Hands.Right.Hand; var q = w.transform.rotation * Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Inverse(w.transform.rotation); var c = w.transform.TransformPoint(GripAt);
            var p = c + q * (h.position - c); Hands.Reach(Hands.Right, p, q * h.rotation, p + w.transform.rotation * _open);
        }
        // 左手（グリップを付けていないとき）：指がハンドガードに入らないよう、手を 4mm 下げて指を少し開く。ほかのグリップの持ち方には何もしない
        static void HoldLeft(DemoWeapon w)
        {
            var root = w.transform; if (root.Find("FPC_vgrip") != null) return; bool ang = root.Find("FPC_agrip") != null; var h = Hands.Left.Hand; var probe = Joints(0)[0]; if (probe == null || Grips.Same(probe.localRotation, _lastSet)) return;   // 直した形のまま（ゲームが書き直していない）なら重ねない
            if (ang) { Curl(f => Of(_angC, f, 1f)); _lastSet = probe.localRotation; return; }   // アングルフォアグリップ：指先だけ開く
            var g = root.rotation; var turn = g * Quaternion.AngleAxis(_holdR.magnitude, _holdR.normalized) * Quaternion.Inverse(g); var c = h.position + h.rotation * Palm; var r = turn * h.rotation;
            Hands.Reach(Hands.Left, c + g * _holdP - r * Palm, r); Curl(f => Of(_holdC, f, 1f)); _lastSet = probe.localRotation;
        }
        static void Stop() { _t = -1f; _quit = true; Restore(); Parts(Vector3.zero, Quaternion.identity, 0f); _w = null; }
        static void Parts(Vector3 p, Quaternion r, float pull) { if (_mag != null) { _mag.localPosition = p; _mag.localRotation = r; } if (_handle != null) _handle.localPosition = new Vector3(0f, 0f, -pull); }
        public static void LateTick()
        {
            if (Running && (_w == null || !_w.isActiveAndEnabled)) Stop();
            if (!_quit) return; _quit = false; if (_pc == null || _clip == null) return;
            var l = _pc._slotMixer?._playables; if (l == null || l.Count == 0) return; var p = l[l.Count - 1].playable;
            if (!p.GetHandle().IsValid() || p.GetAnimationClip()?.Pointer != _clip.Pointer) return; _pc.StopAnimation(0.15f);
        }
        // 銃の傾きは表示の間だけ（次のコマでゲームが腕を決める前に戻す）
        public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }

        public static void Apply(DemoWeapon w, Transform rig)
        {
            if (_w == null || _w.Pointer != w.Pointer || !w.isActiveAndEnabled) { Stop(); return; }
            if (!Pd90Reload.Arms(rig)) return;
            if (_fingers == null) Pose();
            if (_first) { _first = false; _tac = ReloadSpeed.TacticalRunning; } else _t += Time.deltaTime * ReloadSpeed.CurrentSpeed * Rate;
            if (FreezeForTest >= 0f) { _t = FreezeForTest; _tac = TacForTest; }
            if (_t >= (_tac ? Cut + Back : End)) { Stop(); return; }
            float t = _t, back = _tac ? (_live ? Snap(t, Cut, Cut + Back) : Ease(t, Cut, Cut + Back)) : 0f; var bone = w.transform.parent; _p0 = w.transform.localPosition; _r0 = w.transform.localRotation;
            // 銃：グリップの所を中心に傾ける。右手は銃に付いたまま
            var (gp, gr) = At(_live ? _gunL : _gun, _tac ? Mathf.Min(t, _live ? 2.27f : Cut) : t); if (_live) gr = Quaternion.SlerpUnclamped(Quaternion.identity, gr, 1f + (_amp - 1f) * 0.6f);
            gp = Vector3.Lerp(gp, Vector3.zero, back); gr = Quaternion.Slerp(gr, Quaternion.identity, back);
            if (_live)
            {
                Life(t, _tac ? Cut + Back : End, ref gp, ref gr);
                // 弾が残っているとき：構えに戻った勢いで少し沈んでから止まる
                if (_tac && t > Cut) { float x = (t - Cut) / Back, d = Mathf.Sin(Mathf.PI * Mathf.Clamp01((x - 0.35f) / 0.65f)); d *= d; gp += new Vector3(0f, -0.007f * d, -0.004f * d); gr = Quaternion.Euler(2.2f * d, 0f, 3f * d) * gr; }
            }
            var hr = Hands.Right.Hand; var hl = Hands.Left.Hand; Vector3 In(Transform x) => w.transform.InverseTransformPoint(x.position); Quaternion Rin(Transform x) => Quaternion.Inverse(w.transform.rotation) * x.rotation;
            var rp = In(hr); var rr = Rin(hr); var lp0 = In(hl); var lr0 = Rin(hl); var el0 = bone.InverseTransformPoint(Hands.Left.Low.position);
            var piv = _p0 + _r0 * Pivot; w.transform.localPosition = piv + gp + gr * (_p0 - piv); w.transform.localRotation = gr * _r0; _moved = true;
            // 右肩は画面の外。弾倉の右を前腕が通るように、リロードの間だけ外へ逃がす（次のコマの前に戻す）
            float sh = Ease(t, 0.06f, 0.42f) * (_tac ? 1f - back : 1f - Ease(t, 3.13f, 3.66f)); _up = Hands.Right.Up; _up0 = _up.localPosition; _up.position += bone.TransformVector(_shoulder * sh);
            var rw = w.transform.TransformPoint(rp); Hands.Reach(Hands.Right, rw, w.transform.rotation * rr, rw + w.transform.rotation * _open); GripGap = Mathf.Max(GripGap, (hr.position - rw).magnitude);
            // 弾倉・レバー
            var (mp, mr) = At(_live ? _magL : _magK, t); float pull = _tac ? 0f : _pull * Ease(t, 2.81f, 2.98f) * (1f - Mathf.Clamp01((t - 3.05f) / 0.05f));
            var seat = MagAt; Parts(mp + seat - mr * seat, mr, pull);
            // 左手（銃から見て）：構え → 弾倉 →（空のとき）レバー → 構え
            var gripP = seat + mp + mr * (_solid ? GripP - seat : _grab); var gripR = mr * (_solid ? GripR : Quaternion.Euler(_grabTurn) * _gripRot);
            float a = _live ? Snap(t, 0.05f, 0.44f) : Ease(t, 0.06f, 0.45f), leave = _tac ? back : _live ? Snap(t, 2.15f, 2.73f) : Ease(t, 2.14f, 2.71f), home = _tac ? 0f : _live ? Snap(t, 3.12f, 3.62f) : Ease(t, 3.11f, 3.59f);   // レバーと弾倉の時刻はリロードの音に合わせた（抜く 0.48・引く 2.83〜2.95・戻る 3.10）
            var hookR = Quaternion.LookRotation(Vector3.Cross(_hookX, _hookY), _hookY); var hookP = LeverAt + new Vector3(0f, 0f, -pull) + _hook - hookR * Palm; if (_solid) { hookR = HookR; hookP = HookP - new Vector3(0f, 0f, pull); }
            Vector3 lp; Quaternion lr; (lp, lr) = Along(_in, lp0, lr0, gripP, gripR, a);
            if (leave > 0f) { (lp, lr) = _tac ? Along(_back, gripP, gripR, lp0, lr0, leave) : Along(_up2, gripP, gripR, hookP, hookR, leave); }
            if (home > 0f) { (lp, lr) = Along(_home, hookP, hookR, lp0, lr0, home); }
            var want = w.transform.TransformPoint(lp); float busy = _tac ? a * (1f - back) : a * (1f - home);
            var elbow = Vector3.Lerp(el0, bone.InverseTransformPoint(want) + _elbow, busy);
            var elbowW = bone.TransformPoint(elbow); if (_solid && !_tac) elbowW = Vector3.Lerp(elbowW, w.transform.TransformPoint(HookElbow - new Vector3(0f, 0f, pull * 0.5f)), leave * (1f - home));   // レバーの間は、前腕が手とまっすぐ続く所へ肘を置く
            Hands.Reach(Hands.Left, want, w.transform.rotation * lr, elbowW); ReachForTest = Mathf.Max(ReachForTest, (hl.position - want).magnitude);
            // 指：手を動かしている間は力を抜いて開き、弾倉・レバー・銃に触れる直前にだけその形へ閉じる（ずっと曲げたままで「猫の手」に見えた。2026-12-23 ユーザー指摘）
            var way = home > 0f ? _home : leave > 0f ? (_tac ? _back : _up2) : _in;
            float open, shape = 0f, hold;   // open 開いた手・shape レバーの形・hold 構えの形からの混ざり
            if (home > 0f) { shape = 1f; open = Ease(home, 0f, way.F0); hold = 1f - Ease(home, way.F1, 1f); }
            else if (leave > 0f && _tac) { open = Ease(leave, 0f, way.F0); hold = 1f - Ease(leave, way.F1, 1f); }
            else if (leave > 0f) { shape = Ease(leave, 0.35f, 0.7f); open = Ease(leave, 0f, way.F0) * (1f - Ease(leave, way.F1, 1f)); hold = 1f; }
            else { open = 1f - Ease(a, way.F1, 1f); hold = Ease(a, 0f, way.F0); }
            for (int i = 0; i < _fingers.Length; i++) { var f = Hands.Left.Fingers[i]; f.localRotation = Quaternion.Slerp(f.localRotation, Quaternion.Slerp(Quaternion.Slerp(_fingers[i], _hookF[i], shape), _openF[i], open), hold); }
            if (_live) Clear(t);
            // 縦のグリップ：閉じた指がグリップを突き抜けないよう、離す時と戻す時は指を開いたまま通し、最後に握る（research/fams の openv2.py）
            if (w.transform.Find("FPC_vgrip") != null)
            {
                float q = !_live ? t : t < 0.5f ? Old(t, 0.05f, 0.44f, 0.06f, 0.45f) : _tac ? (t > Cut ? Old(t, Cut, Cut + Back, Cut, Cut + Back) : t) : t > 3.12f ? Old(t, 3.12f, 3.62f, 3.11f, 3.59f) + Mathf.Max(0f, t - 3.62f) : t;   // 手が同じ所にいたときの、前の動きの時刻
                float e = _tac ? Cut + Back : 3.62f, u = _tac ? e - 0.25f : e - 0.33f, v = -48f * Mathf.Max(Ease(q, 0f, 0.07f) * (1f - Ease(q, 0.18f, 0.30f)), Ease(q, u, u + 0.08f) * (1f - Ease(q, e - 0.08f, e)));
                if (v < -0.1f) Curl(f => f == 4 ? (v * -0.6f, v * -0.3f, 0f) : (v, v * 0.6f, v * 0.3f));
            }
        }
        // 弾倉をつかむ手の形：AKSU のリロードの、新しい弾倉を持って差し込む所
        static void Solid(Quaternion[] q) { for (int i = 0; i < 15; i++) { var b = UnpHand._bones[i]; b.parent.rotation = Hands.Left.Hand.rotation * q[i] * Quaternion.Inverse(b.localRotation); } }
        static void Pose()
        {
            var (bone, hand, fingers) = Pd90Reload.Sample(_arm, 2.10f); _gripRot = Quaternion.Inverse(bone.rotation) * hand.rotation; _fingers = new Quaternion[Hands.Left.Fingers.Length];
            for (int i = 0; i < _fingers.Length; i++) _fingers[i] = fingers[i] != null ? fingers[i].localRotation : Hands.Left.Fingers[i].localRotation;
            // レバーに掛ける指の形：つかむ形から曲げ足した物（1 度だけ作る）
            var keep = Hands.Left.Fingers.Select(x => x.localRotation).ToArray(); void Set(Quaternion[] q) { for (int i = 0; i < q.Length; i++) Hands.Left.Fingers[i].localRotation = q[i]; }
            Set(_fingers); if (_solid = UnpHand.Bones(Hands.Left.Hand)) Solid(GripF);
            else Curl(f => Of(_grabC, f, 1f));
            var g = Hands.Left.Fingers.Select(x => x.localRotation).ToArray(); Set(_fingers); Curl(f => Of(_openC, f, 1f)); _openF = Hands.Left.Fingers.Select(x => x.localRotation).ToArray();
            Set(_fingers); _fingers = g; if (_solid) Solid(HookF); else Curl(f => Of(_hookC, f, 1f));
            _hookF = Hands.Left.Fingers.Select(x => x.localRotation).ToArray(); for (int i = 0; i < keep.Length; i++) Hands.Left.Fingers[i].localRotation = keep[i];
        }

        // 調整用（テストだけが呼ぶ）：動きの値をファイルから読み直す
        public static void LoadForTest(string file)
        {
            var g = new List<Key>(); var m = new List<Key>();
            foreach (var line in File.ReadAllLines(file))
            {
                var s = line.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries); if (s.Length < 2) continue; var v = s.Skip(1).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); Vector3 V() => new(v[0], v[1], v[2]);
                Way R() => new(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8]);
                Key K() => new(v[0], v[1], v[2], v[3], v.Length > 4 ? v[4] : 0f, v.Length > 5 ? v[5] : 0f, v.Length > 6 ? v[6] : 0f);
                switch (s[0]) { case "gun": g.Add(K()); break; case "mag": m.Add(K()); break; case "grab": _grab = V(); break; case "grabturn": _grabTurn = V(); break; case "hook": _hook = V(); break; case "hookx": _hookX = V().normalized; break; case "hooky": _hookY = V().normalized; break; case "in": _in = R(); break; case "up": _up2 = R(); break; case "home": _home = R(); break; case "back": _back = R(); break; case "hookc": _hookC = v; _fingers = null; break; case "openc": _openC = v; _fingers = null; break; case "grabc": _grabC = v; _fingers = null; break; case "fk": _fk = v; break; case "holdc": _holdC = v; break; case "holdp": _holdP = V(); break; case "holdr": _holdR = V(); break; case "elbow": _elbow = V(); break; case "pull": _pull = v[0]; break; case "yaw": _yaw = v[0]; break; case "shoulder": _shoulder = V(); break; case "open": _open = V(); break; }
            }
            if (g.Count > 1) _gun = g.ToArray(); if (m.Count > 1) _magK = m.ToArray();
        }
    }
}
