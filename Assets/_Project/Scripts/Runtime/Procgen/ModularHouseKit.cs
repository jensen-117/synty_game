using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// The modular house pieces (POLYGON Town SM_Bld_House_*) used to assemble enterable single-storey houses.
    /// Lives in our folder and references third-party prefabs that are imported locally (never committed).
    /// "Auto-fill from POLYGON Town" on the prefab set fills this in.
    ///
    /// Piece conventions, measured from Town v1.9.3 and its Demo scene (all on a 2.5 m grid):
    ///  - Walls span from their pivot 2.5 m along local -X; local +Z is the outside face; foundation hangs below y = 0.
    ///  - Window inserts and door leaves share the pivot and rotation of their wall.
    ///  - Floor and ceiling tiles cover [x-2.5, x] x [z-2.5, z] from their pivot.
    ///  - Corner posts go on each outside corner with the rotation of the wall whose pivot is there.
    ///  - Single-storey hip roof (3 cells deep): a gutter piece on every edge cell, a hip corner on each
    ///    corner cell, and a ridge cap (+3 m) on each middle cell; the ridge's end caps close the hips.
    /// </summary>
    [CreateAssetMenu(menuName = "SyntyGame/Modular House Kit", fileName = "ModularHouseKit")]
    public class ModularHouseKit : ScriptableObject
    {
        [Header("Outside walls (one style per house; index matches across the three lists)")]
        [Tooltip("SM_Bld_House_ExteriorWall_GroundFloor_01..03")]
        public GameObject[] exteriorWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_ExteriorWall_GroundFloor_Window_01..03")]
        public GameObject[] exteriorWindowWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_ExteriorWall_GroundFloor_Door_01..03")]
        public GameObject[] exteriorDoorWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_ExteriorWall_GroundFloor_Corner_01")]
        public GameObject exteriorCorner;
        [Tooltip("Window inserts, SM_Bld_House_Window_01..05 (one kind per house).")]
        public GameObject[] windows = new GameObject[0];
        [Tooltip("Front/back door leaves with frame, SM_Bld_House_Door_01..03.")]
        public GameObject[] doors = new GameObject[0];

        [Header("Inside")]
        [Tooltip("SM_Bld_House_Interior_Floor_01")]
        public GameObject floor;
        [Tooltip("SM_Bld_House_Interior_Ceiling_01")]
        public GameObject ceiling;
        [Tooltip("SM_Bld_House_InteriorWall_01..03 (picked per room pair).")]
        public GameObject[] interiorWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_InteriorWall_Door_01 (wall with a door leaf child).")]
        public GameObject interiorDoorWall;
        [Tooltip("SM_Bld_House_InteriorWall_Corner_01, a 0.2 m post that fills the outer corner where two walls meet in an L.")]
        public GameObject interiorCorner;
        [Tooltip("SM_Bld_House_InteriorWall_Cap_01, the 0.26 m end piece on a wall that stops in the open (the stair's back wall).")]
        public GameObject interiorWallCap;

        [Header("Roof")]
        [Tooltip("SM_Bld_House_Roof_Angled_Gutter_01")]
        public GameObject roofGutter;
        [Tooltip("SM_Bld_House_Roof_End_03 (hip corner)")]
        public GameObject roofHipCorner;
        [Tooltip("SM_Bld_House_Roof_Angled_Cap_Short_02 (ridge end, closes the hip)")]
        public GameObject roofRidgeEnd;
        [Tooltip("SM_Bld_House_Roof_Angled_Cap_Short_01 (ridge middle)")]
        public GameObject roofRidgeMiddle;
        [Tooltip("SM_Bld_House_Roof_Angled_Corner_01 (valley over the inside corner of an L-shaped house)")]
        public GameObject roofValley;
        [Tooltip("Height of the ridge pieces above the walls' base.")]
        public float ridgeHeight = 3f;

        [Header("Upper floor (two-storey houses)")]
        [Tooltip("SM_Bld_House_ExteriorWall_UpperFloor_01..03 (index matches the ground floor wall style)")]
        public GameObject[] upperWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_ExteriorWall_UpperFloor_Window_01..03")]
        public GameObject[] upperWindowWalls = new GameObject[0];
        [Tooltip("SM_Bld_House_ExteriorWall_UpperFloor_Corner_01")]
        public GameObject upperCorner;
        [Tooltip("SM_Bld_House_Interior_Stairs_01 (straight run, 3 m up over 4 m)")]
        public GameObject stairs;
        [Tooltip("SM_Bld_House_Interior_StairsRail_Left_01 / Right_01. Right_01 tops out ~0.28 m too high, so the builder mirrors Left_01 for both sides and only falls back to Right_01 if Left is missing")]
        public GameObject stairRailLeft, stairRailRight;
        [Tooltip("SM_Bld_House_Interior_Rail_01 (rail round the stair well upstairs)")]
        public GameObject landingRail;
        [Tooltip("SM_Bld_House_Interior_Rail_04 (0.97 m rail across the open floor beside the stair top)")]
        public GameObject landingRailShort;
        [Tooltip("SM_Bld_House_Interior_Rail_02 (newel at the stair's top corner)")]
        public GameObject landingRailEnd;
        [Tooltip("SM_Bld_House_Interior_StairsRail_Post_01 (post where landing rails meet)")]
        public GameObject railPost;
        [Tooltip("SM_Bld_House_InteriorWall_UpperFloorFiller_01 (strip covering the gap between storeys round the stair well)")]
        public GameObject floorFiller;

        [Header("Exterior & roof palettes (Town atlas variants; empty = prefab default)")]
        [Tooltip("Clapboard, stone and stucco PolygonTown_* atlas variants swapped onto exterior walls & porch.")]
        public Material[] exteriorPalettes = new Material[0];
        [Tooltip("Standing-seam metal, slate and shingle PolygonTown_* atlas variants swapped onto roofs.")]
        public Material[] roofPalettes = new Material[0];

        [Header("Interior wall finishes (per-room; mixes Town paint atlases + procedural wallpaper & tile)")]
        [Tooltip("Synty PolygonTown_* solid-color wainscoted paint palettes for living rooms, halls, dens and bedrooms.")]
        public Material[] interiorPaintPalettes = new Material[0];
        [Tooltip("Stylized procedural wallpaper materials (stripes, damask) for bedrooms, living rooms and dens.")]
        public Material[] interiorWallpaperPalettes = new Material[0];
        [Tooltip("Stylized ceramic tile materials for kitchens.")]
        public Material[] kitchenWallTiles = new Material[0];
        [Tooltip("Stylized ceramic tile materials for bathrooms.")]
        public Material[] bathroomWallTiles = new Material[0];
        [Tooltip("Unfinished drywall/concrete material for attached garages.")]
        public Material garageWallMaterial;
        [Tooltip("Crisp white trim material (PolygonTown_01_A) kept on interior door casings when wall faces are split.")]
        public Material interiorTrimMaterial;

        [Header("Floor materials (Town atlas variants on the same floor tile; empty = default)")]
        [Tooltip("Town demo bathroom: PolygonTown_04_B; kitchen: PolygonTown_01_B")]
        public Material bathroomFloor;
        public Material kitchenFloor;
        [Tooltip("Wood boards for living rooms, dens, halls and mud rooms (Generic_Wood through the Synty triplanar shader). Empty: the default carpet tile.")]
        public Material woodFloor;
        [Tooltip("Upper floor level above the ground floor.")]
        public float storeyHeight = 3f;

        [Header("Porch")]
        [Tooltip("SM_Bld_House_Deck_01")] public GameObject deck;
        [Tooltip("SM_Bld_House_Deck_End_01")] public GameObject deckEnd;
        [Tooltip("SM_Bld_House_Deck_Post_01")] public GameObject deckPost;
        [Tooltip("SM_Bld_House_Deck_Rail_01")] public GameObject deckRail;
        [Tooltip("SM_Bld_House_Deck_Rail_End_01")] public GameObject deckRailEnd;
        [Tooltip("SM_Bld_House_Deck_Roof_01")] public GameObject deckRoof;
        [Tooltip("SM_Bld_House_Deck_Roof_End_01")] public GameObject deckRoofEnd;

        [Header("Flat roofs and garages (houses built from recipes)")]
        [Tooltip("SM_Bld_House_Roof_Flat_01, stretched over a whole flat-roofed section")] public GameObject roofFlat;
        [Tooltip("SM_Bld_House_Roof_FlatLip_01, the raised edge on each outside wall of a flat roof")] public GameObject roofFlatLip;
        [Tooltip("SM_Bld_House_Roof_FlatLip_Corner_01")] public GameObject roofFlatLipCorner;
        [Tooltip("SM_Bld_House_ExteriorWall_GarageDoor_01, 5 m wide roll-up door")] public GameObject garageDoorWall;
        [Tooltip("SM_Bld_House_Garage_Floor_01, 5 x 5 m slab, stretched to the garage")] public GameObject garageFloor;

        [Header("Shape")]
        [Tooltip("House width in 2.5 m cells, along the street. The roof needs at least 4.")]
        [Range(4, 8)] public int minWidthCells = 6;
        [Range(4, 8)] public int maxWidthCells = 7;
        [Tooltip("The hip roof pieces fit a house exactly 3 cells (7.5 m) deep.")]
        [Range(3, 3)] public int depthCells = 3;
        [Tooltip("Chance of an L-shaped house: a 2 x 2 cell wing at one end, sticking out to the front or back.")]
        [Range(0, 1)] public float lShapeChance = 0.5f;
        [Tooltip("Of the L-shaped houses, the share whose wing sticks out towards the street.")]
        [Range(0, 1)] public float frontWingShare = 0.6f;
        [Tooltip("Chance of a covered porch along the living room's front wall (houses without a front wing).")]
        [Range(0, 1)] public float porchChance = 0.5f;
        [Tooltip("Chance of a two-storey house (rectangular, hall and stair from front to back).")]
        [Range(0, 1)] public float twoStoreyChance = 0.4f;
        [Range(2, 8)] public int minRooms = 4;
        [Range(2, 8)] public int maxRooms = 6;
        [Tooltip("Floor level above the ground. Walls' foundations hang 1 m below their base, so the grey base sits in the ground.")]
        public float floorHeight = 0.2f;
        [Tooltip("Build with doors open. Off: doors start shut and E (walk camera) opens them.")]
        public bool doorsStartOpen = false;

        [SerializeField, HideInInspector] int settingsVersion;

        /// <summary>Moves assets made by older code to the current defaults. Returns true if anything changed.</summary>
        public bool UpgradeSettings()
        {
            if (settingsVersion >= 4) return false;
            if (settingsVersion < 2)
            {
                // v1 (first test build): 5-6 cells only fit 4 rooms; doors started open.
                if (minWidthCells == 5 && maxWidthCells == 6) { minWidthCells = 6; maxWidthCells = 7; }
                doorsStartOpen = false;
            }
            // v3: L shapes and porches. Assets saved before these fields existed load them as 0.
            if (settingsVersion < 3 && lShapeChance == 0f && frontWingShare == 0f && porchChance == 0f) { lShapeChance = 0.5f; frontWingShare = 0.6f; porchChance = 0.5f; }
            // v4: two-storey houses.
            if (settingsVersion < 4 && twoStoreyChance == 0f) twoStoreyChance = 0.4f;
            if (storeyHeight == 0f) storeyHeight = 3f;
            settingsVersion = 4;
            return true;
        }

        [Header("Windows")]
        [Tooltip("SM_Gen_Prop_Plank_01: the board nailed across a window from inside (placeholder until a barricade kit).")]
        public GameObject windowBoard;
        [Tooltip("Hit points, board slots and hold times for every window.")]
        public SyntyGame.Buildings.WindowTuningData windowTuning = new SyntyGame.Buildings.WindowTuningData();

        [Header("Interior furniture & loot")]
        [Tooltip("Furnish rooms automatically via RoomFurnisher when furnitureKit is assigned.")]
        public bool furnishRooms = true;
        [Tooltip("Maps FurnitureKind slots & ItemManifest world prefabs to imported POLYGON Town / Generic prefabs.")]
        public HouseFurnitureKit furnitureKit;

        [Header("Measured piece offsets")]
        [Tooltip("Front door opening centre, measured from the wall pivot along -X (opening is x -1.91..-0.63).")]
        public float doorOpeningCentre = 1.27f;

        public bool HasPorchPieces => deck != null && deckPost != null && deckRoof != null;

        /// <summary>True when pieces added in later versions are still empty, so auto-fill should run again.</summary>
        public bool MissingNewerPieces => roofValley == null || deck == null || stairs == null || upperCorner == null ||
                                          railPost == null || floorFiller == null || bathroomFloor == null || windowBoard == null || interiorWallCap == null ||
                                          roofFlatLip == null || garageDoorWall == null || woodFloor == null ||
                                          exteriorPalettes == null || exteriorPalettes.Length == 0 ||
                                          roofPalettes == null || roofPalettes.Length == 0 ||
                                          interiorPaintPalettes == null || interiorPaintPalettes.Length == 0 ||
                                          interiorWallpaperPalettes == null || interiorWallpaperPalettes.Length == 0 ||
                                          kitchenWallTiles == null || kitchenWallTiles.Length == 0 ||
                                          bathroomWallTiles == null || bathroomWallTiles.Length == 0 ||
                                          garageWallMaterial == null ||
                                          furnitureKit == null || !furnitureKit.IsPopulated;

        public bool HasUpperFloorPieces => stairs != null && upperCorner != null && upperWalls != null && System.Array.Exists(upperWalls, g => g != null);

        /// <summary>All the pieces a house needs, door openings included (without them it would be sealed).</summary>
        public bool IsUsable =>
            Has(exteriorWalls) && Has(exteriorDoorWalls) && interiorDoorWall != null && exteriorCorner != null && floor != null && interiorWalls != null && interiorWalls.Length > 0 &&
            roofGutter != null && roofHipCorner != null && roofRidgeEnd != null && roofRidgeMiddle != null;

        static bool Has(GameObject[] list)
        {
            if (list == null) return false;
            foreach (var g in list) if (g != null) return true;
            return false;
        }
    }
}
