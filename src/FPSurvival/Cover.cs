using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

using FPModOption;

namespace FPSurvival
{
    // 屋上の中央：ソーラーパネルを片付け、屋上にもともとある木の壁（壁・窓あき・ドアあき）を複製して遮蔽物にする
    public static class Cover
    {
        static readonly List<Bounds> _placed = new();
        public static int Placed;
        public static bool Bare => FPModOption.TestMode.Active && System.Environment.GetEnvironmentVariable("FP_BARE") == "1";   // 調査用：何も足さない屋上
        // 屋上にある木の壁の種類（合板の壁 "Wall 1"・窓あき "Window"・ドアあき "Door"）
        static readonly Regex[] Kinds =
        {
            new(@"^Wall 1( \(\d+\))?$", RegexOptions.Compiled),
            new(@"^Window( \(\d+\))?$", RegexOptions.Compiled),
            new(@"^Door( \(\d+\))?$", RegexOptions.Compiled),
        };

        // 置き場所（Out: 非常口から外向きの距離、Side: 横、Yaw: 0 で非常口の方を向く・90 で縦向き）
        //   L 字・T 字・平行の列を組み合わせて、平行と垂直の壁が混ざるようにする
        const float Half = 1.58f, Gap = 0.25f;   // 板の長さの半分・板どうしのすき間
        static readonly (float Out, float Side, float Yaw)[] Layout = BuildLayout();

        static (float, float, float)[] BuildLayout()
        {
            var l = new List<(float, float, float)>();
            // L 字：横向きの板と、その端から外向きに伸びる縦向きの板（dirSide: 縦の板を付ける側、dirOut: 伸ばす向き）
            void L(float o, float s, float dirSide, float dirOut)
            {
                l.Add((o, s, 0f));
                l.Add((o + dirOut * (Half + Gap), s + dirSide * (Half - 0.1f), 90f));
            }
            // T 字：横向きの板の真ん中から縦向きの板
            void T(float o, float s, float dirOut)
            {
                l.Add((o, s, 0f));
                l.Add((o + dirOut * (Half + Gap), s, 90f));
            }
            L(11f, -7f, -1f, 1f); L(11f, 7f, 1f, 1f);
            l.Add((14f, 0f, 90f));
            T(19f, -10f, -1f); T(19f, 10f, -1f);
            l.Add((20f, -3.5f, 0f)); l.Add((20f, 3.5f, 0f));                 // 平行の列
            L(26f, -6f, 1f, 1f); L(26f, 6f, -1f, 1f);
            l.Add((30f, 0f, 0f)); l.Add((30f, -12f, 90f)); l.Add((30f, 12f, 90f));
            T(35f, -6f, -1f); T(35f, 6f, -1f);
            l.Add((40f, -2f, 90f)); l.Add((40f, 2f, 90f));                   // 縦の平行
            return l.ToArray();
        }

        // ボット戦の木の壁（チームデスマッチ用に考えた配置）。座標は世界の x・z（非常口が DoorRef にあるときの値。実際の非常口の位置に合わせてずらす）。
        //   屋上の形：味方の出現は x -5〜6（非常口の前）、敵の出現は x 30〜37（見張り小屋の間）。左（z +）と右（z -）の通りにはゲームの木の壁・土嚢・柵・給水塔がある。
        //   真ん中（x 13〜28、z -9〜9）が開けているので、ここを組み立てる：
        //   ・出現地点どうしが一直線に見えないよう、真ん中に窓あきの壁（窓から撃ち合える）
        //   ・真ん中を渡る間に 5m ごとに隠れられるよう、左右に互い違いの壁（片側は横向き＝通りを分ける、片側は縦向き＝正面の盾）
        //   ・両方の出現地点の出口に盾（出た所をすぐ撃たれない。出口は左右に 2 つ以上）
        //   ・左右の通りの長い見通しを 1 か所ずつ切る
        //   yaw 0：板が z に伸びる（x 方向の撃ち合いをさえぎる）、90：板が x に伸びる
        public static readonly Vector3 DoorRef = new(-5.27f, 1.03f, 1.92f);
        // 屋上の形（0.5m の見取り図で調べた）：
        //   味方の出現 x -5〜3、敵の出現 x 30〜37。z +9〜21 の北の通りと z -7〜-21 の南の通りにはゲームの建物・土嚢・給水塔がある。
        //   真ん中 x 5〜33、z -7〜9 は 28m × 16m の何も無い広場。
        // 木の壁で地図全体を組む（CoD 風。板 1 枚 3.16m）：
        //   ・出現地点の囲い（x 6）：出口 3 つ（北の通路・真ん中のドア・南の通路）と窓 2 つ。出た所を遠くから撃たれない
        //   ・北の通路（z 4.7〜9）と南の通路（z -4.7〜-7）：広場を 3 本に分ける長い壁（z ±4.74、x 6.5〜25.5）。
        //     壁にはドア・窓・すき間があり、真ん中と通路の間を行き来・撃ち合いできる
        //   ・真ん中の道（z -4.7〜4.7）：中央に小さな建物（3.16m × 6.32m、ドア 2・窓 4）。建物の脇は 1.6m の細い路地
        //   ・北（南）の通りの物置と、通りの見通しを切る壁
        //   ・x 16, z 0 を中心に点対称（両チーム同じ条件）。下の Line は味方の側の分（敵の側は点対称に自動で作る）
        // (x, z, yaw, 種類, 長さの倍率) yaw 0 = 板が z に伸びる、90 = x に伸びる。種類 0 壁・1 窓あき・2 ドアあき
        public const float MidX = 16f, P = 3.16f, H = P / 2f;
        // 線に板を並べる：始点から axis の向きに、模様 1 文字ごとに 1 枚（W 壁、w 窓、D ドア、_ すき間）。板は 5% 長くして隣と重ねる
        static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> Line(float x0, float z0, bool alongX, string pattern)
        {
            for (int i = 0; i < pattern.Length; i++)
            {
                int k = pattern[i] switch { 'W' => 0, 'w' => 1, 'D' => 2, _ => -1 };
                if (k < 0) continue;
                float c = (i + 0.5f) * P;
                yield return alongX ? (x0 + c, z0, 90f, k, 1.05f) : (x0, z0 + c, 0f, k, 1.05f);
            }
        }
        // a から b までをぴったり埋める（板の長さを伸び縮みさせる。端はゲームの壁・ほかの板に付ける）
        static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> Seg(float xa, float za, float xb, float zb, string pattern)
        {
            float len = Mathf.Sqrt((xb - xa) * (xb - xa) + (zb - za) * (zb - za));
            int n = pattern.Length;
            float s = len / n / P * 1.03f;
            float yaw = Mathf.Abs(xb - xa) > Mathf.Abs(zb - za) ? 90f : 0f;
            for (int i = 0; i < n; i++)
            {
                int k = pattern[i] switch { 'W' => 0, 'w' => 1, 'D' => 2, _ => -1 };
                if (k < 0) continue;
                float f = (i + 0.5f) / n;
                yield return (xa + (xb - xa) * f, za + (zb - za) * f, yaw, k, s);
            }
        }
        static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> Box(float cx, float cz, int wx, int wz, string n, string e, string s, string w)
        {
            // 板 wx 枚 × wz 枚の建物。各辺の模様は西→東（北・南）、南→北（東・西）
            float hx = wx * H, hz = wz * H;
            foreach (var p in Line(cx - hx, cz + hz, true, n)) yield return p;
            foreach (var p in Line(cx - hx, cz - hz, true, s)) yield return p;
            foreach (var p in Line(cx + hx, cz - hz, false, e)) yield return p;
            foreach (var p in Line(cx - hx, cz - hz, false, w)) yield return p;
        }
        // 真ん中（点対称の半分）：
        //   ・出現地点の囲い（x 5.75、z -5.3〜5.3）：窓・ドア・窓。北と南は通路への出口
        //   ・北の通路と真ん中の道の境（z 5.3、x 5.75〜26.25）：壁・窓・ドア・すき間・窓・壁。囲いの角とつながる
        //   ・真ん中の道の手前の部屋と、北の通路の曲がり角（すき間の東の端から北へ）
        //   ・建物と通路の壁の間は 2.1m（細すぎないように）
        const float EX = 5.75f, CZ = 5.3f;
        static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> HalfPlan =>
            Seg(EX, -CZ, EX, CZ, "wDw")
            .Concat(Seg(EX, CZ, 2f * MidX - EX, CZ, "WwD_wW"))
            .Concat(Box(10.5f, 0f, 1, 2, "w", "Dw", "w", "wD"))
            .Concat(Seg(19.42f, CZ, 19.42f, CZ + 3.3f, "w"));
        static readonly (float X, float Z, float Yaw, int Kind, float S)[] CenterPlan =
        {
            // 真ん中の小さな建物（x 14.4〜17.6、z -3.16〜3.16）：西 = ドア（北寄り）＋窓、東 = ドア（南寄り）＋窓、北・南 = 窓
            (MidX - H, H, 0f, 2, 1.05f), (MidX - H, -H, 0f, 1, 1.05f),
            (MidX + H, -H, 0f, 2, 1.05f), (MidX + H, H, 0f, 1, 1.05f),
            (MidX, P, 90f, 1, 1.05f), (MidX, -P, 90f, 1, 1.05f),
        };
        // 外側の通り（北 z 9〜21、南 z -7〜-21）：ゲームの壁・建物と板の端をつないで部屋と通路にする
        //   （0.5m の見取り図に重ねて tools/botwallplan.py で描き、細いすき間が無いのを確かめた）
        static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> OuterPlan =>
            Seg(-3.0f, 15.2f, 0.3f, 15.2f, "W")                                   // 北西の通りを区切る
            .Concat(Seg(3.0f, 13.6f, 8.5f, 13.6f, "wD"))                          // 北西の部屋（ゲームの壁 x 3 と x 9 の間）
            .Concat(Seg(10.0f, 16.65f, 20.0f, 16.65f, "W_D"))                     // 北の大部屋の南の壁（西・東はゲームの壁と建物）
            .Concat(Seg(15.0f, 18.4f, 15.0f, 21.4f, "w"))                         // 北の大部屋の仕切り
            .Concat(Seg(10.76f, 10.04f, 10.76f, 13.4f, "w")).Concat(Seg(10.76f, 10.04f, 13.92f, 10.04f, "w")).Concat(Seg(13.92f, 10.04f, 13.92f, 13.4f, "D"))   // 北の物置（北はゲームの壁）
            .Concat(Seg(14.5f, 13.4f, 17.8f, 13.4f, "W"))                         // 物置の東：大部屋の前の通路を分ける
            .Concat(Seg(25.0f, 11.85f, 25.0f, 16.9f, "wD"))                        // 北東の庭を区切る
            .Concat(Seg(0.0f, -15.95f, 3.0f, -15.95f, "w")).Concat(Seg(6.3f, -16.1f, 6.3f, -12.6f, "D"))
            .Concat(Seg(0.0f, -12.6f, 6.3f, -12.6f, "wD")).Concat(Seg(0.0f, -15.95f, 0.0f, -12.6f, "w"))   // 南西の建物（南の一部はゲームの壁）
            .Concat(Seg(13.25f, -13.1f, 13.25f, -16.1f, "D"))                     // 南の部屋を 2 つに分ける
            .Concat(Seg(27.0f, -21.4f, 27.0f, -15.0f, "wD")).Concat(Seg(29.0f, -15.0f, 32.0f, -15.0f, "W"))   // 南東の建物（東はゲームの建物）
            .Concat(Seg(27.5f, -10.5f, 27.5f, -13.6f, "w"))                       // 南東の庭の盾
            .Concat(Seg(27.5f, -10.5f, 31.5f, -10.5f, "W"))                       // 南東の庭の盾の上の壁（ゲームの建物まで）
            // 真ん中の広い所をもっと区切る
            .Concat(Seg(6.0f, 10.04f, 8.9f, 10.04f, "w"))                         // 北の通路の北：物置の西の部屋（西はゲームの壁 x 6）
            .Concat(Seg(13.92f, 10.04f, 18.0f, 10.04f, "D"))                      // 北の通路の北：物置の東の庭の入口
            .Concat(Seg(9.17f, CZ, 9.17f, 8.0f, "w"))                             // 北の通路の曲がり角（西）
            .Concat(Seg(22.8f, 8.6f, 26.25f, 8.6f, "w")).Concat(Seg(26.25f, CZ, 26.25f, 8.6f, "w"))   // 敵の側の北の小部屋
            .Concat(Seg(10.0f, -9.6f, 10.0f, -7.0f, "w"))                         // 南の通路の西の仕切り（ゲームの壁から）
            .Concat(Seg(1.5f, 5.6f, 1.5f, 8.8f, "w")).Concat(Seg(1.5f, -5.6f, 1.5f, -8.8f, "w"))   // 味方の出現地点の北・南の盾
            .Concat(Seg(29.5f, -5.6f, 29.5f, -8.8f, "w"));                        // 敵の出現地点の南の盾
        public static IEnumerable<(float X, float Z, float Yaw, int Kind, float S)> BotPlan =>
            CenterPlan.Concat(HalfPlan).Concat(HalfPlan.Select(p => (2f * MidX - p.X, -p.Z, p.Yaw, p.Kind, p.S))).Concat(OuterPlan);

        public static void Place(Transform room, Vector3 doorPos, Vector3 inward)
        {
            _placed.Clear(); _navObs.Clear(); PlacedKinds.Clear();
            RemoveSolar(room, doorPos);
            var templates = Kinds.Select(k => FindTemplate(room, k)).Where(t => t != null).ToList();
            if (templates.Count == 0) { Main.Log("[cover] no wooden wall found on the roof"); return; }
            var outward = -inward;
            var side = Vector3.Cross(Vector3.up, outward);
            var baseRot = Quaternion.LookRotation(side);   // 壁の板は自分の z 方向に伸びるので、yaw 0 で非常口の方を向く
            int n = 0;
            int tried = 0;
            if (Arena.Bots) { PlaceBotPlan(room, doorPos, templates); return; }
            foreach (var (o, s, yaw) in Bare ? Enumerable.Empty<(float, float, float)>() : Layout)
            {
                // 種類（壁・窓あき・ドアあき）は置く順に入れ替える（置けなかった所があっても偏らない）
                var template = templates[n % templates.Count]; tried++;
                var want = doorPos + outward * o + side * s;
                var rot = baseRot * Quaternion.Euler(0f, yaw, 0f);
                Vector3 at;
                if (!FreeSpot(want, rot, doorPos.y, out at)) { Main.Log($"[cover] no room near {want}"); continue; }
                float lift = template.position.y - BoundsOf(template).min.y;
                var go = Object.Instantiate(template.gameObject, at + Vector3.up * lift, rot * Quaternion.Inverse(Quaternion.Euler(0f, template.eulerAngles.y, 0f)) * template.rotation);
                go.name = "FPSurvival cover " + n;
                go.transform.SetParent(room, true);
                go.SetActive(true);
                // 板の中心が置き場所に来るようにずらす
                var b = BoundsOf(go.transform);
                var shift = at - b.center; shift.y = 0f;
                go.transform.position += shift;
                b = BoundsOf(go.transform);
                // 板の向き：自分の x が厚み、z が長さ
                float length = Mathf.Sqrt(b.size.x * b.size.x + b.size.z * b.size.z) * 0.95f;
                var obs = go.AddComponent<NavMeshObstacle>();
                obs.shape = NavMeshObstacleShape.Box;
                obs.center = go.transform.InverseTransformPoint(b.center);
                obs.size = Vector3.Scale(new Vector3(0.4f, b.size.y, Mathf.Min(length, 3.4f)), Inv(go.transform.lossyScale));
                obs.carving = true;
                Physics.SyncTransforms();   // 次の板の空き確認で、この板の当たり判定が新しい位置にあるように
                b.Expand(1.5f);
                _placed.Add(b);
                n++;
            }
            Placed = n;
            Main.Log($"[cover] placed {n}/{tried} walls from [{string.Join(", ", templates.Select(t => t.name))}]");
        }

        static void PlaceBotPlan(Transform room, Vector3 doorPos, List<Transform> templates)
        {
            if (Bare) { Placed = 0; Main.Log("[cover] bare roof"); return; }
            var shift = doorPos - DoorRef; shift.y = 0f;
            int n = 0, tried = 0;
            foreach (var (x, z, yaw, kind, sc) in BotPlan)
            {
                var template = templates[Mathf.Min(kind, templates.Count - 1)]; tried++;
                var want = new Vector3(x, doorPos.y, z) + shift;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                // ずらすと隣の板との間にすき間ができるので、置けない所は置かない
                float half = P * sc / 2.1f - 0.25f;   // 端はゲームの壁に付けるので、調べるのは端を少し除いた所
                if (!FreeSpot(want, rot, doorPos.y, out var at, half))
                {
                    var hs = Physics.OverlapBox(want + Vector3.up * 1.3f, new Vector3(0.3f, 1.0f, half), rot, ~0, QueryTriggerInteraction.Ignore);
                    Main.Log($"[cover] no room at {want} yaw {yaw}: {string.Join(", ", hs.Take(4).Select(h => $"'{h.name}' parent '{h.transform.parent?.name}' at {h.bounds.center:F1} size {h.bounds.size:F1}"))}");
                    continue;
                }
                Make(room, template, at, rot, n++, kind, sc);
            }
            Placed = n;
            Main.Log($"[cover] bot plan: placed {n}/{tried} walls");
        }

        static bool NearFreeWorld(Vector3 want, Quaternion rot, float y, out Vector3 at)
        {
            at = want;
            for (float r = 0.5f; r <= 1.5f; r += 0.5f)
                for (int k = 0; k < 8; k++)
                    if (FreeSpot(want + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * r, rot, y, out at)) return true;
            return false;
        }

        // 1 枚作る（板の中心を at に。ボットが避けるようナビメッシュに穴をあける）
        static readonly List<GameObject> _navObs = new();
        // 板からこれだけ離れて歩く（＋ナビメッシュの半径 0.15）。手や銃が板の向こうへ突き出る分は Bot.HidePoke で隠す
        const float WallClear = 0.35f;
        public static readonly List<(GameObject go, int kind)> PlacedKinds = new();
        static void Make(Transform room, Transform template, Vector3 at, Quaternion rot, int n, int kind, float scale = 1.05f)
        {
            float lift = template.position.y - BoundsOf(template).min.y;
            var go = Object.Instantiate(template.gameObject, at + Vector3.up * lift, rot * Quaternion.Inverse(Quaternion.Euler(0f, template.eulerAngles.y, 0f)) * template.rotation);
            go.name = "FPSurvival cover " + n;
            go.transform.SetParent(room, true);
            go.SetActive(true);
            // 板を長さの向きに 5% 伸ばす：隣の板・角の板と端が重なり、すき間が無くなる
            {
                var along = rot * Vector3.forward;
                var tr = go.transform; int ax = 0; float bestDot = 0f;
                for (int i = 0; i < 3; i++)
                {
                    var v = i == 0 ? tr.right : i == 1 ? tr.up : tr.forward;
                    float d = Mathf.Abs(Vector3.Dot(v, along));
                    if (d > bestDot) { bestDot = d; ax = i; }
                }
                var s = tr.localScale; s[ax] *= scale; tr.localScale = s;
            }
            var b = BoundsOf(go.transform);
            var sh = at - b.center; sh.y = 0f;
            go.transform.position += sh;
            b = BoundsOf(go.transform);
            // ボットが避けるようナビメッシュに穴をあける。ドアあきの板は、ドアの所（真ん中 1.1m）をあけて左右だけ
            var axis = rot * Vector3.forward;
            void Obs(Vector3 c, float len)
            {
                var o = new GameObject("FPSurvival cover nav");
                o.transform.SetParent(room, true);
                o.transform.SetPositionAndRotation(c, rot);
                var ob = o.AddComponent<NavMeshObstacle>();
                ob.shape = NavMeshObstacleShape.Box; ob.center = Vector3.zero;
                ob.size = Vector3.Scale(new Vector3(WallClear * 2f, b.size.y, len), Inv(o.transform.lossyScale));
                ob.carving = true;
                _navObs.Add(o);
            }
            // 板の長さ（実物）。穴は板の端より少し外まで（端の角を道が削らない）。ドアは実物の開口（約 1.05m × 倍率）より少し内側まで
            float lenReal = P * scale;
            if (kind == 2)
            {
                float inner = 0.42f * scale, outer = lenReal / 2f + 0.17f, mid = (inner + outer) / 2f, l = outer - inner;
                Obs(b.center + axis * mid, l); Obs(b.center - axis * mid, l);
            }
            else Obs(b.center, lenReal + 0.35f);
            PlacedKinds.Add((go, kind));
            Physics.SyncTransforms();
            b.Expand(1.5f);
            _placed.Add(b);
        }

        public static bool Blocks(Vector3 p) => _placed.Any(b => b.Contains(new Vector3(p.x, b.center.y, p.z)));

        // 屋上の中央のソーラーパネルを片付ける（エレベーターの部屋の近くの物は残す）
        static void RemoveSolar(Transform room, Vector3 doorPos)
        {
            int n = 0;
            var seen = new HashSet<System.IntPtr>();
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>())
            {
                if (r == null || !IsSolar(r)) continue;
                // 部屋の直下の親（パネルの列）ごと止める
                var top = r.transform;
                while (top.parent != null && top.parent != room) top = top.parent;
                if (!seen.Add(top.Pointer)) continue;
                if (Vector3.Distance(top.position, doorPos) < 4f || BoundsOf(top).size.y > 2.5f) { Main.Log($"[cover] solar kept '{top.name}'"); continue; }
                Main.Log($"[cover] solar removed '{top.name}' at {top.position}");
                top.gameObject.SetActive(false);
                n++;
            }
            Main.Log($"[cover] solar panels removed: {n}");
            if (n > 0) return;
            // 見つからないとき：中央の低い物の名前を出す（調査用）
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>())
            {
                var b = r.bounds;
                if (b.size.y > 1.6f || b.min.y > doorPos.y + 0.5f || Vector3.Distance(b.center, doorPos) > 30f || Vector3.Distance(b.center, doorPos) < 6f) continue;
                var mf = r.GetComponent<MeshFilter>();
                Main.Log($"[cover]   low '{r.name}' parent '{r.transform.parent?.name}' mesh '{mf?.sharedMesh?.name}' mat '{r.sharedMaterial?.name}' at {b.center}");
            }
        }

        // ソーラーパネル：屋上の直下の "Untitled (n)" で、中に板のメッシュ "Plane.00n" がある物
        static readonly Regex SolarParent = new(@"^Untitled( \(\d+\))?$", RegexOptions.Compiled);
        static readonly Regex SolarMesh = new(@"^Plane\.\d+$", RegexOptions.Compiled);

        static bool IsSolar(MeshRenderer r)
        {
            var p = r.transform.parent;
            if (p == null || !SolarParent.IsMatch(p.name)) return false;
            var mf = r.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null && SolarMesh.IsMatch(mf.sharedMesh.name);
        }

        // 床の上で、周りに物が無い所（組み合わせが崩れないよう、ずらさない）
        static bool FreeSpot(Vector3 want, Quaternion rot, float floorY, out Vector3 at, float half = H - 0.1f)
        {
            at = want;
            if (!Physics.Raycast(want + Vector3.up * 3f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(hit.point.y - floorY) > 1.2f) return false;
            var c = hit.point + Vector3.up * 1.3f;
            if (Physics.CheckBox(c, new Vector3(0.3f, 1.0f, half), rot, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!NavMesh.SamplePosition(hit.point, out _, 3f, NavMesh.AllAreas)) return false;
            at = hit.point;
            return true;
        }

        // 屋上にある、まっすぐ置かれた木の壁（斜めの物は向きが分かりにくいので使わない）
        static Transform FindTemplate(Transform room, Regex kind)
        {
            for (int i = 0; i < room.childCount; i++)
            {
                var t = room.GetChild(i);
                if (!t.gameObject.activeInHierarchy || !kind.IsMatch(t.name)) continue;
                var b = BoundsOf(t);
                if (Mathf.Min(b.size.x, b.size.z) > 0.35f || Mathf.Max(b.size.x, b.size.z) < 3f) continue;
                Main.Log($"[cover] template '{t.name}' size {b.size}");
                return t;
            }
            return null;
        }

        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Vector3 Inv(Vector3 v) => new(v.x != 0f ? 1f / v.x : 1f, v.y != 0f ? 1f / v.y : 1f, v.z != 0f ? 1f / v.z : 1f);
    }
}
