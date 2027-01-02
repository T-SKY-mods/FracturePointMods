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
        static readonly int Reload = Animator.StringToHash("Reload"), ReloadEmpty = Animator.StringToHash("ReloadEmpty");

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

        // a の向きを b の向きへ。Unity の FromToRotation はごく小さい角度を切り捨てるので、構えの手がときどき 0.35mm 跳ねた（SG 552、2026-12-24）
        static Quaternion Turn(Vector3 a, Vector3 b)
        {
            a.Normalize(); b.Normalize(); var c = Vector3.Cross(a, b); float w = 1f + Vector3.Dot(a, b); if (w < 1e-4f) return Quaternion.FromToRotation(a, b);
            float k = 1f / Mathf.Sqrt(c.sqrMagnitude + w * w); return new Quaternion(c.x * k, c.y * k, c.z * k, w * k);
        }
        // 肩と手首の間で肘を曲げて、手を pos・rot へ
        public static void Reach(Arm a, Vector3 pos, Quaternion rot, Vector3? elbow = null)
        {
            Vector3 s = a.Up.position; float u = (a.Low.position - s).magnitude, l = (a.Hand.position - a.Low.position).magnitude; var d = pos - s; float r = Mathf.Clamp(d.magnitude, Mathf.Abs(u - l) + 0.001f, (u + l) * 0.999f); var dir = d.normalized;
            var pole = (elbow ?? a.Low.position) - s; pole -= dir * Vector3.Dot(pole, dir); if (pole.sqrMagnitude < 1e-8f) pole = Vector3.down; pole.Normalize();
            float x = (u * u - l * l + r * r) / (2f * r), y = Mathf.Sqrt(Mathf.Max(0f, u * u - x * x)); var e = s + dir * x + pole * y;
            a.Up.rotation = Turn(a.Low.position - s, e - s) * a.Up.rotation;
            a.Low.rotation = Turn(a.Hand.position - a.Low.position, s + dir * r - a.Low.position) * a.Low.rotation;
            a.Hand.rotation = rot;
        }

        public static void Before(Component animator) { SafeWay.Restore(); Pd90Reload.Restore(); FamsReload.Restore(); RfvReload.Restore(); GrosaReload.Restore(); Pm40Reload.Restore(); G4Pull.Restore(); Grips.Undo(); }

        public static void After(Component animator)
        {
            var w = Weapons.Active(); var g = w == null ? null : Guns.Of(Weapons.IdOf(w)); if (g == null || !w.transform.IsChildOf(animator.transform)) return;
            if (!Bind(animator.transform)) return; Grips.Begin(); SafeWay.Clock(w, g); Fix(w, g, animator); SafeWay.Apply(w); Grips.End();
        }
        // MPS-5 の動きで、左手がハンドルに掛かっている間（1）と前後のつなぎ
        public static float HandleTime(DemoWeapon w)
        {
            if (!ReloadShape.Same(27)) return 0f; var an = w._weaponAnimator; if (an == null || ReloadSpeed.TacticalRunning) return 0f; var st = an.GetCurrentAnimatorStateInfo(0); if (st.shortNameHash != Reload && st.shortNameHash != ReloadEmpty) return 0f;
            float t = st.normalizedTime * st.length; float S(float a, float d) => Mathf.SmoothStep(0f, 1f, (t - a) / d); return Mathf.Max(S(0.08f, 0.18f) * (1f - S(0.62f, 0.22f)), S(3.00f, 0.22f) * (1f - S(3.44f, 0.20f)));
        }
        internal static bool EmptyState(DemoWeapon w) { var an = w._weaponAnimator; if (an == null) return false; return an.GetCurrentAnimatorStateInfo(0).shortNameHash == ReloadEmpty || an.IsInTransition(0) && an.GetNextAnimatorStateInfo(0).shortNameHash == ReloadEmpty; }
        // 空のリロードの時刻（リロード中でなければ -1）
        static float EmptyTime(DemoWeapon w) { var an = w._weaponAnimator; if (an == null || ReloadSpeed.TacticalRunning) return -1f; var st = an.GetCurrentAnimatorStateInfo(0); return st.shortNameHash == Reload || st.shortNameHash == ReloadEmpty ? st.normalizedTime * st.length : -1f; }
        static void Fix(DemoWeapon w, Gun g, Component animator)
        {
            if (g.SideLever) { FamsReload.HoldRight(w); Grips.Hold(w, g.Id); if (RfvReload.Running) RfvReload.Apply(w); return; }
            if (g.RightHandle) { FamsReload.HoldRight(w); Grips.Hold(w, g.Id); if (GrosaReload.Running) GrosaReload.Apply(w); return; }
            if (g.Bullpup) { FamsReload.Hold(w); Grips.Hold(w, g.Id); if (FamsReload.Running) FamsReload.Apply(w, animator.transform); return; }
            Grips.Hold(w, g.Id);
            if (g.MagHold) { Pm40Reload.Hold(w); if (Pm40Reload.Running) Pm40Reload.Apply(w); return; }
            if (g.Pd90Reload) { if (Pd90Reload.Running) Pd90Reload.Apply(w, animator.transform); return; }
            if (g.Id == 90001) { if (!Grips.RawLeftForTest) UnpHand.Apply(w); return; }
            Grips.Reload(w, g.Id);
            if (!ReloadShape.Same(g.Id)) return;   // 借りている武器のリロードがゲームの更新で変わった：時刻に頼る手の直しはしない
            if (g.SlapCatch)
            {
                // SKAR-H：空のマガジンからのリロードの最後に、左の手のひらでこの銃のボルトの留め具を叩く
                var ca = w._weaponAnimator; if (ca == null) return; var cs = ca.GetCurrentAnimatorStateInfo(0); if (cs.shortNameHash != ReloadEmpty || ReloadSpeed.TacticalRunning) return;   // M16 は空のときの動きが別の名前
                float ct = cs.normalizedTime * cs.length; Grips.Catch(w, Mathf.SmoothStep(0f, 1f, (ct - 1.60f) / 0.30f) * (1f - Mathf.SmoothStep(0f, 1f, (ct - 2.06f) / 0.28f)), g.Id == 90009 ? new Vector3(-0.003f, 0.022f, 0.013f) : Vector3.zero); return;
            }
            if (g.Id == 90010)
            {
                // G4：左手を、この銃の左前のハンドルの所へ（引くときと、最後に上から叩くとき。MPS-5 のハンドルより 42mm 前・33mm 下）
                if (G4Pull.Apply(w, EmptyTime(w))) return;   // 引くとき：PM40・RFV と同じ流れ
                float hk = HandleTime(w); if (hk > 0.001f) { var el = Left.Low.position; var mv = w.transform.TransformVector(new Vector3(-0.006f, -0.033f, 0.042f) * hk); Reach(Left, Left.Hand.position + mv, Left.Hand.rotation, el + mv * 0.5f); }
                return;
            }
            if (g.PullShift == Vector3.zero) return;
            // Vityag・SG 552：空のマガジンからのリロードの最後に、右手をこの銃のハンドルの位置へ
            var an = w._weaponAnimator; if (an == null) return; var st = an.GetCurrentAnimatorStateInfo(0); if (st.shortNameHash != Reload || an.IsInTransition(0) || ReloadSpeed.TacticalRunning) return;
            float t = st.normalizedTime * st.length, k = Mathf.SmoothStep(0f, 1f, (t - 2.50f) / 0.33f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 3.20f) / 0.25f)); if (k <= 0f || !Bind(animator.transform)) return;
            float back = Mathf.Max(0f, Guns.PullNow(w));
            Reach(Right, Right.Hand.position + w.transform.TransformVector((g.PullShift + new Vector3(0f, 0f, back * (1f - g.Ride))) * k), Right.Hand.rotation);
        }
    }

    // AR75 のリロード：PD-90 のリロードの動きを隠した骨だけの複製で読み（動きのデータは持たない）、左手・弾倉・銃の傾きに当てる。右手はグリップを握ったまま
    // 左手の通り道：手首・指の形を銃から見て決め、銃や弾倉に当たらない曲線で運ぶ（曲線は research/rh/path7.py で、手の形と銃の形の重なりを測って探した。2026-12-24）
    internal static class HandPath
    {
        internal sealed class Pose { public Vector3 P, E; public Quaternion R; public Quaternion[] F; public Pose Shift(Vector3 d) => new() { P = P + d, E = E + d * 0.5f, R = R, F = F }; }
        // Late：1＝着いてから指を閉じる・2＝先に指を開いてから離れる（グリップを握っている手。0 は前からの動き）。Wait：その間、手を止めておく割合。Dip：開け閉めする間の逃げ（2027-01-01、research/n5/ways.py）
        internal readonly struct Way
        {
            public readonly Vector3 A, B, Dip; public readonly float Open, Wait; public readonly int Late;
            public Way(Vector3 a, Vector3 b, float o) { A = a; B = b; Open = o; Dip = Vector3.zero; Wait = 0f; Late = 0; }
            public Way(Vector3 a, Vector3 b, float o, int late, float wait, Vector3 dip) { A = a; B = b; Open = o; Late = late; Wait = wait; Dip = dip; }
        }
        static float S(float x) => Mathf.SmoothStep(0f, 1f, x);
        // いまの左手（指は UnpHand.Bones が見つけた骨）
        internal static Pose Get(Transform root)
        {
            var h = Hands.Left.Hand; var o = new Pose { P = root.InverseTransformPoint(h.position), E = root.InverseTransformPoint(Hands.Left.Low.position), R = Quaternion.Inverse(root.rotation) * h.rotation, F = new Quaternion[15] };
            for (int i = 0; i < 15; i++) o.F[i] = Quaternion.Inverse(h.rotation) * UnpHand._bones[i].rotation; return o;
        }
        internal static Pose At(Pose a, Pose b, Way w, float k)
        {
            k = Mathf.Clamp01(k); float kf = k; if (w.Late == 2) k = Mathf.Clamp01((k - w.Wait) / (1f - w.Wait)); else if (w.Late == 1) k = Mathf.Clamp01(k / (1f - w.Wait)); float u = 1f - k; var o = new Pose { P = u * u * u * a.P + 3f * u * u * k * (a.P + w.A) + 3f * u * k * k * (b.P + w.B) + k * k * k * b.P, E = Vector3.Lerp(a.E, b.E, S(k)), R = Quaternion.Slerp(a.R, b.R, S((k - 0.1f) / 0.8f)), F = new Quaternion[15] };
            if (w.Late > 0) { float v = w.Late == 2 ? kf : 1f - kf; o.P += w.Dip * (S(v / 0.13f) * (1f - S((v - 0.13f) / 0.27f))); }
            float open = w.Open * (w.Late == 2 ? S(kf / 0.14f) * S((1f - kf) / 0.30f) : w.Late == 1 ? S(kf / 0.22f) * S((1f - kf) / 0.16f) : S(k / 0.22f) * S(u / 0.30f)), m = w.Late > 0 ? S((kf - 0.10f) / 0.8f) : S((k - 0.15f) / 0.7f); var z = kf > 0.5f ? b.F : a.F;
            for (int i = 0; i < 15; i++)
            {
                int f = i / 3, j = i % 3; var q = Quaternion.Slerp(a.F[i], b.F[i], m); float c = -open * (f == 4 ? 0.7f : 1f) * (j == 0 ? 0.5f : j == 1 ? 1f : 1.3f);
                var d = z[f * 3 + 2] * Quaternion.Inverse(z[f * 3]); if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w); var ax = new Vector3(d.x, d.y, d.z);
                o.F[i] = ax.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis(c, ax.normalized) * q : q;
            }
            return o;
        }
        internal static void Put(Transform root, Pose p, float n = 1f)
        {
            var h = Hands.Left.Hand; var old = new Quaternion[15]; for (int i = 0; i < 15; i++) old[i] = UnpHand._bones[i].rotation;
            Hands.Reach(Hands.Left, Vector3.Lerp(h.position, root.TransformPoint(p.P), n), Quaternion.Slerp(h.rotation, root.rotation * p.R, n), Vector3.Lerp(Hands.Left.Low.position, root.TransformPoint(p.E), n));
            for (int i = 0; i < 15; i++) { var o = UnpHand._bones[i]; o.parent.rotation = Quaternion.Slerp(old[i], h.rotation * p.F[i], n) * Quaternion.Inverse(o.localRotation); }
        }
    }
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
            var probe = FamsReload.Joints(0)[0]; if (probe == null || Grips.Same(probe.localRotation, _last)) return;   // ゲームが書き直していなければ重ねない
            var root = w.transform; if (_of != w.Pointer || _mag == null || !_mag.IsChildOf(root)) { _of = w.Pointer; _mag = root.Find(Guns.Mp5Mag); }   // 消えた武器と同じ番地が使い回されることがある
            var h = Hands.Left.Hand; bool grip = root.Find("FPC_vgrip") != null || root.Find("FPC_agrip") != null;
            float n = 0f;
            if (_mag != null && Bones(h))
            {
                Vector3 pa = _mag.TransformPoint(AtLow), pb = _mag.TransformPoint(AtMag), ab = pb - pa; float k = Mathf.Clamp01(Vector3.Dot(h.position - pa, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude)); n = Near(h.position, pa + ab * k, Grips.Reach);
            }
            float o = grip ? 0f : Near(root.InverseTransformPoint(h.position), AtHold, 0.05f) * (1f - n); GrabForTest = n; HoldForTest = o;
            var elbow = Hands.Left.Low.position;
            if (o >= 0.001f)
            {
                FamsReload.Curl(f => FamsReload.Of(HoldC, f, o)); var r = HoldR * o;
                Hands.Reach(Hands.Left, h.position + h.rotation * (HoldP * o), h.rotation * Quaternion.AngleAxis(r.magnitude, r.normalized), elbow);
            }
            if (n >= 0.001f)
            {
                Grips.Blend(90001, _mag, GripP, GripR, GripF, n);   // 離す・つかむ途中は指を開く
            }
            if (_mag != null && Bones(h)) Home(root, h, n);
            _last = n + o >= 0.001f || _step == 3 ? probe.localRotation : default;   // 何も変えていない形を覚えると、動かない構えの間ずっと「前のまま」と見なされて手が直らない
        }
        // 構えへ戻る道：MPS-5 の手はハンドガードの上から下りてくるので、太い UNP45 では指が 7〜9mm 銃を通り抜けていた（ユーザー指摘 2026-12-24）→ 左の外側を回って、下から握る
        //   段階 0 構え・1 弾倉を持っている・2 弾倉を入れてレバーを叩きに行く（空のときだけ）・3 構えへ戻る
        //   道と持ち方の値は GripWay（グリップの種類ごと。research/rh/gway.py が作る）
        const float BackTime = 0.42f;
        static int _step; static IntPtr _homeOf; static bool _tac; static float _still, _k, _top, _fade; static Vector3 _at, _rest = new(-0.0026f, -0.0685f, 0.1065f); static HandPath.Pose _idle, _shown, _from; static readonly HandPath.Pose[] _known = new HandPath.Pose[3]; static int _kind;   // _kind：0 グリップなし・1 縦のグリップ（バーティカル・スタビー・KAC）・2 アングル
        public static int HomeForTest; public static bool LogForTest = Environment.GetEnvironmentVariable("FP_UNP_LOG") == "1";
        static void Home(Transform root, Transform h, float n)
        {
            var p = root.InverseTransformPoint(h.position); var mag = root.InverseTransformPoint(_mag.position);
            if (_homeOf != _of) { _homeOf = _of; _step = 0; _still = 0f; _shown = null; _idle = null; }
            // 戻る先は、いま付いているグリップの持ち方。前は「グリップなしの手の近く」でしか覚えなかったので、グリップを付けると覚えられず、グリップなしの位置へ戻ってから握り直していた（ユーザー指摘 2026-12-25）
            int kind = root.Find("FPC_vgrip") != null ? 1 : root.Find("FPC_agrip") != null ? 2 : 0; if (_step == 0 && (_idle == null || kind != _kind)) { _kind = kind; _idle = _known[kind] ?? GripWay.Idle[kind]; }
            _still = (p - _at).sqrMagnitude < 9e-8f ? _still + Time.deltaTime : 0f; _at = p;
            if (_step < 3 && _still > 0.15f && n < 0.01f && (p - (kind == 0 ? AtHold : GripWay.Idle[kind].P)).magnitude < (kind == 0 ? 0.09f : 0.05f)) { _step = 0; _kind = kind; _idle = _known[kind] = HandPath.Get(root); _rest = mag; }
            if (_step == 0 && _idle != null && n > 0.9f && (mag - _rest).magnitude > 0.04f) { _step = 1; _tac = ReloadSpeed.TacticalRunning; }
            else if (_step == 1 && n < 0.985f && (mag - _rest).magnitude < 0.004f) { if (_tac) Go(); else { _step = 2; _top = -1f; } }
            else if (_step == 2) { _top = Mathf.Max(_top, p.y); if (_top > 0.055f && p.y < _top - 0.002f && p.y < 0.061f) Go(); }
            if (_step == 3 && _k >= 1f && n > 0.5f) _step = 0;   // 戻り終わってすぐ次のリロードが始まった（本編の手は、リロードが終わってからグリップへ移る。着くまで待つので、その間のため）
            if (_step == 3)
            {
                _k += Time.deltaTime * ReloadSpeed.CurrentSpeed / BackTime; if (_k >= 1f && ((p - _idle.P).magnitude < 0.003f || _k > 5f)) _fade += Time.deltaTime / 0.12f;
                if (_fade >= 1f) _step = 0; else HandPath.Put(root, HandPath.At(_from, _idle, (_tac ? GripWay.Tac : GripWay.Emp)[_kind], Mathf.SmoothStep(0f, 1f, _k)), 1f - _fade);
            }
            _shown = _step is 1 or 2 ? HandPath.Get(root) : null;
            if (LogForTest && Time.frameCount % 6 == 0) Core.Log($"[unp] step {_step} n {n:0.00} o {HoldForTest:0.00} hand {p * 1000f:F0} mag {(mag - _rest).magnitude * 1000f:0} still {_still:0.00} idle {_idle != null} tac {_tac} k {_k:0.00} dt {Time.deltaTime:0.000}");
        }
        static void Go() { if (_shown == null) { _step = 0; return; } _step = 3; _from = _shown; _k = _fade = 0f; HomeForTest++; }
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
            Ready = false; if (!Hands.Hooked) return; var clip = pd?.reloadClip?.clip; if (clip == null || Mathf.Abs(clip.length - Len) > 0.05f || !ReloadShape.Same(90003, pd)) { Core.Log($"[nw] AR75: the PD-90 reload changed ({clip?.length}), the donor's reload is kept"); return; }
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
        public static void Start(DemoWeapon w) { if (!Ready) return; Restore(); _w = w; _quit = false; _pc = w._playablesController?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); _clip = w.reloadClip?.clip; _t = 0f; _first = true; _tac = false; _outAt = -1f; _seat = null; _mag = w.transform.Find("AR75_mag"); _handle = w.transform.Find("AR75_handle"); ReachForTest = 0f; }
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
            _aBone.localPosition = BoneP; _aBone.localRotation = BoneR; _arm.SampleAnimation(_a, Mathf.Min(t, _tac ? Grab : Go)); _gun.SampleAnimation(_b, t);
            var bone = w.transform.parent; _p0 = w.transform.localPosition; _r0 = w.transform.localRotation; bool lever = !_tac && UnpHand.Bones(Hands.Left.Hand); var idle = lever ? HandPath.Get(w.transform) : null;
            // 銃の傾き：PD-90 の本体の動きを、AR75 の同じ所を中心に
            var R = Rot(_bBody) * Quaternion.Inverse(_bodyR0); var b = C2(_bBody.position); var piv = _body0 + ToMag; Vector3 P(Vector3 v) => b + ToMag + R * (v - piv);
            // レバーを引く間：レバーが目の近くにあるので、銃を少し前・下へ出す
            var push = _tac ? Vector3.zero : new Vector3(0.015f, -0.020f, 0.095f) * (Mathf.SmoothStep(0f, 1f, (t - 1.90f) / 0.40f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 2.62f) / 0.40f)));
            float pl = _tac ? 0f : Mathf.SmoothStep(0f, 1f, (t - 2.37f) / 0.14f) * (1f - Mathf.Clamp01((t - Rel) / 0.035f)); push += R * new Vector3(0f, 0f, -0.012f) * pl;   // 引く力で銃も少し下がる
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
            if (_handle != null) _handle.localPosition = new Vector3(0f, 0f, -Travel * pl);
            // 左手：PD-90 の左手を弾倉・レバーの位置の差だけずらす
            var lp = _aBone.InverseTransformPoint(_aHand.position) + Head + ToMag; var lr = Quaternion.Inverse(_aBone.rotation) * _aHand.rotation; var le = _aBone.InverseTransformPoint(_aElbow.position) + Head + ToMag;
            var sh = R * add; lp += sh + push; le += sh * 0.6f + push;
            var h = Hands.Left.Hand; var hp = Vector3.Lerp(bone.InverseTransformPoint(h.position), lp, w1); var hq = Quaternion.Slerp(Quaternion.Inverse(bone.rotation) * h.rotation, lr, w1); var el = Vector3.Lerp(bone.InverseTransformPoint(Hands.Left.Low.position), le, w1);
            // 戻りの道：弾倉（銃の上）・レバー（銃の左上）から構え（銃の下）へまっすぐ戻すと銃の中を通るので、左へふくらませて回り込む（2026-12-23 ユーザー指摘）
            float bk = Mathf.Clamp01((_t - leave) / (_tac ? Out : 0.38f)), bulge = Mathf.Sin(Mathf.PI * Mathf.SmoothStep(0f, 1f, bk)); var bp = gr * (_tac ? BackTac : BackEmpty) * bulge + gr * new Vector3(-0.022f, 0f, 0f) * (Mathf.SmoothStep(0f, 1f, (_t - 0.08f) / 0.2f) * (1f - Mathf.SmoothStep(0f, 1f, (_t - 0.38f) / 0.14f)));
            // 弾倉をつかみに行く・押し込む手は少し上、レバーへ行って引く手は少し外（手のひらや指先が機関部に 8〜12mm 入っていた）
            float U(float a, float b, float c, float d) => Mathf.SmoothStep(0f, 1f, (_t - a) / (b - a)) * (1f - Mathf.SmoothStep(0f, 1f, (_t - c) / (d - c)));
            bp += gr * new Vector3(0f, 0.010f * U(0.10f, 0.26f, 0.32f, 0.44f) + 0.006f * U(1.74f, 1.84f, 1.92f, 2.02f), 0f); if (!_tac) bp += gr * new Vector3(-0.012f * U(1.86f, 1.95f, 2.62f, 2.78f), 0.008f * U(1.86f, 1.93f, 2.00f, 2.12f), 0f); hp += bp; el += bp * 0.5f;
            var want = bone.TransformPoint(hp); Hands.Reach(Hands.Left, want, bone.rotation * hq, bone.TransformPoint(el)); ReachForTest = Mathf.Max(ReachForTest, (h.position - want).magnitude);
            for (int i = 0; i < _aFingers.Length; i++) if (_aFingers[i] != null) { var f = Hands.Left.Fingers[i]; f.localRotation = Quaternion.Slerp(f.localRotation, _aFingers[i].localRotation, w1); }
            float op = U(0.10f, 0.22f, 0.30f, 0.42f); if (op > 0.01f) FamsReload.Curl(f => f == 4 ? (-20f * op, -10f * op, 0f) : (-30f * op, -20f * op, -10f * op));   // 弾倉へ近づく間は指を開いておく
            Grips.Ar75Mag(_mag, _tac ? U(0.26f, 0.42f, 1.84f, 1.98f) : U(0.26f, 0.42f, 9f, 10f));   // 弾倉を持っている間は、弾倉の幅に合わせた握り
            if (!lever) return; if (t < Go || _seat == null) { _seat = HandPath.Get(w.transform); if (t < Go) return; }
            // 弾倉を押し込んだ手 → レバーをつまむ → 引く → 放して、左の外側を回って構えへ（前は手が機関部の上に乗るだけで、引く動きも見えなかった。ユーザー指摘 2026-12-24）
            LeverForTest = pl; var hook = new HandPath.Pose { P = LevP, R = LevR, E = LevE, F = LevF };
            HandPath.Put(w.transform, t < Rel ? HandPath.At(_seat, hook, Up, Mathf.SmoothStep(0f, 1f, (t - Go) / (On - Go))).Shift(new Vector3(0f, 0f, -Travel * pl)) : HandPath.At(hook.Shift(new Vector3(0f, 0f, -Travel)), idle, Back, Mathf.SmoothStep(0f, 1f, (t - Rel) / (Len - 0.04f - Rel))));
        }
        static readonly Vector3 BackTac = new(-0.115f, 0.02f, 0f), BackEmpty = new(-0.085f, 0f, 0f);
        // レバーの手：Go 弾倉から離れる・On つまむ・Rel 放す（音に合わせた時刻）。銃の座標
        const float Go = 1.86f, On = 2.34f, Rel = 2.625f, Travel = 0.032f; static HandPath.Pose _seat; public static float LeverForTest;
        // PM40 と同じ：手の甲を上にしてかぶせ、握りこぶしの横の穴（人差し指と親指の輪）にレバーを通して引く（2026-12-25 ユーザー指定。research/pm40/arhood.py・path7r.py。前のつまむ手は backup/before_pm40_lever_1225）
        static readonly Vector3 LevP = new(-0.12615f, -0.01791f, -0.09279f), LevE = new(-0.34870f, -0.13314f, -0.13072f); static readonly Quaternion LevR = new(0.37219f, 0.89034f, 0.10375f, 0.24083f);
        static readonly Quaternion[] LevF = { new(0.94219f, -0.30925f, 0.12594f, 0.02794f), new(0.90177f, 0.37827f, -0.20748f, 0.02611f), new(0.68552f, 0.65744f, -0.31151f, 0.02828f), new(0.95115f, -0.26930f, 0.04267f, 0.14482f), new(0.85727f, 0.45837f, -0.20322f, 0.11702f), new(0.61712f, 0.73264f, -0.28205f, 0.05337f), new(0.89842f, -0.41491f, -0.02642f, 0.14138f), new(0.90674f, 0.34313f, -0.21306f, 0.12122f), new(0.68767f, 0.64764f, -0.30550f, 0.11977f), new(0.91292f, -0.37368f, -0.07898f, 0.14391f), new(0.87713f, 0.35039f, -0.32041f, 0.07212f), new(0.64296f, 0.63717f, -0.42288f, 0.04227f), new(-0.21016f, 0.84795f, -0.37439f, 0.31089f), new(-0.60255f, 0.34842f, -0.47935f, 0.53457f), new(-0.64705f, 0.27930f, -0.63102f, 0.32425f) };
        static readonly HandPath.Way Up = new(new(-0.0169f, 0.0108f, -0.0341f), new(-0.0097f, 0.0954f, 0.0855f), 30f), Back = new(new(-0.0391f, -0.0588f, 0.0852f), new(-0.0236f, -0.1009f, -0.0978f), 26f);
    }
}
