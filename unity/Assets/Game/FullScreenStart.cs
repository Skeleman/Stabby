using UnityEngine;

namespace Stabby.Game
{
    static class FullScreenStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Open()
        {
            if (Application.isEditor || Application.isBatchMode || ScreenArgs.Given(System.Environment.GetCommandLineArgs())) return;
            var d = Screen.mainWindowDisplayInfo;
            int w = d.width > 0 ? d.width : Display.main.systemWidth, h = d.height > 0 ? d.height : Display.main.systemHeight;
            if (Screen.fullScreenMode == FullScreenMode.FullScreenWindow && Screen.width == w && Screen.height == h) return;
            Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        }
    }
}
