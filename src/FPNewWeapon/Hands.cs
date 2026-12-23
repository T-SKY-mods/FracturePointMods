using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // ゲームが腕の形を決めた直後（FPSAnimator.LateUpdate の後）に手を直す。普段の構え・走り・のぞき込みには何もしない
    public static class Hands
    {
        public sealed class Arm { public Transform Up, Low, Hand; public Transform[] Fingers; }
        public static bool Hooked; public static Arm Left, Right; static IntPtr _rig;
        static readonly int Reload = Animator.StringToHash("Reload");

        public static bool Bind(Transform rig)
        {
            if (_rig == rig.Pointer && Left?.Hand != null) return true;
            // 同じ名前の骨がほかにもあるので、肩 → 上腕 → 前腕 → 手 とつながっている物だけを使う
            Arm Get(string s)
            {
                var a = new Arm(); int n = 0;
                foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == s + "_Hand") n++;
                    if (a.Up != null || t.name != s + "_UpperArm" || t.parent?.name != s + "_Shoulder") continue;
                    var l = t.Find(s + "_LowerArm"); var h = l?.Find(s + "_Hand"); if (h == null) continue;
                    a.Up = t; a.Low = l; a.Hand = h;
                }
                if (a.Hand != null) a.Fingers = a.Hand.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(s + "_") && t.Pointer != a.Hand.Pointer).ToArray();
                Core.Log($"[nw] {s} arm {(a.Hand != null ? "ok" : "not found")}, bones with the hand's name: {n}"); return a;
            }
            Left = Get("Left"); Right = Get("Right"); _rig = rig.Pointer;
            return Left.Up != null && Left.Low != null && Left.Hand != null && Right.Up != null && Right.Low != null && Right.Hand != null;
        }

        // 肩と手首の間で肘を曲げて、手を pos・rot へ
        public static void Reach(Arm a, Vector3 pos, Quaternion rot, Vector3? elbow = null)
        {
            Vector3 s = a.Up.position; float u = (a.Low.position - s).magnitude, l = (a.Hand.position - a.Low.position).magnitude; var d = pos - s; float r = Mathf.Clamp(d.magnitude, Mathf.Abs(u - l) + 0.001f, (u + l) * 0.999f); var dir = d.normalized;
            var pole = (elbow ?? a.Low.position) - s; pole -= dir * Vector3.Dot(pole, dir); if (pole.sqrMagnitude < 1e-8f) pole = Vector3.down; pole.Normalize();
            float x = (u * u - l * l + r * r) / (2f * r), y = Mathf.Sqrt(Mathf.Max(0f, u * u - x * x)); var e = s + dir * x + pole * y;
            a.Up.rotation = Quaternion.FromToRotation(a.Low.position - s, e - s) * a.Up.rotation;
            a.Low.rotation = Quaternion.FromToRotation(a.Hand.position - a.Low.position, s + dir * r - a.Low.position) * a.Low.rotation;
            a.Hand.rotation = rot;
        }

        public static void Before(Component animator) { Pd90Reload.Restore(); FamsReload.Restore(); }

        public static void After(Component animator)
        {
            var w = Weapons.Active(); var g = w == null ? null : Guns.Of(Weapons.IdOf(w)); if (g == null || !w.transform.IsChildOf(animator.transform)) return;
            if (g.Pd90Reload) { if (Pd90Reload.Running && Bind(animator.transform)) Pd90Reload.Apply(w, animator.transform); return; }
            if (g.Bullpup) { if (!Bind(animator.transform)) return; FamsReload.Hold(w); if (FamsReload.Running) FamsReload.Apply(w, animator.transform); return; }
            if (g.Id == 90001) { if (Bind(animator.transform)) UnpHand.Apply(w); return; }
            if (g.PullShift == Vector3.zero) return;
            // Vityag・SG 552：空のマガジンからのリロードの最後に、右手をこの銃のハンドルの位置へ
            var an = w._weaponAnimator; if (an == null) return; var st = an.GetCurrentAnimatorStateInfo(0); if (st.shortNameHash != Reload || an.IsInTransition(0) || ReloadSpeed.TacticalRunning) return;
            float t = st.normalizedTime * st.length, k = Mathf.SmoothStep(0f, 1f, (t - 2.50f) / 0.33f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 3.20f) / 0.25f)); if (k <= 0f || !Bind(animator.transform)) return;
            float back = Mathf.Max(0f, Guns.PullNow(w));
            Reach(Right, Right.Hand.position + w.transform.TransformVector((g.PullShift + new Vector3(0f, 0f, back * (1f - g.Ride))) * k), Right.Hand.rotation);
        }
    }

    // AR75 のリロード：PD-90 のリロードの動きを隠した骨だけの複製で読み（動きのデータは持たない）、左手・弾倉・銃の傾きに当てる。右手はグリップを握ったまま
    public static class UnpHand
    {
        // UNP45 の左手：MPS-5 の持ち方・リロードのままだと、太い弾倉に指が 14mm、ハンドガードに手が 9mm 入っていた（ユーザー指摘 2026-12-23）。
        // 弾倉：つかんでいる間は、手首と 15 本の指の骨を「弾倉から見て決まった形」にそのまま置く。4 本の指が前を回り、親指が反対側から挟む形（research/fb1 の grip2.py・absgrip.py で計算）
        //   前は元の指の形に曲げ足ししていたが、元の形が途中で変わるので、こぶしが横に付いただけになったり 13mm 入ったりした
        static readonly Vector3 GripP = new(-0.00469f, 0.01497f, -0.00235f); static readonly Quaternion GripR = new(-0.51914f, -0.32503f, 0.71989f, -0.32649f);
        static readonly Quaternion[] GripF =   // 手から見た指の骨の向き（人差し指・中指・薬指・小指・親指 × 付け根・中・先）
        {
            new(0.69816f, -0.68262f, 0.15178f, -0.15350f),
            new(0.94686f, -0.25799f, 0.10957f, -0.15777f),
            new(0.98639f, -0.02473f, 0.03557f, -0.15859f),
            new(0.73487f, -0.67155f, 0.06943f, -0.06449f),
            new(0.99677f, 0.03920f, -0.01551f, -0.06838f),
            new(0.95513f, 0.28450f, -0.03066f, -0.07642f),
            new(0.85279f, -0.51023f, 0.00454f, -0.11137f),
            new(0.99787f, 0.04306f, -0.01822f, -0.04542f),
            new(-0.96405f, -0.24720f, 0.09746f, -0.00132f),
            new(0.81483f, -0.57759f, -0.00355f, -0.04937f),
            new(0.93691f, -0.34608f, -0.03498f, -0.03461f),
            new(0.94741f, 0.23350f, -0.21536f, -0.03883f),
            new(-0.37522f, 0.55558f, -0.28502f, 0.68506f),
            new(-0.35581f, 0.50523f, -0.35222f, 0.70291f),
            new(0.22540f, -0.69004f, 0.35221f, -0.59076f),
        };
        static readonly string[] BoneNames = { "index", "middle", "ring", "pinky", "thumb" };
        // 構え：手首から見たずれと回転（回転軸×度）、指の曲げ足し
        static readonly Vector3 HoldP = new(0.0117f, 0.0007f, -0.0014f), HoldR = new(-3.73f, -0.80f, -8.15f);
        static readonly float[] HoldC = { -10.0f, -16.4f, -7.8f, -10.4f, -4.8f, -5.0f, -7.3f, -4.8f, -4.4f, -2.1f };
        static readonly Vector3 AtLow = new(-0.0057f, 0.0143f, -0.0028f), AtMag = new(-0.0025f, 0.0164f, -0.0034f), AtHold = new(-0.0540f, -0.0565f, 0.1218f);   // つかんでいる手首（弾倉の骨から）・構えの手首（銃の根元から）
        static Quaternion _last; static Transform _mag; static IntPtr _of; internal static Transform[] _bones; static IntPtr _bonesOf; public static float GrabForTest, HoldForTest;
        static float Near(Vector3 a, Vector3 b, float r) => 1f - Mathf.SmoothStep(0f, 1f, ((a - b).magnitude - 0.012f) / r);
        internal static bool Bones(Transform hand)
        {
            if (_bones != null && _bonesOf == hand.Pointer) return _bones.All(x => x != null);
            _bonesOf = hand.Pointer; _bones = new Transform[15]; for (int f = 0; f < 5; f++) for (int k = 0; k < 3; k++) _bones[f * 3 + k] = FamsReload.Joints(f)[k]?.Find($"{BoneNames[f]}_0{k + 1}_l");
            bool ok = _bones.All(x => x != null); if (!ok) Core.Log("[nw] finger bones not found, the donor's hand is kept"); return ok;
        }
        public static void Apply(DemoWeapon w)
        {
            var probe = FamsReload.Joints(0)[0]; if (probe == null || probe.localRotation == _last) return;   // ゲームが書き直していなければ重ねない
            var root = w.transform; if (_of != w.Pointer) { _of = w.Pointer; _mag = root.Find(Guns.Mp5Mag); }
            var h = Hands.Left.Hand; bool grip = root.Find("FPC_vgrip") != null || root.Find("FPC_agrip") != null;
            float n = 0f;
            if (_mag != null && Bones(h))
            {
                Vector3 pa = _mag.TransformPoint(AtLow), pb = _mag.TransformPoint(AtMag), ab = pb - pa; float k = Mathf.Clamp01(Vector3.Dot(h.position - pa, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude)); n = Near(h.position, pa + ab * k, 0.06f);
            }
            float o = grip ? 0f : Near(root.InverseTransformPoint(h.position), AtHold, 0.05f) * (1f - n); GrabForTest = n; HoldForTest = o;
            if (n + o < 0.001f) return; var elbow = Hands.Left.Low.position;
            if (o >= 0.001f)
            {
                FamsReload.Curl(f => FamsReload.Of(HoldC, f, o)); var r = HoldR * o;
                Hands.Reach(Hands.Left, h.position + h.rotation * (HoldP * o), h.rotation * Quaternion.AngleAxis(r.magnitude, r.normalized), elbow);
            }
            if (n >= 0.001f)
            {
                Hands.Reach(Hands.Left, Vector3.Lerp(h.position, _mag.TransformPoint(GripP), n), Quaternion.Slerp(h.rotation, _mag.rotation * GripR, n), elbow);
                for (int i = 0; i < 15; i++)   // 付け根から順に。骨は関節の子なので、骨が決めた向きになるように関節を回す
                {
                    var b = _bones[i]; var j = b.parent; j.rotation = Quaternion.Slerp(b.rotation, h.rotation * GripF[i], n) * Quaternion.Inverse(b.localRotation);
                }
            }
            _last = probe.localRotation;
        }
    }

    public static class Pd90Reload
    {
        const float Len = 3.067f, Cut = 1.85f, Out = 0.50f, Grab = 2.42f;   // Grab：PD-90 の左手がレバーをつかんだ時刻（引く量は AR75 のレバーに合わせて別に足す）
        public static bool Ready; public static string Note = "";
        static AnimationClip _arm, _gun; static Avatar _avatar;
        static GameObject _a, _b; static Transform _aBone, _aHand, _aElbow, _bBody, _bMag, _bSlide; static Transform[] _aFingers;
        static Vector3 _body0, _slide0; static Quaternion _bodyR0; static Matrix4x4 _mag0;
        // PD-90 の武器の根元（x・前・下）→ x・上・前
        static readonly Quaternion C = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        // 腕の動きの中の頭に付いた骨 → PD-90 の武器の根元（構えの実測の差）、PD-90 の弾倉 → AR75 の弾倉
        static readonly Vector3 Head = new(0.0915f, -0.029f, 0.2975f), ToMag = new(-0.0469f, 0.097f, -0.115f);

        public static void Setup(DemoWeapon dw, DemoWeapon pd)
        {
            Ready = false; if (!Hands.Hooked) return; var clip = pd?.reloadClip?.clip; if (clip == null || Mathf.Abs(clip.length - Len) > 0.05f) { Core.Log($"[nw] AR75: the PD-90 reload changed ({clip?.length}), the donor's reload is kept"); return; }
            var host = pd.transform.Find("Model Alignment/weapon")?.GetComponent<Animator>(); var rc = host?.runtimeAnimatorController; if (rc == null) return;
            foreach (var c in rc.animationClips) if (Mathf.Abs(c.length - Len) < 0.05f) _gun = c;
            if (_gun == null) return; _arm = clip;
            // 腕には流さない：入り方の時間をとても長くした複製（重みがほぼ 0 のまま。2000 秒だと、終わった後も残って 200 秒で 1 割ほど混ざり、銃が PD-90 の構えへずれた＝2026-12-23）。リロードの長さ・音・カメラの揺れは PD-90 の物
            Asset Quiet(Asset src) { var a = UnityEngine.Object.Instantiate(src); a.name = src.name + "_AR75"; a.hideFlags = HideFlags.DontUnloadUnusedAsset; var b = a.blendTime; b.blendInTime = 1e9f; a.blendTime = b; a.curves = new Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.AnimCurve>(); return a; }
            dw.reloadClip = Quiet(pd.reloadClip); dw.reloadEmptyClip = Quiet(pd.reloadEmptyClip ?? pd.reloadClip); dw.ReloadClip = pd.ReloadClip; dw.cameraReloadAnimation = pd.cameraReloadAnimation;
            var root = new GameObject("FPNW_pd90"); UnityEngine.Object.DontDestroyOnLoad(root); var ma = pd.transform.Find("Model Alignment"); Bones(ma, root.transform, _ => true); _b = root.transform.Find("Model Alignment/weapon").gameObject; _b.AddComponent<Animator>().enabled = false;
            _bBody = Deep(_b.transform, "root"); _bMag = Deep(_b.transform, "mag"); _bSlide = Deep(_b.transform, "slide"); _gun.SampleAnimation(_b, 0f);
            _body0 = C2(_bBody.position); _bodyR0 = Rot(_bBody); _mag0 = MagIn(); _slide0 = _bBody.InverseTransformPoint(_bSlide.position); Ready = true;
        }
        static Transform Deep(Transform r, string n) => r.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
        static Vector3 C2(Vector3 p) => new(p.x, -p.z, p.y);
        static Quaternion Rot(Transform t) => Conv(t.rotation);
        static Quaternion Conv(Quaternion q) { Vector3 f = C2(q * Vector3.forward), u = C2(q * Vector3.up); return Quaternion.LookRotation(f, u); }
        static Matrix4x4 MagIn() => Matrix4x4.TRS(C2(_bBody.position), Rot(_bBody), Vector3.one).inverse * Matrix4x4.TRS(C2(_bMag.position), Rot(_bMag), Vector3.one);   // 銃の本体から見た弾倉
        static GameObject Bones(Transform src, Transform parent, Func<Transform, bool> take)
        {
            var g = new GameObject(src.name); var t = g.transform; t.SetParent(parent, false); t.localPosition = src.localPosition; t.localRotation = src.localRotation; t.localScale = src.localScale;
            for (int i = 0; i < src.childCount; i++) { var c = src.GetChild(i); if (take(c)) Bones(c, t, take); }
            return g;
        }
        internal static (Transform bone, Transform hand, Transform[] fingers) Sample(AnimationClip clip, float t) { clip.SampleAnimation(_a, t); return (_aBone, _aHand, _aFingers); }
        internal static bool Arms(Transform rig)
        {
            if (_a != null) return true; var an = rig.GetComponent<Animator>(); if (an == null) return false;
            _a = Bones(rig, null, c => c.parent.name == "Head" ? c.name == "IK WeaponBone" : c.parent.name != "IK WeaponBone" && (c.name is "Skeleton" or "Hips" or "Spine" or "Chest" or "UpperChest" or "Neck" or "Head" || c.name.StartsWith("Left_") || c.name.StartsWith("Right_")));
            _a.name = "FPNW_arms"; UnityEngine.Object.DontDestroyOnLoad(_a); _a.transform.position = Vector3.zero; _a.transform.rotation = Quaternion.identity; _a.transform.localScale = Vector3.one; var a = _a.AddComponent<Animator>(); a.avatar = an.avatar; a.enabled = false;
            _aBone = Deep(_a.transform, "IK WeaponBone"); _aHand = Deep(_a.transform, "Left_Hand"); _aElbow = Deep(_a.transform, "Left_LowerArm"); _aFingers = new Transform[Hands.Left.Fingers.Length];
            foreach (var x in _aHand.GetComponentsInChildren<Transform>(true)) for (int i = 0; i < _aFingers.Length; i++) if (Hands.Left.Fingers[i].name == x.name) _aFingers[i] = x;
            return true;
        }

        // 弾倉を機関部・サイトの上でよける（銃から見た左右・上下、m）。時刻は PD-90 の動きの中の秒
        static readonly (float t, float x, float y)[] Way =
        {
            (0.42f, 0f, 0f), (0.54f, 0f, 0.050f), (0.63f, -0.030f, 0.065f), (0.71f, -0.080f, 0.055f), (0.82f, -0.085f, 0.015f), (1.00f, -0.085f, 0f), (1.10f, -0.085f, 0.015f), (1.20f, -0.060f, 0.060f),
            (1.30f, -0.005f, 0.065f), (1.45f, 0f, 0.055f), (1.56f, 0f, 0.035f), (1.68f, 0f, 0f),
        };
        static Vector2 WayAt(float t)
        {
            if (t <= Way[0].t || t >= Way[^1].t) return Vector2.zero; int i = 0; while (t > Way[i + 1].t) i++;
            var (a, b) = (Way[i], Way[i + 1]); float k = Mathf.SmoothStep(0f, 1f, (t - a.t) / (b.t - a.t)); return new(Mathf.Lerp(a.x, b.x, k), Mathf.Lerp(a.y, b.y, k));
        }

        static DemoWeapon _w; static float _t = -1f, _outAt; static bool _tac, _first; static Transform _mag, _handle; static bool _moved;
        public static bool Running => _t >= 0f; public static float TimeForTest => _t; public static float ReachForTest;
        public static void Start(DemoWeapon w) { if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip; _t = 0f; _first = true; _tac = false; _outAt = -1f; _mag = w.transform.Find("AR75_mag"); _handle = w.transform.Find("AR75_handle"); ReachForTest = 0f; }
        static Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController _pc; static bool _quit; static AnimationClip _clip; public static int StoppedForTest;
        static void Stop() { _t = -1f; _quit = true; Restore(); if (_mag != null) { _mag.localPosition = Vector3.zero; _mag.localRotation = Quaternion.identity; } if (_handle != null) _handle.localPosition = Vector3.zero; _w = null; }
        // リロードが終わった・途中で持ち替えたら、腕の再生に残っている（重みほぼ 0 の）動きを止める。後から始まった別の動きは止めない
        public static void LateTick()
        {
            if (Running && (_w == null || !_w.isActiveAndEnabled)) Stop();
            if (!_quit) return; _quit = false; if (_pc == null || _clip == null) return;
            var l = _pc._slotMixer?._playables; if (l == null || l.Count == 0) return; var p = l[l.Count - 1].playable;
            if (!p.GetHandle().IsValid() || p.GetAnimationClip()?.Pointer != _clip.Pointer) return; _pc.StopAnimation(0.15f); StoppedForTest++;
        }
        // 銃の傾きは表示の間だけ（次のコマでゲームが腕を決める前に戻す）
        public static void Restore() { if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }
        // 腕の見本の骨組みは、最初に使った新武器の構えのまま写し取られ、頭に付いた骨の位置は動きに入っていない。FAMS を先に使うと AR75 の手が 11cm ずれて弾倉が浮いた（ユーザー指摘 2026-12-23）→ AR75 の構えの値に固定
        static readonly Vector3 BoneP = new(0.0625f, 0.3329f, 0.1160f); static readonly Quaternion BoneR = new Quaternion(-0.70305f, 0.01570f, 0.05310f, 0.70898f).normalized;
        static Vector3 _p0; static Quaternion _r0;

        public static void Apply(DemoWeapon w, Transform rig)
        {
            if (_w == null || _w.Pointer != w.Pointer || !w.isActiveAndEnabled) { Stop(); return; }
            if (!Arms(rig)) return;
            if (_first) { _first = false; _tac = ReloadSpeed.TacticalRunning; } else _t += Time.deltaTime * ReloadSpeed.CurrentSpeed;
            // 弾が残っているとき：弾倉を押し込んだ所で構えへ戻す（ハンドルは引かない）
            float leave = _tac ? Cut : 2.62f, w1 = Mathf.SmoothStep(0f, 1f, _t / 0.26f) * (1f - Mathf.SmoothStep(0f, 1f, (_t - leave) / (_tac ? Out : 0.38f)));
            if (_t >= (_tac ? Cut + Out : Len)) { Stop(); return; }
            float t = _tac ? Mathf.Min(_t, Cut + 0.02f) : _t, tilt = _tac ? 1f - Mathf.SmoothStep(0f, 1f, (_t - Cut) / Out) : 1f;
            _aBone.localPosition = BoneP; _aBone.localRotation = BoneR; _arm.SampleAnimation(_a, Mathf.Min(t, Grab)); _gun.SampleAnimation(_b, t);
            var bone = w.transform.parent; _p0 = w.transform.localPosition; _r0 = w.transform.localRotation;
            // 銃の傾き：PD-90 の本体の動きを、AR75 の同じ所を中心に
            var R = Rot(_bBody) * Quaternion.Inverse(_bodyR0); var b = C2(_bBody.position); var piv = _body0 + ToMag; Vector3 P(Vector3 v) => b + ToMag + R * (v - piv);
            // レバーを引く間：レバーが目の近くにあるので、銃を少し前・下へ出す
            var push = _tac ? Vector3.zero : new Vector3(0.015f, -0.020f, 0.095f) * (Mathf.SmoothStep(0f, 1f, (t - 1.90f) / 0.40f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 2.62f) / 0.40f)));
            var gr = Quaternion.Slerp(Quaternion.identity, R, tilt); var gp = Vector3.Lerp(Vector3.zero, P(Vector3.zero), tilt) + push;
            var hr = Hands.Right.Hand; var rp = bone.InverseTransformPoint(hr.position); var rr = Quaternion.Inverse(bone.rotation) * hr.rotation;
            w.transform.localPosition = gp + gr * _p0; w.transform.localRotation = gr * _r0; _moved = true;
            Hands.Reach(Hands.Right, bone.TransformPoint(gp + gr * rp), bone.rotation * gr * rr);
            // 弾倉（銃から見た動き）。後ろへ引く量はサイトに当たらないように縮める
            var m = Matrix4x4.TRS(_body0, _bodyR0, Vector3.one) * MagIn() * _mag0.inverse * Matrix4x4.TRS(_body0, _bodyR0, Vector3.one).inverse; var c0 = Matrix4x4.TRS(_body0, _bodyR0, Vector3.one).MultiplyPoint3x4(_mag0.GetColumn(3));
            var mv = m.MultiplyPoint3x4(c0) - c0; var wy = WayAt(t); var add = new Vector3(wy.x, wy.y, -0.7f * mv.z);
            var mt = Matrix4x4.Translate(ToMag + add) * m * Matrix4x4.Translate(-ToMag);
            if (_mag != null) { _mag.localPosition = mt.GetColumn(3); _mag.localRotation = mt.rotation; }
            // 引くレバー
            float pull = Mathf.Max(0f, (_slide0 - _bBody.InverseTransformPoint(_bSlide.position)).magnitude * _bBody.lossyScale.x); if (_handle != null) _handle.localPosition = _tac ? Vector3.zero : new Vector3(0f, 0f, -Mathf.Min(0.032f, pull * 0.62f));
            // 左手：PD-90 の左手を弾倉・レバーの位置の差だけずらす
            float s = _tac ? 0f : Mathf.SmoothStep(0f, 1f, (t - 1.98f) / 0.27f); var lp = _aBone.InverseTransformPoint(_aHand.position) + Head + ToMag; var lr = Quaternion.Inverse(_aBone.rotation) * _aHand.rotation; var le = _aBone.InverseTransformPoint(_aElbow.position) + Head + ToMag;
            var sh = R * add; lp += sh + push; le += sh * 0.6f + push;
            if (s > 0f)
            {
                // レバー：つまむ指先（人差し指と親指の先の間）を AR75 のレバーの左の角へ。手は横から添える
                var tip = lp + lr * TipIn(); var q = Quaternion.AngleAxis(50f, R * Vector3.up); var lever = LeverAt + (_handle != null ? _handle.localPosition : Vector3.zero); var to = w.transform.localPosition + w.transform.localRotation * lever;
                lp = Vector3.Lerp(lp, to + q * (lp - tip), s); le = Vector3.Lerp(le, lp + new Vector3(-0.16f, -0.18f, -0.02f), s); lr = Quaternion.Slerp(lr, q * lr, s);
            }
            var h = Hands.Left.Hand; var hp = Vector3.Lerp(bone.InverseTransformPoint(h.position), lp, w1); var hq = Quaternion.Slerp(Quaternion.Inverse(bone.rotation) * h.rotation, lr, w1); var el = Vector3.Lerp(bone.InverseTransformPoint(Hands.Left.Low.position), le, w1);
            // 戻りの道：弾倉（銃の上）・レバー（銃の左上）から構え（銃の下）へまっすぐ戻すと銃の中を通るので、左へふくらませて回り込む（2026-12-23 ユーザー指摘）
            float bk = Mathf.Clamp01((_t - leave) / (_tac ? Out : 0.38f)), bulge = Mathf.Sin(Mathf.PI * Mathf.SmoothStep(0f, 1f, bk)); var bp = gr * (_tac ? BackTac : BackEmpty) * bulge + gr * new Vector3(-0.022f, 0f, 0f) * (Mathf.SmoothStep(0f, 1f, (_t - 0.08f) / 0.2f) * (1f - Mathf.SmoothStep(0f, 1f, (_t - 0.38f) / 0.14f)));
            // 弾倉をつかみに行く・押し込む手は少し上、レバーへ行って引く手は少し外（手のひらや指先が機関部に 8〜12mm 入っていた）
            float U(float a, float b, float c, float d) => Mathf.SmoothStep(0f, 1f, (_t - a) / (b - a)) * (1f - Mathf.SmoothStep(0f, 1f, (_t - c) / (d - c)));
            bp += gr * new Vector3(0f, 0.010f * U(0.10f, 0.26f, 0.32f, 0.44f) + 0.006f * U(1.74f, 1.84f, 1.92f, 2.02f), 0f); if (!_tac) bp += gr * new Vector3(-0.012f * U(1.86f, 1.95f, 2.62f, 2.78f), 0.008f * U(1.86f, 1.93f, 2.00f, 2.12f), 0f); hp += bp; el += bp * 0.5f;
            var want = bone.TransformPoint(hp); Hands.Reach(Hands.Left, want, bone.rotation * hq, bone.TransformPoint(el)); ReachForTest = Mathf.Max(ReachForTest, (h.position - want).magnitude);
            for (int i = 0; i < _aFingers.Length; i++) if (_aFingers[i] != null) { var f = Hands.Left.Fingers[i]; f.localRotation = Quaternion.Slerp(f.localRotation, _aFingers[i].localRotation, w1); }
        }
        static Vector3 BackTac = new(-0.115f, 0.02f, 0f), BackEmpty = new(-0.085f, 0f, 0f);
        static readonly Vector3 LeverAt = new(-0.027f, 0.036f, -0.094f);   // レバーの左の端（模型は中心から 29mm）。-0.014 では指先が機関部に 17mm 入っていた
        static Vector3 _tip; static bool _tipOk;
        static Vector3 TipIn()   // 手首から見た指先（人差し指と親指）
        {
            if (_tipOk) return _tip; Vector3 v = Vector3.zero; int n = 0;
            foreach (var f in _aFingers) if (f != null && (f.name == "Left_IndexDistal" || f.name == "Left_ThumbDistal")) { v += Quaternion.Inverse(_aHand.rotation) * (f.position - _aHand.position); n++; }
            _tip = n > 0 ? v / n * 1.12f : new Vector3(0f, 0f, 0.1f); _tipOk = true; Core.Log($"[nw] AR75 finger tips {_tip:F3} from {n}"); return _tip;
        }
    }
}
