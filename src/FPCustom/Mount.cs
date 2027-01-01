using System;
using System.Linq;
using System.Collections.Generic;
using FPModOption;
using HarmonyLib;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 手に持っている武器に、装着中の部品の見た目を付ける。
    // 共通の反映の流れ（Weapons）で、レアリティの後に呼ばれるので、持ち替え・作り直しのたびに付け直る
    public static class Mount
    {
        public const string Prefix = "FPC_";

        public static void Install(HarmonyLib.Harmony h)
        {
            if (!Weapons.Ready) Main.Log("[mount] weapon apply pipeline unavailable: visuals OFF");
            Weapons.AddApplier(100, "custom", Apply_All);
            // サイトはこの Mod で選ぶので、熟練度のサイト（レアリティmod）は載せない（両方あると照準点が合わない）
            Link.CustomSights = true;
            CustomUi.Changed += _ => { try { Weapons.ApplyAll(); } catch (Exception e) { Main.Log("[mount] re-apply failed: " + e.Message); } };
        }

        static void Apply_All(GameObject inst, GameObject prefab, int id, int slot)
        {
            if (inst == null || prefab == null || id < 0) return;
            try { Apply(inst, prefab, id); }
            catch (Exception e) { Main.Log($"[mount] failed on {inst.name}: {e}"); }
            // 付けたときの効果（見た目の後。サプレッサーの空の発砲炎は前の FPC_ を消した後に作る）
            try { Effects.Apply(inst, prefab, id); }
            catch (Exception e) { Main.Log($"[effect] failed on {inst.name}: {e}"); }
        }

        // ゲームの部品を複製して付けるもの（アタッチメント → 複製元）
        static Lab.Donor DonorFor(Att a) => a?.Id switch
        {
            "muzzle_brake" => Lab.ArBrake,
            "p_suppressor" => Lab.PistolSup,
            _ => null,
        };

        // 銃身が武器の根元の +Y を向いている武器（Update 23 の MP-9C・PD-90・SR-20S。上は -Z）。
        //   この武器の Fits の値は「前＝銃身の向き、上＝-Z」の座標（Canon）で書き、付けた部品をこの向きに回す（Reframe）
        public static readonly HashSet<int> YForward = new() { 31, 32, 33, 34, 35 };
        static readonly Dictionary<int, string> LaserBody = new() { [31] = "weapon/Rig_ST12SL/root/body front rotation" };
        static readonly Dictionary<int, Quaternion> _frames = new();
        public static Quaternion Frame(int id)
        {
            if (!YForward.Contains(id)) return Quaternion.identity;
            if (_frames.TryGetValue(id, out var q)) return q;
            var prefab = Tracker.ItemById(id)?.Weapon?.gameObject;
            var sp = prefab?.GetComponentInChildren<Il2CppBallistics.Weapon>(true)?.PhysicalBulletSpawnPoint;
            var fwd = sp != null ? prefab.transform.InverseTransformDirection(sp.forward) : Vector3.up;   // 弾の向き＝銃身の向き
            return _frames[id] = Quaternion.LookRotation(fwd, Vector3.back);
        }
        // 銃身の左右の位置（Canon の x。Mount.YForward の武器は根元が銃身の上に無い）
        static readonly Dictionary<int, float> _boreX = new();
        public static float BoreX(int id)
        {
            if (id == 90001) return -0.0055f;   // UNP45
            if (!YForward.Contains(id)) return 0f;
            if (_boreX.TryGetValue(id, out var x)) return x;
            var prefab = Tracker.ItemById(id)?.Weapon?.gameObject;
            var sp = prefab?.GetComponentInChildren<Il2CppBallistics.Weapon>(true)?.PhysicalBulletSpawnPoint;
            if (sp == null) return 0f;
            return _boreX[id] = (Quaternion.Inverse(Frame(id)) * prefab.transform.InverseTransformPoint(sp.position)).x;
        }
        public static GameObject Reframe(GameObject g, int id)
        {
            if (g == null || !YForward.Contains(id)) return g;
            var f = Frame(id);
            g.transform.localPosition = f * g.transform.localPosition;
            g.transform.localRotation = f * g.transform.localRotation;
            return g;
        }

        // PD-90 のサプレッサー（12 個の描画物）をゲームの部品から複製して、後ろの端の中心（銃身の軸の上）を at に置く。前が +Z の座標で返す
        static GameObject AttachPd90Supp(Transform root, Vector3 at, float scale)
        {
            const int Src = 34;
            var src = Tracker.ItemById(Src)?.Weapon?.gameObject?.transform;
            var part = Factory.All.FirstOrDefault(p => p.WeaponId == Src && p.Att == "pd90_supp");
            if (src == null || part == null || !Fits.Muzzles.TryGetValue(Src, out var pm)) return null;
            var inv = Quaternion.Inverse(Frame(Src));
            var axis = pm.At(0f);   // PD-90 の銃身の軸（Canon の x・y）
            var go = new GameObject(Prefix + "pd90supp") { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            var list = new List<(Transform T, Vector3 P, Quaternion R, Vector3 S)>(); float rear = float.MaxValue;
            foreach (var path in part.Paths)
            {
                var t = src.Find(path);
                if (t == null) continue;
                foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mesh = mr.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null || !mr.enabled) continue;
                    var c = new GameObject(mr.name) { layer = go.layer };
                    c.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var nr = c.AddComponent<MeshRenderer>(); nr.sharedMaterials = mr.sharedMaterials; nr.shadowCastingMode = mr.shadowCastingMode; nr.receiveShadows = mr.receiveShadows;
                    c.transform.SetParent(go.transform, false);
                    var rs = src.lossyScale; var ts = mr.transform.lossyScale;
                    var rot = inv * (Quaternion.Inverse(src.rotation) * mr.transform.rotation);
                    var pos = inv * src.InverseTransformPoint(mr.transform.position);
                    var sc = new Vector3(ts.x / rs.x, ts.y / rs.y, ts.z / rs.z);
                    c.transform.localPosition = pos - axis; c.transform.localRotation = rot; c.transform.localScale = sc;
                    var b = mesh.bounds;
                    for (int i = 0; i < 8; i++)
                        rear = Mathf.Min(rear, (pos + rot * Vector3.Scale(sc, b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)))).z);
                }
            }
            if (go.transform.childCount == 0) { UnityEngine.Object.DestroyImmediate(go); return null; }
            go.transform.localScale = Vector3.one * scale;
            go.transform.localPosition = at - new Vector3(0f, 0f, rear * scale);
            return go;
        }

        // 最初からある長い銃口の部品を外せる武器（PD-90・F-57 のサプレッサー）：外したら弾の発射点・火の位置（同じ物）を、銃身の先か付けた部品の先へ下げる
        //   発射点の前の向きに沿って動かすので、サイトが合わせた弾の通り道はそのまま
        static readonly Dictionary<int, string> MuzzlePoint = new() { [34] = "Model Alignment/weapon/root/Muzzle", [37] = "AimPoint (1)" };   // PD-90・F-57
        static void ResetMuzzlePoint(GameObject inst, GameObject prefab, int id)
        {
            if (!MuzzlePoint.TryGetValue(id, out var path)) return;
            var t = inst.transform.Find(path); var pt = prefab.transform.Find(path);
            if (t == null || pt == null) return;
            t.localPosition = pt.localPosition; t.localRotation = pt.localRotation;
        }
        static void MoveMuzzlePoint(GameObject inst, int id, Att mz, GameObject part)
        {
            if (!MuzzlePoint.TryGetValue(id, out var path) || Catalog.IsFactory(mz, id) || !Fits.Muzzles.TryGetValue(id, out var f)) return;
            var root = inst.transform; var t = root.Find(path);
            if (t == null) return;
            var fwd = t.forward;
            float front = Vector3.Dot(root.TransformPoint(Frame(id) * f.At(f.Tip)), fwd);
            if (part != null)
                foreach (var r in part.GetComponentsInChildren<Renderer>(true))
                {
                    var b = r.bounds;
                    for (int i = 0; i < 8; i++)
                        front = Mathf.Max(front, Vector3.Dot(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)), fwd));
                }
            float d = Vector3.Dot(t.position, fwd) - front;
            if (d > 0f) { t.position -= fwd * d; MovedMuzzleForTest = d; }
        }
        public static float MovedMuzzleForTest;

        // QBZ 191 のホイールの構え（斜めのアイアンサイト）は、画面の中心が照星の先の丸に重なり、レーザーの点がそこに隠れる。
        // レーザーを付けたときだけ、目の位置を構えの上へ少し上げて、照星を点のすぐ下に見せる（遠くの当たる位置はほぼ変わらない）
        // 銃の向きでの、画面の上の方向（ホイールの構えは銃を右へ 34° 傾けて見る）× 上げる量
        static readonly Dictionary<int, Vector3> WheelLift = new() { [3] = new Vector3(0.56f, 0.83f, 0f) * 0.02f,
            // PK-Prime：左へ 17° 傾けた構え。照星の先に点が隠れる
            [30] = new Vector3(-0.29f, 0.96f, 0f) * 0.026f };   // 2026-12-18：レーザーを 6mm 銃に寄せたので（浮きの修正）、ビームの先が銃に隠れた分だけ上げる
        static void LiftWheelAim(GameObject inst, GameObject prefab, int id, bool laser)
        {
            bool sightLift = SightLift.TryGetValue(id, out var sl) && Store.Equipped(id, Cat.Sight) is { } st && !Catalog.IsFactory(st, id);
            if (!WheelLift.TryGetValue(id, out var lift) && !sightLift) return;
            var g = inst.GetComponent<DemoWeapon>()?.scopeGroups; var pg = prefab.GetComponent<DemoWeapon>()?.scopeGroups;
            if (g == null || pg == null || g.Count < 2 || pg.Count < 2 || g[1]?.attachments == null || pg[1]?.attachments == null
                || g[1].attachments.Count == 0 || pg[1].attachments.Count == 0) return;
            var ap = g[1].attachments[0]?.aimPoint; var pap = pg[1].attachments[0]?.aimPoint;
            if (ap == null || pap == null) return;
            var local = prefab.transform.InverseTransformPoint(pap.position);
            var add = laser ? lift : Vector3.zero;
            // サイトの台が目の前をふさぐ構え：構えの画面の上（照準点の上向き）へ上げて、サイトの窓から先を見る
            if (sightLift) { var up = prefab.transform.InverseTransformDirection(pap.up); add += up * sl; Main.Log($"[wheel] [{id}] sight lift: aim up (gun) = {up.x:F2},{up.y:F2},{up.z:F2} x {sl * 100f:F0}cm"); }
            ap.position = inst.transform.TransformPoint(local + add);
        }
        // Double-12：ホイールの構え（銃身の上の線を見る）は、サイトを付けるとサイトの台で前が見えない
        static readonly Dictionary<int, float> SightLift = new();   // Double-12 はサイトを付けないことになった（2026-12-18）ので空

        // サイトを付け替えたら、ホイールで選んだ 2 つ目の照準（傾けた構え）から通常の照準に戻す。
        //   戻さないと、例えばスコープで傾けた構えにしたままホロに替えると、右クリックで傾いた構えになりホロを覗けない
        static readonly Dictionary<IntPtr, string> _sightOf = new();
        public static int ScopeResetsForTest;
        static void ResetScopeOnSightChange(GameObject inst, int id)
        {
            try
            {
                var dw = inst.GetComponent<DemoWeapon>();
                if (dw == null) return;
                string sight = Store.Equipped(id, Cat.Sight)?.Id ?? "";
                if (_sightOf.TryGetValue(dw.Pointer, out var was) && was != sight && dw._scopeIndex != 0)
                {
                    dw._scopeIndex = 0; ScopeResetsForTest++;
                    Main.Log($"[mount] {inst.name}: sight {was} -> {sight}, aim back to the main sight");
                }
                _sightOf[dw.Pointer] = sight;
            }
            catch (Exception e) { Main.Log("[mount] scope reset failed: " + e.Message); }
        }

        // ボットの武器：カテゴリごとにランダムに選んで（3 割は無し、外せないサイトは必ず何か）付ける
        static readonly Dictionary<(int, Cat), List<Att>> _randomOpts = new();
        public static string ApplyRandom(GameObject inst, GameObject prefab, int id, int seed)
        {
            var rng = new System.Random(seed);
            var pick = new Dictionary<Cat, Att>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var c in Catalog.CatsFor(id))
            {
                if (c == Cat.SideRail) continue;   // レーザーは銃の向きと光線が合わない（体の構えがプレイヤーと違う）ので付けない
                // 選べる部品の一覧は武器ごとに一度だけ調べる（毎回調べると重い）
                if (!_randomOpts.TryGetValue((id, c), out var opts))
                    _randomOpts[(id, c)] = opts = Catalog.For(id, c).Where(a => !a.OnlyFactory || Catalog.IsFactory(a, id)).ToList();
                if (opts.Count == 0) continue;
                bool must = !Catalog.CanRemove(id, c);
                if (!must && rng.NextDouble() < 0.3) continue;
                pick[c] = opts[rng.Next(opts.Count)];
            }
            double tPick = sw.Elapsed.TotalMilliseconds;
            Store.Override = pick;
            if (tPick > 30) Main.Log($"[mount] slow pick for {id}: {tPick:0}ms");
            try { Apply(inst, prefab, id); }
            finally { Store.Override = null; }
            return string.Join(",", pick.Select(kv => kv.Value.Id));
        }

        public static void Apply(GameObject inst, GameObject prefab, int id)
        {
            var root = inst.transform; Skin.GunId = id;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var marks = new System.Text.StringBuilder(); double last = 0;
            void T(string k) { double n = sw.Elapsed.TotalMilliseconds; if (n - last > 5) marks.Append($"{k} {n - last:0} "); last = n; }
            ResetScopeOnSightChange(inst, id);
            // 前に付けたものを外す
            var old = new List<GameObject>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(Prefix)) old.Add(t.gameObject);
            foreach (var g in old) UnityEngine.Object.DestroyImmediate(g);
            ResetMuzzlePoint(inst, prefab, id);   // 弾の発射点・火の位置をゲームのままに（サイトが弾の向きを合わせる前に）
            StockCut.Undo(root, id);            // ストックを除いた形を戻す（ほかの形の差し替えが今の形を見分けられるよう、いちばん先に）
            MuzzleCut.Undo(inst, prefab, id);   // 銃口の部品を除いた形を戻す（サイト・ハンドガードの差し替えより前に）
            T("undo");

            // 最初から付いている部品：装着中ならそのまま、外していれば消す
            foreach (var p in Factory.On(id))
            {
                var a = Catalog.Get(p.Att);
                bool on = a != null && Catalog.LookOf(Store.Equipped(id, a.Cat))?.Id == p.Att;
                Factory.Show(root, prefab.transform, p, on);
            }
            T("factory");

            var added = new List<string>();
            // グリップ（ゲームのグリップ枠を切り替える。左手の持ち方もゲームのまま）
            Grips.Apply(inst.GetComponent<DemoWeapon>(), prefab.GetComponent<DemoWeapon>(), id);
            T("grips");
            // サイト（外したときはアイアンサイトの高さで狙う）
            Sights.Apply(inst, prefab, id);
            T("sights");
            // グリップ用のレール（サイトの形の差し替えの後に。M16 は両方を合わせた形）
            Guards.Restore(inst, prefab, id);
            GameObject vgrip = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == Prefix + "vgrip" || t.name == Prefix + "agrip" || t.name == Prefix + "bipod") { vgrip = t.gameObject; break; }
            Guards.Apply(inst, prefab, id, vgrip);
            // 銃身が +Y の武器：グリップ・レールは前＝+Z の座標（Canon）で置いたので、武器の向きに回す
            //   左右は x=0 で置いたので、銃身の真下（Canon の弾の発射点の x）へずらしてから回す（2026-12-18 レビュー：PP-41 のグリップ・SR-20S のバイポッドが 5〜6cm 横にずれていた）
            if (YForward.Contains(id) || BoreX(id) != 0f)
                foreach (var n in new[] { "vgrip", "agrip", "bipod", "rail", "block" })
                    for (int i = 0; i < root.childCount; i++)
                        if (root.GetChild(i).name == Prefix + n) { var g = root.GetChild(i).gameObject; g.transform.localPosition += new Vector3(BoreX(id), 0f, 0f); if (Guards.Tilted.TryGetValue(id, out var tl)) g.transform.RotateAround(root.TransformPoint(new Vector3(BoreX(id), tl.BoreY, 0f)), root.TransformDirection(Vector3.forward), tl.Roll); Reframe(g, id); }
            // 測って計算した補正（FitTable）：グリップ
            if (Store.Equipped(id, Cat.Grip) is { } gAtt)
                foreach (var n in new[] { "vgrip", "agrip", "bipod" })
                    for (int i = 0; i < root.childCount; i++)
                        if (root.GetChild(i).name == Prefix + n) FitTable.Nudge(root, root.GetChild(i).gameObject, id, gAtt.Id);
            T("guards");

            // 銃口
            var mz = Store.Equipped(id, Cat.Muzzle);
            GameObject mzGo = null;
            // 武器の銃口の部品（AKSU のブースター・Hunter-32 のハイダー）は、銃口の部品を付けるときは外し、その後ろの端に付ける
            if (Fits.Devices.TryGetValue(id, out var dev) && root.Find(dev)?.GetComponent<Renderer>() is { } dr && prefab.transform.Find(dev)?.GetComponent<Renderer>() is { } pdr)
                dr.enabled = pdr.enabled && (mz == null || Catalog.IsFactory(mz, id));
            // 銃身とひとつのメッシュの銃口の部品（AK-74・QBZ・M16）は、銃口の部品を付けるとき除いた形に
            if (mz != null && !Catalog.IsFactory(mz, id) && Fits.Muzzles.ContainsKey(id)) MuzzleCut.Apply(inst, prefab, id);
            if (mz != null && !Catalog.IsFactory(mz, id) && DonorFor(mz) is { } d && Fits.Muzzles.TryGetValue(id, out var f))
            {
                if ((mzGo = Reframe(Lab.Attach(root, prefab.transform, d, f.At(f.Tip - f.Back), id), id)) != null) added.Add(mz.Id);
                else Main.Log($"[mount] {mz.Id}: game part not found");
            }
            else if (mz != null && !Catalog.IsFactory(mz, id) && AssetParts.MuzzleModel(id, mz) is { } pm && Fits.Muzzles.TryGetValue(id, out var f2))
            {
                if ((mzGo = Reframe(AssetParts.AttachRear(root, pm, f2.At(AssetParts.RearZ(id, pm, f2.Tip, f2.Back)), mz.Id), id)) != null) added.Add(mz.Id);
            }
            else if (Effects.IsPd90Supp(mz) && !Catalog.IsFactory(mz, id) && Fits.Muzzles.TryGetValue(id, out var f3))
            {
                if ((mzGo = Reframe(AttachPd90Supp(root, f3.At(f3.Tip - f3.Back - AssetParts.ThinBack(id)), AssetParts.SuppScale(id)), id)) != null) added.Add(mz.Id);
                else Main.Log($"[mount] {mz.Id}: game part not found");
            }
            FitTable.Nudge(root, mzGo, id, mz?.Id);
            MoveMuzzlePoint(inst, id, mz, mzGo);
            // 最初から付いているバイポッド（PK-Prime。動くメッシュの骨）：ほかのグリップ・なしのときは消す
            if (MuzzleCut.HasFactoryBones(id) && !Catalog.IsFactory(Store.Equipped(id, Cat.Grip), id)) MuzzleCut.HideFactoryBones(inst, prefab, id);
            T("muzzle");
            // ストック（ハンドガン：グリップに付ける。メイン武器：元のストックと差し替える。外したら元のストックを戻す）
            var st = Store.Equipped(id, Cat.Stock);
            RifleStocks.ShowVanilla(root, prefab.transform, id, true);
            GameObject stGo = null;
            if (st != null && !st.Pistol && !Catalog.IsFactory(st, id) /* STN の GL-CORE：見た目は元のストックのまま */ && AssetParts.Supported(id, st) && (stGo = Reframe(RifleStocks.Attach(root, prefab.transform, id, st), id)) != null) added.Add(st.Id);
            else if (st != null && st.Pistol && AssetParts.Supported(id, st) && (stGo = AssetParts.AttachStock(root, id, st.Id)) != null) added.Add(st.Id);
            FitTable.Nudge(root, stGo, id, st?.Id);
            T("stock");
            // 射撃音（サプレッサー）
            Sound.Apply(inst.GetComponent<DemoWeapon>(), prefab.GetComponent<DemoWeapon>(), id);
            T("sound");
            // サイドレール（レーザー。付けている間はずっと点いている）
            var sr = Store.Equipped(id, Cat.SideRail);
            if (sr != null && !Catalog.ShowsFactory(sr, id) && Fits.Lasers.TryGetValue(id, out var lp))
            {
                // メイン武器：左手の指先より前に（ホイールの構えで光線の出口が手に隠れないように。ゲームのレーザーも手より前）。銃口の部品にはかからない
                if (!sr.Pistol)
                {
                    var ls = LaserLab.DonorSize(LaserLab.Rifle);
                    float front = Fits.Muzzles.TryGetValue(id, out var mzf) ? mzf.Tip - mzf.Back - 0.02f : float.MaxValue;
                    if (!Fits.OnRail.Contains(id)) lp.z = Mathf.Min(Mathf.Max(lp.z, Fits.HandFrontZ(id) + ls.z / 2f), front - ls.z / 2f);
                }
                // レール付きハンドガードに替えたときは、その右側面に
                if (!sr.Pistol && root.Find(Prefix + "guard") != null && Guards.Replace.TryGetValue(id, out var gd))
                {
                    var ls = LaserLab.DonorSize(LaserLab.Rifle);
                    lp.x = gd.Max.x + ls.x / 2f;
                    lp.z = Mathf.Min(lp.z, gd.Max.z - ls.z / 2f - 0.005f);   // 前にはみ出さない
                }
                if (!sr.Pistol) Guards.ApplyForLaser(root, id);
                bool railed = !sr.Pistol && Guards.RailedOn(root, id);   // レール付きに丸ごと替わる武器（G4・SR-3V）：右の横のレールに直接
                if (railed) { var ra = Guards.Railed[id].Laser; lp = new Vector3(ra.x + 0.0204f - 0.0045f, ra.y, ra.z); }
                var lg = Reframe(LaserLab.Attach(root, sr.Pistol ? LaserLab.Pistol : LaserLab.Rifle, lp, true), id);
                FitTable.Nudge(root, lg, id, sr.Id);
                // 動く部分に付ける武器（Double-12 の折れる銃身）：その骨の子に（位置はそのまま）
                if (lg != null && LaserBody.TryGetValue(id, out var lb) && root.Find(lb) is { } lbt) lg.transform.SetParent(lbt, true);
                if (lg != null && !sr.Pistol && !railed && Fits.SideRails.TryGetValue(id, out var rail))
                {
                    var rg = ModelLoader.Spawn("rail_riser", root, inst.layer); rg.name = Prefix + "siderail";
                    rg.transform.localPosition = rail.At; rg.transform.localRotation = Quaternion.Euler(0f, 0f, -90f); rg.transform.localScale = new Vector3(0.53f, 0.53f, rail.Length);
                }
                if (lg != null) added.Add(sr.Id);
                else Main.Log($"[mount] {sr.Id}: game part not found");
            }
            // レーザー（最初から付いているものも）：光線を、弾の通り道と 15m 先で交わる向きに（光線の先に弾が当たるように）
            LaserLab.AimAtBullets(inst, prefab);
            LaserLab.Tint(inst, sr?.Beam);
            LiftWheelAim(inst, prefab, id, root.Find(Prefix + "laser") != null);
            T("laser");
            // 本体が骨ごと動く武器（PD-90）：部品を毎フレーム骨に合わせる
            BodyFollow.Bind(inst, prefab, id);
            Main.Log($"[mount] {inst.name} (id {id}): {Store.Describe(id)} added=[{string.Join(",", added)}]");
            if (sw.Elapsed.TotalMilliseconds > 30) Main.Log($"[mount] slow {sw.Elapsed.TotalMilliseconds:0}ms: {marks}");
        }

        // テスト用：付けた部品の数（label = 複製元の名前。null ならすべて）
        public static int Count(Transform root, string label = null)
        {
            int n = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == Prefix + label || (label == null && t.name.StartsWith(Prefix))) n++;
            return n;
        }
    }
}
