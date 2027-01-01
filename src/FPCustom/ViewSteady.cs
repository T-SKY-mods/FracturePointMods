using System;
using FPModOption;
using HarmonyLib;
using UnityEngine;
using CamCtl = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Camera.FPSCameraController;

namespace FPCustom
{
    // FLUX ブレースの「視点ブレ軽減」：歩き・横移動の体の動きで視点が上下左右へ揺れるのを半分にする（2026-12-30 ユーザー指定「歩行の揺れは軽減」）。
    //   カメラは頭の骨に付いているので、体の動き（上下 6〜10cm）をそのまま拾う。体の一番上（腕・銃・カメラの親）をまとめて逆へ動かすので、
    //   撃ったときの反動で体が押される動きには掛けない（掛けると反動が一瞬で終わる不自然な動きになる。2026-12-30 ユーザー指摘）。
    //   銃とサイトと画面の関係は変わらない。しゃがみ・リーンなどの大きい動きは MaxOff までしか追わないので、そのまま見える
    public static class ViewSteady
    {
        const float Cut = 0.5f, MaxOff = 0.06f, Tau = 1.0f, Blend = 0.25f, Shot = 0.5f;
        static Transform _node; static IntPtr _player; static Vector3 _base, _wrote, _off, _avg, _keep; static bool _has; static float _w;
        public static Vector3 OffsetForTest => _off;

        public static void Install(HarmonyLib.Harmony h) => FPModOption.SafePatcher.Raw(h, AccessTools.Method(typeof(CamCtl), "UpdateCamera"), null, CoopGuard.Hm(typeof(ViewSteady), nameof(Post)), "FPCustom", "CamCtl.UpdateCamera");

        static void Post(CamCtl __instance)
        {
            try
            {
                var fps = Refs.Fps; if (fps == null) return;
                var dw = Weapons.Active(); bool on = Main.Enabled && dw != null && Effects.NoSway(Weapons.IdOf(dw));
                if (!on && _w <= 0f && !_has) return;
                if (dw != null && dw._fpsCameraController != null && dw._fpsCameraController.Pointer != __instance.Pointer) return;
                var root = fps.transform; var cam = fps.Camera != null ? fps.Camera : Camera.main?.transform; if (cam == null) return;
                if (_node == null || _player != fps.Pointer)
                {
                    _node = null; _has = false; _w = 0f; _off = _keep = Vector3.zero; _player = fps.Pointer;
                    var t = cam; while (t != null && t.parent != null && t.parent.Pointer != root.Pointer) t = t.parent;
                    if (t == null || t.parent == null || t.Pointer == cam.Pointer) { Core.LogOnce("steady", "[steady] body of the player not found"); return; }
                    _node = t; Main.Log($"[steady] body: {t.name} under {root.name}, camera {cam.name}");
                }
                float dt = Time.deltaTime; if (dt <= 0f) return;
                // ゲームが体の位置を書き直していれば、それを元の位置とする
                var now = _node.localPosition; if (!_has || (now - _wrote).sqrMagnitude > 1e-10f) { _base = now; _off = Vector3.zero; }
                var raw = root.InverseTransformPoint(cam.position) - _off;
                if (!_has) { _avg = raw; _has = true; }
                _avg = Vector3.Lerp(raw, raw + Vector3.ClampMagnitude(_avg - raw, MaxOff), Mathf.Exp(-dt / Tau));
                _w = Mathf.MoveTowards(_w, on ? 1f : 0f, dt / Blend);
                float cut = Cut * Mathf.SmoothStep(0f, 1f, _w);
                if (on && cut > 0.01f && Time.time - SightReturn.LastShot < Shot) { _off = _keep; _avg = raw + _off / cut; }   // 反動の間はずらす量を変えない（反動はそのまま見える）
                else _off = (_avg - raw) * cut;
                _keep = _off;
                _node.localPosition = _base + _off; _wrote = _node.localPosition;
                if (!on && _w <= 0f) { _node.localPosition = _base; _has = false; _off = _keep = Vector3.zero; }
            }
            catch (Exception e) { Core.LogOnce("steadyfail", "[steady] failed: " + e.Message); }
        }
    }
}
