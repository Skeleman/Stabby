using System.IO;
using System.Text.RegularExpressions;

namespace Stabby.Content
{
    public static class ColourEdit
    {
        static Regex Anchor(string key, string value) => new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*\"" + Regex.Escape(value) + "\"");

        static Regex Colour(string key) => new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\"");

        public static int Line(string path, string anchorKey, string anchorValue)
        {
            var text = File.ReadAllText(path);
            var m = Anchor(anchorKey, anchorValue).Match(text);
            if (!m.Success) return -1;
            int line = 1;
            for (int i = 0; i < m.Index; i++) if (text[i] == '\n') line++;
            return line;
        }

        public static string Find(string path, string anchorKey, string anchorValue, string colourKey, out int index)
        {
            index = -1;
            var text = File.ReadAllText(path);
            var m = Locate(text, anchorKey, anchorValue, colourKey);
            if (m == null) return null;
            index = m.Groups[1].Index;
            return m.Groups[1].Value;
        }

        public static bool Write(string path, string anchorKey, string anchorValue, string colourKey, string hex)
        {
            if (!Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")) return false;
            var text = File.ReadAllText(path);
            var m = Locate(text, anchorKey, anchorValue, colourKey);
            if (m == null) return false;
            var g = m.Groups[1];
            if (string.Equals(g.Value, hex, System.StringComparison.OrdinalIgnoreCase)) return true;
            File.WriteAllText(path, text.Substring(0, g.Index) + hex.ToLowerInvariant() + text.Substring(g.Index + g.Length));
            return true;
        }

        static Match Locate(string text, string anchorKey, string anchorValue, string colourKey)
        {
            var a = Anchor(anchorKey, anchorValue).Match(text);
            if (!a.Success) return null;
            int depth = 0, end = text.Length;
            for (int i = a.Index + a.Length; i < text.Length; i++)
            {
                if (text[i] == '{' || text[i] == '[') depth++;
                else if ((text[i] == '}' || text[i] == ']') && --depth < 0) { end = i; break; }
            }
            var c = Colour(colourKey).Match(text, a.Index, end - a.Index);
            return c.Success ? c : null;
        }
    }
}
