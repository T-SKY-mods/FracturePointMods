using System.Collections.Generic;
namespace FPMall
{
    // tools/game_density.py --emit が作る（本編の平均。big・small・ceil＝/10m²、wall＝/壁10m）。手で直さない
    public static class DensityTargets
    {
        public static readonly Dictionary<string, (float b, float s, float w, float c)> T = new()
        {
            { "Atrium_Collapsed", (0.916f, 0.973f, 2.063f, 0.000f) },   // role
            { "Atrium_Collapsed:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Atrium_Collapsed:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // role
            { "Atrium_Collapsed:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.2
            { "Atrium_Collapsed:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Atrium_Skylight", (0.916f, 0.973f, 2.063f, 0.086f) },   // role
            { "Atrium_Skylight:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Atrium_Skylight:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.05
            { "Atrium_Skylight:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.2
            { "Atrium_Skylight:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Back_Dock", (2.045f, 2.231f, 0.932f, 2.005f) },   // Parking_EndOfFloor
            { "Back_Hall", (1.685f, 0.695f, 1.698f, 5.616f) },   // Corridor_Straight
            { "Back_Locker", (3.209f, 1.224f, 0.902f, 2.636f) },   // Office_CHill
            { "Back_Machine", (3.663f, 2.433f, 1.547f, 2.585f) },   // role
            { "Back_Machine:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 1.0
            { "Back_Machine:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 1.5
            { "Back_Machine:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.5
            { "Back_Machine:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 1.5
            { "Back_Security", (7.429f, 9.739f, 1.070f, 0.406f) },   // Room_Security
            { "Back_Stairs", (1.685f, 0.695f, 1.698f, 5.616f) },   // Corridor_Straight
            { "Back_Storage", (8.260f, 7.014f, 0.006f, 0.000f) },   // Room_Storage
            { "Back_Toilet", (2.036f, 1.369f, 2.176f, 0.000f) },   // Room_Toilet
            { "Border_Hoarding", (1.453f, 1.748f, 0.034f, 0.708f) },   // Office_Medium_Construction_cor
            { "Border_Sheeting", (1.453f, 1.748f, 0.034f, 0.708f) },   // Office_Medium_Construction_cor
            { "Border_Shutter", (1.453f, 1.748f, 0.034f, 0.708f) },   // Office_Medium_Construction_cor
            { "Border_StaffDoor", (1.453f, 1.748f, 0.034f, 0.708f) },   // Office_Medium_Construction_cor
            { "Mall_Corner", (1.282f, 1.217f, 2.063f, 0.517f) },   // role
            { "Mall_Corner:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.35
            { "Mall_Corner:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Mall_Corner:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Mall_Corner:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Mall_FoodHall", (2.198f, 1.947f, 2.063f, 0.345f) },   // role
            { "Mall_FoodHall:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Mall_FoodHall:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.2
            { "Mall_FoodHall:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Mall_FoodHall:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Mall_Long", (1.282f, 1.217f, 2.063f, 0.517f) },   // role
            { "Mall_Long:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.35
            { "Mall_Long:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Mall_Long:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Mall_Long:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Mall_Plaza", (1.465f, 1.460f, 2.063f, 0.345f) },   // role
            { "Mall_Plaza:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Mall_Plaza:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.2
            { "Mall_Plaza:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Mall_Plaza:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Mall_Straight", (1.282f, 1.217f, 2.063f, 0.517f) },   // role
            { "Mall_Straight:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.35
            { "Mall_Straight:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Mall_Straight:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Mall_Straight:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Mall_Tee", (1.282f, 1.217f, 2.063f, 0.517f) },   // role
            { "Mall_Tee:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.35
            { "Mall_Tee:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Mall_Tee:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.25
            { "Mall_Tee:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 2.0
            { "Shop_Apparel", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Apparel:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Apparel:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Apparel:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Apparel:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_Bank", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Bank:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Bank:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Bank:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Bank:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_Electronics", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Electronics:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Electronics:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Electronics:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Electronics:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_FoodCourt", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_FoodCourt:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_FoodCourt:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_FoodCourt:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_FoodCourt:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_Grocery", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Grocery:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Grocery:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Grocery:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Grocery:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_Outdoor", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Outdoor:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Outdoor:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Outdoor:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Outdoor:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Shop_Pharmacy", (2.198f, 1.947f, 4.126f, 0.517f) },   // role
            { "Shop_Pharmacy:big10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.6
            { "Shop_Pharmacy:ceil10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.3
            { "Shop_Pharmacy:small10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 0.4
            { "Shop_Pharmacy:wall10", (3.663f, 4.867f, 1.032f, 1.723f) },   // 4.0
            { "Start_Lobby", (3.342f, 2.965f, 0.791f, 2.292f) },   // Parking_Reception
            { "Start_Service", (2.499f, 4.500f, 0.710f, 1.988f) },   // Office_EndOfFloor
            { "Works_Demolition", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_FrameFloor", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_Gutted", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_Materials", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_Partition", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_ScaffoldVoid", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_SiteOffice", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
            { "Works_StripFloor", (1.401f, 2.168f, 0.015f, 0.247f) },   // Office_Medium_Construction
        };
    }
}
