using System;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // 新武器の握り（2026-12-24 ユーザー指摘「UNP の右手がグリップにめり込む」と、ほかの銃・左手の水平点検）：
    //   元の武器の手の形のままだと、グリップの太さ・角度・位置が違うので、指や手のひらが 7〜14mm 入っていた。手と銃の形から計算した差（research/rh の solve.py・gen.py）を、構えの位置に手がある間だけ足す
    public static class Grips
    {
        sealed class Fix { public int Id; public bool Right; public Vector3 At, Move; public Quaternion Turn; public Quaternion[] F; public Fix(int id, bool r, Vector3 at, Vector3 mv, Quaternion t, Quaternion[] f) { Id = id; Right = r; At = at; Move = mv; Turn = t; F = f; } }
        sealed class Mag { public int Id; public Vector3 P; public Quaternion R; public Vector3[] Path; public Quaternion[] F; public Mag(int id, Vector3 p, Quaternion r, Vector3[] path, Quaternion[] f) { Id = id; P = p; R = r; Path = path; F = f; } }
        // At：手首（銃の根元から）・Move/Turn：手首のずれと回転（銃から見て）・F：指の骨の回転の差（手から見て。人差し指・中指・薬指・小指・親指 × 付け根・中・先）
        static readonly Fix[] Holds =
        {
            new(90001, true, new(0.02161f, -0.17073f, -0.11465f), new(0.00108f, 0.00725f, 0.01737f), new(0.08282f, -0.02116f, -0.07643f, 0.99340f), new Quaternion[] { new(0.18018f, -0.17907f, -0.06849f, 0.96477f), new(0.46767f, -0.01097f, -0.35404f, 0.80983f), new(0.46961f, -0.05982f, -0.05496f, 0.87913f), new(0.22190f, -0.02301f, -0.04309f, 0.97385f), new(0.12924f, -0.00720f, 0.13079f, 0.98292f), new(0.15709f, 0.04389f, 0.21393f, 0.96314f), new(0.20995f, -0.04937f, 0.01772f, 0.97631f), new(0.21913f, -0.08631f, 0.09160f, 0.96754f), new(0.18455f, 0.08328f, 0.34308f, 0.91723f), new(0.20437f, -0.02579f, 0.01810f, 0.97839f), new(0.19265f, -0.05701f, 0.08787f, 0.97566f), new(0.14513f, 0.12549f, 0.30876f, 0.93159f), new(0.06644f, 0.02067f, 0.03487f, 0.99697f), new(0.23723f, 0.10793f, -0.14902f, 0.95387f), new(0.26530f, 0.18857f, -0.22130f, 0.91929f) }),
            new(90002, true, new(0.02084f, -0.10865f, -0.21819f), new(0.00804f, 0.00279f, -0.02026f), new(-0.01075f, 0.01537f, -0.00553f, 0.99981f), new Quaternion[] { new(-0.02467f, 0.04347f, -0.07932f, 0.99559f), new(-0.03111f, 0.04422f, -0.04799f, 0.99738f), new(-0.03098f, 0.04420f, -0.04860f, 0.99736f), new(0.00205f, 0.00266f, 0.02508f, 0.99968f), new(-0.01498f, 0.04815f, 0.12470f, 0.99091f), new(-0.01573f, 0.05014f, 0.12905f, 0.99024f), new(-0.00385f, 0.00842f, 0.03148f, 0.99946f), new(-0.02916f, 0.05378f, 0.14460f, 0.98760f), new(-0.03040f, 0.05598f, 0.15010f, 0.98662f), new(-0.00960f, 0.01926f, 0.02903f, 0.99935f), new(-0.03430f, 0.07121f, 0.11529f, 0.99018f), new(-0.03539f, 0.07350f, 0.11910f, 0.98953f), new(0.00234f, 0.01830f, -0.08441f, 0.99626f), new(-0.00145f, 0.01821f, -0.07593f, 0.99695f), new(0.00254f, 0.01830f, -0.08487f, 0.99622f) }),
            new(90003, true, new(0.02085f, -0.10865f, -0.21819f), new(0.01413f, 0.00108f, -0.01728f), new(0.01557f, -0.01396f, -0.00567f, 0.99977f), new Quaternion[] { new(0.00063f, 0.01189f, -0.04765f, 0.99879f), new(-0.01415f, 0.01133f, 0.01433f, 0.99973f), new(-0.02177f, 0.01102f, 0.04631f, 0.99863f), new(-0.02711f, 0.05961f, 0.07319f, 0.99517f), new(-0.04077f, 0.10790f, 0.17422f, 0.97793f), new(-0.04096f, 0.10858f, 0.17565f, 0.97759f), new(-0.02121f, 0.03858f, 0.08776f, 0.99517f), new(-0.04256f, 0.07865f, 0.18656f, 0.97837f), new(-0.04504f, 0.08332f, 0.19807f, 0.97560f), new(-0.01751f, 0.03719f, 0.06535f, 0.99702f), new(-0.03438f, 0.07203f, 0.12345f, 0.98914f), new(-0.03364f, 0.07050f, 0.12090f, 0.98959f), new(-0.03455f, 0.03379f, -0.08467f, 0.99524f), new(-0.01844f, 0.03278f, -0.12219f, 0.99179f), new(-0.00295f, 0.03177f, -0.15804f, 0.98692f) }),
            new(90004, true, new(0.02084f, -0.10865f, -0.21820f), new(0.00728f, 0.00321f, -0.00165f), new(0.00754f, 0.00546f, 0.02553f, 0.99963f), new Quaternion[] { new(-0.00033f, 0.01139f, -0.04177f, 0.99906f), new(-0.01478f, 0.01082f, 0.01869f, 0.99966f), new(-0.03842f, 0.00978f, 0.11799f, 0.99222f), new(-0.03558f, 0.08070f, 0.09709f, 0.99136f), new(-0.05389f, 0.15181f, 0.24483f, 0.95609f), new(-0.05529f, 0.15734f, 0.25640f, 0.95208f), new(-0.01551f, 0.02788f, 0.06158f, 0.99759f), new(-0.03859f, 0.07119f, 0.16833f, 0.98240f), new(-0.04227f, 0.07811f, 0.18539f, 0.97864f), new(-0.02060f, 0.03946f, 0.04892f, 0.99781f), new(-0.04320f, 0.08885f, 0.13021f, 0.98655f), new(-0.04653f, 0.09614f, 0.14222f, 0.98406f), new(-0.05693f, 0.03315f, -0.02193f, 0.99759f), new(-0.03195f, 0.03196f, -0.08037f, 0.99574f), new(-0.01657f, 0.03117f, -0.11606f, 0.99261f) }),
            new(90005, true, new(0.05147f, -0.10865f, -0.20544f), new(-0.00037f, 0.00729f, -0.00321f), new(0.03626f, 0.03748f, 0.02494f, 0.99833f), new Quaternion[] { new(-0.00730f, 0.01105f, -0.01231f, 0.99984f), new(-0.00983f, 0.01094f, -0.00173f, 0.99989f), new(-0.01034f, 0.01092f, 0.00038f, 0.99989f), new(-0.01273f, 0.03899f, 0.09258f, 0.99486f), new(-0.02349f, 0.06888f, 0.15749f, 0.98484f), new(-0.02312f, 0.06785f, 0.15527f, 0.98527f), new(-0.02454f, 0.04479f, 0.10241f, 0.99343f), new(-0.04468f, 0.08265f, 0.19572f, 0.97615f), new(-0.04210f, 0.07781f, 0.18378f, 0.97898f), new(-0.02201f, 0.04828f, 0.09718f, 0.99385f), new(-0.04056f, 0.08526f, 0.15932f, 0.98270f), new(-0.03250f, 0.06918f, 0.13232f, 0.98826f), new(0.13918f, -0.03149f, -0.07469f, 0.98694f), new(0.08795f, -0.04675f, 0.02420f, 0.99473f), new(0.08106f, -0.04873f, 0.03732f, 0.99482f) }),
            new(90006, true, new(0.02084f, -0.10865f, -0.21820f), new(0.00671f, -0.02464f, 0.01703f), new(-0.03524f, 0.02904f, -0.01148f, 0.99889f), new Quaternion[] { new(-0.01726f, 0.03211f, -0.05871f, 0.99761f), new(-0.02635f, 0.03258f, -0.01684f, 0.99898f), new(-0.03098f, 0.03280f, 0.00458f, 0.99897f), new(-0.00303f, 0.01200f, 0.03393f, 0.99935f), new(-0.02216f, 0.06519f, 0.14946f, 0.98637f), new(-0.02388f, 0.06995f, 0.15979f, 0.98438f), new(-0.00434f, 0.00797f, 0.01956f, 0.99977f), new(-0.03038f, 0.05593f, 0.13831f, 0.98834f), new(-0.03579f, 0.06589f, 0.16298f, 0.98378f), new(0.00024f, 0.00081f, 0.00567f, 0.99998f), new(-0.02461f, 0.05200f, 0.09112f, 0.99418f), new(-0.02858f, 0.06019f, 0.10478f, 0.99226f), new(-0.04109f, 0.03069f, -0.04963f, 0.99745f), new(-0.01660f, 0.02971f, -0.10635f, 0.99375f), new(0.00111f, 0.02893f, -0.14703f, 0.98871f) }),
            new(90002, false, new(-0.04499f, -0.02866f, 0.05963f), new(-0.00435f, -0.00392f, 0.00982f), new(0.03656f, 0.07779f, 0.02990f, 0.99585f), new Quaternion[] { new(0.00066f, 0.01815f, 0.04321f, 0.99890f), new(0.01387f, -0.03809f, -0.15476f, 0.98712f), new(0.01264f, -0.03279f, -0.13611f, 0.99007f), new(-0.00180f, -0.00256f, 0.00015f, 1.00000f), new(-0.01707f, -0.03235f, -0.10010f, 0.99430f), new(-0.01347f, -0.02532f, -0.07644f, 0.99666f), new(-0.01871f, -0.02673f, -0.01982f, 0.99927f), new(-0.04533f, -0.06669f, -0.10844f, 0.99083f), new(-0.04234f, -0.06221f, -0.09848f, 0.99229f), new(-0.04970f, -0.04969f, -0.04718f, 0.99641f), new(-0.10695f, -0.09551f, -0.15261f, 0.97783f), new(-0.10782f, -0.09621f, -0.15421f, 0.97741f), new(0.11303f, 0.01707f, 0.02247f, 0.99319f), new(0.09955f, 0.02529f, 0.00828f, 0.99468f), new(0.13815f, 0.00163f, 0.04904f, 0.98919f) }),
            new(90003, false, new(-0.04498f, -0.02266f, 0.08762f), new(-0.00322f, -0.00468f, -0.00492f), new(-0.00011f, 0.02541f, 0.06208f, 0.99775f), new Quaternion[] { new(-0.02850f, -0.06322f, -0.02292f, 0.99733f), new(0.00824f, -0.14771f, -0.29245f, 0.94477f), new(-0.02445f, -0.07307f, -0.05359f, 0.99559f), new(-0.03091f, -0.05898f, -0.11934f, 0.99062f), new(-0.04084f, -0.08232f, -0.19542f, 0.97640f), new(-0.04818f, -0.09966f, -0.25225f, 0.96131f), new(-0.04781f, -0.06859f, -0.13213f, 0.98770f), new(-0.06496f, -0.09333f, -0.18779f, 0.97560f), new(-0.07757f, -0.11153f, -0.22879f, 0.96395f), new(-0.09653f, -0.08729f, -0.13312f, 0.98252f), new(-0.12248f, -0.10804f, -0.18112f, 0.96981f), new(-0.14126f, -0.12302f, -0.21595f, 0.95827f), new(-0.05455f, 0.08447f, -0.12178f, 0.98745f), new(0.09382f, -0.00017f, 0.03873f, 0.99484f), new(0.18128f, -0.05148f, 0.13504f, 0.97275f) }),
            new(90004, false, new(-0.04498f, -0.02266f, 0.07562f), new(0.00067f, -0.00323f, 0.00189f), new(0.02009f, 0.02338f, 0.02232f, 0.99928f), new Quaternion[] { new(-0.01900f, -0.02645f, 0.01290f, 0.99939f), new(-0.01946f, -0.02508f, 0.01732f, 0.99935f), new(-0.02518f, -0.00795f, 0.07278f, 0.99700f), new(0.00448f, 0.00722f, 0.01264f, 0.99988f), new(0.00307f, 0.00461f, 0.00372f, 0.99998f), new(0.00125f, 0.00126f, -0.00773f, 0.99997f), new(0.00747f, 0.01026f, 0.02181f, 0.99968f), new(0.00121f, 0.00166f, 0.00222f, 1.00000f), new(-0.00148f, -0.00203f, -0.00618f, 0.99998f), new(0.03093f, 0.02380f, 0.04606f, 0.99818f), new(-0.00452f, -0.00134f, -0.01455f, 0.99988f), new(-0.01645f, -0.00981f, -0.03493f, 0.99921f), new(0.05072f, -0.00618f, 0.03098f, 0.99821f), new(0.04757f, -0.00446f, 0.02740f, 0.99848f), new(0.03979f, -0.00023f, 0.01859f, 0.99903f) }),
            new(90005, false, new(-0.04724f, -0.03908f, -0.03015f), new(-0.00013f, 0.00788f, 0.00569f), new(-0.01880f, 0.01437f, 0.05836f, 0.99802f), new Quaternion[] { new(-0.02586f, -0.02488f, 0.01665f, 0.99922f), new(-0.01472f, -0.05707f, -0.08693f, 0.99447f), new(-0.00907f, -0.07292f, -0.13838f, 0.98765f), new(-0.00700f, -0.01373f, -0.04894f, 0.99868f), new(-0.00389f, -0.00780f, -0.02849f, 0.99956f), new(0.00642f, 0.01192f, 0.03951f, 0.99913f), new(-0.03403f, -0.04422f, -0.06859f, 0.99608f), new(-0.04483f, -0.05990f, -0.10429f, 0.99173f), new(-0.03286f, -0.04252f, -0.06473f, 0.99645f), new(-0.02273f, -0.00750f, -0.07866f, 0.99661f), new(-0.07477f, -0.04011f, -0.16508f, 0.98262f), new(-0.06119f, -0.03159f, -0.14257f, 0.98739f), new(-0.05156f, 0.06981f, -0.09749f, 0.99144f), new(0.04749f, -0.01076f, 0.02547f, 0.99849f), new(0.08816f, -0.04409f, 0.07626f, 0.99220f) }),
        };
        // リロードで弾倉をつかむ左手：弾倉から見た手首・指の骨の向き（手から見て）。Path：元の動きで手首が通る所（弾倉から見て）
        static readonly Mag[] Mags =
        {
            new(90002, new(-0.04596f, -0.18748f, -0.04713f), new(-0.14534f, -0.93343f, -0.31966f, 0.07345f), new Vector3[] { new(-0.04474f, -0.16803f, -0.06396f), new(-0.02080f, -0.20511f, -0.00137f), new(-0.05766f, -0.18618f, -0.03092f) }, new Quaternion[] { new(0.65182f, -0.68799f, 0.31795f, 0.02657f), new(0.99659f, -0.08076f, 0.00293f, 0.01639f), new(0.98130f, 0.16316f, -0.10109f, 0.01477f), new(0.78240f, -0.58242f, 0.16829f, 0.14252f), new(0.94999f, 0.23796f, -0.13830f, 0.14755f), new(0.89997f, 0.37825f, -0.17976f, 0.12110f), new(0.77604f, -0.61608f, 0.04265f, 0.12802f), new(0.95040f, 0.21444f, -0.18743f, 0.12499f), new(0.86112f, 0.38698f, -0.29392f, 0.14947f), new(0.85751f, -0.48552f, -0.00859f, 0.16990f), new(0.96046f, 0.01395f, -0.22028f, 0.16972f), new(0.87042f, 0.25501f, -0.39293f, 0.15151f), new(-0.33446f, 0.71336f, -0.16664f, 0.59285f), new(-0.55536f, 0.10804f, -0.48256f, 0.66860f), new(-0.45539f, -0.30801f, -0.56382f, 0.61632f) }),
            new(90003, new(-0.04324f, 0.05630f, 0.07774f), new(-0.53131f, -0.77876f, 0.24854f, 0.22243f), new Vector3[] {  }, new Quaternion[] { new(-0.91471f, 0.37565f, -0.14704f, 0.02380f), new(0.97643f, 0.20456f, -0.04124f, 0.05517f), new(0.93515f, 0.32926f, -0.12092f, 0.04962f), new(0.90297f, -0.39900f, 0.15837f, 0.01918f), new(0.87803f, 0.42541f, -0.18747f, 0.11379f), new(0.85536f, 0.47618f, -0.18005f, 0.09586f), new(0.88638f, -0.35045f, 0.12903f, 0.27360f), new(0.83170f, 0.34146f, -0.27986f, 0.33670f), new(0.76797f, 0.41491f, -0.34736f, 0.34265f), new(0.93290f, -0.11233f, -0.09464f, 0.32881f), new(0.90588f, 0.12215f, -0.22272f, 0.33891f), new(0.77146f, 0.38105f, -0.41846f, 0.29077f), new(-0.22482f, 0.81441f, -0.04055f, 0.53344f), new(-0.42938f, 0.51085f, 0.07763f, 0.74070f), new(-0.61134f, 0.44577f, -0.28188f, 0.58999f) }),
            new(90004, new(-0.05266f, -0.20901f, 0.00215f), new(-0.12746f, -0.93881f, -0.29848f, 0.11531f), new Vector3[] { new(-0.04393f, -0.17110f, -0.06146f), new(-0.01869f, -0.21060f, -0.00092f), new(-0.05471f, -0.18744f, -0.02783f), new(-0.04206f, -0.18845f, 0.03489f) }, new Quaternion[] { new(-0.70892f, 0.67160f, -0.15002f, 0.15453f), new(-0.94959f, 0.24838f, -0.10792f, 0.15792f), new(-0.98375f, 0.06695f, -0.04352f, 0.16079f), new(-0.73580f, 0.67054f, -0.06932f, 0.06456f), new(-0.99701f, 0.03230f, 0.00895f, 0.06964f), new(-0.98804f, -0.13091f, 0.01465f, 0.08010f), new(-0.81859f, 0.56195f, -0.01335f, 0.11805f), new(-0.99861f, 0.00980f, 0.01107f, 0.05059f), new(-0.98862f, -0.12358f, 0.08377f, 0.01871f), new(-0.84076f, 0.53886f, 0.01699f, 0.04977f), new(-0.95088f, 0.30389f, 0.04650f, 0.03632f), new(-0.96025f, -0.18398f, 0.20598f, 0.04044f), new(-0.47084f, 0.39861f, -0.16451f, 0.76965f), new(-0.46904f, 0.28515f, -0.18988f, 0.81403f), new(-0.39447f, 0.51115f, -0.21410f, 0.73300f) }),
        };

        // UNP45 の人差し指：リロード中は元の動きで指の形が大きく変わり、構え用の差を足すと機関部に 15mm 入った → 構えの形から離れたら、引き金に掛けた形に置く（手から見た、直す前の構えの骨の向き）
        static readonly Quaternion[] UnpIndex = { new(0.09008f, 0.36066f, 0.63673f, 0.67556f), new(-0.12657f, 0.06500f, 0.37568f, 0.91576f), new(-0.11369f, -0.04222f, 0.01562f, 0.99250f) }; static readonly string[] IndexBones = { "Right_IndexProximal", "index_02_r", "index_03_r" };
        static readonly Transform[] _ib = new Transform[3]; static IntPtr _ibOf;
        static void KeepIndex(Fix x, Quaternion r0, Quaternion r1, float k)
        {
            if (_ibOf != _of) { _ibOf = _of; for (int i = 0; i < 3; i++) _ib[i] = _r[i].Find(IndexBones[i]); }
            if (_ib[0] == null || _ib[1] == null || _ib[2] == null) return; float far = 0f; var back = Quaternion.Inverse(r0);
            for (int i = 0; i < 3; i++) far = Mathf.Max(far, Quaternion.Angle(back * _old[i] * _ib[i].localRotation, UnpIndex[i]));
            float m = Mathf.SmoothStep(0f, 1f, (far - 15f) / 25f); FarForTest = far; if (m < 0.001f) return;
            for (int i = 0; i < 3; i++) { var want = r1 * x.F[i] * UnpIndex[i] * Quaternion.Inverse(_ib[i].localRotation); _r[i].rotation = Quaternion.Slerp(r1 * Quaternion.Slerp(Quaternion.identity, x.F[i], k) * back * _old[i], Quaternion.Slerp(r1 * back * _old[i], want, k), m); }
        }
        public static float FarForTest;
        static readonly string[] Names = { "Index", "Middle", "Ring", "Pinky", "Thumb" }, Parts = { "Proximal", "Intermediate", "Distal" };
        static Transform[] _all, _r, _l; static Quaternion[] _orig, _last; static IntPtr _of; static bool _have; static readonly Quaternion[] _old = new Quaternion[15];
        static IntPtr _magOf; static Transform _mag;
        public static bool RawLeftForTest;   // テストだけ：左手を直さない元の動きを記録する
        public static float RightForTest, LeftForTest, MagForTest;
        static Transform[] Joints(Hands.Arm a, string s)
        {
            var o = new Transform[15]; for (int i = 0; i < 15; i++) { string n = s + Names[i / 3] + Parts[i % 3]; foreach (var t in a.Fingers) if (t.name == n) { o[i] = t; break; } }
            return o;
        }
        static bool Bones()
        {
            if (_of == Hands.Right.Hand.Pointer && _all != null) return true;
            _r = Joints(Hands.Right, "Right_"); _l = Joints(Hands.Left, "Left_"); if (_r.Any(x => x == null) || _l.Any(x => x == null)) { _all = null; return false; }
            _all = new[] { Hands.Right.Up, Hands.Right.Low, Hands.Right.Hand, Hands.Left.Up, Hands.Left.Low, Hands.Left.Hand }.Concat(_r).Concat(_l).ToArray(); _orig = new Quaternion[_all.Length]; _last = new Quaternion[_all.Length]; _have = false; _of = Hands.Right.Hand.Pointer; return true;
        }
        // ゲームが書き直していない骨は、前のコマで直す前の形に戻してから始める（重ね掛けの防止）
        //   比べるのは完全に同じ値かどうか。Unity の == は 0.16 度までの差を同じと見なすので、呼吸で少し動いた腕が 1 コマ前の形に戻され、構えの左手が小刻みに震えた（ユーザー指摘 2026-12-24）
        public static bool RoughForTest;
        internal static bool Same(Quaternion a, Quaternion b) => RoughForTest ? a == b : a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
        public static void Begin()
        {
            if (!Bones()) return;
            for (int i = 0; i < _all.Length; i++) { var q = _all[i].localRotation; if (_have && Same(q, _last[i])) _all[i].localRotation = _orig[i]; else _orig[i] = q; }
        }
        // ゲームが腕を決める前に、前のコマで直した形を元へ戻す（ゲームの腕の計算は今の形から始まるので、直した形が混ざると手がときどき 0.3〜0.5mm 跳ねた）
        public static void Undo()
        {
            if (!_have || _all == null || RoughForTest || Hands.Right.Hand == null || _of != Hands.Right.Hand.Pointer) return;
            for (int i = 0; i < _all.Length; i++) if (Same(_all[i].localRotation, _last[i])) _all[i].localRotation = _orig[i];
        }
        public static void End() { if (_all == null) return; for (int i = 0; i < _all.Length; i++) _last[i] = _all[i].localRotation; _have = true; }

        static float Near(float d, float r) => 1f - Mathf.SmoothStep(0f, 1f, (d - 0.012f) / r);
        public static void Hold(DemoWeapon w, int id)
        {
            RightForTest = LeftForTest = 0f; if (_all == null) return; var root = w.transform;
            foreach (var x in Holds)
            {
                if (x.Id != id || RawLeftForTest && !x.Right) continue; var arm = x.Right ? Hands.Right : Hands.Left; var h = arm.Hand; float k = Near((root.InverseTransformPoint(h.position) - x.At).magnitude, 0.05f); if (k < 0.001f) continue;
                if (!x.Right && (root.Find("FPC_vgrip") != null || root.Find("FPC_agrip") != null)) continue;   // グリップを付けたときの左手は別の持ち方
                var j = x.Right ? _r : _l; for (int i = 0; i < 15; i++) _old[i] = j[i].rotation;
                var g = root.rotation; var r0 = h.rotation; var r1 = g * Quaternion.Slerp(Quaternion.identity, x.Turn, k) * Quaternion.Inverse(g) * r0;
                Hands.Reach(arm, h.position + g * (x.Move * k), r1); var back = Quaternion.Inverse(r0);
                for (int i = 0; i < 15; i++) j[i].rotation = r1 * Quaternion.Slerp(Quaternion.identity, x.F[i], k) * back * _old[i];
                if (x.Right && id == 90001) KeepIndex(x, r0, r1, k);
                if (x.Right) RightForTest = k; else LeftForTest = k;
            }
        }
        // 離す・つかむ途中：指を開き、手首を弾倉から逃がす（そのまま混ぜると、指が弾倉を 10〜12mm 通り抜けていた。research/rh/rel3.py で決めた値）
        public const float Reach = 0.08f;
        static (float finger, float thumb, Vector3 push) Loose(int id) => id switch
        {
            90001 => (60.0f, 55.0f, new(-0.0132f, 0.0230f, 0.0000f)),
            90002 => (60.0f, 60.0f, new(-0.0045f, -0.0145f, 0.0112f)),
            90004 => (7.0f, 5.0f, new(-0.0398f, -0.0053f, 0.0009f)),
            _ => (0f, 0f, Vector3.zero),
        };
        internal static void Blend(int id, Transform mag, Vector3 p, Quaternion r, Quaternion[] fs, float n)
        {
            var h = Hands.Left.Hand; var elbow = Hands.Left.Low.position; for (int i = 0; i < 15; i++) _old[i] = UnpHand._bones[i].rotation;
            var (fg, th, push) = Loose(id); float b = Mathf.SmoothStep(0f, 1f, n / 0.22f) * Mathf.SmoothStep(0f, 1f, (1f - n) / 0.22f);
            Hands.Reach(Hands.Left, Vector3.Lerp(h.position, mag.TransformPoint(p), n) + mag.rotation * (push * b), Quaternion.Slerp(h.rotation, mag.rotation * r, n), elbow);
            for (int i = 0; i < 15; i++)
            {
                var o = UnpHand._bones[i]; int f = i / 3, j = i % 3; var q = Quaternion.Slerp(_old[i], h.rotation * fs[i], n); float c = -(f == 4 ? th : fg) * b * (j == 0 ? 0.5f : j == 1 ? 1f : 1.3f);
                if (Mathf.Abs(c) > 0.01f) { var d = fs[f * 3 + 2] * Quaternion.Inverse(fs[f * 3]); if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w); q = h.rotation * Quaternion.AngleAxis(c, new Vector3(d.x, d.y, d.z).normalized) * Quaternion.Inverse(h.rotation) * q; }
                o.parent.rotation = q * Quaternion.Inverse(o.localRotation);
            }
        }
        static void Take(Mag m, Transform mag, float n) { Blend(m.Id, mag, m.P, m.R, m.F, n); MagForTest = n; }
        // Vityag・SG 552：手首が弾倉のそばを通っている間だけ
        public static void Reload(DemoWeapon w, int id)
        {
            MagForTest = 0f; if (_all == null || RawLeftForTest) return; var m = Mags.FirstOrDefault(x => x.Id == id); if (m == null || m.Path.Length == 0) return;
            if (_magOf != w.Pointer || _mag == null || !_mag.IsChildOf(w.transform)) { _magOf = w.Pointer; string n = id == 90002 ? "Vityag_mag" : "SG552_mag"; _mag = w.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n); }
            if (_mag == null || !UnpHand.Bones(Hands.Left.Hand)) return; var p = _mag.InverseTransformPoint(Hands.Left.Hand.position); float d = 9f;
            for (int i = 0; i + 1 < m.Path.Length; i++) { Vector3 a = m.Path[i], ab = m.Path[i + 1] - a; d = Mathf.Min(d, (p - a - ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude))).magnitude); }
            float k = Near(d, Reach); if (k >= 0.001f) Take(m, _mag, k);
        }
        // AR75：弾倉を持っている時刻だけ（重みは呼ぶ側）
        public static void Ar75Mag(Transform mag, float k) { MagForTest = k; if (k < 0.001f || mag == null || _all == null || !UnpHand.Bones(Hands.Left.Hand)) return; Take(Mags.First(x => x.Id == 90003), mag, k); }
    }
}
