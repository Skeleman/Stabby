using System.Collections.Generic;
using Stabby.World;

namespace Stabby.Content
{
    internal sealed class TreeFormReader : TreeFields
    {
        readonly Stack<Json> open = new Stack<Json>();
        readonly Stack<string> path = new Stack<string>();
        readonly List<string> errors;

        TreeFormReader(List<string> errors) { this.errors = errors; }

        public static TreeForm Read(Json o, List<string> errors)
        {
            var form = new TreeForm { Id = o.String("id", "") };
            var r = new TreeFormReader(errors);
            r.open.Push(o);
            r.path.Push("tree form " + form.Id + ": ");
            form.Visit(r);
            o.End();
            return form;
        }

        public override bool Open(string name, bool present, bool required)
        {
            var o = open.Peek().Object(name);
            if (o == null)
            {
                if (required) Fault(name, "is missing");
                return false;
            }
            open.Push(o);
            path.Push(path.Peek() + name + ".");
            return true;
        }

        public override void Close()
        {
            open.Pop().End();
            path.Pop();
        }

        protected override float[] Values(string name, float[] now) => open.Peek().Numbers(name);
        protected override List<float[]> Rows(string name, List<float[]> now) => open.Peek().NumberRows(name);
        protected override string Word(string name, string now) => open.Peek().String(name, "");
        protected override void Fault(string name, string need) => errors.Add(path.Peek() + name + " " + need);
    }
}
