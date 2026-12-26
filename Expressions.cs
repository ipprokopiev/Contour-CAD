using System.Text.RegularExpressions;

record Variable(string Name, string Unit, string Formula, string Note = "");
readonly record struct Quantity(double Value, int Length = 0, int Angle = 0)
{
    public static Quantity Unit(string unit) => unit.ToLowerInvariant() switch
    {
        "mm" => new(1, 1),
        "cm" => new(10, 1),
        "m" => new(1000, 1),
        "in" => new(25.4, 1),
        "deg" or "°" => new(1, 0, 1),
        "rad" => new(180 / Math.PI, 0, 1),
        "1" or "" => new(1),
        _ => throw new FormatException("Unit / Единица " + unit)
    };
    public bool Scalar => Length == 0 && Angle == 0;
    public void Same(Quantity b)
    {
        if (Length != b.Length || Angle != b.Angle) throw new FormatException("Несъвместими единици / Unit mismatch");
    }
    public Quantity Mul(Quantity b, int n = 1) => new(n == 1 ? Value * b.Value : Value / b.Value, Length + n * b.Length, Angle + n * b.Angle);
    public Quantity As(string unit)
    {
        var u = Unit(unit);
        if (Scalar) return Mul(u);
        Same(u); return this;
    }
}
sealed class Parameters
{
    readonly Dictionary<string, Variable> defs = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Quantity> values = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> path = [];
    static readonly string[] units = ["mm", "cm", "m", "in", "deg", "rad", "°"];
    public Parameters(Variable[] variables)
    {
        if (variables.Length > 256) throw new FormatException("≤ 256");
        foreach (var v in variables)
        {
            if (!Regex.IsMatch(v.Name, @"^[\p{L}_][\p{L}\p{Nd}_]{0,47}$") || v.Name.ToLowerInvariant() == "pi" ||
                units.Contains(v.Name, StringComparer.OrdinalIgnoreCase) || !defs.TryAdd(v.Name, v))
                throw new FormatException("Невалидно или повторено име / Invalid or duplicate name " + v.Name);
        }
        foreach (var v in variables) Find(v.Name);
    }
    Quantity Find(string key)
    {
        if (key.Equals("pi", StringComparison.OrdinalIgnoreCase)) return new(Math.PI);
        if (units.Contains(key, StringComparer.OrdinalIgnoreCase)) return Quantity.Unit(key);
        if (values.TryGetValue(key, out var result)) return result;
        if (!defs.TryGetValue(key, out var variable)) throw new FormatException("Неизвестен параметър / Unknown parameter " + key);
        if (path.Contains(key, StringComparer.OrdinalIgnoreCase)) throw new FormatException("Цикъл / Cycle   " + string.Join(" → ", path.Append(key)));
        if (path.Count >= 64) throw new FormatException("Too many dependencies");
        path.Add(key);
        try
        {
            result = Parse(variable.Formula).As(variable.Unit);
            if (!double.IsFinite(result.Value)) throw new FormatException("Invalid value");
            return values[key] = result;
        }
        catch (FormatException ex) when (path.Count == 1) { throw new FormatException(key + "   ·   " + ex.Message); }
        finally { path.RemoveAt(path.Count - 1); }
    }
    public double Value(string expr, string unit = "mm") => Parse(expr).As(unit).Value;
    public double Display(Variable v) => Find(v.Name).Value / Quantity.Unit(v.Unit).Value;
    Quantity Parse(string text)
    {
        text = text.Trim().TrimStart('=').Trim().Replace(',', '.');
        if (text.Length > 512 || text.Length == 0) throw new FormatException("Формула / Formula");
        int pos = 0, depth = 0;
        char Peek()
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
            return pos < text.Length ? text[pos] : '\0';
        }
        bool Eat(char c) { if (Peek() != c) return false; pos++; return true; }
        FormatException Bad() => new("Формула / Formula   " + text + "  [" + (pos + 1) + "]");
        string Name()
        {
            Peek(); int i = pos;
            while (pos < text.Length && (char.IsLetterOrDigit(text[pos]) || text[pos] is '_' or '°')) pos++;
            if (i == pos) throw Bad(); return text[i..pos];
        }
        Quantity Atom()
        {
            if (Eat('(')) { var v = Expr(); if (!Eat(')')) throw Bad(); return v; }
            if (char.IsDigit(Peek()) || Peek() == '.')
            {
                int i = pos; while (pos < text.Length && (char.IsDigit(text[pos]) || text[pos] == '.')) pos++;
                if (pos < text.Length && text[pos] is 'e' or 'E')
                {
                    pos++; if (pos < text.Length && text[pos] is '+' or '-') pos++;
                    while (pos < text.Length && char.IsDigit(text[pos])) pos++;
                }
                if (!double.TryParse(text[i..pos], NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) throw Bad();
                Quantity q = new(d);
                if (char.IsLetter(Peek()) || Peek() == '°') q = q.Mul(Quantity.Unit(Name()));
                return q;
            }
            var name = Name();
            if (!Eat('(')) return Find(name);
            var x = Expr(); Quantity? y = Eat(';') ? Expr() : null;
            if (!Eat(')')) throw Bad();
            var fn = name.ToLowerInvariant();
            if (fn is "min" or "max")
            {
                if (y == null) throw Bad(); x.Same(y.Value);
                return (fn == "min") == (x.Value < y.Value.Value) ? x : y.Value;
            }
            if (y != null) throw Bad();
            if (fn == "abs") return x with { Value = Math.Abs(x.Value) };
            if (fn == "round") return x with { Value = Math.Round(x.Value) };
            if (fn == "sqrt" && x.Length % 2 == 0 && x.Angle % 2 == 0) return new(Math.Sqrt(x.Value), x.Length / 2, x.Angle / 2);
            if (!x.Scalar) x.Same(new(1, 0, 1));
            double a = x.Value * Math.PI / 180;
            return new(fn switch { "sin" => Math.Sin(a), "cos" => Math.Cos(a), "tan" => Math.Tan(a), _ => throw Bad() });
        }
        Quantity Expr(int min = 0)
        {
            if (++depth > 48) throw Bad();
            Quantity v;
            if (Eat('-')) v = Expr(3).Mul(new(-1)); else if (Eat('+')) v = Expr(3); else v = Atom();
            while (true)
            {
                var op = Peek(); int priority = op switch { '+' or '-' => 1, '*' or '/' => 2, '^' => 3, _ => -1 };
                if (priority < min) break;
                pos++; var b = Expr(priority + (op == '^' ? 0 : 1));
                if (op is '+' or '-')
                {
                    v.Same(b); v = v with { Value = v.Value + (op == '+' ? b.Value : -b.Value) };
                }
                else if (op == '^')
                {
                    if (!b.Scalar || Math.Abs(b.Value) > 12 || b.Value != Math.Truncate(b.Value)) throw Bad();
                    v = new(Math.Pow(v.Value, b.Value), v.Length * (int)b.Value, v.Angle * (int)b.Value);
                }
                else v = v.Mul(b, op == '*' ? 1 : -1);
            }
            depth--;
            if (!double.IsFinite(v.Value) || Math.Abs(v.Value) > 1e15 || Math.Abs((long)v.Length) > 32 || Math.Abs((long)v.Angle) > 32) throw Bad();
            return v;
        }
        var result = Expr(); if (Peek() != '\0') throw Bad(); return result;
    }
}
