using System;

namespace FlowLegend.PlumberRush.Model
{
    /// <summary>Tham số luật (GDD sheet Rules_Params) và công thức thời gian / sao / xu.</summary>
    public static class PRLevelRules
    {
        /// <summary>Xong 1 câu đố (1 tầng, hoặc 1 lượt ở màn 1–4): +10 giây.</summary>
        public const float ClearBonusSec = 10f;
        /// <summary>Xong 1 câu đố: +10 xu.</summary>
        public const int ClearBonusCoins = 10;
        /// <summary>Toang: -5 giây.</summary>
        public const float OopsPenaltySec = 5f;
        /// <summary>Sau toang đồng hồ còn tối thiểu 1 giây (không thua vì toang).</summary>
        public const float OopsMinTimeLeft = 1f;
        /// <summary>Hoạt cảnh toang, sau đó hoàn tác thao tác cuối.</summary>
        public const float OopsAnimSec = 2.9f;
        /// <summary>Thanh tiến độ khi xong tầng.</summary>
        public const float ClearProgressSec = 1.4f;
        /// <summary>Thẻ FTUE nhận chạm sau 0,3 giây; đồng hồ dừng khi thẻ hiện.</summary>
        public const float CardTapDelaySec = 0.3f;
        public const float Star3Ratio = 0.5f;
        public const float Star2Ratio = 0.2f;
        public const int MaxSameLiquidCustomers = 2;
        public const int MaxBuildings = 2;
        /// <summary>Bán kính hút đầu ống vào lỗ / chạm khớp / chạm van, theo đơn vị màn GDD (màn rộng 400).</summary>
        public const float SnapRadiusScreen = 36f, JointTapRadiusScreen = 23f, ValveTapRadiusScreen = 26f, ScreenWidthUnits = 400f;

        /// <summary>Đổi bán kính GDD (đơn vị màn rộng 400) sang đơn vị bàn, biết bề rộng bàn đang hiện (đơn vị bàn).</summary>
        public static float ScreenToBoard(float screenUnits, float visibleBoardWidth) => screenUnits / ScreenWidthUnits * visibleBoardWidth;

        public static int GridSizeForLevel(int level) => level <= 4 ? 3 : 4;

        /// <summary>Ngưỡng 3 sao (giây còn lại) mặc định: ceil(time × 0,5).</summary>
        public static float DefaultStar3(float time) => (float)Math.Ceiling(time * Star3Ratio - 1e-4);
        public static float DefaultStar2(float time) => (float)Math.Ceiling(time * Star2Ratio - 1e-4);

        /// <summary>Số sao khi thắng: còn ≥ star3 → 3, còn ≥ star2 → 2, còn lại 1. Ngưỡng ≤ 0 thì dùng tỉ lệ GDD (&gt; 50%, &gt; 20%).</summary>
        public static int Stars(float timeLeft, float totalTime, float star3 = 0f, float star2 = 0f)
        {
            if (star3 > 0f && star2 > 0f)
                return timeLeft >= star3 ? 3 : timeLeft >= star2 ? 2 : 1;
            return timeLeft > totalTime * Star3Ratio ? 3 : timeLeft > totalTime * Star2Ratio ? 2 : 1;
        }

        public static int Stars(PRLevelData level, float timeLeft) => Stars(timeLeft, level.timeSec, level.star3TimeLeft, level.star2TimeLeft);

        /// <summary>Xu khi thắng màn = ceil(thời gian còn lại).</summary>
        public static int WinCoins(float timeLeft) => (int)Math.Ceiling(Math.Max(0f, timeLeft) - 1e-4);

        public static float AfterOops(float timeLeft) => Math.Max(OopsMinTimeLeft, timeLeft - OopsPenaltySec);
        public static float AfterClear(float timeLeft) => timeLeft + ClearBonusSec;
    }

    /// <summary>Đồng hồ + xu của một màn (thuần C#). Controller gọi Tick mỗi frame.</summary>
    public sealed class PRLevelTimer
    {
        public float TotalTime { get; private set; }
        public float TimeLeft { get; private set; }
        public int Coins { get; private set; }
        public int OopsCount { get; private set; }
        public int ClearedPuzzles { get; private set; }
        /// <summary>Dừng đồng hồ (thẻ FTUE đang hiện, hoạt cảnh xong tầng...).</summary>
        public bool Paused;
        public bool IsOut => TimeLeft <= 0f;

        public PRLevelTimer(float totalTime) { TotalTime = totalTime; TimeLeft = totalTime; }

        public void Tick(float dt)
        {
            if (Paused || IsOut) return;
            TimeLeft = Math.Max(0f, TimeLeft - dt);
        }

        public void OnPuzzleCleared()
        {
            TimeLeft = PRLevelRules.AfterClear(TimeLeft);
            Coins += PRLevelRules.ClearBonusCoins;
            ClearedPuzzles++;
        }

        public void OnOops()
        {
            TimeLeft = PRLevelRules.AfterOops(TimeLeft);
            OopsCount++;
        }

        public int Stars(PRLevelData level) => PRLevelRules.Stars(level, TimeLeft);
        public int WinCoins => PRLevelRules.WinCoins(TimeLeft);
    }
}
