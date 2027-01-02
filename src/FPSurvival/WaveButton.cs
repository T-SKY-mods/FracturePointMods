using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 自販機の隣の操作台（2027-01-02 ユーザー指定）：ウェーブの合間に赤いボタンを押すと、次のウェーブまでの残りが 5 秒になる。合間の長さ（60 秒）はそのまま
    //   模型は自作（tools/blender/wave_button.py → assets/survival_models）。DLL に入れて、ModelLoader にメモリから渡す
    //   調べる操作は非常口と同じ：DoorInteraction を付け、Patches がここへ回す。使えない間は調べる所ごと消す（表示が出ない）
    public static class WaveButton
    {
        public const float Left = 5f;
        static readonly string[] Parts = { "fps_wb_stand", "fps_wb_button", "fps_wb_lamp" };
        static readonly Vector3 ButtonAt = new(0f, 1.0154f, 0.0527f);
        static readonly Quaternion ButtonTilt = Quaternion.Euler(28f, 0f, 0f);

        static bool _packed;
        static GameObject _go, _trigger;
        static Transform _button;
        static DoorInteraction _use;
        static Material _lamp;
        static AudioSource _audio;
        static float _pressed = -9f;
        static int _lit = -1;

        public static bool Is(Il2CppSystem.Object o) => o != null && _use != null && o.Pointer == _use.Pointer;
        public static string Text() => Main.T("次のウェーブを早める", "Start next wave sooner");

        static void Pack()
        {
            if (_packed) return; _packed = true;
            var a = Assembly.GetExecutingAssembly();
            foreach (var n in a.GetManifestResourceNames().Where(n => n.StartsWith("wb/")))
            {
                using var s = a.GetManifestResourceStream(n); using var m = new MemoryStream(); s.CopyTo(m);
                FPModOption.ModelLoader.AddPacked(n.Substring(3).Replace('\\', '/'), m.ToArray());
            }
        }

        // 画像の読み込みを、屋上へ着く前（読み込み中）に済ませておく
        public static void Preload()
        {
            try
            {
                if (FPModOption.Weapons.ItemById(0) == null) return;   // 材質の元（AK-74）がまだ無い：置くときに読む
                var sw = System.Diagnostics.Stopwatch.StartNew(); Pack();
                foreach (var p in Parts) FPModOption.ModelLoader.Load(p);
                Main.Log($"[button] models ready in {sw.ElapsedMilliseconds} ms");
            }
            catch (Exception e) { Main.Log("[button] preload failed: " + e.Message); }
        }

        // 自販機の横の壁ぎわに置く。wall：自販機の後ろの壁（床の高さ）、n：壁の面の向き、away：非常口から離れる向き
        public static void Place(Transform room, Vector3 wall, Vector3 n, Vector3 away)
        {
            _go = null; _trigger = null; _use = null; _button = null; _lit = -1;
            try
            {
                // 自販機の近くのパイプ椅子は置かない（2027-01-02 ユーザー指定）
                foreach (var t in room.GetComponentsInChildren<Transform>())
                {
                    if (t == null || !t.name.StartsWith("Chair_01") || (t.parent != null && t.parent.name.StartsWith("Chair_01"))) continue;
                    var d = t.position - wall; d.y = 0f; if (d.magnitude > 6f) continue;
                    bool near = d.magnitude < 2.6f; Main.Log($"[button] chair '{t.name}' {d.magnitude:0.0} m from the vending machine{(near ? ": removed" : "")}");
                    if (near) t.gameObject.SetActive(false);
                }
                Physics.SyncTransforms();
                // 自販機の前面とそろえて、非常口の側からも見えるようにする（壁ぎわだと自販機の陰になる）。小さい物（椅子など）は自販機のときと同じくどける
                foreach (float front in new[] { 0.80f, 0.235f })
                    foreach (float d in new[] { 1.35f, 1.5f, 1.2f, 1.7f, 1.0f })   // 近すぎると自販機の赤い光で台が真っ赤になり、質感が見えない
                    {
                        var from = wall + away * d + n * 1.6f + Vector3.up * 1.2f;
                        if (!Physics.Raycast(wall + away * d + n * front + Vector3.up * 1.9f, Vector3.down, out var floor, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        float y = Mathf.Abs(floor.point.y - wall.y) < 0.15f ? floor.point.y : wall.y;
                        var back = Physics.RaycastAll(from, -n, 2.6f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).FirstOrDefault(h => !Arena.Thin(h.collider) && !Arena.IsSmall(h.collider));
                        if (back.collider == null) continue;
                        var at = back.point; at.y = y; at += n * front;
                        var hits = Physics.OverlapBox(at + Vector3.up * 0.80f, new Vector3(0.21f, 0.68f, 0.17f), Quaternion.LookRotation(n), ~0, QueryTriggerInteraction.Ignore).Where(c => !Arena.Thin(c)).ToList();
                        var big = hits.FirstOrDefault(c => !Arena.IsSmall(c));
                        if (big != null) { Main.Log($"[button] {d:0.00} m beside the vending machine is taken by '{big.name}'"); continue; }
                        // 台の前に立つ所の小物もどける
                        hits.AddRange(Physics.OverlapBox(at + n * 0.55f + Vector3.up * 0.80f, new Vector3(0.35f, 0.68f, 0.40f), Quaternion.LookRotation(n), ~0, QueryTriggerInteraction.Ignore).Where(c => !Arena.Thin(c) && Arena.IsSmall(c)));
                        foreach (var c in hits)
                        {
                            var t = c.transform; while (t.parent != null && t.parent != room) t = t.parent;
                            if (t == room || t.parent == null || !t.gameObject.activeSelf || t.GetComponentInChildren<VendingMachine>() != null) continue;
                            Main.Log($"[button] moved aside '{t.name}'"); t.gameObject.SetActive(false);
                        }
                        Build(room, at, n); Main.Log($"[button] stand at {at}, {d:0.00} m beside the vending machine, {front:0.00} m from the wall"); return;
                    }
                Main.Log("[button] no room beside the vending machine");
            }
            catch (Exception e) { Main.Log("[button] failed: " + e); }
        }

        static void Build(Transform room, Vector3 at, Vector3 n)
        {
            Pack();
            _go = new GameObject("FPSurvival wave button"); _go.transform.SetParent(room, true);
            _go.transform.position = at; _go.transform.rotation = Quaternion.LookRotation(n);
            GameObject Part(string name) { var g = FPModOption.ModelLoader.Spawn(name, _go.transform, 0); g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; return g; }
            Part(Parts[0]);
            _button = Part(Parts[1]).transform; _button.localPosition = ButtonAt; _button.localRotation = ButtonTilt;
            var lamp = Part(Parts[2]).GetComponent<MeshRenderer>(); lamp.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_lamp == null) { _lamp = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color")) { name = "FPSurvival wave lamp", hideFlags = HideFlags.DontUnloadUnusedAsset }; }
            lamp.sharedMaterial = _lamp;
            var body = _go.AddComponent<BoxCollider>(); body.center = new Vector3(0f, 0.725f, 0f); body.size = new Vector3(0.38f, 1.45f, 0.32f);
            var ob = _go.AddComponent<NavMeshObstacle>(); ob.center = body.center; ob.size = body.size; ob.carving = true;
            _trigger = new GameObject("FPSurvival wave button use"); _trigger.transform.SetParent(_go.transform, false);
            var box = _trigger.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 0.95f, 0.02f); box.size = new Vector3(0.50f, 1.9f, 0.44f); box.isTrigger = true;
            _use = _trigger.AddComponent<DoorInteraction>(); _trigger.SetActive(false);
            _audio = _go.AddComponent<AudioSource>(); _audio.playOnAwake = false; _audio.spatialBlend = 1f; _audio.minDistance = 1.5f; _audio.maxDistance = 15f; _audio.volume = 1f; _audio.clip = Click();
            var sfx = Object.FindObjectsOfType<LevelElevator>().Select(e => e.DoorsSource).FirstOrDefault(a => a != null && a.outputAudioMixerGroup != null); if (sfx != null) _audio.outputAudioMixerGroup = sfx.outputAudioMixerGroup;   // 本編の効果音の音量に従う
            Tick(false);
        }

        // 押した音：本編のエレベーターのボタンの音をそのまま鳴らす（2027-01-02 ユーザー：自作の波形は安っぽい）。音のファイルは MOD に入れず、ゲームが読み込んでいる物を使う
        static AudioClip _click;
        static AudioClip Click()
        {
            if (_click != null) return _click;
            var all = Resources.FindObjectsOfTypeAll<AudioClip>();
            foreach (var name in new[] { "ElevatorBtn", "scope_switch", "Click" }) { _click = all.FirstOrDefault(c => c != null && c.name == name); if (_click != null) break; }
            Main.Log($"[button] sound '{_click?.name}' {(_click != null ? _click.length * 1000f : 0f):0} ms"); return _click;
        }

        // 毎回の更新：使えるときだけ調べられる・緑に光る。押した所は少し沈んで戻る
        public static void Tick(bool usable)
        {
            if (_go == null) return;
            usable |= LitForTest;
            if (_audio != null && _audio.isPlaying) PlayedForTest = true;
            if (_trigger.activeSelf != usable) _trigger.SetActive(usable);
            int lit = usable ? 1 : 0;
            if (lit != _lit) { _lit = lit; var c = usable ? new Color(0.07f, 0.68f, 0.17f) : new Color(0.022f, 0.032f, 0.025f); _lamp.color = c; if (_lamp.HasProperty("_BaseColor")) _lamp.SetColor("_BaseColor", c); }
            float t = Time.time - _pressed, down = t < 0f || t > 0.30f ? 0f : t < 0.06f ? t / 0.06f : t < 0.14f ? 1f : (0.30f - t) / 0.16f;
            var p = ButtonAt - ButtonTilt * Vector3.up * (0.011f * down); if (_button.localPosition != p) _button.localPosition = p;
        }

        public static void Press()
        {
            if (!Arena.Hurry(Left)) return;
            _pressed = Time.time; try { _audio?.Play(); } catch { }
        }

        public static bool PlayedForTest; public static string SoundForTest => $"{_audio?.clip?.name} / {_audio?.outputAudioMixerGroup?.name}";
        public static bool LitForTest;
        public static GameObject ForTest => _go; public static DoorInteraction UseForTest => _use; public static bool UsableForTest => _trigger != null && _trigger.activeSelf;
    }
}
