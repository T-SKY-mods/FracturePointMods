using System;
using System.Collections.Generic;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using AttachHand = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AttachHandLayer.AttachHandLayerSettings;
using LayerSettings = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorLayerSettings;
using PoseList = Il2CppSystem.Collections.Generic.List<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorLayerSettings>;
using Group = Il2CppDemo.Scripts.Runtime.AttachmentSystem.AttachmentGroup<Il2CppDemo.Scripts.Runtime.AttachmentSystem.BaseAttachment>;

namespace FPCustom
{
    // グリップ。武器にはゲームのグリップ枠（gripAttachments：EmptyGrip / GripMount / AngledGripMount_45）があり、
    // 枠ごとに左手の持ち方（attachmentLayerSettings）が決まっている。枠を切り替えて持ち方はゲームに任せ、
    // 見た目はゲームで実際に付いているグリップ（AK-12）を複製して枠の位置に置く（枠の中の使われていない模型は消す）
    public static class Grips
    {
        public const string EmptyName = "EmptyGrip", EmptyName2 = "GripEmpty", VerticalName = "GripMount", AngledName = "AngledGripMount_45";

        // 複製元：AK-12 のバーティカルグリップ（枠ごと）
        const int DonorWeapon = 2;
        const string DonorPath = "GripMount";

        static string SlotName(Att a) => a?.Id switch
        {
            null => null,
            "vertical_grip" or "stubby_grip" or "kac_grip" or "shift_grip" or "rk6_grip" or "bcm_grip" => VerticalName,   // スタビー・KAC グリップ：バーティカルグリップと同じ枠・位置・持ち方
            "angled_grip" => AngledName,
            "bipod" => null,   // バイポッド：いつもの持ち方（「なし」の枠）のまま
            _ => "",
        };

        // バーティカルグリップと同じ枠・位置に付くもの（見た目だけ別の模型）
        public static bool IsVertical(Att a) => a?.Id is "vertical_grip" or "stubby_grip" or "kac_grip" or "shift_grip" or "rk6_grip" or "bcm_grip";
        // 模型（Firearms Kit（CC0）の foregrip.001＝短いスタビー、foregrip.003＝長い KAC 型）
        static string GripModel(Att a) => a?.Id switch { "stubby_grip" => "stubby", "kac_grip" => "kac", "shift_grip" => "g_shift", "rk6_grip" => "g_rk6", "bcm_grip" => "g_bcm", "bipod" => BipodModel, _ => null };
        const string BipodModel = "bipod";   // Firearms Kit（CC0）のレール用バイポッド（脚を開いた形）

        static string Leaf(string n) { int i = n.LastIndexOf('/'); return i < 0 ? n : n.Substring(i + 1); }

        // 枠の番号（無ければ -1）。a = null は「なし」の枠
        public static int SlotIndex(DemoWeapon dw, Att a)
        {
            var l = dw?.gripAttachments?.attachments;
            if (l == null) return -1;
            var want = SlotName(a);
            for (int i = 0; i < l.Count; i++)
            {
                var n = l[i] == null ? null : Leaf(l[i].gameObject.name);
                if (n == null) continue;
                if (want == null ? (n == EmptyName || n == EmptyName2) : n == want) return i;
            }
            return -1;
        }

        // グリップ枠（バーティカル、無ければアングル）の前後位置（武器の根元の座標）。左手の位置の目安
        public static float? SlotZ(int id)
        {
            var dw = PrefabDw(id);
            var l = dw?.gripAttachments?.attachments;
            if (l == null) return null;
            foreach (var want in new[] { VerticalName, AngledName })
                for (int i = 0; i < l.Count; i++)
                    if (l[i] != null && Leaf(l[i].gameObject.name) == want) return dw.transform.InverseTransformPoint(l[i].transform.position).z;
            return null;
        }

        static DemoWeapon PrefabDw(int id) => Tracker.ItemById(id)?.Weapon?.gameObject?.GetComponent<DemoWeapon>();

        // その武器で付けられるか（枠があるか。見た目の素材が無いものは付けられない）
        public static bool Supported(int id, Att a)
        {
            var dw = PrefabDw(id);
            if (dw == null) return false;
            // 枠が合わない武器（Manual）：「なし」の枠を使い、持ち方を作る（AFG）／借りる（バーティカル）
            if (GripModel(a) is { } gm && !AssetParts.Has(gm)) return false;
            if (a?.Id == "bipod") return Guards.Available(id) && BipodSpot(id) != null && (SlotIndex(dw, null) >= 0 || EmptyPoseFrom.ContainsKey(id) || NoSlots(dw));
            if (a != null && Manual.ContainsKey(id))
                return SlotIndex(dw, null) >= 0 && Guards.Available(id)
                    && (a.Id == "angled_grip" ? AssetParts.Has(AfgModel) : IsVertical(a) && (VDonor.ContainsKey(id) || OwnHold.Contains(id)));
            if (SlotIndex(dw, a) < 0) return false;
            if (a != null && !Guards.Available(id)) return false;   // レールのモデルが無い
            return a == null || IsVertical(a) || (a.Id == "angled_grip" && AssetParts.Has(AfgModel) && AfgSpot(id) != null);
        }

        public static void Apply(DemoWeapon dw, DemoWeapon pdw, int id)
        {
            var group = dw?.gripAttachments;
            // グリップの枠が 1 つも無い武器（SR-20S）：持ち方はいつものまま。バイポッドだけ置く
            if (NoSlots(dw))
            {
                var ba = Store.Equipped(id, Cat.Grip);
                if (ba?.Id == "bipod" && !Catalog.IsFactory(ba, id)) Place(null, dw.transform, id, ba);
                return;
            }
            if (group?.attachments == null || pdw?.gripAttachments == null) return;
            // 前に差し替えた枠（Mount が消した複製）をゲームの枠に戻す
            for (int i = 0; i < group.attachments.Count && i < pdw.gripAttachments.attachments.Count; i++)
                if (group.attachments[i] == null || group.attachments[i].gameObject.name.StartsWith(Mount.Prefix)) group.attachments[i] = pdw.gripAttachments.attachments[i];
            var a = Store.Equipped(id, Cat.Grip);
            bool factory = Catalog.IsFactory(a, id);
            bool afg = !factory && a?.Id == "angled_grip";
            bool manualV = !factory && IsVertical(a) && Manual.ContainsKey(id);
            var slotAtt = a?.Id == "bipod" ? null : a;   // バイポッドは持ち方も枠も「なし」と同じ
            // アングルフォアグリップは「なし」の枠（持ち方を少しずらす）。「なし」の枠が無い武器（Hunter-32）はアングルの枠
            int idx = factory ? pdw.gripAttachments._activeIndex : (afg || manualV) ? SlotIndex(dw, null) : SlotIndex(dw, slotAtt);
            if (afg && idx < 0) idx = SlotIndex(dw, a);
            // 「なし」の枠が無い武器（Hunter-32）：最初の枠のまま、左手の持ち方だけ同じ形の武器の「なし」の枠から借りる
            bool borrow = slotAtt == null && idx < 0 && EmptyPoseFrom.ContainsKey(id);
            if (idx < 0) { if (!borrow) Main.Log($"[grip] {dw.name}: no slot for {a?.Id ?? "none"}"); idx = pdw.gripAttachments._activeIndex; if (!borrow) a = null; afg = false; }
            var want = afg ? AfgPose(id) : manualV ? VgripPose(id) : borrow ? EmptyPose(id) : null;
            if (!factory && GripModel(a) is { } hm && a.Id != "bipod") want = RaisedPose(id, hm, want ?? pdw.gripAttachments.attachments[idx]?.attachmentLayerSettings, !manualV && IsVertical(a) && (HandleZ.ContainsKey(hm) ? SlotHandFixKk : SlotHandFix).TryGetValue(id, out var shf) ? shf : Vector3.zero);
            // 枠がほかの武器と共有の物（武器の外の AK12_Scriptable。ACE-31・Swiss・Hunter-12・MPS-5）は、持ち方を変えると他の武器に移るので、この武器用に複製して差し替える
            if (want != null && group.attachments[idx] is { } shared && !shared.transform.IsChildOf(dw.transform))
            {
                var cg = UnityEngine.Object.Instantiate(shared.gameObject, dw.transform, false);
                cg.name = Mount.Prefix + "slot_" + shared.gameObject.name;
                cg.transform.localPosition = shared.transform.localPosition;
                cg.transform.localRotation = shared.transform.localRotation;
                var ca = cg.GetComponent<Il2CppDemo.Scripts.Runtime.AttachmentSystem.BaseAttachment>();
                if (ca != null) { group.attachments[idx] = ca; Main.Log($"[grip] {dw.name}: own copy of shared slot {shared.gameObject.name}"); }
                else UnityEngine.Object.Destroy(cg);
            }
            bool poseChanged = SetPose(group, pdw.gripAttachments, idx, want);

            if (group._activeIndex != idx || poseChanged)
            {
                group._activeIndex = idx;
                // 持っている武器なら、ゲームの手順で持ち方を付け直す（持っていない武器は次に持ったときにゲームがやる）
                var active = Refs.Fps?.GetActiveItem();
                if (active != null && active.Pointer == dw.Pointer)
                {
                    try
                    {
                        var anim = dw._fpsAnimator ?? Refs.Fps?.GetComponentInChildren<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimator>(true);
                        if (anim != null) group.Initialize(anim);
                        else Main.Log("[grip] no animator yet (game will link on equip)");
                    }
                    catch (Exception e) { Main.Log("[grip] Initialize failed: " + e); }
                }
            }
            // 枠の表示：選んだ枠だけ有効、他は消す（ゲームの Initialize と同じ）
            for (int i = 0; i < group.attachments.Count; i++)
            {
                var s = group.attachments[i];
                if (s == null) continue;
                bool on = i == idx;
                if (s.gameObject.activeSelf != on) s.gameObject.SetActive(on);
            }
            // 最初から付いているグリップが枠の外の模型の武器（M16 Tactical：WPN_M16_Exchangeables_foregrip）は、枠の中のゲームのグリップ（RK-2）を消す。
            //   持ち方のために枠は有効のまま。2 つのグリップが少しずれて重なって見えた（2026-12-19 ユーザー指摘）
            if (factory && a != null && FactoryOutsideSlot.Contains(id) && group.attachments[idx] is { } fs)
                foreach (var r in fs.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            if (a == null || factory) return;

            Place(group.attachments[idx].transform, dw.transform, id, a);
        }

        static readonly HashSet<int> FactoryOutsideSlot = new() { 36 };

        static bool NoSlots(DemoWeapon dw) => dw != null && (dw.gripAttachments?.attachments == null || dw.gripAttachments.attachments.Count == 0);

        // 「なし」の枠が無い武器 → 持ち方を借りる武器（同じ形の銃）
        static readonly Dictionary<int, int> EmptyPoseFrom = new() { [18] = 19 };   // Hunter-32 ← Hunter-12

        // その武器（無ければ借りる武器）の「なし」の枠の持ち方
        static PoseList EmptyPose(int id)
        {
            var dw = PrefabDw(id);
            int di = SlotIndex(dw, null);
            if (di < 0 && EmptyPoseFrom.TryGetValue(id, out var donor)) { dw = PrefabDw(donor); di = SlotIndex(dw, null); }
            return di < 0 ? null : dw.gripAttachments.attachments[di].attachmentLayerSettings;
        }

        // アングルフォアグリップの左手：グリップなしの持ち方の手の位置だけをずらす（武器の根元の座標。ゲームの値はほぼそのまま根元の座標で効く）。
        // 実物の持ち方：ハンドガードを手のひらで包んで、AFG の後ろの斜面に手のひらの付け根を当てる
        // 前後は武器ごとに、手首（Left_Hand）が AFG の後ろの端の AfgGap 後ろに来るように（custprobe：AK-74 で 3.5cm 下げた形が実物に近い）
        public static Vector3 AfgHandShift = Vector3.zero;
        const float AfgGap = 0.059f;
        const float AfgLength = 0.110f;   // AFG の模型の前後の長さ
        static readonly Dictionary<int, (Vector3 shift, int from, Quaternion turn, PoseList list)> _afgPose = new();
        // 手首が弾倉に当たる武器（ハンドガードが短く AFG を前へ出せない）：手だけ前へ（手のひらの付け根が AFG の斜面に乗る）
        static readonly Dictionary<int, float> AfgHandFwd = new() { [16] = 0.012f, [19] = 0.015f, [11] = 0.015f };   // ACE-31・Hunter-12・AKSU
        // 2026-12-18 計測：PP-41 だけ手首が AFG 上面から 3cm 低かった（既存の武器は 0〜-0.006）
        // 2026-12-19 ユーザー指摘「M16 Tactical・PK-Prime のアングルフォアグリップで左手がハンドガードに食い込む」（AdsAudit handprobe で測定）：
        //   M16 Tactical：持ち方は M16（細い A2 ハンドガード、幅 ±22mm）の物。RIS は幅 ±31mm・上面 +39mm（fitexport8）で、親指（x -22〜-27・y 23〜40）と
        //   右の指（x 23〜31）が中に入っていた。AK-74（ハンドガード ±23mm で親指が外側 4〜13mm・銃身の軸の上 10〜13mm）と同じ形になるよう、左へ 10mm・下へ 12mm
        //   2026-12-19 ユーザー指示：M16 Tactical・PK-Prime は「バニラの握り方のまま、アングルフォアグリップの分だけ少し下へ」→ 手の形と前後はそのまま（AfgZ で AFG を手の前に置く）、下へ 10mm
        static readonly Dictionary<int, Vector3> AfgFix = new() { [36] = new Vector3(0f, -0.010f, 0f), [30] = new Vector3(0f, -0.010f, 0f) };
        // 既存の武器のアングルフォアグリップの握り方（指の形ごと）を借りる：武器 → (借りる武器, 手の位置の足し分)
        //   2026-12-22 ユーザー指示：アングルフォアグリップを左手で全部隠すように握る。グリップが手袋・指を突き抜けていた武器は、AK-12 の持ち方を
        //   「手首がグリップ上面の中心から (-45, -13, -94) mm」に置く（afghand で測って 4 方向の絵で確認。太いハンドガードの武器は右へ 6mm・下へ 14mm まで）。
        //   Tactic R-15（15）は突き抜けていないので元のまま
        public static readonly Dictionary<int, (int donor, Vector3 adj)> AfgDonor = new()
        {
            [32] = (2, new(0.0649f, 0.2426f, 0.0322f)),   // MP-9C（根元の前が +Y。向きは AfgTurn）：手首がグリップ上面の中心から (-45, -19, -79) mm を、レールの傾き 10.5 度ごと回した所（リロードの後、人差し指の先がレーザーに 5mm 入ったので 6mm 下げた）
            [0] = (2, new(0.0000f, -0.0216f, -0.0166f)),   // AK-74
            [2] = (2, new(0.0060f, -0.0080f, -0.0148f)),   // AK-12
            [3] = (2, new(0.0000f, -0.0166f, -0.0148f)),   // QBZ 191
            [4] = (2, new(0.0000f, -0.0206f, -0.0148f)),   // AKMS
            [10] = (2, new(0.0000f, -0.0146f, 0.0082f)),   // M16
            [11] = (2, new(0.0000f, -0.0166f, -0.0436f)),   // AKSU
            [12] = (2, new(0.0000f, -0.0166f, -0.0148f)),   // AKM
            [14] = (2, new(0.0060f, -0.0278f, 0.0284f)),   // VAL
            [16] = (2, new(0.0060f, -0.0211f, -0.0076f)),   // ACE-31
            [18] = (2, new(0.0000f, -0.0080f, -0.0148f)),   // Hunter-32
            [19] = (2, new(0.0000f, -0.0158f, -0.0156f)),   // Hunter-12
            [20] = (2, new(0.0000f, -0.0090f, 0.0062f)),   // Type 89
            [21] = (2, new(0.0000f, -0.0004f, -0.0057f)),   // ER-15S
            [27] = (2, new(0.0000f, -0.0468f, 0.0172f)),   // MPS-5
            [90001] = (2, new(-0.0055f, -0.0666f, 0.0764f)),   // UNP45：MPS-5 の値＋グリップの位置の差
            [90002] = (2, new(0.0000f, -0.0211f, -0.0616f)), [90003] = (2, new(0.0000f, -0.0050f, -0.0316f)), [90004] = (2, new(0.0000f, -0.0134f, -0.0316f)), [90005] = (2, new(0.0000f, -0.0256f, -0.1356f)), [90007] = (2, new(0.0000f, -0.0215f, 0.0034f)), [90008] = (2, new(0.0000f, -0.0034f, 0.0384f)), [90009] = (2, new(0.0000f, -0.0021f, 0.0184f)), [90010] = (2, new(0.0140f, -0.0556f, 0.1134f)), [90011] = (2, new(0.0060f, -0.0377f, -0.0756f)), [90012] = (2, new(0.0000f, -0.0326f, -0.1356f)), [90013] = (2, new(0.0000f, -0.0225f, -0.1356f)),   // Vityag・AR75・SG 552：同じ決まり（上面＋0.0094、中心−0.1816）
            [28] = (2, new(0.0000f, -0.0468f, 0.0172f)),   // Viper M5A3
            [30] = (2, new(0.0000f, 0.0050f, 0.3174f)),   // PK-Prime
            [36] = (2, new(0.0060f, -0.0239f, 0.0161f)),   // M16 Tactical
        };
        // 借りた持ち方の手の向きの足し分（銃身が根元の +Y を向く武器は、そのまま借りると手が逆さになる。MP-9C）
        public static readonly Dictionary<int, Quaternion> AfgTurn = new() { [32] = new(0.40380f, -0.39721f, 0.51310f, 0.64490f) };   // AK-12 の握り（research/mp9grip/turn.py で解いた）
        static PoseList AfgPose(int id)
        {
            var spot = AfgSpot(id);
            float rear = (spot?.y ?? 0f) - AfgLength / 2f + (Fits.GripShiftZ.TryGetValue(id, out var gz) ? gz : 0f) + (AfgShiftZ.TryGetValue(id, out var az) ? az : 0f);
            float dz = spot == null ? 0f : rear - AfgGap - Fits.EmptyHandZ(id);
            var shift = Mount.Frame(id) * (AfgHandShift + new Vector3(0f, 0f, dz + (AfgHandFwd.TryGetValue(id, out var hf) ? hf : 0f)) + (AfgFix.TryGetValue(id, out var af) ? af : Vector3.zero));   // 根元の向きに（Mount.YForward）
            int from = id;
            if (AfgDonor.TryGetValue(id, out var dn)) { from = dn.donor; shift = dn.adj; }
            var turn = AfgTurn.TryGetValue(id, out var tq) ? tq : Quaternion.identity;
            if (_afgPose.TryGetValue(id, out var c) && c.shift == shift && c.from == from && c.turn == turn && c.list != null) return c.list;
            var src = EmptyPose(from);
            if (src == null) return null;
            var list = new PoseList();
            for (int k = 0; k < src.Count; k++)
            {
                var st = src[k];
                var ah = st?.TryCast<AttachHand>();
                if (ah == null) { list.Add(st); continue; }
                var cl = UnityEngine.Object.Instantiate(ah);
                cl.name = ah.name + "_FPC_afg";
                cl.hideFlags = HideFlags.DontUnloadUnusedAsset;
                var o = cl.handPoseOffset; o.position += shift; if (turn != Quaternion.identity) o.rotation = turn * o.rotation; cl.handPoseOffset = o;
                list.Add(cl.Cast<LayerSettings>());
            }
            _afgPose[id] = (shift, from, turn, list);
            return list;
        }

        // バーティカルグリップの枠が無い武器（Manual）：同じ形の持ち方の武器のバーティカルの枠から持ち方を借りて、グリップの位置の差だけ手をずらす
        static readonly Dictionary<int, int> VDonor = new() { [0] = 2, [16] = 2, [17] = 2, [19] = 2, [14] = 2, [27] = 28, [30] = 2, [33] = 2, [90001] = 28, [90002] = 2, [90003] = 2, [90004] = 2, [90005] = 2, [90007] = 2, [90008] = 10, [90009] = 10, [90010] = 28, [90011] = 2, [90012] = 2, [90013] = 2 };   // AK 型 ← AK-12、MP5 型 ← Viper M5A3
        static readonly Dictionary<int, (Vector3 shift, PoseList list)> _vPose = new();

        // AK-12 のグリップ（複製元）の上面・前後の中心の、枠からの差（武器の根元の座標）
        static Vector2? _gripTop;
        static Vector2? GripTop()
        {
            if (_gripTop != null) return _gripTop;
            var dp = Tracker.ItemById(DonorWeapon)?.Weapon?.gameObject;
            var src = dp?.transform.Find(DonorPath);
            if (src == null) return null;
            var b = Lab.MeshBounds(src, dp.transform);
            var sp = dp.transform.InverseTransformPoint(src.position);
            return _gripTop = new Vector2(b.max.y - sp.y, b.center.z - sp.z);
        }

        // Manual の武器で、グリップの上面が Manual.Y・中心が Manual.Z に来る枠の位置
        static Vector3? VirtualSlot(int id)
        {
            if (!Manual.TryGetValue(id, out var m) || GripTop() is not Vector2 t) return null;
            // 足したレールの下に付く武器は、レールの厚みの分だけ下（Guards.Apply がグリップを下げるのと同じ量。手もそこへ）
            return new Vector3(0f, m.Y - t.x - Guards.RailDrop(id), m.Z - t.y);
        }

        static Vector3 HandOffset(PoseList l)
        {
            for (int k = 0; l != null && k < l.Count; k++) if (l[k]?.TryCast<AttachHand>() is { } ah) return ah.handPoseOffset.position;
            return Vector3.zero;
        }

        // 測った手首のずれの直し（Canon）。cust23 の hand-gripTop：PK-Prime・PP-41 とも手首がグリップより 32.4cm 後ろだった（2026-12-18 ユーザー指摘：左手がグリップに届いていない）
        //   PP-41 は 2 回目（Unity の絵、2026-12-18）：手首が上へ 4.4cm・外へ 1.4cm・後ろへ 0.9cm ずれていた分を足す
        // 2026-12-18 Unity の計測（fitexport3）：既存の武器（AK-74・ACE-31・AK-12・Viper）の縦のグリップは、手首がグリップ上面の中心から (-0.056, -0.085, -0.047)。
        // 新しい武器も同じ握り方になるように合わせる（PK-Prime は手が 5〜9mm 浮き、M16 Tactical は 16〜30mm 浮いていた）
        static readonly Dictionary<int, Vector3> VFix = new() { [30] = new(-0.0060f, 0f, 0.2774f), [33] = new(0.0142f, -0.0440f, 0.3334f), [90008] = new(0f, -0.0040f, 0f), [90009] = new(0f, -0.0050f, 0f), [90011] = new(-0.0030f, -0.0060f, 0f) /* なしの持ち方を下げた分（Guns.cs の HandShift） */ };   // PP-41 は元のまま（後ろへ寄せると手首が横へ逃げて触れる所が減った：fitexport4）
        // 縦のグリップも、いつもの（純正の前グリップの）左手のまま握る武器：グリップを、純正の前グリップがあった所に置く（MP-9C。2026-12-29）
        static readonly HashSet<int> OwnHold = new() { 32 };
        static PoseList VgripPose(int id)
        {
            if (!VDonor.TryGetValue(id, out var d) || VirtualSlot(id) is not Vector3 vp) return null;
            var ddw = PrefabDw(d);
            int di = SlotIndex(ddw, Catalog.Get("vertical_grip"));
            if (di < 0) return null;
            var dslot = ddw.gripAttachments.attachments[di];
            var dpos = ddw.transform.InverseTransformPoint(dslot.transform.position);
            // グリップの位置の差＋「なし」の持ち方の差（同じ形の持ち方なら 0）
            //   2026-12-18：手の位置のずれは武器の根元の座標で効く（PP-41 の AFG で前へ出すと手が下へ動いた）。Canon の量は Mount.Frame で根元の向きに回す
            var canon = vp - dpos + new Vector3(Mount.BoreX(id), 0f, Fits.EmptyHandZ(d) - Fits.EmptyHandZ(id)) + (VFix.TryGetValue(id, out var vf) ? vf : Vector3.zero);   // グリップは銃身の真下（Mount.BoreX）
            var shift = Mount.Frame(id) * canon + (HandOffset(EmptyPose(id)) - HandOffset(EmptyPose(d)));
            if (_vPose.TryGetValue(id, out var c) && c.shift == shift && c.list != null) return c.list;
            var src = dslot.attachmentLayerSettings;
            if (src == null) return null;
            var list = new PoseList();
            for (int k = 0; k < src.Count; k++)
            {
                var st = src[k];
                var ah = st?.TryCast<AttachHand>();
                if (ah == null) { list.Add(st); continue; }
                var cl = UnityEngine.Object.Instantiate(ah);
                cl.name = ah.name + "_FPC_vgrip";
                cl.hideFlags = HideFlags.DontUnloadUnusedAsset;
                var o = cl.handPoseOffset; o.position += shift; cl.handPoseOffset = o;
                list.Add(cl.Cast<LayerSettings>());
            }
            Main.Log($"[grip] [{id}] vertical pose from [{d}] shift={shift}");
            _vPose[id] = (shift, list);
            return list;
        }

        // 枠 idx の持ち方を want に（null ならゲームのまま）。他の枠はゲームのままに戻す。選んだ枠が変わったら true
        static bool SetPose(Group group, Group pgroup, int idx, PoseList want)
        {
            bool changed = false;
            for (int i = 0; i < group.attachments.Count && i < pgroup.attachments.Count; i++)
            {
                var slot = group.attachments[i]; var ps = pgroup.attachments[i];
                if (slot == null || ps == null) continue;
                var w = i == idx && want != null ? want : ps.attachmentLayerSettings;
                if (slot.attachmentLayerSettings != null && w != null && slot.attachmentLayerSettings.Pointer == w.Pointer) continue;
                slot.attachmentLayerSettings = w;
                if (i == idx) { changed = true; Main.Log($"[grip] {slot.gameObject.name}: hand pose {(want != null ? w[0]?.name : "restored")}"); }
            }
            return changed;
        }

        // 枠の中の使われていない模型は消して、AK-12 のグリップを複製して枠の位置に置く
        // ハンドガードの下にレールが無い武器は、レール／レール付きハンドガードを付ける（Guards。サイトの後に Mount から）
        public static IEnumerable<int> NeedsRail => new[] { 0, 3, 4, 10, 11, 12, 14, 20 };   // AK-74・QBZ・AKMS・M16・AKSU・AKM・VAL・Type 89

        // アングルフォアグリップ：Magpul AFG（無料モデル）を、枠の取り付け金具の上面・前後の中心に合わせて銃と平行に置く
        const string AfgModel = "afg";
        const bool AfgFlip = true;    // 模型の前が -Z（深い方が後ろ。実物の向き）

        // 大きくして付ける武器（UNP45・FAMS）：グリップの実寸は同じだが、目からグリップまでが約 45cm（ほかの武器は 38〜43cm）と遠く、画面では小さく写った（ユーザー指摘 2026-12-23）。
        //   握る太さは少しだけ（指が沈まないように）、長さは多めに。レールに付く上面の中心は動かさない
        static readonly HashSet<int> Bigger = new() { 90001, 90005 };
        static Vector3 SizeOf(int id, string att) => !Bigger.Contains(id) ? Vector3.one : att switch { "angled_grip" => new(1.06f, 1.14f, 1.14f), "bipod" => new(1.12f, 1.12f, 1.12f),
            // スタビー・KAC：軸の太さが 24mm で、握る手（太さ 36mm のバーティカルの持ち方）に隠れて細く短く見えた（ユーザー指摘 2026-12-23）→ 軸を 34mm に
            "stubby_grip" or "stubby" => new(1.40f, 1.25f, 1.40f), "kac_grip" or "kac" => new(1.42f, 1.18f, 1.42f), _ => new(1.06f, 1.14f, 1.06f) };
        public static GameObject Place(Transform slot, Transform root, int id, Att a = null)
        {
            var go = PlaceRaw(slot, root, id, a); var s = SizeOf(id, a?.Id); if (go == null || s == Vector3.one) return go;
            var b = Lab.MeshBounds(go.transform, root); var box = new GameObject(go.name) { layer = go.layer }; go.name = "grip_model";
            box.transform.SetParent(root, false); box.transform.localPosition = new Vector3(b.center.x, b.max.y, b.center.z); go.transform.SetParent(box.transform, true); box.transform.localScale = s; return box;
        }

        static GameObject PlaceRaw(Transform slot, Transform root, int id, Att a = null)
        {
            if (a?.Id == "angled_grip") return PlaceAfg(slot, root, id);
            if (a?.Id == "bipod") return PlaceBipod(slot, root, id);
            if (GripModel(a) is { } gm)
            {
                // スタビー・KAC グリップ：バーティカルグリップを置いてその上面・中心を測り、同じところへ模型を置き換える
                var v = PlaceRaw(slot, root, id);
                if (v == null) return null;
                var gb = Lab.MeshBounds(v.transform, root);
                UnityEngine.Object.DestroyImmediate(v);
                var made = PlaceModel(root, gm, false, new Vector3(gb.center.x, gb.max.y, gb.center.z), "vgrip");
                // 目印（空の子）：手の形が同じグリップを、新武器側の手の通り道で見分けるため（SafeWay.KindOf）
                if (made != null && (gm == "g_rk6" || gm == "g_bcm")) new GameObject("kind_" + gm).transform.SetParent(made.transform, false);
                return made;
            }
            foreach (var r in slot.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var dp = Tracker.ItemById(DonorWeapon)?.Weapon?.gameObject;
            var src = dp?.transform.Find(DonorPath);
            if (src == null) { Main.Log("[grip] donor grip not found"); return null; }
            var go = UnityEngine.Object.Instantiate(src.gameObject, slot.parent, false);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
            go.name = Mount.Prefix + "vgrip";
            go.SetActive(true);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            // 大きさは複製元の武器と同じに（武器の根元に対しての大きさをそろえる）
            var want = Div(src.lossyScale, dp.transform.lossyScale);
            if (VirtualSlot(id) is Vector3 vs)
            {
                // 枠が合わない武器：ハンドガードの下面に上面を合わせる
                go.transform.SetParent(root, false);
                go.transform.localPosition = vs;
                go.transform.localRotation = Quaternion.Inverse(dp.transform.rotation) * src.rotation;
                go.transform.localScale = want;
            }
            else
            {
                go.transform.localPosition = slot.localPosition;
                go.transform.localRotation = slot.localRotation;
                var parentRel = Div(slot.parent.lossyScale, root.lossyScale);
                go.transform.localScale = Div(want, parentRel);
            }
            SetLayer(go.transform, root.gameObject.layer);
            if (Fits.GripShiftZ.TryGetValue(id, out var dz))
                go.transform.position += root.TransformVector(new Vector3(0f, 0f, dz));
            if (VShiftZ.TryGetValue(id, out var vz))
                go.transform.position += root.TransformVector(new Vector3(0f, 0f, vz));
            return go;
        }

        // バーティカルグリップ（KAC・短いグリップ）だけ前後にずらす（アングルは別）。M16 Tactical：枠の位置は純正のグリップより 5.7cm 前で、
        //   手（純正のグリップの持ち方のまま）が届いていなかった（2026-12-18 Unity の絵のレビュー）→ 純正のグリップの位置へ
        static readonly Dictionary<int, float> VShiftZ = new() { [36] = -0.057f };

        // 枠の取り付け金具（枠そのもののメッシュ。中の RK-2 は使わない）の範囲（武器の根元の座標）
        static Bounds? MountBounds(Transform slot, Transform root)
        {
            var mf = slot?.GetComponent<MeshFilter>();
            if (mf?.sharedMesh == null) return null;
            var m = root.worldToLocalMatrix * slot.localToWorldMatrix; var lb = mf.sharedMesh.bounds;
            var mb = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
            for (int i = 0; i < 8; i++) mb.Encapsulate(m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return mb;
        }

        // アングルフォアグリップの位置（武器の根元の座標：上面の高さと前後の中心）。
        //   高さはバーティカルの枠の金具の上面（バーティカルグリップと同じ高さ）。バーティカルの枠が無い武器は、アングルの枠の金具の上面。
        //   ただしアングルの枠が別の武器（AK-12）の部品の中にある武器は、位置が合っていないので付けない
        static readonly HashSet<int> NoAfg = new() { 29 };   // Beater：枠の位置がハンドガードの中（レールも無い）
        // グリップ枠が AK-12 の部品の中にある武器（位置が合わない）：ハンドガードの下面を測った値（custrail）。
        //   y = AFG の上面（レールがある武器はレールの下面＋かかり、無い武器はハンドガードの下面＝足すレールの上面）、z = 中心、Slope = 下面の傾き（前へ 1m で上へ）
        public readonly struct ManualSpot { public readonly float Y, Z, Slope; public ManualSpot(float y, float z, float slope = 0f) { Y = y; Z = z; Slope = slope; } }
        public static readonly Dictionary<int, ManualSpot> Manual = new()
        {
            // z は AFG を付けたときに手首が弾倉に当たらない位置（custcheck の横・下からの画像）
            [0] = new(-0.035f + Guards.RailHook, 0.165f),   // AK-74：レール付きハンドガード（Guards.Replace。下面 -0.035・z 0.064〜0.221）。z はゲームのアングルの枠（0.162）の辺り
            [16] = new(-0.0165f, 0.170f),            // ACE-31：もともと下にレール（歯の下面 -0.0205）
            [19] = new(-0.0166f, 0.166f),            // Hunter-12：短いハンドガード z 0.105〜0.215（レールを足す）
            [14] = new(-0.0232f, 0.206f),            // VAL：サプレッサーの根元のレールの台（Guards.Blocks）の下のレールの下面＋かかり・台の中央
            [27] = new(-0.0562f, 0.1988f),           // MPS-5：Viper のレール付きハンドガードに替える（Guards.FromWeapon）。Viper の AFG と同じ位置
            [90001] = new(-0.0800f + Guards.RailHook, 0.258f),   // UNP45：ハンドガードの下のレール（模型に入っている。歯の下 -0.0800、z 0.203〜0.322）
            [90012] = new(-0.0420f + Guards.RailHook, 0.062f),   // RFV
            [90013] = new(-0.0319f + Guards.RailHook, 0.062f),   // GROSA（レール付きのハンドガード）
            [90002] = new(-0.0345f + Guards.RailHook, 0.120f), [90003] = new(-0.0184f + Guards.RailHook, 0.150f), [90004] = new(-0.0268f + Guards.RailHook, 0.150f), [90005] = new(-0.0350f + Guards.RailHook, 0.066f), [90007] = new(-0.0349f + Guards.RailHook, 0.185f), [90008] = new(-0.0168f + Guards.RailHook, 0.220f), [90009] = new(-0.0155f + Guards.RailHook, 0.200f), [90010] = new(-0.0560f + Guards.RailHook, 0.250f) /* 前すぎて不自然（2026-12-31 ユーザー指摘）：手首が何も付けないときと同じ前後（0.197）に来る所 */, [90011] = new(-0.0410f + Guards.RailHook, 0.136f) /* グリップのときだけのレール付きハンドガード（Guards.Railed） */,   // Vityag・AR75・SG 552：模型の下のレール
            [30] = new(-0.0084f + Guards.RailHook, 0.340f),   // 2026-12-18 ユーザー指示「持ち方はバニラを基本に」：バニラの左手首 z 0.325 の真下（弾薬箱は z 0.27 まで）。   // PK-Prime：ハンドガードの下のレール（歯の下 -0.0084。レールは z 0.30〜0.55）。0.48 では腕が伸び切って手がグリップの上に乗った（2026-12-18 Unity の絵）ので 8cm 後ろへ
            [32] = new(-0.0544f - 0.0256f, 0.2850f),   // MP-9C（Canon。左右は Mount が銃身の真下へ）：純正の前グリップを切った跡。レールは下面に沿って斜め（Guards.Tilted）、グリップはレールに直角
            // [33] PP-41：グリップをやめた（2026-12-19）。前の値 (-0.0650, 0.3900)   // 2026-12-18 レビューで 0.365 も試したが、手は 4mm しか後ろへ来ず（腕の曲がりの限り）手とグリップが 5〜15mm 離れたので 0.39 のまま。バニラの左手は弾倉（z 0.30 まで）の上なので、放熱筒のいちばん後ろ（レールの後ろの端が弾倉の前）。           // PP-41：放熱筒の下面（測った -0.068 ではレールが 3mm 浮いた（ユーザー指摘 2026-12-18）ので -0.065、z 0.35〜0.56）に足すレール（Mount.YForward の座標）。ドラム（〜0.30）に手首が当たらない位置   // 2026-12-18：腕が伸び切り手首が 2.4cm 後ろだったので 2cm 後ろへ
        };
        public static float Slope(int id) => Manual.TryGetValue(id, out var m) ? m.Slope : 0f;

        // アングルフォアグリップの前後の中心を決めて置く武器（ゲームの枠が前すぎて、ハンドガードの前の端から出る）
        // PK-Prime（2026-12-19 ユーザー指摘で見直し）：手をバニラの持ち方の位置（手首 z 0.325）から動かさず、AFG をその前（後ろの端が手首の AfgGap 前）に置く。
        //   前は AFG を z 0.34 に置いて手を 4cm 後ろへずらしていたので、太い機関部の前に指が食い込んだ
        static readonly Dictionary<int, float> AfgZ = new() { [11] = 0.138f, [90010] = 0.2950f /* 手首が弾倉に当たらない所 */, [90011] = 0.1210f /* SR-3V：前の端がレールの前からはみ出さないように */, [32] = 0.3050f /* 後ろの端が引き金の枠のすぐ前。大きさはほかの銃と同じ（2026-12-29 ユーザー指示） */, [30] = 0.325f + AfgGap + AfgLength / 2f, [36] = 0.0797f + AfgGap + AfgLength / 2f };   // 30・36：手はバニラの前後の位置のまま（dz = 0）   // AKSU：レール付きハンドガード z 0.073〜0.200 の中央

        // アングルフォアグリップの上面の高さを決めて置く武器（ゲームのバーティカルの枠の金具がレールより高い）
        static readonly Dictionary<int, float> AfgTop = new() { [36] = -0.0233f + Guards.RailHook };   // M16 Tactical：RIS の下のレールの歯の下 -0.0233（custall の AFGFIT）

        public static Vector2? AfgSpot(int id)
        {
            var s = AfgSpotRaw(id);
            if (s != null && AfgTop.TryGetValue(id, out var top)) s = new Vector2(top, s.Value.y);
            return s != null && AfgZ.TryGetValue(id, out var z) ? new Vector2(s.Value.x, z) : s;
        }

        static Vector2? AfgSpotRaw(int id)
        {
            if (Manual.TryGetValue(id, out var ms)) return new Vector2(ms.Y, ms.Z);
            var dw = PrefabDw(id);
            var l = dw?.gripAttachments?.attachments;
            if (l == null) return null;
            var root = dw.transform;
            Transform v = null, an = null;
            for (int i = 0; i < l.Count; i++)
            {
                if (l[i] == null) continue;
                var n = Leaf(l[i].gameObject.name);
                if (n == VerticalName) v = l[i].transform; else if (n == AngledName) an = l[i].transform;
            }
            if (an == null) return null;
            var ab = MountBounds(an, root);
            if (ab == null) return null;
            if (v != null && MountBounds(v, root) is Bounds vb) return new Vector2(vb.max.y, ab.Value.center.z);
            if (an.parent != root || NoAfg.Contains(id)) return null;
            return new Vector2(ab.Value.max.y, ab.Value.center.z);
        }

        // アングルフォアグリップだけ前へずらす（後ろの端が弾倉・弾倉の差し込み口に入る武器。custparts の AFGFIT で確認）
        static readonly Dictionary<int, float> AfgShiftZ = new() { [28] = 0.032f, [30] = 0.060f, [33] = 0.030f };   // Viper M5A3。PK-Prime・PP-41：縦のグリップを後ろへ寄せた分、アングルは元の位置（手のひらが弾薬箱・弾倉の上に来ない）

        static GameObject PlaceAfg(Transform slot, Transform root, int id)
        {
            var spot = AfgSpot(id);
            foreach (var r in slot.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            if (spot == null) return null;
            var model = new AssetParts.Model { Name = AfgModel, Flip = AfgFlip };
            var dir = System.IO.Path.Combine(Guards.ModelDir, AfgModel);
            GameObject go;
            try { go = ModelLoader.Spawn(dir, root, root.gameObject.layer); }
            catch (Exception e) { Main.Log("[grip] afg model failed: " + e.Message); return null; }
            go.name = Mount.Prefix + "agrip";
            var b = ModelLoader.Load(dir).Bounds;
            var rot = model.Flip ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            var c = rot * b.center;
            go.transform.localRotation = rot;
            go.transform.localPosition = new Vector3(-c.x, spot.Value.x - (c.y + b.extents.y), spot.Value.y - c.z);
            if (Fits.GripShiftZ.TryGetValue(id, out var dz)) go.transform.localPosition += new Vector3(0f, 0f, dz);
            if (AfgShiftZ.TryGetValue(id, out var adz)) go.transform.localPosition += new Vector3(0f, 0f, adz);
            if (!Skin.Own(go, root)) Skin.Apply(go, root, Skin.Role.Grip);
            return go;
        }

        // 模型を、描画の範囲の「上面の中心」が top に来るように置く（flip：Y で 180 度回す）。名前は Mount.Prefix + name
        // 握る所（高さの真ん中）の前後の中心（模型の座標）
        static readonly Dictionary<string, float> HandleZ = new() { ["g_shift"] = -0.0195f, ["g_rk6"] = -0.0030f, ["g_bcm"] = -0.0017f };

        static GameObject PlaceModel(Transform root, string model, bool flip, Vector3 top, string name, Skin.Role role = Skin.Role.Grip)
        {
            var dir = System.IO.Path.Combine(Guards.ModelDir, model);
            GameObject go;
            try { go = ModelLoader.Spawn(dir, root, root.gameObject.layer); }
            catch (Exception e) { Main.Log($"[grip] {model} model failed: {e.Message}"); return null; }
            go.name = Mount.Prefix + name;
            var b = ModelLoader.Load(dir).Bounds;
            var rot = flip ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            var c = rot * b.center;
            if (HandleZ.TryGetValue(model, out var hz)) c.z = hz;   // 自作のグリップ（tools/make_grips.py）：前後は握る所の中心で合わせる
            go.transform.localRotation = rot;
            go.transform.localPosition = new Vector3(top.x - c.x, top.y - (c.y + b.extents.y), top.z - c.z);
            if (model.StartsWith("g_")) { Skin.MatchGun(go, root, grip: true); return go; }   // 絵を焼き込んだ自作の模型：銃の色とつやに合わせる
            if (Skin.Own(go, root)) return go;
            Skin.ApplyPart(go, root, role);   // ほかのアタッチメントと同じ細かさの汚れ・凹凸・つや（銃の材質を引き伸ばすとのっぺりする）
            return go;
        }

        // ---------- スタビー・KAC グリップ：ゲームのバーティカルグリップ（高さ VanillaGripH）より短いので、左手を上へずらして握る ----------
        // ずらす量＝高さの差 × RaiseRate（手の位置は武器の根元の座標で上へ）。値は custnew の手の骨（Left_Hand）の位置と横からの画像で確かめる
        public const float VanillaGripH = 0.125f;
        public static float RaiseRate = 1f;
        static readonly Dictionary<(int, string), (float raise, Vector3 fix, PoseList list)> _raised = new();
        // AR 型の持ち方（M16・R-15・Type 89・ER-15S）：ゲームのバーティカルの持ち方がもともと高い（手首がグリップの上面の 5cm 下。AK 型は 8.5cm 下）ので、
        //   上へずらすと手が銃にめり込む。ずらさない（custgriphand：スタビーの手首が AK-74 と同じ 5cm 下）
        static readonly HashSet<int> NoRaise = new() { 10, 15, 20, 21, 32 };   // 32（MP-9C）：純正の前グリップの下の端が短いグリップと同じ高さ
        // 純正のグリップの枠の持ち方を使う武器（M16 Tactical）：KAC・短いグリップは既存の武器と同じ握り方（手首がグリップ上面の中心から (-0.056, -0.062/-0.047, -0.047)）へ。
        //   2026-12-18 Unity の計測：純正のグリップ用の手のままでは 16〜30mm 浮いていた
        static readonly Dictionary<int, Vector3> SlotHandFix = new() { [36] = new(-0.0180f, -0.0394f, -0.0559f) };   // 手首を合わせた後、Unity で手をずらして探した（触れる所 KAC 68・短いグリップ 53、中に入る 1%。既存の武器は 53・27）
        // SHIFT・RK-6・BCM（2026-12-26）：M16・ER-15S（指がグリップを回り込む）と同じ手とグリップの位置関係に（左に 19mm・前に 20mm ずれて指が埋もれていた）
        static readonly Dictionary<int, Vector3> SlotHandFixKk = new() { [36] = new(0.0010f, -0.0394f, -0.0760f) };
        // 新武器：手を上げる量の上限（m）。ハンドガードは本編の銃より太い・低いので、短いグリップで上げきると人差し指と親指が中に 5〜8mm 入った（2026-12-31 ユーザー指摘「SKAR のグリップで手が銃に食い込む」）
        //   SKAR-H・STN は M16 の持ち方（もともと高い）を借りているので 0。値は research/n5/dy.py（重なり 3mm 未満になる高さ）
        static readonly Dictionary<int, float> MaxRaise = new() { [90001] = 0.024f, [90002] = 0.029f, [90003] = 0.023f, [90004] = 0.023f, [90005] = 0.032f, [90007] = 0.036f, [90008] = 0f, [90009] = 0f, [90010] = 0.037f, [90011] = 0.035f, [90012] = 0.037f, [90013] = 0.037f };
        static PoseList RaisedPose(int id, string model, PoseList src, Vector3 fix = default)
        {
            if (src == null) return null;
            if (NoRaise.Contains(id) && fix == Vector3.zero) return src;
            float h = ModelLoader.Load(System.IO.Path.Combine(Guards.ModelDir, model)).Bounds.size.y * SizeOf(id, model).y;
            float raise = NoRaise.Contains(id) ? 0f : Mathf.Max(0f, VanillaGripH - h) * RaiseRate;
            if (MaxRaise.TryGetValue(id, out var cap)) raise = Mathf.Min(raise, cap);
            if (_raised.TryGetValue((id, model), out var c) && c.raise == raise && c.fix == fix && c.list != null) return c.list;
            var list = new PoseList();
            for (int k = 0; k < src.Count; k++)
            {
                var st = src[k];
                var ah = st?.TryCast<AttachHand>();
                if (ah == null) { list.Add(st); continue; }
                var cl = UnityEngine.Object.Instantiate(ah);
                cl.name = ah.name + "_FPC_" + model;
                cl.hideFlags = HideFlags.DontUnloadUnusedAsset;
                var o = cl.handPoseOffset;
                o.position += Mount.Frame(id) * (new Vector3(0f, raise, 0f) + fix);   // 根元の向きに（Mount.YForward）
                cl.handPoseOffset = o;
                list.Add(cl.Cast<LayerSettings>());
            }
            _raised[(id, model)] = (raise, fix, list);
            return list;
        }

        // ---------- バイポッド：レールの前の方（左手の指先より前）。持ち方はいつものまま ----------
        public const float BipodHandGap = 0.025f;   // 左手の指先の前の端からのすき間
        // バイポッドの上面の高さ・前後の中心（武器の根元の座標）。上面はグリップと同じ高さ（レールの下面）
        // 武器ごとの測った値（上面の高さ, 前後の中心）。custnew の BIPODAT（PartsLab.BipodFit）を書き写す。無い武器は下の計算
        //   レール（ハンドガード）の下面の前の端。2026-11-01 測定
        //   （付け替えたハンドガードの武器の高さは Guards がレールの下面に合わせ直す。足したレールの武器は下の計算）
        static readonly Dictionary<int, Vector2> BipodAt = new()
        {
            [0] = new(-0.0174f, 0.1985f),   // AK-74：レール付きハンドガードの前の端（0.221）から AKMS・AKM と同じだけ手前
            [2] = new(-0.0174f, 0.2125f),   // AK-12
            [3] = new(-0.0117f, 0.2387f),   // QBZ 191：ハンドガードの前の下の元からあるレール（z 0.20〜0.255、歯の下 -0.0157）に直接
            [4] = new(-0.0174f, 0.2015f),   // AKMS
            [10] = new(-0.0098f, 0.3315f),   // M16
            [12] = new(-0.0174f, 0.2145f),   // AKM
            [15] = new(0.0009f, 0.2735f),   // Tactic R-15
            [16] = new(-0.0165f, 0.2087f),   // ACE-31
            [18] = new(-0.0129f, 0.2500f),   // Hunter-32：短いレール（前の端 0.200）では左手と重なるので、その前のハンドガードの下面（z 0.197〜0.277、-0.0129）に
            [21] = new(-0.0140f, 0.3067f),   // ER-15S：ハンドガードの下の短いレール（z 0.228〜0.323。歯の下 -0.0182 から 4.2mm 上＝ほかのレールと同じかかり方）
            [27] = new(-0.0545f, 0.2635f),   // MPS-5
            [90001] = new(-0.0800f + Guards.RailHook, 0.2930f),   // UNP45
            [90012] = new(-0.0420f + Guards.RailHook, 0.082f),   // RFV
            [90013] = new(-0.0319f + Guards.RailHook, 0.150f),   // GROSA：レールを 3cm 伸ばして先端の近く（2027-01-02 ユーザー指定）
            [90002] = new(-0.0345f + Guards.RailHook, 0.163f), [90003] = new(-0.0184f + Guards.RailHook, 0.265f), [90004] = new(-0.0268f + Guards.RailHook, 0.196f), [90005] = new(-0.0350f + Guards.RailHook, 0.092f), [90007] = new(-0.0349f + Guards.RailHook, 0.320f), [90008] = new(-0.0168f + Guards.RailHook, 0.273f), [90009] = new(-0.0155f + Guards.RailHook, 0.262f), [90010] = new(-0.0560f + Guards.RailHook, 0.450f),   // Vityag・AR75・SG 552
            [28] = new(-0.0546f, 0.2635f),   // Viper M5A3
            [35] = new(-0.0838f, 0.4400f),   // SR-20S：先台の下面（-0.0838、前の端 0.485。Mount.YForward の座標）の前の方（スリングスイベルのスタッドに付ける）
        };
        // 足したレールの武器のバイポッド用のレール：（上面の高さ, 前の端＝ハンドガードの前の端）。custnew の BIPODPROF（足したレールを隠して測った下面）＋4mm
        //   （測った一番下の画素は見た目の下面より 4mm ほど下に出る。横からの画像で 4mm のすき間が出たので合わせた。グリップの高さ（AK-74 -0.0174）とも合う）
        public const float BipodRailLen = 0.07f;
        static readonly Dictionary<int, Vector2> BipodRails = new()
        {
            [17] = new(-0.0271f, 0.378f),   // Swiss 751：下面 -0.0311、前の端 0.381

            [20] = new(-0.0056f, 0.346f),   // Type 89：ハンドガードの前の部分（0.258〜0.348）の下面 -0.0096
        };
        // 元からレールがあるので、バイポッドには足したレールを付けない武器（グリップは今まで通り足したレール）
        public static readonly HashSet<int> BipodOwnRail = new() { 3 };   // QBZ 191
        public static Vector2? BipodRail(int id) => BipodRails.TryGetValue(id, out var r) ? r : null;
        // 左手より前にレールが無い武器：バイポッドは付けない
        static readonly HashSet<int> NoBipod = new() { 11, 19, 90011 };   // AKSU・Hunter-12
        public static Vector2? RailSpot(int id) => AfgSpotRaw(id);   // グリップが付く所（高さ＝レールの下面, 前後）
        public static Vector2? BipodSpot(int id)
        {
            if (NoBipod.Contains(id) || !AssetParts.Has(BipodModel) && PkpBipodBox() == null) return null;
            if (BipodAt.TryGetValue(id, out var at)) return at;
            float depth = BipodDepth();
            // 足したレールの武器：レール（BipodRail）の前の端から 4mm 手前にバイポッドの前の端。高さは Guards がレールの下に合わせる
            if (BipodRail(id) is { } br) return new Vector2(br.x, br.y - 0.004f - depth / 2f);
            var spot = AfgSpotRaw(id);   // グリップの枠の無い武器（Swiss 751）は null
            if (spot == null) return null;
            // 台（AS VAL）：台の前の端
            if (Guards.Blocks.TryGetValue(id, out var bk)) return new Vector2(spot.Value.x, bk.Max.z - depth / 2f - 0.003f);
            float z = Fits.HandFrontZ(id) + BipodHandGap + depth / 2f;
            // 銃口の部品・レール付きハンドガードの前の端より前には出さない
            if (Fits.Muzzles.TryGetValue(id, out var mf)) z = Mathf.Min(z, mf.Tip - mf.Back - 0.03f - depth / 2f);
            if (Guards.Replace.TryGetValue(id, out var gd)) z = Mathf.Min(z, gd.Max.z - depth / 2f - 0.005f);
            return new Vector2(spot.Value.x, z);
        }

        // 2026-12-18 Unity の計測：SR-20S のバイポッドの付け根が銃床の下面から 4.2mm 浮いていた
        static readonly Dictionary<int, float> BipodUp = new() { [35] = 0.0040f };
        static GameObject PlaceBipod(Transform slot, Transform root, int id)
        {
            var spot = BipodSpot(id);
            if (spot == null) return null;
            float y = spot.Value.x - (Manual.ContainsKey(id) && !BipodAt.ContainsKey(id) && !Guards.Blocks.ContainsKey(id) ? Guards.RailDrop(id) : 0f);
            if (BipodUp.TryGetValue(id, out var bu)) y += bu;
            var top = new Vector3(0f, y, spot.Value.y);
            return PlacePkpBipod(root, top) ?? PlaceModel(root, BipodModel, false, top, "bipod", Skin.Role.Body);   // 金属の部品
        }

        // バイポッドの形は PK-Prime のバイポッド（ゲームの部品。骨 6〜8：bipod.base・bipod.R・bipod.L の形を PK-Prime と同じ並びで置く）。
        //   ユーザー指定 2026-12-18：今あるバイポッドも、新しい武器に付けるバイポッドも PK-Prime の物を使う
        static readonly int[] PkpBipodBones = { 6, 7, 8 };
        const int PkpId = 30;
        const string PkpSkin = "pkpanim-edited/zenitco_pkp";
        static Bounds? _pkpBipodBox;
        static (Matrix4x4 m, Mesh mesh)[] PkpBipodParts(out Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material> mats, out UnityEngine.Rendering.ShadowCastingMode shadow)
        {
            mats = null; shadow = UnityEngine.Rendering.ShadowCastingMode.On;
            var pp = Tracker.ItemById(PkpId)?.Weapon?.gameObject;
            var sk = pp?.transform.Find(PkpSkin)?.GetComponent<SkinnedMeshRenderer>();
            if (sk == null) return null;
            var bones = sk.bones;
            var list = new List<(Matrix4x4, Mesh)>();
            foreach (var b in PkpBipodBones)
            {
                var path = System.IO.Path.Combine(Guards.ModelDir, $"pkp_nomuz_b{b}.fpm");
                if (b >= bones.Length || bones[b] == null || !System.IO.File.Exists(path)) return null;
                list.Add((pp.transform.worldToLocalMatrix * bones[b].localToWorldMatrix, ModelLoader.LoadMesh(path)));
            }
            mats = sk.sharedMaterials; shadow = sk.shadowCastingMode;
            return list.ToArray();
        }

        // PK-Prime のバイポッドの大きさ（PK-Prime の根元の座標）
        static Bounds? PkpBipodBox()
        {
            if (_pkpBipodBox != null) return _pkpBipodBox;
            var parts = PkpBipodParts(out _, out _);
            if (parts == null) return null;
            Bounds? box = null;
            foreach (var (m, mesh) in parts)
            {
                var mb = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (box is Bounds bb) { bb.Encapsulate(c); box = bb; } else box = new Bounds(c, Vector3.zero);
                }
            }
            return _pkpBipodBox = box;
        }

        // 上面の中心が top に来るように置く（PlaceModel と同じ合わせ方）
        static GameObject PlacePkpBipod(Transform root, Vector3 top)
        {
            var parts = PkpBipodParts(out var mats, out var shadow);
            if (parts == null || PkpBipodBox() is not Bounds box) return null;
            var go = new GameObject(Mount.Prefix + "bipod") { layer = root.gameObject.layer };
            go.transform.SetParent(root, false);
            for (int i = 0; i < parts.Length; i++)
            {
                var (m, mesh) = parts[i];
                var c = new GameObject($"pkp_bipod_{PkpBipodBones[i]}") { layer = root.gameObject.layer };
                c.transform.SetParent(go.transform, false);
                c.transform.localPosition = m.GetColumn(3);
                c.transform.localRotation = m.rotation;
                c.transform.localScale = m.lossyScale;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = c.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats; mr.shadowCastingMode = shadow;
            }
            go.transform.localPosition = new Vector3(top.x - box.center.x, top.y - box.max.y, top.z - box.center.z);
            return go;
        }

        // バイポッドの前後の長さ（PK-Prime の物。読めないときは前の模型）
        static float BipodDepth() => PkpBipodBox() is Bounds b ? b.size.z : ModelLoader.Load(System.IO.Path.Combine(Guards.ModelDir, BipodModel)).Bounds.size.z;

        static Vector3 Div(Vector3 a, Vector3 b) => new(a.x / b.x, a.y / b.y, a.z / b.z);

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
