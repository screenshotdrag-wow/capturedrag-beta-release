namespace ScreenshotDrag.Utils
{
    public static class Constants
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001; // Alt key modifier
        public const uint VK_S = 0x53; // S key for single capture (Alt+S)
        public const uint VK_D = 0x44; // D key for multi capture (Alt+D)
        
        public const int HOTKEY_ID_SINGLE_CAPTURE = 9000;
        public const int HOTKEY_ID_MULTI_CAPTURE = 9001;
    }
}

