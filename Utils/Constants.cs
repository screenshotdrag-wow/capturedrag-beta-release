namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Contains all application constants including hotkeys, window flags, UI settings, and registry keys.
    /// Centralized location for all magic numbers and configuration values.
    /// </summary>
    public static class Constants
    {
        // Hotkey Constants
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001; // Alt key modifier
        public const uint VK_S = 0x53; // S key for single capture (Alt+S)
        public const uint VK_D = 0x44; // D key for multi capture (Alt+D)
        
        public const int HOTKEY_ID_SINGLE_CAPTURE = 9000;
        public const int HOTKEY_ID_MULTI_CAPTURE = 9001;
        
        // Window Constants
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;
        
        // SetWindowPos Constants
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;
        
        // RedrawWindow Constants
        public const uint RDW_INVALIDATE = 0x0001;
        public const uint RDW_ERASE = 0x0004;
        public const uint RDW_ALLCHILDREN = 0x0080;
        public const uint RDW_UPDATENOW = 0x0100;
        
        // UI Constants
        public const double DEFAULT_THUMBNAIL_WIDTH = 100;
        public const double DEFAULT_THUMBNAIL_HEIGHT = 75;
        public const double THUMBNAIL_SPACING = 8.0;
        public const double THUMBNAIL_PADDING = 25.0;
        public const int THUMBNAIL_COLUMNS_NORMAL = 3;
        public const int THUMBNAIL_COLUMNS_MAXIMIZED = 10;
        
        // Timing Constants
        public const int WINDOW_HIDE_DELAY_MS = 50;
        public const int CAPTURE_DELAY_MS = 30;
        public const int NEXT_CAPTURE_DELAY_MS = 300;
        
        // Editor Constants
        // 줌 범위: 합리적인 최소/최대 범위로 제한하여 사용자에게 통제감 제공
        public const double MIN_ZOOM = 0.05;   // 5% (최소 줌 아웃 - 캡처본 전체 윤곽은 볼 수 있어야 함)
        public const double MAX_ZOOM = 8.0;     // 800% (최대 줌 인 - 픽셀 단위 섬세한 편집 가능)
        public const double REFERENCE_ZOOM = 1.0; // 100% (1:1 픽셀 비율 참조점)
        public const double ZOOM_STEP = 0.05;   // 줌 단계 (부드러운 줌)
        
        // Registry Keys
        public const string REGISTRY_KEY = @"Software\CaptureDrag";
        public const string REGISTRY_VALUE_SAVE_TO_FOLDER = "SaveToLocalFolder";
        public const string REGISTRY_VALUE_START_WITH_WINDOWS = "StartWithWindows";
        public const string REGISTRY_VALUE_MINIMIZE_TO_TRAY = "MinimizeToTray";
        public const string REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE = "ConfirmEditorClose";
        public const string REGISTRY_VALUE_AUTO_UPDATE_CHECK = "AutoUpdateCheck";
        public const string REGISTRY_VALUE_AUTO_OPEN_DASHBOARD = "AutoOpenDashboard";
        public const string REGISTRY_VALUE_STANDARD_RESOLUTION = "StandardResolution";
        public const string REGISTRY_VALUE_AUTO_CLEANUP = "AutoCleanup";
        public const string REGISTRY_VALUE_MAX_FILE_COUNT = "MaxFileCount";
        public const string REGISTRY_VALUE_MAX_FOLDER_SIZE = "MaxFolderSize";
        public const string REGISTRY_VALUE_SCREENSHOT_FOLDER = "ScreenshotFolder";
    }
}

