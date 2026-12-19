using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 置き方の印（名前の後ろの " ~x"）と、物理で落として置く処理（PLACEMENT_REQUEST 2-2）。
    //   ~f 床置き、~t 家具などの上、~d 落ちた・倒れた物（物理で落とす）、~w 壁付け（背面が壁に接する）、~c 天井から下がる物、~x 例外（わざと刺さっている）
    //   セットは "set:<種類>" の子にまとめる（落とすとき、別のセットの物どうしはぶつからない＝重ならない所に置く）
    public static class Settle
    {
        static bool StandFixed(Rigidbody r)
        {
            for (var p = r.transform; p != null; p = p.parent)
            {
                var n = p.name; if (n.Contains("door") || n.Contains("shutter") || n.Contains("hatch") || n.Contains("Door")) return false;
                if (TagOf(p) != null) return Bounds(r.transform).size.y > 1.2f;
            }
            return false;
        }
        static Dictionary<int, string> _tagC;   // 階の組み立ての間だけ：名前から読む印を覚えておく（同じ物を何度も見る）
        public static string TagOf(Transform t)
        {
            if (_tagC == null) return TagIn(t); int id = t.GetInstanceID(); if (!_tagC.TryGetValue(id, out var v)) _tagC[id] = v = TagIn(t); return v;
        }
        static string TagIn(Transform t) { var n = t.name; int k = n.LastIndexOf(" ~", StringComparison.Ordinal); return k >= 0 && k + 2 < n.Length ? n.Substring(k + 2, 1) : null; }
        public static GameObject Tag(GameObject g, string tag) { if (g != null && g.name.IndexOf(" ~", StringComparison.Ordinal) < 0) g.name += " ~" + tag; return g; }

        // 当たり判定の無い小物に、確かめ・落とすための一時的な当たり（凸の外形、読めない形は箱）を付ける
        public const string TmpName = "FPMall tmpcol";
        public static void AddTemp(GameObject g, bool convex)
        {
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(false))
            {
                var m = mf.sharedMesh; if (m == null || mf.GetComponent<MeshRenderer>() == null) continue;
                var c = new GameObject(TmpName); c.transform.SetParent(mf.transform, false);
                bool ok = false;
                if (m.isReadable && m.vertexCount >= 4)
                    try { var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = m; mc.convex = convex; ok = true; } catch { }
                if (!ok) { var bc = c.GetComponent<BoxCollider>() ?? c.AddComponent<BoxCollider>(); bc.center = m.bounds.center; bc.size = Vector3.Max(m.bounds.size, Vector3.one * 0.01f); }
            }
        }
        public static void RemoveTemp(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(x => x.name == TmpName).ToList()) Object.DestroyImmediate(t.gameObject);
        }
        static string SetOf(Transform t, Transform room) { for (var p = t; p != null && p != room; p = p.parent) if (p.name.StartsWith("set:")) return p.GetInstanceID().ToString(); return "parent" + (t.parent != null ? t.parent.GetInstanceID() : 0); }

        public static int Dropped, Rooms, Resolved; public static float LastMs;
        // 部屋 rooms の中の ~d の物を落とす。他の物（床・壁・家具）は動かない。結果はそのまま残す
        public static void Run(IEnumerable<Transform> rooms0) => Slice.Drain(Steps(rooms0));
        public static System.Collections.IEnumerator Steps(IEnumerable<Transform> rooms0) { _tagC = new(); try { yield return StepsCore(rooms0); } finally { _tagC = null; } }
        public static System.Collections.IEnumerator StepsCore(IEnumerable<Transform> rooms0)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rooms = rooms0.ToList();
            // 本編の密度に合わせて足す・減らす（PLACEMENT_REQUEST 2-5）。足した物もこの後で落として重なりを直す
            if (!Kit.Patterns) foreach (var room in rooms) { try { Kit.Fill(room); } catch (Exception e) { Main.Log("fill " + room?.name + ": " + e.Message); } }
            Physics.SyncTransforms(); long fillMs = sw.ElapsedMilliseconds; Main.Log($"fill: {fillMs} ms for {rooms.Count} rooms");
            var drops = new List<(Transform t, Rigidbody rb, string set, List<Collider> own, List<bool> was)>();
            var statics = new List<GameObject>();
            foreach (var room in rooms)
            {
                if (room == null) continue; Rooms++; yield return null; int nT = 0;
                foreach (var t in room.GetComponentsInChildren<Transform>(false))
                {
                    if (t == null) continue; if (++nT % 60 == 0) yield return null;
                    var tg = TagOf(t); if (tg == null) continue;
                    if (tg == "d")
                    {
                        var own = t.GetComponentsInChildren<Collider>(false).ToList(); var was = own.Select(c => c.enabled).ToList();
                        foreach (var c in own) c.enabled = false;
                        AddTemp(t.gameObject, true);
                        var rb = t.gameObject.AddComponent<Rigidbody>();
                        var sz = Bounds(t).size; rb.mass = Mathf.Clamp(sz.x * sz.y * sz.z * 200f, 0.5f, 80f);
                        rb.drag = 0.4f; rb.angularDrag = 0.8f; rb.interpolation = RigidbodyInterpolation.None; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                        drops.Add((t, rb, SetOf(t, room), own, was));
                    }
                    else if (t.GetComponentInChildren<Collider>(false) == null && (tg == "f" || tg == "t" || tg == "x" || tg == "w")) { AddTemp(t.gameObject, true); statics.Add(t.gameObject); }   // audit と同じ凸の外形（瓦礫のくぼみに落ちた板が audit ではめり込みになる）
                }
                // 当たり判定のない見た目だけの物（腰壁の板・エプロン・台の板など）にも一時的な箱（落ちた物がすり抜けない）。床の貼り物は除く
                foreach (var mf in room.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (++nT % 40 == 0) yield return null;
                    if (mf.sharedMesh == null || IsDecal(mf) || mf.GetComponent<Collider>() != null || TagOf(mf.transform) != null || InTagged(mf.transform, room)) continue;
                    if (mf.GetComponent<MeshRenderer>() == null) continue;
                    var c = new GameObject(TmpName); c.transform.SetParent(mf.transform, false);
                    var bc = c.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.005f);
                    statics.Add(c);
                }
            }
            // 床置き・上置きの物のめり込みを、重なりの深さだけ横へ押し出して解消する（壁の仕上げ・幅木・隣の物。小さい方が動く）
            Physics.SyncTransforms();
            foreach (var room in rooms) if (room != null) yield return Depenetrate(room);
            // 壁付けの物（~w）を一番近い壁の面へ寄せる（背面が壁に接する：PLACEMENT_REQUEST 2-1）
            Physics.SyncTransforms();
            foreach (var room in rooms) if (room != null) foreach (var t in room.GetComponentsInChildren<Transform>(false)) if (TagOf(t) == "w") { SnapWall(t); yield return null; }
            Physics.SyncTransforms();
            if (drops.Count == 0) { foreach (var room in rooms) if (room != null) yield return Validate(room); foreach (var s in statics) if (s != null) { if (s.name == TmpName) Object.DestroyImmediate(s); else RemoveTemp(s.transform); } yield break; }
            // 別のセットの落ちる物どうしはぶつけない（互いに関係ない物が積み重ならない）
            var bnds = drops.Select(d => { var b = Bounds(d.t); b.Expand(1.5f); return b; }).ToList();
            var cols = drops.Select(d => d.t.GetComponentsInChildren<Collider>(false).Where(c => c.name == TmpName).ToArray()).ToList();
            for (int a = 0; a < drops.Count; a++)
                for (int b = a + 1; b < drops.Count; b++)
                {
                    if (drops[a].set == drops[b].set) continue;
                    if (!bnds[a].Intersects(bnds[b])) continue;
                    foreach (var ca in cols[a]) foreach (var cb in cols[b]) Physics.IgnoreCollision(ca, cb, true);
                }
            // ゲームの他の物理（扉・死体など）は止めておく
            var others = Object.FindObjectsOfType<Rigidbody>().Where(r => !drops.Any(d => d.rb == r)).Select(r => (r, r.isKinematic)).ToList();
            foreach (var (r, _) in others) r.isKinematic = true;
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script; Physics.SyncTransforms();
                for (int i = 0; i < 120; i++)
                {
                    Physics.Simulate(0.02f); yield return null;
                    if (i > 30 && i % 10 == 0 && drops.All(d => d.rb.IsSleeping() || d.rb.velocity.sqrMagnitude < 1e-4f)) break;
                }
            }
            finally { Physics.simulationMode = mode; foreach (var (r, k) in others) if (r != null) r.isKinematic = k || StandFixed(r); }   // r42：背の高いゲームの物理の物（ロッカー等）が後で傾いて壁にもたれていた
            // 落ちた後に残った重なり（はじめから重なっていた物・薄い床に沈んだ物）を、重なりの深さだけ押し出す
            foreach (var d in drops) if (d.rb != null) d.rb.isKinematic = true;
            Physics.SyncTransforms();
            for (int pass = 0; pass < 8; pass++)
            {
                int fixedN = 0;
                for (int a = 0; a < drops.Count; a++)
                {
                    var d = drops[a]; if (d.t == null || !d.t.gameObject.activeInHierarchy) continue;
                    var mine = cols[a]; if (mine.Length == 0) continue; yield return null;
                    Vector3 push = Vector3.zero;
                    foreach (var ca in mine)
                    {
                        var bb = ca.bounds;
                        foreach (var cb in Physics.OverlapBox(bb.center, bb.extents + Vector3.one * 0.01f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (cb == null || cb.transform.IsChildOf(d.t)) continue;
                            if (Physics.GetIgnoreCollision(ca, cb)) continue;
                            if (!Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dir, out var dist) || dist < 0.006f) continue;
                            var v = dir * dist;
                            if (Mathf.Abs(v.x) > Mathf.Abs(push.x)) push.x = v.x;
                            if (v.y > push.y) push.y = v.y;
                            if (Mathf.Abs(v.z) > Mathf.Abs(push.z)) push.z = v.z;
                        }
                    }
                    if (push.sqrMagnitude < 1e-6f) continue;
                    d.t.position += push * 1.05f; fixedN++; Resolved++;
                }
                Physics.SyncTransforms();
                if (fixedN == 0) break;
            }
            foreach (var d in drops)
            {
                // 床の下へ抜けた物は消す（落とした結果が確かめられない）
                if (d.t.position.y < -5f + d.t.root.position.y) { d.t.gameObject.SetActive(false); continue; }
                Object.DestroyImmediate(d.rb);
                // 自前の当たりがある物は、それを戻してから確かめる（落とすときの凸の当たりと形が違う）
                if (d.own.Count > 0) RemoveTemp(d.t);
                for (int i = 0; i < d.own.Count; i++) if (d.own[i] != null) d.own[i].enabled = d.was[i];
                Dropped++;
            }
            // 落とした大物が途中で引っかかって斜めに立つ（r37 3/3：ロッカー・棚・かご台車が何もない所に傾いて立つ）→ 消す。横倒し（ほぼ 90 度）と立ったまま（8 度未満）は残す
            if (Kit.Patterns) foreach (var d in drops)
            {
                if (d.t == null || !d.t.gameObject.activeInHierarchy) continue; var b = Bounds(d.t); float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                float tilt = Vector3.Angle(d.t.up, d.t.root.up); float lean = Mathf.Min(tilt, Mathf.Abs(90f - tilt)); if (tilt > 100f) lean = Mathf.Min(lean, Mathf.Abs(180f - tilt));
                if (big >= 0.9f && lean > 8f) { Main.Log($"settle: removed leaning {d.t.name} tilt {tilt:0} size {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0} in {d.t.root.name}"); d.t.gameObject.SetActive(false); Leaning++; }
            }
            foreach (var room in rooms) if (room != null) { yield return Validate(room); yield return Validate(room); }   // 2 回目：先に動かした・隠した物に載っていた物
            foreach (var d in drops) if (d.t != null && d.own.Count == 0) RemoveTemp(d.t);
            foreach (var s in statics) if (s != null) { if (s.name == TmpName) Object.DestroyImmediate(s); else RemoveTemp(s.transform); }
            foreach (var room in rooms) if (room != null) { if (Kit.Patterns) Kit.Retexture(room.gameObject); yield return null; yield return MergeDecals(room); }   // 部屋パターン：あとから付いた素材のない材質も直す
            Physics.SyncTransforms();
            LastMs = (float)sw.Elapsed.TotalMilliseconds;
            Main.Log($"settle: dropped {drops.Count} objects in {Rooms} rooms, {LastMs:0} ms; resolved {Resolved}, moved {Moved2}, hidden {Hidden}, decals merged {MergedDecals} into {MergedGroups}");
        }
        public static int Pushed, Leaning;
        static float Vol(Bounds b) => b.size.x * b.size.y * b.size.z;
        static System.Collections.IEnumerator Depenetrate(Transform room)
        {
            var items = room.GetComponentsInChildren<Transform>(false).Where(t => { var g = TagOf(t); return g == "f" || g == "t"; }).ToList();
            for (int pass = 0; pass < 3; pass++)
            {
                int moved = 0;
                foreach (var t in items)
                {
                    var cols = t.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger).ToArray(); if (cols.Length == 0) continue; yield return null;
                    var mb = Bounds(t); float mv = Vol(mb);
                    Vector3 push = Vector3.zero;
                    foreach (var ca in cols)
                        foreach (var cb in Physics.OverlapBox(ca.bounds.center, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room) || cb.isTrigger) continue;
                            Transform ot = null; for (var q = cb.transform; q != null && q != room; q = q.parent) if (TagOf(q) != null) { ot = q; break; }
                            var otg = ot != null ? TagOf(ot) : null;
                            if (otg == "x" || otg == "c" || otg == "d") continue;
                            if (ot != null && ot.IsChildOf(t)) continue;
                            if (ot != null && (otg == "f" || otg == "t") && Vol(Bounds(ot)) < mv) continue;   // 小さい方が動く
                            if (cb.bounds.max.y <= mb.min.y + 0.03f) continue;   // 下の床・台
                            if (!Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dir, out var dist) || dist < 0.004f) continue;
                            var h = new Vector3(dir.x, 0f, dir.z); Vector3 p2;
                            if (h.magnitude >= 0.5f) p2 = h.normalized * (dist / h.magnitude + 0.003f);
                            else
                            {
                                // 上下に抜けるのが近い重なり（幅木・低い帯）：横へ少しずつ動かして重ならなくなる所を探す
                                p2 = Vector3.zero; var away = mb.center - cb.bounds.center; away.y = 0f;
                                var dirs = new List<Vector3> { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }.OrderByDescending(v => Vector3.Dot(v, away)).ToList();
                                bool done = false;
                                for (float k = 0.01f; k <= 0.4f && !done; k += 0.01f)
                                    foreach (var v in dirs)
                                        if (!Physics.ComputePenetration(ca, ca.transform.position + v * k, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var d2) || d2 < 0.003f) { p2 = v * (k + 0.003f); done = true; break; }
                                if (!done) continue;
                            }
                            if (Mathf.Abs(p2.x) > Mathf.Abs(push.x)) push.x = p2.x; if (Mathf.Abs(p2.z) > Mathf.Abs(push.z)) push.z = p2.z;
                        }
                    if (push.sqrMagnitude < 1e-6f || push.magnitude > 0.6f) continue;
                    t.position += push; moved++; Pushed++;
                }
                Physics.SyncTransforms();
                if (moved == 0) break;
            }
        }
        // ---- 最後の確かめ（audit と同じ条件）：めり込み 1 cm 超・壁から離れた壁付けを、近くの空いた所へずらす。無ければ小物は置かない ----
        public static int Moved2, Hidden;
        static Transform OwnerIn(Transform t, Transform room) { for (var q = t; q != null && q != room; q = q.parent) if (TagOf(q) != null) return q; return null; }
        static float Pen(Transform t, Transform room, Collider[] mine, Vector3 off)
        {
            float worst = 0f;
            foreach (var ca in mine)
            {
                if (ca == null) continue; var bb = ca.bounds;
                foreach (var cb in Physics.OverlapBox(bb.center + off, bb.extents + Vector3.one * 0.005f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (cb == null || cb.isTrigger || cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room)) continue;
                    if (cb.GetComponentInParent<CharacterController>() != null) continue;
                    var ot = OwnerIn(cb.transform, room); var otg = ot != null ? TagOf(ot) : null;
                    if (otg == "x" || otg == "c") continue;
                    if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                    if (Physics.ComputePenetration(ca, ca.transform.position + off, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var d) && d > worst) worst = d;
                }
            }
            return worst;
        }
        static bool Touch(Transform t, Transform room)
        {
            var b = Bounds(t);
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                var u1 = d.x != 0f ? Vector3.forward * b.extents.z : Vector3.right * b.extents.x; var u2 = Vector3.up * b.extents.y;
                for (int ia = -1; ia <= 1; ia++) for (int ib = -1; ib <= 1; ib++)
                    {
                        var face = b.center + Vector3.Scale(d, b.extents) + u1 * (ia * 0.8f) + u2 * (ib * 0.8f);
                        foreach (var h in Physics.RaycastAll(face - d * 0.02f, d, 0.03f, ~0, QueryTriggerInteraction.Ignore))
                            if (!h.transform.IsChildOf(t) && h.transform.IsChildOf(room) && h.transform.GetComponentInParent<CharacterController>() == null) return true;
                    }
            }
            return false;
        }
        static bool Supported(Transform t, Transform room, Vector3 off)
        {
            var b = Bounds(t); b.center += off; float best = -99f, bestFloor = -99f;
            foreach (var o in new[] { Vector2.zero, new Vector2(0.3f, 0.3f), new Vector2(-0.3f, 0.3f), new Vector2(0.3f, -0.3f), new Vector2(-0.3f, -0.3f) })
            {
                var p0 = new Vector3(b.center.x + o.x * b.size.x, b.min.y + Mathf.Min(0.5f, b.size.y * 0.5f + 0.02f), b.center.z + o.y * b.size.z);
                foreach (var h in Physics.RaycastAll(p0, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.transform.IsChildOf(t) || !h.transform.IsChildOf(room)) continue;
                    var ot = OwnerIn(h.transform, room); if (ot != null && TagOf(ot) == "c") continue;
                    if (h.point.y > best) best = h.point.y;
                    if (ot == null && h.point.y > bestFloor) bestFloor = h.point.y;
                }
            }
            return best > -98f && b.min.y - best <= 0.01f && bestFloor - b.min.y <= 0.03f;
        }
        static (float d, string n) PenWho(Transform t, Transform room, Collider[] mine)
        {
            float worst = 0f; string who = "-";
            foreach (var ca in mine)
            {
                if (ca == null) continue; var bb = ca.bounds;
                foreach (var cb in Physics.OverlapBox(bb.center, bb.extents + Vector3.one * 0.005f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (cb == null || cb.isTrigger || cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room)) continue;
                    if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                    if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var d) && d > worst) { worst = d; who = (cb.name == TmpName ? cb.transform.parent.name : cb.name); }
                }
            }
            return (worst, who);
        }
        static bool TouchBelow(Transform t, Transform room, Collider[] mine)
        {
            foreach (var ca in mine)
                foreach (var cb in Physics.OverlapBox(ca.bounds.center + Vector3.down * 0.012f, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (cb == null || cb.isTrigger || cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room)) continue;
                    if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                    if (Physics.ComputePenetration(ca, ca.transform.position + Vector3.down * 0.012f, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dd, out var d) && d > 0.0005f && dd.y > 0.3f) return true;
                }
            return false;
        }
        static float Gap(Transform t, Transform room)
        {
            var b = Bounds(t); float best = -99f;
            foreach (var o in new[] { Vector2.zero, new Vector2(0.3f, 0.3f), new Vector2(-0.3f, 0.3f), new Vector2(0.3f, -0.3f), new Vector2(-0.3f, -0.3f) })
            {
                var p0 = new Vector3(b.center.x + o.x * b.size.x, b.min.y + Mathf.Min(0.5f, b.size.y * 0.5f + 0.02f), b.center.z + o.y * b.size.z);
                foreach (var h in Physics.RaycastAll(p0, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.transform.IsChildOf(t) || !h.transform.IsChildOf(room)) continue;
                    var ot = OwnerIn(h.transform, room); if (ot != null && TagOf(ot) == "c") continue;
                    if (h.point.y > best) best = h.point.y;
                }
            }
            return best < -98f ? -1f : b.min.y - best;
        }
        static System.Collections.IEnumerator Validate(Transform room)
        {
            Physics.SyncTransforms(); int nV = 0;
            var items = room.GetComponentsInChildren<Transform>(false).Where(t => { var g = TagOf(t); return g == "f" || g == "t" || g == "d" || g == "w"; }).ToList();
            foreach (var t in items)
            {
                if (t == null || !t.gameObject.activeInHierarchy || t.name.Contains("food_stall")) continue;
                var tg = TagOf(t); yield return null; if (t == null) continue;
                var mine = t.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger).ToArray();
                // 落とした物が接触の余白・押し出しで少し浮いていたら、支えまで下ろす（めり込まない所まで）
                if (tg == "d" && mine.Length > 0)
                {
                    float gap = Gap(t, room);
                    if (gap > 0.004f && gap < 0.35f)
                        for (float down = gap - 0.002f; down > 0.002f; down -= 0.004f)
                            if (Pen(t, room, mine, Vector3.down * down) <= 0.008f) { t.position += Vector3.down * down; Physics.SyncTransforms(); break; }
                }
                bool wallBad = tg == "w" && !Touch(t, room);
                if (mine.Length == 0 && !wallBad) continue;
                if (!wallBad && Pen(t, room, mine, Vector3.zero) <= 0.009f)
                {
                    // 落とした物で、光線でも接触でも下に支えが無い物は置かない（audit の浮きと同じ条件）
                    if (tg == "d" && mine.Length > 0) { float gp = Gap(t, room); if ((gp < 0f || gp > 0.01f) && !TouchBelow(t, room, mine)) { t.gameObject.SetActive(false); Hidden++; Main.Log($"settle: hid {t.name} in {room.name} (no support)"); } }
                    continue;
                }
                var p0 = t.position; bool ok = false;
                if (tg == "w")
                {
                    var b = Bounds(t); var along = b.size.x < b.size.z ? Vector3.forward : Vector3.right;
                    foreach (var a in new[] { 0f, 0.2f, -0.2f, 0.4f, -0.4f, 0.6f, -0.6f, 0.9f, -0.9f, 1.3f, -1.3f })
                    {
                        foreach (var v in new[] { 0f, -0.15f, 0.15f, -0.3f })
                        {
                            t.position = p0 + along * a + Vector3.up * v; Physics.SyncTransforms(); SnapWall(t); Physics.SyncTransforms(); yield return null;
                            if (Touch(t, room) && Pen(t, room, mine, Vector3.zero) <= 0.006f) { ok = true; break; }
                        }
                        if (ok) break;
                    }
                }
                else
                {
                    var dirs = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, new Vector3(0.71f, 0f, 0.71f), new Vector3(-0.71f, 0f, 0.71f), new Vector3(0.71f, 0f, -0.71f), new Vector3(-0.71f, 0f, -0.71f) };
                    for (float r = 0.02f; r <= 1.2f && !ok; r += (r < 0.6f ? 0.02f : 0.05f))
                        foreach (var d in dirs)
                        {
                            var off = d * r;
                            if (++nV % 12 == 0) yield return null; if (Pen(t, room, mine, off) <= 0.006f && Supported(t, room, off)) { t.position = p0 + off; ok = true; break; }
                        }
                    if (!ok && tg == "d")
                        for (float u = 0.01f; u <= 0.3f && !ok; u += 0.01f)
                            if (Pen(t, room, mine, Vector3.up * u) <= 0.006f) { t.position = p0 + Vector3.up * u; ok = true; }
                    // 持ち上げた・ずらした落とし物が浮いたままなら置かない
                    if (ok && tg == "d") { Physics.SyncTransforms(); float gq = Gap(t, room); if ((gq < 0f || gq > 0.01f) && !TouchBelow(t, room, mine)) ok = false; }
                }
                if (ok) { Moved2++; Physics.SyncTransforms(); continue; }
                t.position = p0;
                var bb = Bounds(t);
                if (tg == "w" || tg == "d" || Vol(bb) < 0.15f)
                {
                    string why = "";
                    if (tg == "w") { var pc = PenWho(t, room, mine); why = $" (touch {Touch(t, room)}, pen {pc.d * 100f:0.0}cm into {pc.n}, size {bb.size})"; }
                    t.gameObject.SetActive(false); Hidden++; Main.Log($"settle: hid {t.name} in {room.name}{why}");
                }
                Physics.SyncTransforms();
            }
        }
        public static int Snapped;
        static void SnapWall(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            // 4 方向とも試し、背面が一番少ない動きで壁に着く向きを選ぶ（奥行きのある部品は薄い向きが背面とは限らない）
            float best = 1e9f; Vector3 bd = Vector3.zero; bool thinX = b.size.x < b.size.z;
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                bool alongX = d.x != 0f; float ext = alongX ? b.extents.x : b.extents.z;
                var side = alongX ? Vector3.forward : Vector3.right; float sw = (alongX ? b.extents.z : b.extents.x) * 0.8f, sh = b.extents.y * 0.8f;
                // 面の 9 点から壁へ。一番手前の面（帯・腰壁の板など）に合わせる
                float front = 1e9f;
                for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++)
                    {
                        var o = b.center + side * (a * sw) + Vector3.up * (c * sh) - d * 0.4f;
                        foreach (var h in Physics.RaycastAll(o, d, 0.4f + ext + 0.8f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (h.transform.IsChildOf(t) || TagOf(h.transform) == "d") continue;
                            float sd = h.distance - 0.4f; if (sd < -ext - 0.16f) continue;   // 物の前にある別の物
                            if (sd < front) front = sd;
                        }
                    }
                if (front > 1e8f) continue;
                float gap = front - ext;
                // 薄い向き（板・貼り紙）を優先：厚い向きは同じ近さでも 0.1 m 分不利に
                float score = Mathf.Abs(gap) + ((alongX == thinX) ? 0f : 0.1f);
                if (score < best) { best = score; bd = d * gap; }
            }
            if (best > 1e8f || bd.magnitude < 0.002f) return;
            t.position += bd - bd.normalized * 0.001f; Snapped++;
        }
        public static bool IsDecal(MeshFilter mf) => mf.sharedMesh != null && (mf.sharedMesh.name == "FPMall quad" || mf.sharedMesh.name == "FPMall decals") || mf.name == "shard";
        // 描画の負荷：部屋の貼り物（汚れ・しみ・印刷）を材質ごとに 1 つの形にまとめる（見た目は同じ、描く数が減る）。
        //   動く物（扉・シャッター・物理の物）に付いた物はまとめない。元の物は残して描かないだけ（名前で探す処理がある）
        public static int MergedDecals, MergedGroups;
        static System.Collections.IEnumerator MergeDecals(Transform room)
        {
            int nR = 0; var groups = new Dictionary<Material, List<MeshRenderer>>();
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (++nR % 150 == 0) yield return null; if (!r.enabled || r.sharedMaterial == null) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != "FPMall quad") continue;
                bool moving = false;
                for (var p = r.transform; p != null && p != room; p = p.parent)
                {
                    var pn = p.name.ToLowerInvariant();
                    if (p.GetComponent<Rigidbody>() != null || p.GetComponent<Animator>() != null || pn.Contains("door") || pn.Contains("shutter") || pn.Contains("hatch")) { moving = true; break; }
                }
                if (moving) continue;
                if (!groups.TryGetValue(r.sharedMaterial, out var l)) groups[r.sharedMaterial] = l = new List<MeshRenderer>();
                l.Add(r);
            }
            var w2l = room.worldToLocalMatrix;
            foreach (var kv in groups)
            {
                if (kv.Value.Count < 2) continue; yield return null;
                var ci = new CombineInstance[kv.Value.Count];
                for (int k = 0; k < ci.Length; k++) ci[k] = new CombineInstance { mesh = kv.Value[k].GetComponent<MeshFilter>().sharedMesh, transform = w2l * kv.Value[k].transform.localToWorldMatrix };
                var m = new Mesh { name = "FPMall decals" }; m.CombineMeshes(ci, true, true); m.RecalculateBounds();
                var go = new GameObject("decals merged " + kv.Key.name); go.transform.SetParent(room, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                foreach (var r in kv.Value) r.enabled = false;
                MergedDecals += kv.Value.Count; MergedGroups++;
            }
        }
        public static bool InTagged(Transform t, Transform room) { for (var p = t.parent; p != null && p != room; p = p.parent) if (TagOf(p) != null) return true; return false; }
        public static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
    }
}
