using UnityEngine;

namespace Stabby.Game
{
    public sealed class WarpHud : MonoBehaviour
    {
        const float ShowSeconds = 2f;
        const int MinFontPx = 22, LinesTall = 36;
        static WarpHud hud;
        string text;
        float until;
        GUIStyle style;

        public static string Readout;

        public static void Ensure()
        {
            if (hud != null) return;
            var go = new GameObject(nameof(WarpHud)) { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            hud = go.AddComponent<WarpHud>();
        }

        public static void Show(string line, float seconds = ShowSeconds)
        {
            Ensure();
            hud.text = line;
            hud.until = Time.unscaledTime + seconds;
        }

        void Draw(Rect r, string line)
        {
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), line, style);
            style.normal.textColor = Color.white;
            GUI.Label(r, line, style);
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            int px = style.fontSize = Mathf.Max(MinFontPx, Screen.height / LinesTall);
            float wide = Screen.width - 2 * px;
            if (Readout != null) Draw(new Rect(px, px / 2, wide, 2 * px), Readout);
            if (DebugKeys.HelpOn) Draw(new Rect(px, 5 * px / 2, wide, Screen.height - 6 * px), DebugKeys.HelpText());
            if (text == null || Time.unscaledTime > until) return;
            float tall = style.CalcHeight(new GUIContent(text), wide);
            Draw(new Rect(px, Screen.height - px - tall, wide, tall), text);
        }
    }
}
