namespace WaterFlow
{
    /// <summary>Mọi đường dẫn asset của 02_Gameplay ở MỘT chỗ. Đổi cấu trúc thư mục thì chỉ sửa file này.</summary>
    public static class GamePaths
    {
        public const string Res = "Assets/02_Gameplay/Res";
        public const string Prefabs = Res + "/Prefabs";
        /// <summary>Dữ liệu ScriptableObject: Elements/, Liquids/ và 2 thư viện.</summary>
        public const string Data = Res + "/Data";
        /// <summary>1 PNG = 1 chỗ hiện trong game; designer ghi đè PNG cùng tên (xem README.md trong thư mục đó).</summary>
        public const string Sprites = Res + "/Sprites";
        public const string Vfx = Res + "/VFX";
        public const string GamePlayScene = Res + "/Scenes/GamePlay.unity";
        /// <summary>Scene trống chỉ để sửa màn bằng Level Editor, không vào build.</summary>
        public const string LevelEditorScene = Res + "/Scenes/LevelEditor.unity";

        /// <summary>Thư mục file màn (JSON LevelData, đuôi .txt), sinh bởi LevelGenerator từ GDD hoặc sửa bằng Level Editor.</summary>
        public const string LevelsDir = "Assets/Resources/Levels";
        /// <summary>Đường dẫn Resources.Load của thư mục màn.</summary>
        public const string LevelsResources = "Levels";
        /// <summary>Tên file màn: string.Format(LevelFileFormat, n) → "Level_7".</summary>
        public const string LevelFileFormat = "Level_{0}";
        /// <summary>GDD nguồn của bộ sinh màn.</summary>
        public const string Gdd = "Assets/GDD/Plumber-Rush-Master-Design.xlsx";
    }
}
