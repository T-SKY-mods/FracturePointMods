using System;
using FPModOption;
using UnityEngine;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Key = FPNewWeapon.FamsReload.Key;

namespace FPNewWeapon
{
    // PM40 の左手とリロード（自作の動き。2026-12-25 ユーザー指定「デフォルト状態で左手はマガジンを持つ」）
    //   構えの左手がもう弾倉を握っているので、リロードは握ったまま抜き、新しい弾倉を握って差し込む。弾が残っているときは手を戻す動きがいらない。空のときだけ、左のレバーを拳で引いてから弾倉へ戻る
    //   時間・音は元の武器（AKSU）のリロードの物。右手はグリップを握ったまま。形と通り道は手と銃の形から計算した（research/pm40 の grip.py・hood.py・path3.py・path4.py）
    public static class Pm40Reload
    {
        static readonly HandPath.Pose Mag = new() { P = new(-0.04366f, -0.15206f, 0.11011f), E = new(-0.18720f, -0.19592f, -0.09414f), R = new(-0.05956f, -0.82016f, -0.56019f, 0.09988f), F = new Quaternion[] { new(-0.90108f, 0.38683f, -0.10183f, 0.16746f), new(-0.95439f, -0.26143f, -0.01148f, 0.14375f), new(-0.87393f, -0.46935f, 0.06200f, 0.11004f), new(-0.91026f, 0.40467f, -0.04138f, 0.07715f), new(-0.89421f, -0.44139f, 0.05120f, 0.05430f), new(-0.78319f, -0.61543f, 0.06506f, 0.06022f), new(-0.96201f, 0.25974f, 0.03420f, 0.07687f), new(0.86899f, 0.48879f, -0.07695f, 0.00423f), new(0.73383f, 0.66201f, -0.13318f, 0.07416f), new(-0.92961f, 0.35744f, 0.07442f, 0.05014f), new(-0.98887f, -0.04773f, 0.13288f, 0.04691f), new(-0.76463f, -0.58626f, 0.26665f, 0.02318f), new(-0.41333f, 0.48608f, -0.26401f, 0.72332f), new(-0.46627f, 0.31533f, -0.26287f, 0.78362f), new(-0.39412f, 0.50875f, -0.27468f, 0.71442f) } };
        // レバー：手の甲を上にしてかぶせ、握りこぶしの横の穴（人差し指と親指の輪）にレバーを通して引く（2026-12-25 ユーザー指定。research/pm40/hood.py・path3.py・path4.py）
        static readonly HandPath.Pose Lever = new() { P = new(-0.09903f, -0.05245f, -0.01333f), E = new(-0.31838f, -0.16737f, -0.06739f), R = new(0.26315f, 0.87006f, 0.32661f, 0.25897f), F = new Quaternion[] { new(0.94841f, -0.29278f, 0.11832f, 0.02829f), new(0.87725f, 0.42191f, -0.22738f, 0.02670f), new(0.61855f, 0.71043f, -0.33463f, 0.02657f), new(0.95595f, -0.25272f, 0.03676f, 0.14474f), new(0.83558f, 0.49360f, -0.21332f, 0.11250f), new(0.56270f, 0.77188f, -0.29262f, 0.04402f), new(0.90515f, -0.39915f, -0.03219f, 0.14266f), new(0.89255f, 0.37482f, -0.22120f, 0.11801f), new(0.64770f, 0.68646f, -0.31035f, 0.11373f), new(0.91977f, -0.35436f, -0.08859f, 0.14354f), new(0.86136f, 0.38077f, -0.32960f, 0.06662f), new(0.60306f, 0.67272f, -0.42727f, 0.03472f), new(-0.20245f, 0.85519f, -0.36190f, 0.31094f), new(-0.58852f, 0.36578f, -0.47464f, 0.54275f), new(-0.63847f, 0.30050f, -0.62576f, 0.33239f) } };
        static readonly HandPath.Way Up = new(new(-0.0163f, 0.0053f, 0.0069f), new(-0.0771f, -0.0115f, 0.0397f), 74f), Back_ = new(new(-0.0221f, -0.0099f, 0.0207f), new(-0.0990f, 0.0065f, 0.0151f), 78f);   // どちらも弾倉→レバーの向きで解いた道。戻りは逆にたどる
        const float Len = 4.467f, Cut = 2.12f, Back = 0.55f, End = 3.75f, Pull = 0.090f;
        // 銃（構えからのずれ。グリップを中心に回す。x 右・y 上・z 前、m・度）：本編の AKSU のリロードと同じくらいの傾き。弾倉を抜くときに引かれ、押し込みで跳ね、レバーで引かれて戻る
        static readonly Key[] _gun = { new(0f, 0f, 0f, 0f), new(0.07f, 0.002f, -0.005f, -0.003f, 1.5f, 0.5f, 2f), new(0.32f, 0.045f, 0.058f, 0.020f, -24f, 8f, -36f), new(0.43f, 0.047f, 0.046f, 0.022f, -19f, 7f, -29f), new(0.50f, 0.046f, 0.050f, 0.022f, -21f, 7f, -31f),
            new(0.62f, 0.043f, 0.034f, 0.024f, -14f, 5f, -23f), new(0.77f, 0.050f, 0.058f, 0.018f, -25f, 9f, -36f), new(1.00f, 0.046f, 0.047f, 0.022f, -20f, 7f, -29f), new(1.24f, 0.047f, 0.044f, 0.023f, -18f, 9f, -26f), new(1.52f, 0.050f, 0.054f, 0.019f, -24f, 7f, -37f), new(1.76f, 0.047f, 0.047f, 0.022f, -20f, 7f, -32f),
            new(1.93f, 0.046f, 0.041f, 0.023f, -18f, 6f, -31f), new(2.05f, 0.049f, 0.064f, 0.017f, -27f, 9f, -28f), new(2.17f, 0.046f, 0.045f, 0.022f, -19f, 7f, -32f), new(2.27f, 0.046f, 0.046f, 0.021f, -20f, 7f, -30f),
            new(2.60f, 0.032f, 0.014f, 0.034f, -6f, 4f, -11f), new(2.78f, 0.029f, 0.020f, 0.030f, -10f, 5f, -16f), new(2.99f, 0.030f, 0.009f, 0.000f, -15f, 3f, -22f), new(3.05f, 0.030f, 0.011f, 0.008f, -12f, 3f, -19f), new(3.13f, 0.026f, 0.023f, 0.042f, -4f, 6f, -8f), new(3.24f, 0.027f, 0.016f, 0.026f, -8f, 5f, -12f),
            new(3.52f, 0.002f, -0.008f, -0.003f, 2.2f, 1f, 3.5f), new(3.64f, 0.001f, 0.002f, 0.002f, -0.6f, 0f, -0.8f), new(3.75f, 0f, 0f, 0f) };
        // 弾倉（差さった位置からのずれ。銃から見て）：差し込み口が深いので、8.5cm まっすぐ下げてから傾ける
        static readonly Key[] _magK = { new(0.46f, 0f, 0f, 0f), new(0.53f, 0f, -0.010f, 0f), new(0.62f, 0f, -0.060f, 0f), new(0.67f, 0f, -0.092f, 0f, 0f, 0f, -1f), new(0.80f, -0.040f, -0.190f, -0.045f, 10f, 0f, -12f), new(1.00f, -0.090f, -0.335f, -0.320f, 24f, 0f, -26f), new(1.26f, -0.090f, -0.335f, -0.310f, 24f, 0f, -26f),
            new(1.50f, -0.034f, -0.168f, -0.030f, 8f, 0f, -11f), new(1.64f, -0.004f, -0.106f, -0.002f, 1f, 0f, -2f), new(1.74f, 0f, -0.090f, 0f), new(1.86f, 0f, -0.036f, 0f), new(1.95f, 0f, -0.027f, 0f), new(2.04f, 0f, 0f, 0f) };
        static readonly (float t, float a)[] _hits = { (0.60f, 1.2f), (2.04f, 2.0f), (3.10f, 1.8f) };
        static readonly Vector3 Pivot = new(0f, -0.080f, -0.110f), MagAt = new(0f, -0.120f, 0.170f);

        public static bool Ready; static AnimationClip _clip0;
        public static void Setup(DemoWeapon dw)
        {
            Ready = false; if (!Hands.Hooked) return; var clip = dw.reloadClip?.clip;
            if (clip == null || Mathf.Abs(clip.length - Len) > 0.05f) { Core.Log($"[nw] PM40: the donor's reload changed ({clip?.length}), it is kept"); return; }
            // 腕には流さない（入り方の時間をとても長くした複製）：FAMS・AR75 と同じ
            Asset Quiet(Asset src) { var a = UnityEngine.Object.Instantiate(src); a.name = src.name + "_PM40"; a.hideFlags = HideFlags.DontUnloadUnusedAsset; var b = a.blendTime; b.blendInTime = 1e9f; a.blendTime = b; a.curves = new Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.AnimCurve>(); return a; }
            var e = dw.reloadEmptyClip ?? dw.reloadClip; dw.reloadClip = Quiet(dw.reloadClip); dw.reloadEmptyClip = Quiet(e); _clip0 = clip; Ready = true;
        }

        static DemoWeapon _w; static float _t = -1f, _amp = 1f, _phase; static bool _tac, _first, _moved, _quit; static Transform _mag, _handle; static Vector3 _p0, _up0; static Quaternion _r0; static Transform _up;
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController _pc; static AnimationClip _clip;
        static DemoWeapon _seen; static Transform _seenHandle; static int _ammo = -1, _shots; static float _fired = -1f;
        public static bool Running => _t >= 0f; public static float TimeForTest => _t; public static float HoldForTest, ReachForTest, GripGap, FreezeForTest = -1f; public static bool TacForTest;

        public static void Start(DemoWeapon w)
        {
            if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip;
            _amp = UnityEngine.Random.Range(0.95f, 1.05f); _phase = UnityEngine.Random.Range(0f, 6.28f); _t = 0f; _first = true; _tac = false; ReachForTest = GripGap = 0f; _mag = w.transform.Find("PM40_mag"); _handle = w.transform.Find("PM40_handle"); _cockStart = _cocked; _fired = -1f;
        }
        // 遊底（レバーと一体）：MP40 はオープンボルト。弾があるときは後ろで止まって待ち、撃つと前へ走って戻る。撃ち終わりも後ろで止まる。弾が切れたら前で止まる（2026-12-25 ユーザー指定「実際に動く部品を動かす・止まる所で止める」）
        const float Rest = 0.084f, Fwd = 0.016f, Dwell = 0.026f, BackT = 0.078f, LastT = 0.100f, CloseT = 0.145f, TrigTurn = 11f;
        static bool _cocked, _cockStart, _last, _dash; static float _z;   // _dash：後ろで止まっていた所からの 1 発目（前へ走るコマを入れる）。連射中は撃った瞬間に前へ着いている
        static float _pulled = -9f, _trig; static Transform _trigger; static readonly Vector3 TrigAt = new(0f, -0.049f, -0.073f);
        public static float BoltForTest;
        static void Parts(Vector3 p, Quaternion r, float pull) { if (_mag != null) { _mag.localPosition = p; _mag.localRotation = r; } if (_handle != null) _handle.localPosition = new Vector3(0f, 0f, -pull); }
        static void Stop() { _t = -1f; _quit = true; Restore(); Parts(Vector3.zero, Quaternion.identity, _cocked || _pulled > Time.time - 1f ? Rest : 0f); _w = null; }
        public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }

        public static void LateTick()
        {
            if (Running && (_w == null || !_w.isActiveAndEnabled)) Stop();
            if (_quit)
            {
                _quit = false; var l = _pc?._slotMixer?._playables;
                if (l != null && l.Count > 0 && _clip != null) { var p = l[l.Count - 1].playable; if (p.GetHandle().IsValid() && p.GetAnimationClip()?.Pointer == _clip.Pointer) _pc.StopAnimation(0.15f); }
            }
            Cycle();
        }
        // 撃つと遊底が前へ走り、薬莢を出しながら戻って後ろで止まる。最後の 1 発は戻ったあと前へ出て止まる。引き金も引く
        static void Cycle()
        {
            var w = Weapons.Active(); if (w == null || Guns.Of(Weapons.IdOf(w)) is not { MagHold: true }) { _seen = null; return; }
            int a = w.SelectedMag?.AmmoCount ?? -1;
            if (_seen == null || _seen.Pointer != w.Pointer) { _seen = w; _seenHandle = w.transform.Find("PM40_handle"); _trigger = w.transform.Find("PM40_trigger"); _ammo = -1; _shots = Guns.Shots; _fired = -1f; _trig = 0f; _pulled = -9f; _cocked = a != 0; _z = _cocked ? Rest : 0f; }
            if (Guns.Fired(ref _shots, _ammo, a, _fired)) { _dash = _z > Rest * 0.9f; _fired = Time.time; _last = false; } if (_ammo == 1 && a == 0) _last = true; _ammo = a;
            if (a >= 0) _cocked = a > 0 || Time.time - _pulled < 1f;   // 弾が入るのがリロードの終わりより少し遅れても、前へ戻らないように
            float x = _fired < 0f ? 9f : Time.time - _fired;
            _trig = Mathf.MoveTowards(_trig, x < 0.10f && !Running ? 1f : 0f, Time.deltaTime / (x < 0.10f ? 0.02f : 0.07f));
            if (_trigger != null) { var r = Quaternion.Euler(TrigTurn * _trig, 0f, 0f); _trigger.localRotation = r; _trigger.localPosition = TrigAt - r * TrigAt; }
            if (Running || _seenHandle == null) return;
            float z = _cocked ? Rest : 0f, d0 = _dash ? Dwell : 0.004f, gap = 60f / Mathf.Max(60f, w.fireRate);
            if (_dash && x < Fwd) z = Rest * (1f - x / Fwd);
            else if (x < d0) z = 0f;
            else if (x < BackT) z = Pull * Mathf.Sin(Mathf.PI * 0.5f * (x - d0) / (BackT - d0));
            else if (_last && x < LastT) z = Pull;
            else if (_last && x < CloseT) { float k = (x - LastT) / (CloseT - LastT); z = Pull * (1f - k * k); }
            else if (!_last && x < gap + 0.03f && w.IsInvoking("OnFire")) { float k = Mathf.Clamp01((x - BackT) / Mathf.Max(0.02f, gap - BackT)); z = Pull * (1f - k * k); }   // 撃ち続けている間は後ろで止まらず、ばねで前へ走る（2026-12-25 ユーザー指摘：止まって見えた）
            else if (!_last && x < 9f) { z = Mathf.MoveTowards(_z, Rest, Time.deltaTime * Rest / 0.045f); if (Mathf.Abs(z - Rest) < 1e-4f) _fired = -1f; }
            else _fired = -1f;
            _z = z;
            _seenHandle.localPosition = new Vector3(0f, 0f, -z); BoltForTest = z; if (z > Guns.MaxBack) Guns.MaxBack = z;
        }

        static float Ease(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, (t - a) / (b - a));
        // 構え・照準：左手を弾倉へ。ゲームの左手（HandShift で弾倉のそばに置いてある）が離れているとき（走る・持ち替えなど）は、その分だけ弱める
        public static void Hold(DemoWeapon w)
        {
            HoldForTest = 0f; if (Running || Grips.RawLeftForTest || !UnpHand.Bones(Hands.Left.Hand)) return;
            float d = (w.transform.InverseTransformPoint(Hands.Left.Hand.position) - Mag.P).magnitude, n = 1f - Mathf.SmoothStep(0f, 1f, (d - 0.020f) / 0.07f); HoldForTest = n; if (n >= 0.001f) HandPath.Put(w.transform, Mag, n);
        }

        public static void Apply(DemoWeapon w)
        {
            if (_w == null || _w.Pointer != w.Pointer || !w.isActiveAndEnabled) { Stop(); return; }
            if (!UnpHand.Bones(Hands.Left.Hand)) return;
            if (_first) { _first = false; _tac = ReloadSpeed.TacticalRunning; } else _t += Time.deltaTime * ReloadSpeed.CurrentSpeed;
            if (FreezeForTest >= 0f) { _t = FreezeForTest; _tac = TacForTest; }
            float end = _tac ? Cut + Back : End; if (_t >= end) { Stop(); Hold(w); return; }
            float t = _t, back = _tac ? FamsReload.Snap(t, Cut, end) : 0f; var root = w.transform; _p0 = root.localPosition; _r0 = root.localRotation;
            var (gp, gr) = FamsReload.At(_gun, _tac ? Mathf.Min(t, 2.27f) : t); gr = Quaternion.SlerpUnclamped(Quaternion.identity, gr, _amp); gp = Vector3.Lerp(gp, Vector3.zero, back); gr = Quaternion.Slerp(gr, Quaternion.identity, back);
            // 当たったときの揺れと、支える腕の小さな揺れ（始めと終わりは 0）
            float shake = 0f; foreach (var h in _hits) if (t > h.t && !(_tac && h.t > Cut)) { float x = t - h.t; shake += h.a * Mathf.Exp(-13f * x) * Mathf.Sin(58f * x); }
            float q = Mathf.SmoothStep(0f, 1f, t / 0.35f) * Mathf.SmoothStep(0f, 1f, (end - t) / 0.45f), a = Mathf.Sin(7.3f * t + _phase), b = Mathf.Sin(11.9f * t + 1.7f * _phase), c = Mathf.Sin(5.1f * t + 2.3f * _phase);
            gr *= Quaternion.Euler(shake + q * (0.8f * a + 0.35f * b), q * 0.6f * c, -0.7f * shake + q * (1.0f * c - 0.4f * b)); gp += new Vector3(0.0012f * c, 0.0015f * a, -0.0006f * shake) * q;
            if (_tac && t > Cut) { float x = (t - Cut) / Back, d = Mathf.Sin(Mathf.PI * Mathf.Clamp01((x - 0.35f) / 0.65f)); d *= d; gp += new Vector3(0f, -0.006f * d, -0.004f * d); gr = Quaternion.Euler(2f * d, 0f, 2.5f * d) * gr; }
            // 銃をグリップの所を中心に傾ける。右手は銃に付いたまま
            var hr = Hands.Right.Hand; var rp = root.InverseTransformPoint(hr.position); var rr = Quaternion.Inverse(root.rotation) * hr.rotation; var start = HandPath.Get(root);
            var piv = _p0 + _r0 * Pivot; root.localPosition = piv + gp + gr * (_p0 - piv); root.localRotation = gr * _r0; _moved = true;
            var rw = root.TransformPoint(rp); Hands.Reach(Hands.Right, rw, root.rotation * rr); GripGap = Mathf.Max(GripGap, (hr.position - rw).magnitude);
            // 弾倉・レバー
            var (mp, mr) = FamsReload.At(_magK, t); float rest = _cockStart ? Rest : 0f, pull = _tac ? rest : Mathf.Lerp(rest, Pull, Mathf.Pow(Mathf.Clamp01((t - 2.83f) / 0.15f), 1.7f)) - (Pull - Rest) * Mathf.Clamp01((t - 3.05f) / 0.04f);   // 引ききってから、少し戻って掛かる（元の音の「戻る音」に合わせる）
            if (!_tac && t > 2.98f) _pulled = Time.time; Parts(MagAt + mp - mr * MagAt, mr, pull);
            // 左手（銃から見て）：弾倉と一緒に動く →（空のとき）レバーを拳で引く → 弾倉へ
            var pose = new HandPath.Pose { P = MagAt + mp + mr * (Mag.P - MagAt), R = mr * Mag.R, E = Mag.E + mp * 0.5f, F = Mag.F };
            if (!_tac)
            {
                float up = FamsReload.Snap(t, 2.15f, 2.73f), down = FamsReload.Snap(t, 3.12f, 3.62f); var lever = Lever.Shift(new Vector3(0f, 0f, -pull)); lever.E += new Vector3(0.115f, -0.115f, -0.050f) * (0.35f + 0.65f * Mathf.Clamp01(pull / Rest));   // 引くにつれて肘を下げる（真横に張ると手首が折れて見えた）
                if (down > 0f) pose = HandPath.At(Mag, lever, Back_, 1f - down); else if (up > 0f) pose = HandPath.At(Mag, lever, Up, up);
            }
            float n = Ease(t, 0f, 0.12f); if (n < 1f) pose = HandPath.At(start, pose, default, n);   // 始めの左手が弾倉から離れていたとき（走った直後など）
            // 弾倉を抜く・差す所で腕が伸びきると、手が弾倉から遅れて指が 10mm 入った（測定 2026-12-25）→ 足りない分だけ肩（画面の外）を前へ送る。次のコマの前に戻す
            var ls = Hands.Left; var to = root.TransformPoint(pose.P) - ls.Up.position; float arm = (ls.Low.position - ls.Up.position).magnitude + (ls.Hand.position - ls.Low.position).magnitude, over = to.magnitude - arm * 0.965f;
            if (over > 0f) { _up = ls.Up; _up0 = _up.localPosition; _up.position += to.normalized * over; }
            HandPath.Put(root, pose); ReachForTest = Mathf.Max(ReachForTest, (Hands.Left.Hand.position - root.TransformPoint(pose.P)).magnitude);
        }
    }
}
