using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Key = FPNewWeapon.FamsReload.Key;

namespace FPNewWeapon
{
    // G4 の空のリロードの初め：左前のハンドルを、PM40・RFV と同じ流れで引く（2026-12-31 ユーザー指定）
    //   銃を持ち上げて左へ傾ける → 肘を左へ張って、拳を上から掛ける → 引くと銃も引かれて傾く → 手を開いて弾倉へ。ハンドルの動き・音・その後の弾倉の交換は元の武器（MPS-5）の物
    public static class G4Pull
    {
        const float Take = 0.27f, Let = 0.58f, End = 0.98f, Full = 0.072f;
        static readonly Key[] _gun = { new(0f, 0f, 0f, 0f), new(0.05f, 0.001f, -0.004f, -0.004f, 1f, 0.5f, 1.5f), new(0.25f, 0.012f, 0.013f, -0.028f, -7f, 5f, -14f), new(0.30f, 0.012f, 0.011f, -0.026f, -6f, 5f, -12f), new(0.44f, 0.009f, 0.003f, -0.064f, -12f, 3f, -23f), new(0.51f, 0.012f, 0.012f, -0.038f, -6f, 5f, -14f), new(0.60f, 0.011f, 0.009f, -0.043f, -7f, 4f, -16f), new(0.80f, 0.004f, 0.002f, -0.014f, -2f, 1.5f, -5f), new(End, 0f, 0f, 0f) };
        static readonly Vector3 Pivot = new(0f, -0.080f, -0.060f), At = new(0.0150f, -0.0455f, 0.3055f), Open = new(0.26f, -0.1f, 0f), Bend = new(0.115f, -0.115f, -0.050f);
        internal static HandPath.Way In = new(new(-0.080f, -0.030f, 0.000f), new(-0.085f, 0.012f, 0.030f), 70f), Away = new(new(-0.075f, 0.006f, 0.015f), new(-0.060f, -0.030f, 0.010f), 66f);
        static DemoWeapon _w; static bool _moved; static Vector3 _p0, _up0; static Quaternion _r0; static Transform _up; public static float ReachForTest;
        public static void Restore() { if (_up != null) { _up.localPosition = _up0; _up = null; } if (!_moved) return; _moved = false; if (_w != null) { _w.transform.localPosition = _p0; _w.transform.localRotation = _r0; } }

        // t：元の動きの時刻。引く場面でなければ false
        internal static bool Apply(DemoWeapon w, float t)
        {
            if (t <= 0f || t >= End || Grips.RawLeftForTest || !UnpHand.Bones(Hands.Left.Hand)) return false;
            _w = w; var root = w.transform; _p0 = root.localPosition; _r0 = root.localRotation; var (gp, gr) = FamsReload.At(_gun, t);
            // 引き切ったときの当たりの揺れ
            float x = t - 0.45f; if (x > 0f) gr *= Quaternion.Euler(1.8f * Mathf.Exp(-13f * x) * Mathf.Sin(58f * x), 0f, -1.2f * Mathf.Exp(-13f * x) * Mathf.Sin(58f * x));
            var hr = Hands.Right.Hand; var rp = root.InverseTransformPoint(hr.position); var rr = Quaternion.Inverse(root.rotation) * hr.rotation; var start = HandPath.Get(root);
            var piv = _p0 + _r0 * Pivot; root.localPosition = piv + gp + gr * (_p0 - piv); root.localRotation = gr * _r0; _moved = true;
            var rw = root.TransformPoint(rp); Hands.Reach(Hands.Right, rw, root.rotation * rr, rw + root.rotation * Open);
            float back = Guns.HandleBack(w); var fist = RfvReload.Lever.Shift(At + new Vector3(0f, 0f, -back)); fist.E = fist.P + (RfvReload.Lever.E - RfvReload.Lever.P) + Bend * (0.35f + 0.65f * Mathf.Clamp01(back / Full));
            var pose = t < Take ? HandPath.At(start, fist, SafeWay.Or(w, 'p', In), FamsReload.Snap(t, 0.01f, Take)) : t < Let ? fist : HandPath.At(fist, start, Away, FamsReload.Snap(t, Let, End));
            // 腕が伸びきると手が遅れる → 足りない分だけ肩（画面の外）を送る（PM40・RFV と同じ）
            var ls = Hands.Left; var to = root.TransformPoint(pose.P) - ls.Up.position; float arm = (ls.Low.position - ls.Up.position).magnitude + (ls.Hand.position - ls.Low.position).magnitude, over = to.magnitude - arm * 0.965f;
            if (over > 0f) { _up = ls.Up; _up0 = _up.localPosition; _up.position += to.normalized * over; }
            HandPath.Put(root, pose); ReachForTest = Mathf.Max(ReachForTest, (ls.Hand.position - root.TransformPoint(pose.P)).magnitude); return true;
        }
    }
}
