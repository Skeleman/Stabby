using UnityEngine;

namespace Stabby.Game
{
    public sealed class WarpHud : MonoBehaviour
    {
        const float ShowSeconds = 2f;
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

        public static void Show(string line)
        {
            Ensure();
            hud.text = line;
            hud.until = Time.unscaledTime + ShowSeconds;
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
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            if (Readout != null) Draw(new Rect(20, 10, Screen.width - 40, 36), Readout);
            if (DebugKeys.HelpOn) Draw(new Rect(20, 50, Screen.width - 40, Screen.height - 120), DebugKeys.HelpText());
            if (text == null || Time.unscaledTime > until) return;
            Draw(new Rect(20, Screen.height - 60, Screen.width - 40, 40), text);
        }
    }
}
