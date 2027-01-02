using System.Collections.Generic;
using FPModOption;
using UnityEngine;

namespace FPCustom
{
    // シールドRMS サイトと Burris スコープの台座（2026-12-30 ユーザー指摘：RMS の台座の形がおかしい・取り付け位置がおかしい武器が多い・スコープがレールの上に立っている）。
    //   もとの台座は、RMS は爪がレールより 1cm 近く広く、Burris は溝がレールより狭くて、どちらもレールの上に乗っているだけに見えた。
    //   レールを両側から抱える自作のクランプ（rms_clamp・scope_clamp、原点＝レールの歯の上面の中心）と、本体までのすき間を埋める台（rms_block・scope_block）に替える。
    //   数値はゲーム内の断面の絵（テスト mountsec → research/delta/railtab.py）で測ったもの。どれも照準の模様からの位置（台座の向き、m）
    public static class SightMount
    {
        public struct Rail { public float T, X, W, Ys; public Rail(float t, float x, float w, float ys = 1f) { T = t / 1000f; X = x / 1000f; W = w / 21.2f; Ys = ys; } }   // レールの歯の上面・左右の中心・幅（mm で書く）、クランプの縦の縮み
        // かさ上げの台（riser）の上に載る武器（M16・R-15・ER-15S・M16T）は表に書かず、台の高さから計算する
        static readonly Dictionary<int, Rail> Rms = new()
        {
            [0] = new(-20.9f, 0f, 18.9f), [2] = new(-20.1f, -1.35f, 21.1f), [3] = new(-20.1f, 0.5f, 24.3f), [4] = new(-21.2f, 0f, 21.8f), [11] = new(-20.9f, 0f, 18.9f), [12] = new(-20.9f, 0f, 18.9f),
            [17] = new(-26.7f, -0.4f, 18.3f), [18] = new(-24.5f, 0f, 20.3f), [19] = new(-21.2f, 0f, 21.9f), [20] = new(-23.9f, 0f, 21.6f), [27] = new(-24.7f, 1.7f, 21.4f), [28] = new(-20.2f, -0.1f, 21.3f),
            [30] = new(-19.3f, -1.6f, 24.9f), [32] = new(-22.2f, -0.3f, 17.4f, 0.75f), [33] = new(-15.5f, 0.1f, 21.6f), [34] = new(-15.6f, -0.2f, 18.6f),
            [90001] = new(-20.0f, 0f, 20.0f), [90002] = new(-20.2f, 0.9f, 21.0f), [90003] = new(-20.2f, 1.0f, 21.0f), [90004] = new(-20.2f, 0.8f, 21.0f), [90005] = new(-19.3f, 0f, 21.1f), [90006] = new(-15.7f, 0f, 21.4f),
            [90007] = new(-20.1f, 0.2f, 21.2f), [90008] = new(-20.1f, 0.3f, 21.2f), [90009] = new(-20.1f, 0.3f, 20.5f), [90012] = new(-20.1f, 0.3f, 21.2f), [90013] = new(-20.1f, 0.3f, 21.2f),
        };
        static readonly Dictionary<int, Rail> Scope = new()
        {
            [0] = new(-22.4f, 0f, 18.9f), [12] = new(-22.4f, 0f, 18.9f), [2] = new(-21.6f, -1.3f, 21.1f), [3] = new(-21.6f, 0.6f, 24.3f), [4] = new(-22.6f, 0f, 21.8f), [17] = new(-28.2f, -0.4f, 18.3f),
            [20] = new(-25.2f, 0.1f, 21.0f), [27] = new(-26.3f, 1.8f, 21.4f), [30] = new(-20.7f, -1.6f, 24.9f), [32] = new(-23.9f, -0.3f, 17.9f, 0.75f), [33] = new(-23.7f, 0.2f, 21.8f), [34] = new(-19.3f, -0.4f, 18.6f),
            [90001] = new(-28.1f, 0f, 20.0f), [90004] = new(-28.3f, 0.8f, 21.0f), [90005] = new(-27.6f, 0f, 21.1f), [90006] = new(-23.7f, 0f, 21.7f), [90007] = new(-28.3f, 0.2f, 21.2f), [90008] = new(-28.4f, 0.3f, 21.2f), [90009] = new(-28.4f, 0.3f, 20.5f), [90012] = new(-28.4f, 0.3f, 21.2f), [90013] = new(-28.4f, 0.3f, 21.2f),
        };
        // サイトがレールの中心から 1mm ほど左だった新武器：レールの中心へ寄せる（構えたときの目の線も一緒に動く）
        static readonly HashSet<int> Centre = new() { 90002, 90003, 90004 };
        // もとの台座の部品（隠す）
        static readonly string[] Old = { "Cube.001_low", "Cube.004_low", "Cylinder.002_low" };

        const float RmsBottom = -0.0168f, ScopeDeck = -0.0232f, ScopeBottom = -0.0251f;   // RMS の本体の底、Burris の溝の天井、台を差し込む高さ
        const float Plate = 0.0018f;       // クランプの上の板の厚さ
        public const float RiserTop = -0.0201f;   // RMS をかさ上げの台に載せるときの、台の上面の高さ
        public const float RiserX = 0.735f;       // かさ上げの台のレールの幅を、本物のレールの幅（21mm）に

        public static bool Is(string att) => att == "ace_sight" || att == "sr20_scope";
        public static bool IsRms(string att) => att == "ace_sight";
        static Dictionary<int, Rail> Table(string att) => att == "ace_sight" ? Rms : att == "sr20_scope" ? Scope : null;

        // サイトを上げる量：レールが本体にめり込む武器だけ
        public static float Raise(int id, string att)
        {
            var t = Table(att);
            if (t == null || !t.TryGetValue(id, out var r)) return 0f;
            return Mathf.Max(0f, r.T - (att == "ace_sight" ? RmsBottom - 0.0024f : ScopeDeck));
        }
        public static float ShiftX(int id, string att) => Centre.Contains(id) && Table(att) is { } t && t.TryGetValue(id, out var r) ? r.X : 0f;

        // reticle：台座の座標での照準の模様の中心（上げたあと）。riserTop：かさ上げの台の上面（無ければ NaN）
        public static void Build(int id, string att, GameObject mount, GameObject sight, Transform gun, Vector3 reticle, float riserTop, int layer)
        {
            bool rms = att == "ace_sight";
            Rail r;
            if (!float.IsNaN(riserTop)) r = new Rail((riserTop - reticle.y) * 1000f, 0f, 22f) { X = -reticle.x };
            else if (Table(att) is { } t && t.TryGetValue(id, out r)) { r.T -= Raise(id, att); r.X -= ShiftX(id, att); }
            else return;
            if (rms)
                foreach (var mf in sight.GetComponentsInChildren<MeshRenderer>(true))
                    if (System.Array.IndexOf(Old, mf.gameObject.name) >= 0) mf.enabled = false;
            float z = reticle.z + (rms ? -0.0203f : 0.1276f), y = reticle.y + r.T;
            Part(rms ? "rms_clamp" : "scope_clamp", new Vector3(reticle.x + r.X, y, z), new Vector3(r.W, r.Ys, 1f));
            float from = r.T + Plate - 0.0002f, to = rms ? RmsBottom + 0.0003f : ScopeBottom;
            if (to - from > 0.0006f) Part(rms ? "rms_block" : "scope_block", new Vector3(reticle.x + r.X * 0.5f, reticle.y + from, z), new Vector3(1f, (to - from) / 0.006f, 1f));

            void Part(string model, Vector3 pos, Vector3 scale)
            {
                var go = ModelLoader.Spawn(model, mount.transform, layer);
                if (go == null) { Main.Log($"[optic] {model} not found"); return; }
                go.name = Mount.Prefix + model;
                go.transform.localPosition = pos; go.transform.localRotation = Quaternion.identity; go.transform.localScale = scale;
                Skin.Own(go, gun);
            }
        }
    }
}
