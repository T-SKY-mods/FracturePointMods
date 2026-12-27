using System;
using System.Collections.Generic;
using FPModOption;
using Il2CppBallistics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPRange
{
    // マネキン 1 体：ゲーム内の敵の見た目（Looks）＋同じ当たり判定・倍率・防具。レーンの紙の的の代わりに立ち、的を動かすボタンでそのまま前後する
    public sealed class Dummy
    {
        public const float Hp = 100000f;   // 体力（当たるたびに満タンへ戻すので倒れない）
        public readonly Kind Kind; public readonly GameObject Root; public readonly LivingEntity Entity;
        public readonly HashSet<IntPtr> Armor = new();   // 防具の板の当たり判定
        public Il2Cpp.ShootingRangeTargetManager Follow; public float MinX;
        readonly List<Renderer> _paper = new(); readonly List<Collider> _paperHit = new();   // 隠した紙の的
        int _part; readonly GameObject _hits; Transform _target;
        public bool Built => _part >= Kind.Parts.Length;

        public Dummy(Kind kind, Vector3 pos, Quaternion rot)
        {
            Kind = kind;
            Root = new GameObject("FPRangeDummy_" + kind.Id); Root.transform.SetPositionAndRotation(pos, rot);
            var hits = new GameObject("Hits"); hits.SetActive(false); hits.transform.SetParent(Root.transform, false);
            Entity = hits.AddComponent<LivingEntity>(); Entity.StartHealth = Hp;
            // 本物の足には箱とカプセルの 2 つが 1 つの部品に付いている。別の部品に分けると弾の減り方が変わるので、同じ組み方にする
            GameObject last = null; Kind.Box lb = default;
            foreach (var b in kind.Boxes)
            {
                bool same = last != null && lb.Name == b.Name && lb.Pos == b.Pos && !b.Armor; var go = same ? last : new GameObject(b.Name) { layer = b.Layer }; last = go; lb = b;
                go.transform.SetParent(hits.transform, false);
                go.transform.localPosition = b.Pos; go.transform.localRotation = b.Rot; go.transform.localScale = b.Scale;
                Collider col;
                if (b.Shape == 0) { var c = go.AddComponent<BoxCollider>(); c.center = b.Center; c.size = b.Size; col = c; }
                else if (b.Shape == 1) { var c = go.AddComponent<CapsuleCollider>(); c.center = b.Center; c.radius = b.Size.x; c.height = b.Size.y; c.direction = (int)b.Size.z; col = c; }
                else { var c = go.AddComponent<SphereCollider>(); c.center = b.Center; c.radius = b.Size.x; col = c; }
                if (same) { col.isTrigger = true; continue; }
                col.isTrigger = true;   // ゲームの敵と同じ（弾だけが当たる）
                go.AddComponent<Il2Cpp.DefaultBallisticObject>().MatID = b.Mat;
                if (b.Armor) Armor.Add(col.Pointer);
                else { var l = go.AddComponent<LivingEntityCollider>(); l.DamageMultiplier = b.Mult; l.ParentLivingEntity = Entity; }
            }
            _hits = hits;
        }

        public void Refill() => Entity.myHealth = Hp;
        public float Dist2(Vector3 p) => (p - Root.transform.position).sqrMagnitude;

        public void ReplacePaper(Transform target) => _target = target;
        void HidePaper(Transform target)
        {
            foreach (var r in target.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; _paper.Add(r); }
            foreach (var c in target.GetComponentsInChildren<Collider>()) if (c.enabled) { c.enabled = false; _paperHit.Add(c); }
        }
        public void Destroy()
        {
            if (Refs.Alive(Root)) Object.Destroy(Root);
            foreach (var r in _paper) if (r != null) r.enabled = true;
            foreach (var c in _paperHit) if (c != null) c.enabled = true;
        }

        // 見た目を 1 つ進めたら true
        public bool BuildStep()
        {
            if (Built) return false;
            // 見た目がそろうまでは紙の的のまま。そろったら入れ替える
            if (Looks.Step(Kind, Root.transform, ref _part)) { _hits.SetActive(true); Refill(); Stand(); if (_target != null) HidePaper(_target); foreach (var r in Root.GetComponentsInChildren<Renderer>()) r.enabled = true; }
            return true;
        }
        // 台座と支柱（見た目だけ。弾は当たらない）
        public const float StandTop = 0.025f;
        void Stand()
        {
            void Cyl(string n, Vector3 at, float r, float h)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = n; Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(Root.transform, false); g.transform.localPosition = at; g.transform.localScale = new Vector3(r * 2f, h * 0.5f, r * 2f); g.GetComponent<MeshRenderer>().sharedMaterial = Looks.StandMat();
            }
            Cyl("Base", new Vector3(0.02f, -StandTop * 0.5f, 0.02f), 0.31f, StandTop);
            Cyl("Pole", new Vector3(0f, 0.44f, 0f), 0.013f, 0.88f);
        }
        public void Move()
        {
            if (Follow == null || !Refs.Alive(Follow)) return;
            var t = Follow.Target; if (t == null) return;
            var p = Root.transform.position; float x = Mathf.Max(t.position.x, MinX);
            if (Mathf.Abs(x - p.x) > 0.001f) Root.transform.position = new Vector3(x, p.y, p.z);
        }
    }

    // 射撃場のマネキン全部
    public static class Dummies
    {
        const float NearLimit = 1.9f;      // 的の動く机（射座）から離しておく距離
        public static readonly List<Dummy> All = new();
        static float _next; static int _tries; static bool _stop;

        public static void Forget() { All.Clear(); _tries = 0; _next = 0f; _stop = false; }
        public static void Remove() { foreach (var d in All) d.Destroy(); Forget(); _stop = true; }

        public static Dummy Of(LivingEntity e) { if (e != null) foreach (var d in All) if (d.Entity.Pointer == e.Pointer) return d; return null; }
        // 隣のレーンとは 1.5 m しか離れていないので、いちばん近い 1 体を選ぶ
        public static Dummy Near(Vector3 p) { Dummy best = null; float b = 4.5f; foreach (var d in All) { float q = d.Dist2(p); if (q < b) { b = q; best = d; } } return best; }

        public static void Tick()
        {
            if (All.Count == 0)
            {
                if (_stop || Core.Scene != Core.HubScene) return;
                if (!Looks.Ready) { Looks.Begin(); if (Looks.Failed) _stop = true; return; }   // 見た目を読めないときは何も置かない（紙の的のまま）
                if (_tries >= 15 || Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 1f; _tries++;
                Place();
                return;
            }
            if (!Refs.Alive(All[0].Root)) { Forget(); return; }
            var w = System.Diagnostics.Stopwatch.StartNew(); while (w.Elapsed.TotalMilliseconds < 3.0 && All.Exists(d => d.BuildStep())) { }   // 1 フレームに 3 ms まで
            foreach (var d in All) d.Move();
        }

        // 動く的（ShootingRangeTargetManager）のレーンへ、射座から見て右から Kinds の順に置く（射座は -X の側を背にするので、右 = -Z）。
        //   動かない的のレーンでは拠点の兵士が撃っているので使わない
        static void Place()
        {
            var movers = new List<Il2Cpp.ShootingRangeTargetManager>();
            foreach (var m in Object.FindObjectsOfType<Il2Cpp.ShootingRangeTargetManager>()) if (m != null && m.Target != null) movers.Add(m);
            if (movers.Count == 0) return;
            movers.Sort((a, b) => a.Target.position.z.CompareTo(b.Target.position.z));
            Transform floor = null; var range = movers[0].transform.parent;
            for (int i = 0; range != null && i < range.childCount; i++) if (range.GetChild(i).name == "Shooting Range") floor = range.GetChild(i);
            if (floor == null) { Core.Log("[range] the range room was not found: OFF"); _stop = true; return; }
            var buttons = Object.FindObjectsOfType<Il2Cpp.EventOnInteraction>();
            for (int i = 0; i < Kinds.All.Length && i < movers.Count; i++)
            {
                var k = Kinds.All[i]; if (!Looks.Has(k)) continue;
                var target = movers[i].Target; float desk = float.MinValue;   // 射座のボタンの位置（的は +X へ離れる）
                foreach (var e in buttons) { var q = e.transform.position; if (Mathf.Abs(q.z - target.position.z) < 0.6f && q.x < target.position.x + 3f && Mathf.Abs(q.y - floor.position.y) < 2f) desk = Mathf.Max(desk, q.x); }
                var d = new Dummy(k, new Vector3(Mathf.Max(target.position.x, desk + NearLimit), floor.position.y + Dummy.StandTop, target.position.z), Quaternion.LookRotation(Vector3.left)) { Follow = movers[i], MinX = desk + NearLimit };
                d.ReplacePaper(target); All.Add(d);
                Core.Log($"[range] '{k.Id}' at {d.Root.transform.position} in place of '{movers[i].name}', nearest x {d.MinX:0.0}");
            }
            if (All.Count == 0) _stop = true;
        }
    }
}
