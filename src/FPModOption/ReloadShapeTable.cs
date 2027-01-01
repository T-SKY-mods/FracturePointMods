using System.Collections.Generic;
namespace FPModOption
{
    // tools/reload_table.py が作る。手で編集しない。並びは ReloadShape.Measure の順
    public static class ReloadShapeTable
    {
        public static readonly Dictionary<int, float[]> Of = new()
        {
            [0] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // AK-74：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / reload ak testable / W_AK12_ReloadEmpty
            [1] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // SP-229：с завода 2 / Skeleton_TNEW / test_reload / W_Mk23Mod0_ReloadEmpty
            [2] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // AK-12：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_polymer_mag / W_AK12_ReloadEmpty
            [3] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // QBZ 191：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_polymer_mag / W_AK12_ReloadEmpty
            [4] = new[] { 4.4667f, 0f, 4.45f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // AKMS：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / old_akwaw / W_AK12_ReloadEmpty
            [5] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // Eagle .50：с завода 2 / Skeleton_TNEW / reload 1911 / W_Mk23Mod0_ReloadEmpty
            [6] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // TT：с завода 2 / Skeleton_TNEW / reload 1911 / W_Mk23Mod0_ReloadEmpty
            [7] = new[] { 2.8f, 2.7333f, 3.7867f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // Model 92：с завода 2 / Skeleton_TNEW / p99_reload / W_Mk23Mod0_ReloadEmpty
            [8] = new[] { 2.8f, 2.7333f, 3.64f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // GR-21：с завода 2 / Skeleton_TNEW / reload hi point / W_Mk23Mod0_ReloadEmpty
            [9] = new[] { 2.8f, 2.7333f, 3.7867f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // SP-320：с завода 2 / Skeleton_TNEW / p99_reload / W_Mk23Mod0_ReloadEmpty
            [10] = new[] { 2.85f, 0f, 4.8833f, 3.7041f, 2.0167f, 0f, 0.1816f, 0.1713f, 0.0614f, 0.02f, 0f, 0f, 0f },   // M16：C_Mk18_ReloadEmpty / C_Mk18_ReloadEmpty / ar15_reload / A_W_Mk18_Reload_Empty
            [11] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // AKSU：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_polymer_mag / W_AK12_ReloadEmpty
            [12] = new[] { 4.4667f, 0f, 4.45f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // AKM：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / old_akwaw / W_AK12_ReloadEmpty
            [13] = new[] { 2.8f, 2.7333f, 3.7867f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0062f, 0.0062f, 0.0062f },   // G-18C Auto：с завода 2 / Skeleton_TNEW / p99_reload / W_Mk23Mod0_ReloadEmpty
            [14] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // VAL：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_reload / W_AK12_ReloadEmpty
            [15] = new[] { 2.85f, 0f, 4.7103f, 3.7041f, 2.0167f, 0f, 0.1816f, 0.1713f, 0.0614f, 0.02f, 0f, 0f, 0f },   // Tactic R-15：C_Mk18_ReloadEmpty / C_Mk18_ReloadEmpty / m4_reload / A_W_Mk18_Reload_Empty
            [16] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // ACE-31：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_reload / W_AK12_ReloadEmpty
            [17] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // Swiss 751：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_polymer_mag / W_AK12_ReloadEmpty
            [18] = new[] { 4.4667f, 0f, 4.45f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // Hunter-32：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / old_ak_polymer_mag / W_AK12_ReloadEmpty
            [19] = new[] { 4.4667f, 0f, 4.45f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // Hunter-12：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / old_ak_polymer_mag / W_AK12_ReloadEmpty
            [20] = new[] { 2.85f, 0f, 4.8833f, 3.7041f, 2.0167f, 0f, 0.1816f, 0.1713f, 0.0614f, 0.02f, 0f, 0f, 0f },   // Type 89：C_Mk18_ReloadEmpty / C_Mk18_ReloadEmpty / ar15_reload / A_W_Mk18_Reload_Empty
            [21] = new[] { 2.85f, 0f, 4.7103f, 3.7041f, 2.0167f, 0f, 0.1816f, 0.1713f, 0.0614f, 0.02f, 0f, 0f, 0f },   // ER-15S：C_Mk18_ReloadEmpty / C_Mk18_ReloadEmpty / m4_reload / A_W_Mk18_Reload_Empty
            [22] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // J-941：с завода 2 / Skeleton_TNEW / reload sig 2 / W_Mk23Mod0_ReloadEmpty
            [23] = new[] { 2.8f, 2.7333f, 3.7867f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0061f, 0.0061f, 0.0061f },   // Compact CV-1：с завода 2 / Skeleton_TNEW / p99_reload / W_micro_ReloadEmpty
            [24] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // GSH：с завода 2 / Skeleton_TNEW / reload 1911 / W_Mk23Mod0_ReloadEmpty
            [25] = new[] { 2.8f, 2.7333f, 3.8009f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // 1911 Works：с завода 2 / Skeleton_TNEW / reload 1911 / W_Mk23Mod0_ReloadEmpty
            [26] = new[] { 4.4667f, 0f, 4.2596f, 4.8804f, 4.5f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // RPG：C_AK12_ReloadEmpty / C_AK12_ReloadEmpty / ak_reload / W_AK12_ReloadEmpty
            [27] = new[] { 4.4667f, 0f, 5.1605f, 5.9f, 8.9667f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // MPS-5：reload / reload / MP5 / weaponReload + W_AK12_ReloadEmpty
            [28] = new[] { 4.4667f, 0f, 5.1605f, 5.7f, 8.9667f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // Viper M5A3：reload / reload / MP5 / weaponReload + W_AK12_ReloadEmpty
            [29] = new[] { 4.4667f, 0f, 5.1605f, 5.9f, 8.9667f, 0f, 0.2136f, 0.0877f, 0.0044f, 0f, 0.038f, 0f, 0f },   // "Beater" MPS-5 ：reload / reload / MP5 / weaponReload + W_AK12_ReloadEmpty
            [30] = new[] { 6.1667f, 6.3f, 6.39f, 20.3333f, 21.4333f, 3.2133f, 4.4764f, 5.2899f, 5.0932f, 4.5193f, 3.8186f, 3.6478f, 3.4947f },   // PK-Prime：PKP Reload Hands / PKP Reload Empty Hands / reload default / weaponReload + PKP Reload Empty Weapon + PKP Reload Weapon + W_AK12_ReloadEmpty
            [31] = new[] { 2.8833f, 0f, 3.197f, 7f, 11.85f, 0.0252f, 0.5217f, 0.8142f, 0.7064f, 0.6967f, 0.7408f, 0.7155f, 0.6555f },   // Double-12：reload double / reload double / reload / weaponReload + reload double end + W_AK12_ReloadEmpty
            [32] = new[] { 4.0833f, 0f, 4.4973f, 7f, 4.0833f, 0.1818f, 0.3721f, 0.2699f, 0.273f, 0.3028f, 0.3483f, 0.4675f, 0.0209f },   // MP-9C：Skeleton|Action / Skeleton|Action / mp9 reload / WeaponRig|Action.001
            [33] = new[] { 3.96f, 0f, 4.1736f, 7f, 3.96f, 0.2035f, 0.2674f, 0.2669f, 0.2265f, 0.0396f, 0.0209f, 0.0436f, 0.0315f },   // PP-41：Skeleton|Action / Skeleton|Action / ppsh-reload / Armature|Action.001
            [34] = new[] { 3.0667f, 0f, 3.56f, 7f, 3.0667f, 0.0518f, 0.1217f, 0.1859f, 0.0699f, 0.0737f, 0.0531f, 0.0359f, 0.0333f },   // PD-90：Skeleton|Action / Skeleton|Action / P90 reload12 / Armature|Action.001
            [35] = new[] { 4.0333f, 0f, 4.0026f, 12.0667f, 4.0333f, 0.1372f, 0.2785f, 0.1268f, 0.1632f, 0.0337f, 0.2519f, 0.0464f, 0.0198f },   // SR-20S：Scene / Scene / bolt action / SR20 Magazine Reload
            [36] = new[] { 2.85f, 0f, 4.8833f, 3.7041f, 2.0167f, 0f, 0.1816f, 0.1713f, 0.0614f, 0.02f, 0f, 0f, 0f },   // M16 Tactical：C_Mk18_ReloadEmpty / C_Mk18_ReloadEmpty / ar15_reload / A_W_Mk18_Reload_Empty
            [37] = new[] { 2.8f, 2.7333f, 3.7867f, 3.9028f, 3.0667f, 0f, 0.0832f, 0.025f, 0f, 0f, 0.0006f, 0.0006f, 0.0006f },   // F-57：с завода 2 / Skeleton_TNEW / p99_reload / W_Mk23Mod0_ReloadEmpty
        };
    }
}
