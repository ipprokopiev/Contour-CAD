record Dimensions(string X = null, string Y = null, string Width = null, string Height = null, string Length = null)
{
    public bool Any => X != null || Y != null || Width != null || Height != null || Length != null;
    public static string Link(string s) => s == null || double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? null : s;
}
record Relation(string Kind, int A, int B = -1, int C = -1, int Ends = 0, string Expr = null, Point Anchor = default, Point Tail = default);
static class Constraints
{
    record Equation(int[] Index, Func<double> Residual, string Name);
    static InvalidDataException Conflict(string name) => new("Конфликт / Conflict   " + name);
    public static Sketch Solve(Sketch s, Parameters env) => Compute(s, env, false).Item1;
    public static int Freedom(Sketch s, Parameters env) => Compute(s, env, true).Item2;
    static (Sketch, int) Compute(Sketch s, Parameters env, bool rank)
    {
        s.Check();
        if (!rank && s.Relations.Length == 0 && s.Items.All(e => e.Links == null)) return (s, 0);
        if (s.Relations.Length > 512) throw Conflict("512");
        // Apply driving values in local coordinates before relaxation.
        for (int i = 0; i < s.Items.Length; i++)
        {
            var e = s.Items[i]; if (e.Links is not Dimensions d) continue;
            double Val(string exp, double fallback) => exp == null ? fallback : env.Value(exp);
            var a = new Point(Val(d.X, e.A.X), Val(d.Y, e.A.Y));
            var delta = e.Delta;
            if (e.Type == ShapeType.Circle) delta *= Val(d.Width, 2 * e.Radius) / (2 * e.Radius);
            else if (e.Type == ShapeType.Rectangle)
            {
                double w = Val(d.Width, Math.Abs(delta.X)), h = e.Constraint == Rule.Square ? w : Val(d.Height, Math.Abs(delta.Y));
                if (w < .01 || h < .01) throw Conflict("#" + (i + 1));
                delta = new(Math.CopySign(w, delta.X), Math.CopySign(h, delta.Y));
            }
            else
            {
                delta = new(Val(d.Width, delta.X), Val(d.Height, delta.Y));
                if (d.Length != null) delta *= env.Value(d.Length) / delta.Length;
            }
            s = s.Edit(i, e with { A = a, B = a + delta });
        }
        var x = new List<double>(); var shared = new Dictionary<Point, int>();
        int Node(Point p, bool join = false)
        {
            if (join && shared.TryGetValue(p, out var index)) return index;
            int k = x.Count; x.Add(p.X); x.Add(p.Y); if (join) shared[p] = k; return k;
        }
        var items = s.Items; int n = items.Length;
        var start = new int[n]; var end = new int[n];
        for (int i = 0; i < n; i++)
        {
            var e = items[i]; bool join = e.Type == ShapeType.Line;
            start[i] = Node(e.A, join);
            if (e.Type == ShapeType.Circle) { end[i] = x.Count; x.Add(e.Radius); }
            else end[i] = Node(e.B, join);
        }
        var vars = x.ToArray();
        Point A(int i) => new(vars[start[i]], vars[start[i] + 1]);
        Point B(int i) => items[i].Type == ShapeType.Circle ? A(i) + items[i].Delta * (vars[end[i]] / items[i].Radius) : new(vars[end[i]], vars[end[i] + 1]);
        Point P(int i, int tail) => tail == 0 ? A(i) : B(i);
        Vector V(int i) => B(i) - A(i);
        double Size(int i) => items[i].Type == ShapeType.Circle ? vars[end[i]] : V(i).Length;
        Vector Unit(int i) => V(i) / Math.Max(1e-10, V(i).Length);
        var equations = new List<Equation>();
        void Eq(string label, Func<double> fn, params int[] indices)
        {
            int[] ids = indices.Where(i => i >= 0).SelectMany(i => new[] { start[i], start[i] + 1, end[i], items[i].Type == ShapeType.Circle ? end[i] : end[i] + 1 }).Distinct().ToArray();
            equations.Add(new(ids, fn, label));
        }
        for (int j = 0; j < n; j++)
        {
            int i = j; var e = items[i]; string name = "#" + (i + 1);
            if (e.Constraint == Rule.Horizontal) Eq(name, () => V(i).Y, i);
            if (e.Constraint == Rule.Vertical) Eq(name, () => V(i).X, i);
            if (e.Constraint == Rule.Square) Eq(name, () => Math.Abs(V(i).X) - Math.Abs(V(i).Y), i);
            if (e.Links is not Dimensions d) continue;
            void Bind(string exp, Func<double> read)
            {
                if (exp == null) return; var val = env.Value(exp); Eq(name + " " + exp, () => read() - val, i);
            }
            Bind(d.X, () => A(i).X); Bind(d.Y, () => A(i).Y);
            Bind(d.Width, () => e.Type switch { ShapeType.Rectangle => Math.Abs(V(i).X), ShapeType.Circle => 2 * Size(i), _ => V(i).X });
            Bind(d.Height, () => e.Type == ShapeType.Rectangle ? Math.Abs(V(i).Y) : V(i).Y);
            Bind(d.Length, () => V(i).Length);
        }
        foreach (var r in s.Relations)
        {
            int i = r.A, j = r.B, k = r.C;
            if (i < 0 || i >= n || j >= n || k >= n) throw Conflict(r.Kind);
            void Add(Func<double> fn) => Eq(r.Kind + " #" + (i + 1), fn, i, j, k);
            void Match(Func<Vector> fn) { Add(() => fn().X); Add(() => fn().Y); }
            Point First() => P(i, r.Ends & 1);
            Point Second() => P(j, r.Ends & 2);
            double startingAngle = Vector.AngleBetween(V(i), V(j >= 0 ? j : i));
            double AxisAngle(double target) => Math.IEEERemainder(Vector.AngleBetween(V(i), V(j)) - target, 360) * .16;
            double parallelTarget = Math.Abs(startingAngle) > 90 ? 180 : 0;
            switch (r.Kind)
            {
                case "Fix":
                    Match(() => A(i) - r.Anchor);
                    if (items[i].Type == ShapeType.Circle) Add(() => Size(i) - (r.Tail - r.Anchor).Length);
                    else Match(() => B(i) - r.Tail); break;
                case "Coincident": Match(() => First() - Second()); break;
                case "Concentric": Match(() => A(i) - A(j)); break;
                case "Midpoint": Match(() => First() - (A(j) + .5 * V(j))); break;
                case "Parallel": Add(() => AxisAngle(parallelTarget)); break;
                case "Collinear":
                    Add(() => AxisAngle(parallelTarget));
                    Add(() => Vector.CrossProduct(A(i) - A(j), Unit(j))); break;
                case "Perpendicular": Add(() => AxisAngle(startingAngle < 0 ? -90 : 90)); break;
                case "Equal":
                    if (items[i].Type == ShapeType.Rectangle)
                    {
                        Add(() => Math.Abs(V(i).X) - Math.Abs(V(j).X)); Add(() => Math.Abs(V(i).Y) - Math.Abs(V(j).Y));
                    }
                    else Add(() => Size(i) - Size(j)); break;
                case "Tangent":
                    if (items[j].Type == ShapeType.Circle) Add(() => (A(i) - A(j)).Length - Size(i) - Size(j));
                    else Add(() => Math.Abs(Vector.CrossProduct(A(i) - A(j), Unit(j))) - Size(i)); break;
                case "Symmetry":
                    Add(() => Vector.Multiply(First() - Second(), Unit(k)));
                    Add(() => Vector.CrossProduct(First() + (Second() - First()) * .5 - A(k), Unit(k))); break;
                case "Distance":
                    {
                        double v = env.Value(r.Expr); if (v < 0) throw Conflict(r.Expr); Add(() => (First() - Second()).Length - v); break;
                    }
                case "Angle":
                    {
                        double ang = env.Value(r.Expr, "deg"); Add(() => Math.IEEERemainder(Vector.AngleBetween(V(i), V(j)) - ang, 360) * .1); break;
                    }
                default: throw Conflict(r.Kind);
            }
        }
        // Sparse damped projections. Shared vertices use one pair of unknowns.
        double[] grad = new double[vars.Length];
        double Gradient(Equation eq)
        {
            double norm = 0;
            foreach (int id in eq.Index)
            {
                double value = vars[id]; double step = 1e-6 * Math.Max(1, Math.Abs(value) * .001);
                vars[id] = value + step; double plus = eq.Residual(); vars[id] = value - step; double minus = eq.Residual(); vars[id] = value;
                grad[id] = (plus - minus) / (2 * step); norm += grad[id] * grad[id];
            }
            return norm;
        }
        string worst = "";
        for (int loop = 0; loop < 450; loop++)
        {
            double max = 0;
            foreach (var eq in equations)
            {
                double err = eq.Residual();
                if (!double.IsFinite(err)) throw Conflict(eq.Name);
                if (Math.Abs(err) < 1e-9) continue;
                if (Math.Abs(err) > max) { max = Math.Abs(err); worst = eq.Name; }
                double norm = Gradient(eq);
                if (norm < 1e-18) continue;
                foreach (int id in eq.Index) vars[id] -= err * grad[id] / norm;
            }
            if (max < 1e-9) break;
            if (loop == 449 && max > 1e-6) throw Conflict(worst);
        }
        int freedom = vars.Length;
        if (rank && vars.Length <= 256)
        {
            List<double[]> basis = [];
            foreach (var eq in equations)
            {
                Array.Clear(grad); Gradient(eq);
                foreach (var b in basis)
                {
                    double dot = 0; for (int z = 0; z < b.Length; z++) dot += grad[z] * b[z];
                    for (int z = 0; z < b.Length; z++) grad[z] -= dot * b[z];
                }
                var len = Math.Sqrt(grad.Sum(t => t * t)); if (len < 1e-6) continue;
                basis.Add(grad.Select(t => t / len).ToArray()); freedom--;
            }
        }
        else if (rank) freedom = -1;
        foreach (var r in s.Relations.Where(t => t.Kind == "Coincident" && items[t.A].Type == ShapeType.Line && items[t.B].Type == ShapeType.Line))
        {
            int a = (r.Ends & 1) == 0 ? start[r.A] : end[r.A], b = (r.Ends & 2) == 0 ? start[r.B] : end[r.B];
            vars[b] = vars[a]; vars[b + 1] = vars[a + 1];
        }
        // Exact H/V values are needed for joining profiles on later edits.
        for (int pass = 0; pass < n; pass++)
        {
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                int dim = items[i].Constraint switch { Rule.Horizontal => 1, Rule.Vertical => 0, _ => -1 };
                if (dim < 0 || vars[end[i] + dim] == vars[start[i] + dim]) continue;
                vars[end[i] + dim] = vars[start[i] + dim]; changed = true;
            }
            if (!changed) break;
        }
        var output = new Entity[n];
        for (int i = 0; i < n; i++)
        {
            if (Size(i) <= 0) throw Conflict("#" + (i + 1));
            output[i] = (items[i] with { A = A(i) }).Adjust(B(i));
        }
        foreach (var eq in equations) if (Math.Abs(eq.Residual()) > 1e-5) throw Conflict(eq.Name);
        var result = s with { Items = output }; result.Check(); return (result, freedom);
    }
}

