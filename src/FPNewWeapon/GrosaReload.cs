using System;
using FPModOption;
using UnityEngine;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Key = FPNewWeapon.FamsReload.Key;

namespace FPNewWeapon
{
    // GROSA のリロード（自作の動き。2027-01-01）：弾倉がグリップの後ろ、引くハンドルが右の後ろにある 7.62x39 のブルパップ
    //   弾倉の入れ替えは RFV と同じ流れ（左手）。撃ち切ったときは、左手が構えへ戻って銃を支え、銃を左へ倒して右手で右のハンドルを引く（実銃と同じ。手の形は AK の引き方に合わせた物。research/gl）
    //   撃ったとき、遊底と一体のハンドルが往復する（AK と同じ）。時間・音は元の武器（AKSU）のリロードの物
    public static class GrosaReload
    {
        const float Len = 4.467f, Cut = 2.12f, Back = 0.55f, End = 3.80f, Pull = 0.078f;
        // 銃（構えからのずれ。グリップを中心に回す。x 右・y 上・z 前、m・度）
        static readonly Key[] _gun = { new(0f, 0f, 0f, 0f), new(0.07f, 0.004f, -0.007f, -0.004f, 1.8f, 0.5f, 2.5f), new(0.31f, -0.034f, 0.176f, 0.080f, -24f, -13f, -50f), new(0.43f, -0.028f, 0.162f, 0.080f, -18f, -10f, -41f), new(0.50f, -0.029f, 0.166f, 0.080f, -20f, -11f, -43f),
            new(0.61f, -0.042f, 0.144f, 0.083f, -13f, -15f, -34f), new(0.77f, -0.024f, 0.178f, 0.076f, -26f, -8f, -50f), new(1.00f, -0.031f, 0.163f, 0.082f, -19f, -12f, -39f), new(1.24f, -0.022f, 0.155f, 0.086f, -16f, -6f, -32f), new(1.50f, -0.036f, 0.175f, 0.077f, -24f, -17f, -53f), new(1.72f, -0.030f, 0.165f, 0.080f, -19f, -13f, -46f),
            new(1.93f, -0.032f, 0.156f, 0.082f, -16f, -14f, -49f), new(2.05f, -0.025f, 0.186f, 0.074f, -28f, -9f, -39f), new(2.17f, -0.031f, 0.162f, 0.081f, -18f, -12f, -46f), new(2.27f, -0.026f, 0.158f, 0.080f, -20f, -10f, -42f),
            // 左へ倒して右のハンドルを見せる（z 回りが正＝右側が上がる）
            new(2.64f, -0.030f, 0.040f, 0.120f, -6f, -10f, 26f), new(2.80f, -0.030f, 0.048f, 0.130f, -7f, -11f, 31f), new(2.99f, -0.030f, 0.044f, 0.104f, -9f, -12f, 35f), new(3.05f, -0.030f, 0.045f, 0.110f, -8f, -11f, 32f), new(3.13f, -0.024f, 0.048f, 0.126f, -4f, -8f, 22f), new(3.25f, -0.018f, 0.032f, 0.075f, -6f, -8f, 23f),
            new(3.56f, 0.002f, -0.009f, -0.003f, 2.4f, 1f, 4f), new(3.69f, 0.001f, 0.002f, 0.002f, -0.7f, 0f, -0.9f), new(3.80f, 0f, 0f, 0f) };
        // 弾倉（差さった位置からのずれ。銃から見て）：後ろの受けが深いので、7cm まっすぐ下げてから傾ける
        static readonly Key[] _magK = { new(0.46f, 0f, 0f, 0f), new(0.54f, 0f, -0.012f, 0f), new(0.63f, -0.002f, -0.074f, 0.002f, 0f, 0f, -1f), new(0.75f, -0.070f, -0.200f, 0f, 9f, 0f, -16f), new(0.96f, -0.19f, -0.42f, -0.06f, 22f, 0f, -36f), new(1.30f, -0.19f, -0.42f, -0.04f, 20f, 0f, -36f),
            new(1.55f, -0.048f, -0.152f, 0.006f, 7f, 0f, -13f), new(1.68f, -0.010f, -0.098f, 0.003f, 1f, 0f, -3f), new(1.80f, 0f, -0.074f, 0f), new(1.89f, 0f, -0.030f, 0f), new(1.97f, 0f, -0.024f, 0f), new(2.04f, 0f, 0f, 0f) };
        static readonly (float t, float a)[] _hits = { (0.61f, 1.4f), (2.04f, 2.4f), (3.11f, 1.8f) };
        static readonly Vector3 Pivot = new(0f, -0.080f, -0.140f), MagAt = new(0f, -0.075f, -0.272f), Shoulder = new(0.32f, -0.06f, 0.1f), Open = new(0.26f, -0.1f, 0f), ElbowOff = new(-0.14f, -0.22f, -0.10f);
        static readonly HandPath.Pose Mag = new() { P = new(-0.04759f, -0.17754f, -0.25869f), R = new(0.11400f, 0.95001f, 0.25898f, -0.13196f), F = new Quaternion[] { new(0.60158f, -0.76829f, 0.16506f, -0.14344f), new(0.97739f, -0.11226f, 0.08387f, -0.15834f), new(0.95756f, 0.25305f, -0.01821f, -0.13677f), new(-0.63145f, 0.76922f, -0.07973f, 0.05664f), new(0.99472f, 0.07492f, -0.01876f, -0.06762f), new(0.91548f, 0.39354f, -0.04201f, -0.07248f), new(0.56293f, -0.81100f, 0.06204f, -0.14673f), new(0.99869f, 0.00726f, -0.01338f, -0.04893f), new(0.90615f, 0.40653f, -0.11329f, 0.02813f), new(0.65344f, -0.75283f, 0.06476f, -0.04553f), new(0.96214f, -0.26378f, -0.05721f, -0.03784f), new(0.85569f, 0.45170f, -0.25071f, -0.03013f), new(-0.29377f, 0.55954f, -0.18215f, 0.75328f), new(0.34775f, -0.37939f, 0.20132f, -0.83343f), new(0.30575f, -0.54310f, 0.17683f, -0.76177f) } };
        // 右手（ハンドルに掛けた形。銃から見て）：手の甲を外に向け、人差し指と中指をハンドルの前へ掛ける、AK の引き方（2027-01-02 ユーザー：他の武器のレバーを引く手に合わせる。research/gl/fit2.py・path.py）
        static readonly HandPath.Pose Fist = new() { P = new(0.09168f, -0.02640f, -0.29171f), E = new(0.12168f, -0.11140f, -0.48671f), R = new(-0.39333f, 0.66890f, 0.11742f, -0.61974f), F = new Quaternion[] { new(0.09744f, 0.18587f, 0.50272f, 0.83859f), new(-0.08419f, -0.05634f, 0.09924f, -0.98989f), new(0.07543f, -0.05925f, -0.31758f, 0.94337f), new(0.03479f, 0.07156f, 0.47132f, 0.87837f), new(0.04811f, -0.07478f, -0.20783f, 0.97411f), new(0.05937f, -0.10213f, -0.33219f, 0.93578f), new(-0.09952f, -0.10761f, 0.19303f, 0.97018f), new(0.03264f, -0.30131f, -0.79492f, 0.52560f), new(0.04758f, -0.25875f, -0.96133f, -0.08140f), new(0.14585f, 0.14601f, -0.21464f, -0.95464f), new(0.03185f, -0.38842f, -0.69611f, 0.60295f), new(0.11635f, -0.32332f, -0.92428f, -0.16623f), new(0.69244f, 0.38522f, 0.33263f, 0.51136f), new(0.56075f, 0.53200f, 0.07697f, 0.62977f), new(0.33369f, 0.64283f, -0.23209f, 0.64927f) } };
        static readonly HandPath.Way In = new(new(-0.0546f, -0.1375f, -0.0793f), new(-0.0537f, -0.0721f, 0.0892f), 60f), Away = new(new(-0.1439f, -0.0064f, 0.0669f), new(-0.0886f, -0.1361f, -0.1140f), 60f),
            Up = new(new(0.00891f, -0.04362f, -0.00065f), new(0.04771f, -0.01829f, 0.00043f), 56f, 2, 0.013f, Vector3.zero), Down = new(new(0.00458f, -0.05210f, 0.00070f), new(0.09421f, -0.00115f, 0.00238f), 65f, 2, 0.013f, Vector3.zero) /* ハンドルからグリップへ、逆向きにたどる */;

        // ---------- 右手の指 ----------
        static Transform[] _rb; static IntPtr _rbOf;
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        static bool RightBones()
        {
            var h = Hands.Right.Hand; if (_rb != null && _rbOf == h.Pointer && _rb[0] != null) return true; _rbOf = h.Pointer; var o = new Transform[15];
            for (int f = 0; f < 5; f++) for (int k = 0; k < 3; k++)
            {
                string joint = "Right_" + Fingers[f] + (k == 0 ? "Proximal" : k == 1 ? "Intermediate" : "Distal"), bone = k == 0 ? "Right_" + Fingers[f] + "Proximal" : Fingers[f].ToLowerInvariant() + "_0" + (k + 1) + "_r";
                foreach (var t in Hands.Right.Fingers) if (t.name == joint && t.Find(bone) is { } b) { o[f * 3 + k] = b; break; }
                if (o[f * 3 + k] == null) { Core.LogOnce("grosa-hand", "[nw] GROSA: right finger bone not found: " + bone); _rb = null; return false; }
            }
            _rb = o; return true;
        }
        static HandPath.Pose GetRight(Transform root)
        {
            var h = Hands.Right.Hand; var o = new HandPath.Pose { P = root.InverseTransformPoint(h.position), E = root.InverseTransformPoint(Hands.Right.Low.position), R = Quaternion.Inverse(root.rotation) * h.rotation, F = new Quaternion[15] };
            for (int i = 0; i < 15; i++) o.F[i] = Quaternion.Inverse(h.rotation) * _rb[i].rotation; return o;
        }
        static void PutRight(Transform root, HandPath.Pose p)
        {
            var a = Hands.Right; var to = root.TransformPoint(p.P) - a.Up.position; float arm = (a.Low.position - a.Up.position).magnitude + (a.Hand.position - a.Low.position).magnitude, over = to.magnitude - arm * 0.965f;
            if (over > 0f) a.Up.position += to.normalized * over;   // 腕が足りない分は肩（画面の外）を送る。元の位置は _upR が覚えている
            Hands.Reach(a, root.TransformPoint(p.P), root.rotation * p.R, root.TransformPoint(p.E));
            for (int i = 0; i < 15; i++) { var o = _rb[i]; o.parent.rotation = a.Hand.rotation * p.F[i] * Quaternion.Inverse(o.localRotation); }
        }

        public static bool Ready; static AnimationClip _clip0;
        static float Rate = 1f;   // 借りている元のリロードの長さが変わったら、動き全体をその長さに合わせる
        public static void Setup(DemoWeapon dw)
        {
            Ready = false; if (!Hands.Hooked) return; var clip = dw.reloadClip?.clip;
            Rate = ReloadShape.Rate(clip, Len); if (Rate <= 0f) { Core.Log($"[nw] GROSA: the donor's reload changed ({clip?.length}), it is kept"); return; }
            Asset Quiet(Asset src) { var a = UnityEngine.Object.Instantiate(src); a.name = src.name + "_GROSA"; a.hideFlags = HideFlags.DontUnloadUnusedAsset; var b = a.blendTime; b.blendInTime = 1e9f; a.blendTime = b; a.curves = new Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.AnimCurve>(); return a; }   // 腕には流さない：FAMS・PM40 と同じ
            var e = dw.reloadEmptyClip ?? dw.reloadClip; dw.reloadClip = Quiet(dw.reloadClip); dw.reloadEmptyClip = Quiet(e); _clip0 = clip; Ready = true;
        }

        static DemoWeapon _w; static float _t = -1f, _amp = 1f, _phase; static bool _tac, _first, _moved, _quit; static Transform _mag, _handle, _up, _upR; static Vector3 _p0, _up0, _upR0; static Quaternion _r0;
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController _pc; static AnimationClip _clip;
        public static bool Running => _t >= 0f; public static float TimeForTest => _t; public static float ReachForTest, GripGap, GrabForTest, FreezeForTest = -1f; public static bool TacForTest;
        public static void Start(DemoWeapon w)
        {
            if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip;
            _amp = UnityEngine.Random.Range(0.95f, 1.05f); _phase = UnityEngine.Random.Range(0f, 6.28f); _t = 0f; _first = true; _tac = false; ReachForTest = GripGap = 0f; _mag = w.transform.Find("GROSA_mag"); _handle = w.transform.Find("GROSA_handle");
        }
        static void Parts(Vector3 p, Quaternion r, float pull) { if (_mag != null) { _mag.localPosition = p; _mag.localRotation = r; } if (_handle != null) _handle.localPosition = new Vector3(0f, 0f, -pull); }
        static void Stop() { _t = -1f; _quit = true; Restore(); Parts(Vector3.zero, Quaternion.identity, 0f); _w = null; }
        // 銃の傾きと肩の移動は表示の間だけ（次のコマでゲームが腕を決める前に戻す）
        public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } if (_upR != null) { _upR.localPosition = _upR0; _upR = null; } if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }
        public static void LateTick()
        {
            if (Running && (_w == null || !_w.isActiveAndEnabled)) Stop(); Cycle();
            if (!_quit) return; _quit = false; var l = _pc?._slotMixer?._playables;
            if (l != null && l.Count > 0 && _clip != null) { var p = l[l.Count - 1].playable; if (p.GetHandle().IsValid() && p.GetAnimationClip()?.Pointer == _clip.Pointer) _pc.StopAnimation(0.15f); }
        }
        // 撃つと遊底とハンドルが一往復（骨は使わない）
        const float CycleTime = 0.075f, CycleLen = 0.075f; static DemoWeapon _cw; static Transform _ch; static int _seen, _ammo; static float _fired = -1f; static bool _out; public static float CycleForTest;
        static void Cycle()
        {
            var w = Weapons.Active(); if (w == null || Weapons.IdOf(w) != 90013) { _cw = null; _ch = null; return; }
            if (_cw == null || _cw.Pointer != w.Pointer || _ch == null) { _cw = w; _ch = w.transform.Find("GROSA_handle"); _seen = Guns.Shots; _ammo = -1; _fired = -1f; _out = false; }
            if (_ch == null) return; int a = w.SelectedMag?.AmmoCount ?? -1; if (Guns.Fired(ref _seen, _ammo, a, _fired)) _fired = Time.time; _ammo = a; if (Running) { _fired = -1f; _out = false; return; }
            if (_fired < 0f) { if (_out) { _out = false; _ch.localPosition = Vector3.zero; } return; }
            float k = (Time.time - _fired) / CycleTime, z = k >= 1f ? 0f : CycleLen * (k < 0.4f ? k / 0.4f : (1f - k) / 0.6f); if (k >= 1f) _fired = -1f; _out = z > 0f; _ch.localPosition = new Vector3(0f, 0f, -z); CycleForTest = Mathf.Max(CycleForTest, z);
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
            float sh = Ease(t, 0.06f, 0.42f) * (_tac ? 1f - back : (1f - 0.65f * Ease(t, 2.25f, 2.75f)) * (1f - Ease(t, 3.13f, 3.66f)));  /* 引くときは肩を戻して、腕を後ろから伸ばす */ _upR = Hands.Right.Up; _upR0 = _upR.localPosition; _upR.position += bone.TransformVector(Shoulder * sh);
            var rw = root.TransformPoint(rp); Hands.Reach(Hands.Right, rw, root.rotation * rr, rw + root.rotation * Open); float grab = FamsReload.Snap(t, 2.24f, 2.77f); if (_tac || grab <= 0f) GripGap = Mathf.Max(GripGap, (hr.position - rw).magnitude);
            // 弾倉・レバー
            var (mp, mr) = FamsReload.At(_magK, t); float hand = _tac ? 0f : Pull * Mathf.Pow(Mathf.Clamp01((t - 2.83f) / 0.15f), 1.7f), pull = hand * (1f - Mathf.Clamp01((t - 3.10f) / 0.05f)); Parts(MagAt + mp - mr * MagAt, mr, pull);
            // 右手：グリップ → ハンドル → 引ききって放す → グリップ。引いている間はハンドルと一緒に下がる
            if (!_tac && grab > 0f && RightBones())
            {
                var grip = GetRight(root); var fist = Fist.Shift(new Vector3(0f, 0f, -hand)); float down = FamsReload.Snap(t, 2.99f, 3.56f);   // 手が横へ抜けてから、ハンドルが前へ走る（3.10）
                if (down < 1f) PutRight(root, down > 0f ? HandPath.At(grip, fist, Down, 1f - down) : HandPath.At(grip, fist, Up, grab)); GrabForTest = down > 0f ? 1f - down : grab;
            }
            // 左手（銃から見て）：構え → 弾倉 →（空のとき）レバーを拳で引く → 構え。レバーは引ききって離すので、手はレバーと一緒には前へ戻らない
            Vector3 Elbow(Vector3 p) => root.InverseTransformPoint(bone.TransformPoint(bone.InverseTransformPoint(root.TransformPoint(p)) + ElbowOff));
            start.E = root.InverseTransformPoint(bone.TransformPoint(startElbow));
            var mag = new HandPath.Pose { P = MagAt + mp + mr * (Mag.P - MagAt), R = mr * Mag.R, F = Mag.F }; mag.E = Elbow(mag.P);
            float into = FamsReload.Snap(t, 0.05f, 0.44f); var pose = into < 1f ? HandPath.At(start, mag, SafeWay.Or(w, 's', In), into) : mag;
            float home = _tac ? back : FamsReload.Snap(t, 2.15f, 2.68f); if (home > 0f) pose = HandPath.At(mag, start, SafeWay.Or(w, 't', Away), home);   // 戻る道は弾が残っているときと同じ
            // 腕が伸びきると手が弾倉から遅れる → 足りない分だけ肩（画面の外）を送る（PM40 と同じ）
            var ls = Hands.Left; var to = root.TransformPoint(pose.P) - ls.Up.position; float arm = (ls.Low.position - ls.Up.position).magnitude + (ls.Hand.position - ls.Low.position).magnitude, over = to.magnitude - arm * 0.965f;
            if (over > 0f) { _up = ls.Up; _up0 = _up.localPosition; _up.position += to.normalized * over; }
            HandPath.Put(root, pose); ReachForTest = Mathf.Max(ReachForTest, (Hands.Left.Hand.position - root.TransformPoint(pose.P)).magnitude);
        }
    }
}