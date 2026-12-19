// Tên event dùng với TigerForge EventManager (thay cho enum EventID của EventDispatcher cũ).
// Event có dữ liệu: phát bằng EventManager.EmitEventData, đọc bằng EventManager.GetData.
public partial class EventName
{
    public const string NONE = "NONE";
    public const string PLAYER_DEAD = "PLAYER_DEAD";
    public const string PLAYER_RESPAWN = "PLAYER_RESPAWN";
    public const string DISABLE_OUTLINE_BIRD = "DISABLE_OUTLINE_BIRD";
    public const string BUY_PRODUCT_SUCCESS_FIRST = "BUY_PRODUCT_SUCCESS_FIRST"; // data: string product id
    public const string BUY_PRODUCT_SUCCESS = "BUY_PRODUCT_SUCCESS";             // data: TypePackIAP
    public const string CHANGE_LANGUAGE = "CHANGE_LANGUAGE";
    public const string REMOVE_ADS = "REMOVE_ADS";
    public const string FLY_OUT_RANDOM = "FLY_OUT_RANDOM";
    public const string NOT_ENOUGH_COIN_TO_BUY = "NOT_ENOUGH_COIN_TO_BUY";       // data: TypePackIAP
    public const string CATCH_BIRD = "CATCH_BIRD";
    public const string EXIT_BIRD = "EXIT_BIRD";
    public const string OPEN_SHOP = "OPEN_SHOP";
    public const string HEALTH_CHANGE = "HEALTH_CHANGE";
    public const string RELOAD_SALE_HOME = "RELOAD_SALE_HOME";
    public const string CLOSE_POPUP = "CLOSE_POPUP";
    public const string RELOAD_SALE_SHOP = "RELOAD_SALE_SHOP";
    public const string RELOAD_SALE_POPUP = "RELOAD_SALE_POPUP";

    // Login
    public const string ON_LOGIN_GG_OR_FB_COMPLETE = "ON_LOGIN_GG_OR_FB_COMPLETE";
    public const string RELOAD_NAME = "RELOAD_NAME";
    public const string RELOAD_AVATAR = "RELOAD_AVATAR";
    public const string LOAD_AVATAR_SUCCESS = "LOAD_AVATAR_SUCCESS";
    public const string UPDATE_NAME_AVATAR = "UPDATE_NAME_AVATAR";

    public const string BUYED_ITEM = "BUYED_ITEM";                               // data: GiftType
    public const string RELOAD_SALE_VIDEO_HOME = "RELOAD_SALE_VIDEO_HOME";
    public const string IAP_INIT_DONE = "IAP_INIT_DONE";
    public const string UNLOCK_MOVE_BIRD = "UNLOCK_MOVE_BIRD";
    public const string CHECK_NOTI_CLAIM_REWARD_ROYAL_PASS = "CHECK_NOTI_CLAIM_REWARD_ROYAL_PASS";
    public const string MOVE_COMPLETED = "MOVE_COMPLETED";
    public const string CAT_MOVE_ON_BOARD_BEGIN = "CAT_MOVE_ON_BOARD_BEGIN";
    public const string CAT_MOVE_ON_BOARD_COMPLETED = "CAT_MOVE_ON_BOARD_COMPLETED";

    // Mini game
    public const string MINI_GAME_CONNECT_BIRD_EGG = "MINI_GAME_CONNECT_BIRD_EGG";
    public const string MINI_GAME_TRIPLE_BIRD_EGG = "MINI_GAME_TRIPLE_BIRD_EGG";

    // Enum cũ để SHOW_MREC và HIDE_MREC cùng giá trị 40 (cùng một event). Giờ tách thành 2 event riêng.
    public const string SHOW_MREC = "SHOW_MREC";
    public const string HIDE_MREC = "HIDE_MREC";

    public const string EVENT_CLICK_STANDING = "EVENT_CLICK_STANDING";
}
