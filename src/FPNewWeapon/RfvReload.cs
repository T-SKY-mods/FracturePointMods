using System;
using FPModOption;
using UnityEngine;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Key = FPNewWeapon.FamsReload.Key;

namespace FPNewWeapon
{
    // RFV のリロード（自作の動き。2026-12-31）：弾倉がグリップの後ろ、引くレバーが左前にある 7.62mm のブルパップ
    //   銃の傾け方と弾倉の握りは FAMS、レバーの引き方は PM40 の拳（ユーザー指定「レバーは拳で」）。時間・音は元の武器（AKSU）のリロードの物。右手はグリップを握ったまま
    public static class RfvReload
    {
        const float Len = 4.467f, Cut = 2.12f, Back = 0.55f, End = 3.75f, Pull = 0.085f;
        // 銃（構えからのずれ。グリップを中心に回す。x 右・y 上・z 前、m・度）
        static readonly Key[] _gun = { new(0f, 0f, 0f, 0f), new(0.07f, 0.004f, -0.007f, -0.004f, 1.8f, 0.5f, 2.5f), new(0.31f, -0.034f, 0.176f, 0.080f, -24f, -13f, -50f), new(0.43f, -0.028f, 0.162f, 0.080f, -18f, -10f, -41f), new(0.50f, -0.029f, 0.166f, 0.080f, -20f, -11f, -43f),
            new(0.61f, -0.042f, 0.144f, 0.083f, -13f, -15f, -34f), new(0.77f, -0.024f, 0.178f, 0.076f, -26f, -8f, -50f), new(1.00f, -0.031f, 0.163f, 0.082f, -19f, -12f, -39f), new(1.24f, -0.022f, 0.155f, 0.086f, -16f, -6f, -32f), new(1.50f, -0.036f, 0.175f, 0.077f, -24f, -17f, -53f), new(1.72f, -0.030f, 0.165f, 0.080f, -19f, -13f, -46f),
            new(1.93f, -0.032f, 0.156f, 0.082f, -16f, -14f, -49f), new(2.05f, -0.025f, 0.186f, 0.074f, -28f, -9f, -39f), new(2.17f, -0.031f, 0.162f, 0.081f, -18f, -12f, -46f), new(2.27f, -0.026f, 0.158f, 0.080f, -20f, -10f, -42f),
            new(2.60f, 0.030f, 0.012f, 0.040f, -6f, 4f, -12f), new(2.78f, 0.027f, 0.019f, 0.036f, -10f, 5f, -17f), new(2.99f, 0.028f, 0.006f, 0.004f, -15f, 3f, -23f), new(3.05f, 0.028f, 0.009f, 0.012f, -12f, 3f, -20f), new(3.13f, 0.024f, 0.022f, 0.046f, -4f, 6f, -9f), new(3.24f, 0.025f, 0.014f, 0.030f, -8f, 5f, -13f),
            new(3.52f, 0.002f, -0.009f, -0.003f, 2.4f, 1f, 4f), new(3.64f, 0.001f, 0.002f, 0.002f, -0.7f, 0f, -0.9f), new(3.75f, 0f, 0f, 0f) };
        // 弾倉（差さった位置からのずれ。銃から見て）：後ろの受けが深いので、7cm まっすぐ下げてから傾ける
        static readonly Key[] _magK = { new(0.46f, 0f, 0f, 0f), new(0.54f, 0f, -0.012f, 0f), new(0.63f, -0.002f, -0.074f, 0.002f, 0f, 0f, -1f), new(0.75f, -0.070f, -0.200f, 0f, 9f, 0f, -16f), new(0.96f, -0.19f, -0.42f, -0.06f, 22f, 0f, -36f), new(1.30f, -0.19f, -0.42f, -0.04f, 20f, 0f, -36f),
            new(1.55f, -0.048f, -0.152f, 0.006f, 7f, 0f, -13f), new(1.68f, -0.010f, -0.098f, 0.003f, 1f, 0f, -3f), new(1.80f, 0f, -0.074f, 0f), new(1.89f, 0f, -0.030f, 0f), new(1.97f, 0f, -0.024f, 0f), new(2.04f, 0f, 0f, 0f) };
        static readonly (float t, float a)[] _hits = { (0.61f, 1.4f), (2.04f, 2.4f), (3.10f, 2.0f) };
        static readonly Vector3 Pivot = new(0f, -0.080f, -0.150f), MagAt = new(0f, -0.083f, -0.266f), Shoulder = new(0.32f, -0.06f, 0.1f), Open = new(0.26f, -0.1f, 0f), ElbowOff = new(-0.14f, -0.22f, -0.10f);
        static readonly HandPath.Pose Mag = new() { P = new(-0.05991f, -0.19309f, -0.25820f), R = new(-0.17303f, -0.79437f, -0.41364f, 0.40980f), F = new Quaternion[] { new(0.85582f, -0.47500f, 0.20377f, 0.02080f), new(0.97620f, 0.17832f, -0.12322f, 0.00700f), new(0.93002f, 0.32243f, -0.17626f, 0.00537f), new(0.86847f, -0.46168f, 0.11326f, 0.14064f), new(0.73522f, 0.62445f, -0.25088f, 0.08110f), new(-0.20593f, -0.92323f, 0.32289f, 0.03140f), new(0.83751f, -0.52707f, 0.02224f, 0.14238f), new(0.73349f, 0.63353f, -0.24352f, 0.03638f), new(-0.19705f, -0.95502f, 0.22116f, 0.01384f), new(0.84846f, -0.50605f, -0.01043f, 0.15468f), new(0.83103f, 0.45452f, -0.32057f, -0.00530f), new(0.18199f, 0.92780f, -0.30594f, -0.11168f), new(-0.44366f, 0.65403f, 0.03043f, 0.61195f), new(0.45710f, 0.00841f, 0.11089f, -0.88244f), new(-0.41769f, -0.23742f, -0.45465f, 0.74998f) } };
        static readonly HandPath.Pose Lever0 = new() { P = new(-0.09903f, -0.05245f, -0.01333f), E = new(-0.31838f, -0.16737f, -0.06739f), R = new(0.26315f, 0.87006f, 0.32661f, 0.25897f), F = new Quaternion[] { new(0.94841f, -0.29278f, 0.11832f, 0.02829f), new(0.87725f, 0.42191f, -0.22738f, 0.02670f), new(0.61855f, 0.71043f, -0.33463f, 0.02657f), new(0.95595f, -0.25272f, 0.03676f, 0.14474f), new(0.83558f, 0.49360f, -0.21332f, 0.11250f), new(0.56270f, 0.77188f, -0.29262f, 0.04402f), new(0.90515f, -0.39915f, -0.03219f, 0.14266f), new(0.89255f, 0.37482f, -0.22120f, 0.11801f), new(0.64770f, 0.68646f, -0.31035f, 0.11373f), new(0.91977f, -0.35436f, -0.08859f, 0.14354f), new(0.86136f, 0.38077f, -0.32960f, 0.06662f), new(0.60306f, 0.67272f, -0.42727f, 0.03472f), new(-0.20245f, 0.85519f, -0.36190f, 0.31094f), new(-0.58852f, 0.36578f, -0.47464f, 0.54275f), new(-0.63847f, 0.30050f, -0.62576f, 0.33239f) } };
        internal static readonly HandPath.Pose Lever = Lever0.Shift(new Vector3(-0.0180f, 0.0280f, -0.0270f));
        static readonly HandPath.Way In = new(new(-0.0546f, -0.1375f, -0.0793f), new(-0.0537f, -0.0721f, 0.0892f), 60f), Away = new(new(-0.1439f, -0.0064f, 0.0669f), new(-0.0886f, -0.1361f, -0.1140f), 60f),
            Up = new(new(-0.1414f, 0.0320f, 0.0520f), new(-0.0900f, -0.0115f, 0.0397f), 74f), Home = new(new(-0.0850f, 0.0065f, 0.0151f), new(-0.0600f, -0.0600f, -0.0100f), 70f);

        public static bool Ready; static AnimationClip _clip0;
        static float Rate = 1f;   // 借りている元のリロードの長さが変わったら、動き全体をその長さに合わせる
        public static void Setup(DemoWeapon dw)
        {
            Ready = false; if (!Hands.Hooked) return; var clip = dw.reloadClip?.clip;
            Rate = ReloadShape.Rate(clip, Len); if (Rate <= 0f) { Core.Log($"[nw] RFV: the donor's reload changed ({clip?.length}), it is kept"); return; }
            Asset Quiet(Asset src) { var a = UnityEngine.Object.Instantiate(src); a.name = src.name + "_RFV"; a.hideFlags = HideFlags.DontUnloadUnusedAsset; var b = a.blendTime; b.blendInTime = 1e9f; a.blendTime = b; a.curves = new Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.AnimCurve>(); return a; }   // 腕には流さない：FAMS・PM40 と同じ
            var e = dw.reloadEmptyClip ?? dw.reloadClip; dw.reloadClip = Quiet(dw.reloadClip); dw.reloadEmptyClip = Quiet(e); _clip0 = clip; Ready = true;
        }

        static DemoWeapon _w; static float _t = -1f, _amp = 1f, _phase; static bool _tac, _first, _moved, _quit; static Transform _mag, _handle, _up, _upR; static Vector3 _p0, _up0, _upR0; static Quaternion _r0;
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController _pc; static AnimationClip _clip;
        public static bool Running => _t >= 0f; public static float TimeForTest => _t; public static float ReachForTest, GripGap, FreezeForTest = -1f; public static bool TacForTest;
        public static void Start(DemoWeapon w)
        {
            if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip;
            _amp = UnityEngine.Random.Range(0.95f, 1.05f); _phase = UnityEngine.Random.Range(0f, 6.28f); _t = 0f; _first = true; _tac = false; ReachForTest = GripGap = 0f; _mag = w.transform.Find("RFV_mag"); _handle = w.transform.Find("RFV_handle");
        }
        static void Parts(Vector3 p, Quaternion r, float pull) { if (_mag != null) { _mag.localPosition = p; _mag.localRotation = r; } if (_handle != null) _handle.localPosition = new Vector3(0f, 0f, -pull); }
        static void Stop() { _t = -1f; _quit = true; Restore(); Parts(Vector3.zero, Quaternion.identity, 0f); _w = null; }
        // 銃の傾きと肩の移動は表示の間だけ（次のコマでゲームが腕を決める前に戻す）
        public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } if (_upR != null) { _upR.localPosition = _upR0; _upR = null; } if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }
        public static void LateTick()
        {
            if (Running && (_w == null || !_w.isActiveAndEnabled)) Stop();
            if (!_quit) return; _quit = false; var l = _pc?._slotMixer?._playables;
            if (l != null && l.Count > 0 && _clip != null) { var p = l[l.Count - 1].playable; if (p.GetHandle().IsValid() && p.GetAnimationClip()?.Pointer == _clip.Pointer) _pc.StopAnimation(0.15f); }
        }
        static float Ease(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, (t - a) / (b - a));

        public static void Apply(DemoWeapon w)
        {
            if (_w == null || _w.Pointer != w.Pointer || !w.isActiveAndEnabled) { Stop(); return; }
            if (!UnpHand.Bones(Hands.Left.Hand)) return;
            if (_first) { _first = false; _tac = ReloadSpeed.TacticalRunning; } else _t += Time.deltaTime * ReloadSpeed.CurrentSpeed * Rate;
            if (FreezeForTest >= 0f) { _t = FreezeForTest; _tac = TacForTest; }
            float end = _tac ? Cut + Back : End; if (_t >= end) { Stop(); return; }
            float t = _t, back = _tac ? FamsReload.Snap(t, Cut, end) : 0f; var root = w.transform; var bone = root.parent; _p0 = root.localPosition; _r0 = root.localRotation;
            var (gp, gr) = FamsReload.At(_gun, _tac ? Mathf.Min(t, 2.27f) : t); gr = Quaternion.SlerpUnclamped(Quaternion.identity, gr, _amp); gp = Vector3.Lerp(gp, Vector3.zero, back); gr = Quaternion.Slerp(gr, Quaternion.identity, back);
            // 当たったときの揺れと、支える腕の小さな揺れ（始めと終わりは 0）
            float shake = 0f; foreach (var h in _hits) if (t > h.t && !(_tac && h.t > Cut)) { float x = t - h.t; shake += h.a * Mathf.Exp(-13f * x) * Mathf.Sin(58f * x); }
            float q = Mathf.SmoothStep(0f, 1f, t / 0.35f) * Mathf.SmoothStep(0f, 1f, (end - t) / 0.45f), a = Mathf.Sin(7.3f * t + _phase), b = Mathf.Sin(11.9f * t + 1.7f * _phase), c = Mathf.Sin(5.1f * t + 2.3f * _phase);
            gr *= Quaternion.Euler(shake + q * (0.8f * a + 0.35f * b), q * 0.6f * c, -0.7f * shake + q * (1.0f * c - 0.4f * b)); gp += new Vector3(0.0012f * c, 0.0015f * a, -0.0006f * shake) * q;
            if (_tac && t > Cut) { float x = (t - Cut) / Back, d = Mathf.Sin(Mathf.PI * Mathf.Clamp01((x - 0.35f) / 0.65f)); d *= d; gp += new Vector3(0f, -0.007f * d, -0.004f * d); gr = Quaternion.Euler(2.2f * d, 0f, 3f * d) * gr; }
            // 銃をグリップの所を中心に傾ける。右手は銃に付いたまま、右肩は弾倉の右を前腕が通るように外へ（FAMS と同じ）
            var hr = Hands.Right.Hand; var rp = root.InverseTransformPoint(hr.position); var rr = Quaternion.Inverse(root.rotation) * hr.rotation; var start = HandPath.Get(root); var startElbow = bone.InverseTransformPoint(Hands.Left.Low.position);
            var piv = _p0 + _r0 * Pivot; root.localPosition = piv + gp + gr * (_p0 - piv); root.localRotation = gr * _r0; _moved = true;
            float sh = Ease(t, 0.06f, 0.42f) * (_tac ? 1f - back : 1f - Ease(t, 3.13f, 3.66f)); _upR = Hands.Right.Up; _upR0 = _upR.localPosition; _upR.position += bone.TransformVector(Shoulder * sh);
            var rw = root.TransformPoint(rp); Hands.Reach(Hands.Right, rw, root.rotation * rr, rw + root.rotation * Open); GripGap = Mathf.Max(GripGap, (hr.position - rw).magnitude);
            // 弾倉・レバー
            var (mp, mr) = FamsReload.At(_magK, t); float pull = _tac ? 0f : Pull * Mathf.Pow(Mathf.Clamp01((t - 2.83f) / 0.15f), 1.7f) * (1f - Mathf.Clamp01((t - 3.05f) / 0.05f)); Parts(MagAt + mp - mr * MagAt, mr, pull);
            // 左手（銃から見て）：構え → 弾倉 →（空のとき）レバーを拳で引く → 構え。レバーは引ききって離すので、手はレバーと一緒には前へ戻らない
            Vector3 Elbow(Vector3 p) => root.InverseTransformPoint(bone.TransformPoint(bone.InverseTransformPoint(root.TransformPoint(p)) + ElbowOff));
            start.E = root.InverseTransformPoint(bone.TransformPoint(startElbow));
            var mag = new HandPath.Pose { P = MagAt + mp + mr * (Mag.P - MagAt), R = mr * Mag.R, F = Mag.F }; mag.E = Elbow(mag.P);
            float into = FamsReload.Snap(t, 0.05f, 0.44f); var pose = into < 1f ? HandPath.At(start, mag, SafeWay.Or(w, 's', In), into) : mag;
            if (_tac) { if (back > 0f) pose = HandPath.At(mag, start, SafeWay.Or(w, 't', Away), back); }
            else
            {
                float hand = Pull * Mathf.Pow(Mathf.Clamp01((t - 2.83f) / 0.15f), 1.7f), up = FamsReload.Snap(t, 2.15f, 2.73f), down = FamsReload.Snap(t, 3.08f, 3.62f); var lever = Lever.Shift(new Vector3(0f, 0f, -hand)); lever.E += new Vector3(0.115f, -0.115f, -0.050f) * (0.35f + 0.65f * Mathf.Clamp01(hand / Pull));
                if (down > 0f) pose = HandPath.At(lever, start, SafeWay.Or(w, 'e', Home), down); else if (up > 0f) pose = HandPath.At(mag, lever, Up, up);
            }
            // 腕が伸びきると手が弾倉から遅れる → 足りない分だけ肩（画面の外）を送る（PM40 と同じ）
            var ls = Hands.Left; var to = root.TransformPoint(pose.P) - ls.Up.position; float arm = (ls.Low.position - ls.Up.position).magnitude + (ls.Hand.position - ls.Low.position).magnitude, over = to.magnitude - arm * 0.965f;
            if (over > 0f) { _up = ls.Up; _up0 = _up.localPosition; _up.position += to.normalized * over; }
            HandPath.Put(root, pose); ReachForTest = Mathf.Max(ReachForTest, (Hands.Left.Hand.position - root.TransformPoint(pose.P)).magnitude);
        }
    }
}
