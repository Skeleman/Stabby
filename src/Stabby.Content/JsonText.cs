using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Stabby.Content
{
    public enum JsonKind { Null, Bool, Number, Text, List, Map }

    public sealed class JsonNode
    {
        public JsonKind Kind { get; internal set; }
        public string Key { get; internal set; }
        public string Raw { get; internal set; }
        public string Value { get; internal set; }
        public bool Flag { get; internal set; }
        public IReadOnlyList<JsonNode> Items => list;
        internal readonly List<JsonNode> list = new List<JsonNode>();
        internal int Start, End, KeyStart;

        public float Number => float.TryParse(Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

        public JsonNode this[string key]
        {
            get
            {
                if (Kind != JsonKind.Map) return null;
                foreach (var m in list)
                    if (m.Key == key) return m;
                return null;
            }
        }
    }

    public sealed class JsonText
    {
        public string Text { get; }
        public JsonNode Root { get; }
        readonly string name;

        JsonText(string text, string name)
        {
            Text = text;
            this.name = name;
            Root = Wrap(Json.Parse(text, name), null, text);
        }

        public static JsonText Parse(string text, string name) => new JsonText(text, name);

        static JsonNode Wrap(Json j, string key, string text)
        {
            var n = new JsonNode { Key = key, Start = j.Start, End = j.Stop, KeyStart = j.KeyStart, Raw = text.Substring(j.Start, j.Stop - j.Start) };
            if (j.IsObject)
            {
                n.Kind = JsonKind.Map;
                foreach (var k in j.Keys) n.list.Add(Wrap(j.Member(k), k, text));
            }
            else if (j.IsArray)
            {
                n.Kind = JsonKind.List;
                foreach (var i in j.Items) n.list.Add(Wrap(i, null, text));
            }
            else if (j.IsString) { n.Kind = JsonKind.Text; n.Value = j.Text; }
            else if (j.IsNumber) n.Kind = JsonKind.Number;
            else if (j.IsBool) { n.Kind = JsonKind.Bool; n.Flag = j.Flag; }
            return n;
        }

        JsonText Splice(int start, int end, string insert) =>
            new JsonText(Text.Substring(0, start) + insert + Text.Substring(end), name);

        public JsonText Replace(JsonNode n, string literal) => Splice(n.Start, n.End, literal);

        public JsonText SetNumber(JsonNode n, float v) => Replace(n, Number(v, n.Raw));

        public JsonText SetString(JsonNode n, string v) => Replace(n, Quote(v));

        public JsonText Add(JsonNode obj, string key, string literal)
        {
            string member = Quote(key) + ": " + literal;
            if (obj.list.Count == 0) return Splice(obj.Start, obj.End, "{ " + member + " }");
            var last = obj.list[obj.list.Count - 1];
            bool lines = Text.IndexOf('\n', last.End, obj.End - last.End) >= 0;
            return Splice(last.End, last.End, lines ? ",\n" + Indent(last.KeyStart) + member : ", " + member);
        }

        public JsonText Remove(JsonNode parent, int index)
        {
            var items = parent.list;
            int Begin(JsonNode n) => n.Key != null ? n.KeyStart : n.Start;
            if (index > 0) return Splice(items[index - 1].End, items[index].End, "");
            if (items.Count > 1) return Splice(Begin(items[0]), Begin(items[1]), "");
            return Splice(parent.Start + 1, parent.End - 1, "");
        }

        public JsonText Duplicate(JsonNode array, int index)
        {
            var items = array.list;
            var n = items[index];
            string gap = index > 0 ? Text.Substring(items[index - 1].End, n.Start - items[index - 1].End)
                : items.Count > 1 ? Text.Substring(n.End, items[1].Start - n.End) : ", ";
            return Splice(n.End, n.End, gap + n.Raw);
        }

        string Indent(int at)
        {
            int line = Text.LastIndexOf('\n', Math.Max(at - 1, 0)) + 1;
            int k = line;
            while (k < at && (Text[k] == ' ' || Text[k] == '\t')) k++;
            return Text.Substring(line, k - line);
        }

        public static string Number(float v, string like)
        {
            string s = v.ToString("0.#####", CultureInfo.InvariantCulture);
            if (s == "-0") s = "0";
            return like != null && like.Contains('.') && !s.Contains('.') ? s + ".0" : s;
        }

        public static string Quote(string v)
        {
            var b = new StringBuilder();
            JsonWriter.Quote(b, v);
            return b.ToString();
        }
    }
}
