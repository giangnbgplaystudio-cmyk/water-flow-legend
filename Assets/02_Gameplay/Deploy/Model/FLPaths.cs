namespace FlowLegend
{
    /// <summary>
    /// Mọi đường dẫn asset của 02_Gameplay ở MỘT chỗ. Đổi cấu trúc thư mục thì chỉ sửa file này.
    /// Res/Prefabs = prefab, Res/Data = dữ liệu (ScriptableObject), Res/Sprites = ảnh.
    /// Sprites/PlumberRush2D: 1 PNG = 1 chỗ hiện trong game; designer ghi đè PNG cùng tên (xem README.md trong thư mục đó).
    /// </summary>
    public static class FLPaths
    {
        public const string Res = "Assets/02_Gameplay/Res";

        // prefabs
        public const string Prefabs = Res + "/Prefabs";
        public const string PrefabsFL = Prefabs + "/FlowLegend";
        public const string PrefabsPR = Prefabs + "/PlumberRush";

        // data
        public const string Data = Res + "/Data";
        public const string DataFL = Data + "/FlowLegend";
        public const string PieceDefinitionsFL = DataFL + "/PieceDefinitions";
        public const string PieceLibraryFL = DataFL + "/FLPieceLibrary.asset";
        public const string DataPR = Data + "/PlumberRush";

        // sprites
        public const string Sprites = Res + "/Sprites";
        public const string SpritesFL = Sprites + "/FlowLegend";
        public const string SpritesFLUI = SpritesFL + "/UI";
        public const string EditorIconsFL = SpritesFL + "/EditorIcons";
        public const string SpritesPR = Sprites + "/PlumberRush2D";
        /// <summary>PNG do builder sinh từ PNG nguồn (dải màu chất, mảnh cắt): không sửa tay.</summary>
        public const string SpritesPRGenerated = SpritesPR + "/_Generated";
        public const string MaterialsPR = Res + "/Materials/PlumberRush";

        // khác
        public const string Scenes = Res + "/Scenes";
        public const string GamePlayScene = Scenes + "/GamePlay.unity";
        public const string LevelEditorScene = Scenes + "/LevelEditor.unity";
        public const string Levels = Res + "/Levels";
        public const string AudioFL = Res + "/Audio/FlowLegend";
        public const string VfxFL = Res + "/VFX/FlowLegend";
        public const string CharactersFL = Res + "/Characters/FlowLegend";
        public const string CharacterPrefabs2DFL = CharactersFL + "/Prefab2D";
        public const string FontsFL = Res + "/Fonts/FlowLegend";
        public const string Skins = Res + "/Skins";

        // Plumber Rush: file màn (JSON PRLevelData) trong Resources, sinh bởi LevelGen từ GDD
        /// <summary>Thư mục file màn Plumber Rush (project-relative).</summary>
        public const string LevelsPRDir = "Assets/Resources/PlumberRush/Levels";
        /// <summary>Đường dẫn Resources.Load của thư mục màn Plumber Rush.</summary>
        public const string LevelsPRResources = "PlumberRush/Levels";
        /// <summary>Tên file màn: string.Format(LevelPRFileFormat, n) → "Level_7" (đuôi .txt, TextAsset).</summary>
        public const string LevelPRFileFormat = "Level_{0}";
        /// <summary>GDD nguồn của bộ sinh màn Plumber Rush.</summary>
        public const string GddPR = "Assets/GDD/Plumber-Rush-Master-Design.xlsx";
    }
}
