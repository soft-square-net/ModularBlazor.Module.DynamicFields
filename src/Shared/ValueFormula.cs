// Shared, one source file for two assemblies: Core compiles it in its field namespace (the server's checks) and
// DynamicFields.Rendering in its own (the renderer and the editor in the browser), so a formula means the same
// on both sides. No dependencies beyond the BCL.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Logic;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// Something wrong with a rule or a formula, for the person writing it: an English template with <c>{0}</c> placeholders
/// (the builder looks the template up in its translations) and its arguments.
/// </summary>
public sealed record RuleText(string Text, params object[] Args)
{
    public override string ToString() => string.Format(CultureInfo.InvariantCulture, Text, Args);
}

/// <summary>A function a formula can call, for the builder's help list: <c>round(number, decimals)</c>.</summary>
public sealed record FormulaFunction(string Name, string Signature, string Description, int MinArgs, int MaxArgs);

/// <summary>
/// The formula of a calculated value, such as <c>price * quantity</c>, <c>concat(firstName, " ", lastName)</c> or
/// <c>days(startDate, endDate) + 1</c>. A name is another value of the same field, by its key; the rest is numbers, text
/// in quotes, <c>true</c>, <c>false</c>, the operators <c>+ - * / % = != &lt; &lt;= &gt; &gt;= and or not</c> and the
/// functions in <see cref="Functions"/>. A formula only computes: it reads nothing but the values it is given (no clock,
/// no requests), so the browser and the server get the same answer.
/// <para>
/// Values are numbers (<see cref="decimal"/>), text, yes/no, dates (<see cref="DateOnly"/>), moments
/// (<see cref="DateTimeOffset"/>), lists, or nothing (<c>null</c>: an empty value). Arithmetic on an empty value gives
/// an empty result, as does dividing by zero; text functions read an empty value as empty text.
/// </para>
/// </summary>
public sealed class ValueFormula
{
    public const int MaxLength = 1000;
    private const int MaxDepth = 40;
    private const int MaxTextLength = 20_000;

    /// <summary>Every function, in the order the builder lists them.</summary>
    public static IReadOnlyList<FormulaFunction> Functions { get; } =
    [
        new("concat", "concat(a, b, …)", "Joins the values into one text.", 1, int.MaxValue),
        new("join", "join(\", \", a, b, …)", "Joins the values that are not empty, with the first text between them.", 2, int.MaxValue),
        new("if", "if(condition, then, otherwise)", "One value when the condition holds, the other when it does not.", 3, 3),
        new("coalesce", "coalesce(a, b, …)", "The first value that is not empty.", 1, int.MaxValue),
        new("empty", "empty(a)", "True when the value is empty.", 1, 1),
        new("sum", "sum(a, b, …)", "Adds numbers; empty values are skipped.", 1, int.MaxValue),
        new("avg", "avg(a, b, …)", "The average of the numbers that are not empty.", 1, int.MaxValue),
        new("min", "min(a, b, …)", "The smallest number or the earliest date.", 1, int.MaxValue),
        new("max", "max(a, b, …)", "The largest number or the latest date.", 1, int.MaxValue),
        new("count", "count(a)", "How many values a list has.", 1, int.MaxValue),
        new("round", "round(number, decimals)", "Rounds a number, to whole numbers when no decimals are given.", 1, 2),
        new("floor", "floor(number)", "Rounds a number down.", 1, 1),
        new("ceil", "ceil(number)", "Rounds a number up.", 1, 1),
        new("abs", "abs(number)", "A number without its minus sign.", 1, 1),
        new("number", "number(text)", "Text read as a number.", 1, 1),
        new("text", "text(a)", "Any value as text.", 1, 1),
        new("len", "len(text)", "How many characters a text has.", 1, 1),
        new("words", "words(text)", "How many words a text has.", 1, 1),
        new("upper", "upper(text)", "Text in capital letters.", 1, 1),
        new("lower", "lower(text)", "Text in small letters.", 1, 1),
        new("trim", "trim(text)", "Text without spaces at its ends.", 1, 1),
        new("left", "left(text, n)", "The first n characters of a text.", 2, 2),
        new("right", "right(text, n)", "The last n characters of a text.", 2, 2),
        new("replace", "replace(text, find, with)", "Text with every find replaced.", 3, 3),
        new("days", "days(from, to)", "How many days from one date to another.", 2, 2),
        new("addDays", "addDays(date, n)", "A date n days later (earlier when n is negative).", 2, 2),
        new("year", "year(date)", "The year of a date.", 1, 1),
        new("month", "month(date)", "The month of a date, 1 to 12.", 1, 1),
        new("day", "day(date)", "The day of the month of a date.", 1, 1),
    ];

    private static readonly Dictionary<string, FormulaFunction> ByName = Functions.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

    private readonly Node _root;

    private ValueFormula(Node root, IReadOnlyList<string> references)
    {
        _root = root;
        References = references;
    }

    /// <summary>The keys of the values the formula reads, each once, in the order they appear.</summary>
    public IReadOnlyList<string> References { get; }

    /// <summary>Reads a formula; when it has a mistake, <paramref name="error"/> says what.</summary>
    public static bool TryParse(string? text, out ValueFormula? formula, out RuleText? error)
    {
        formula = null;
        error = null;
        var source = text ?? "";
        if (source.Trim().Length == 0)
        {
            error = new("The formula is empty.");
            return false;
        }
        if (source.Length > MaxLength)
        {
            error = new("The formula is longer than {0} characters.", MaxLength);
            return false;
        }
        try
        {
            var parser = new Parser(Tokenize(source));
            var root = parser.ParseAll();
            formula = new ValueFormula(root, parser.References);
            return true;
        }
        catch (FormulaException e)
        {
            error = e.Problem;
            return false;
        }
    }

    /// <summary>
    /// The formula's result; <paramref name="read"/> gives a named value (null: empty). Never throws for bad input: what
    /// cannot be computed is empty.
    /// </summary>
    public object? Evaluate(Func<string, object?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            return _root.Eval(read);
        }
        catch (Exception e) when (e is OverflowException or ArgumentOutOfRangeException or DivideByZeroException or FormatException)
        {
            return null;
        }
    }

    // ---- values ----------------------------------------------------------------------------------------------------

    /// <summary>Whether a value counts as empty: nothing, blank text, or a list of nothing.</summary>
    internal static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string s => s.Trim().Length == 0,
        IReadOnlyList<object?> list => list.All(IsEmpty),
        _ => false
    };

    internal static bool Truthy(object? value) => value switch
    {
        null => false,
        bool b => b,
        decimal d => d != 0,
        _ => !IsEmpty(value)
    };

    internal static string ToText(object? value) => value switch
    {
        null => "",
        string s => s,
        bool b => b ? "true" : "false",
        decimal d => Number(d),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset moment => moment.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
        IReadOnlyList<object?> list => string.Join(", ", list.Where(i => !IsEmpty(i)).Select(ToText)),
        _ => value.ToString() ?? ""
    };

    /// <summary>A number as text, without trailing zeros: 2.50 is <c>2.5</c>.</summary>
    internal static string Number(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);

    internal static decimal? ToNumber(object? value) => value switch
    {
        decimal d => d,
        string s when decimal.TryParse(s.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) => n,
        _ => null
    };

    internal static DateOnly? ToDate(object? value) => value switch
    {
        DateOnly d => d,
        DateTimeOffset m => DateOnly.FromDateTime(m.DateTime),
        string s when DateOnly.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) => d,
        _ => null
    };

    private static IEnumerable<object?> Flat(IEnumerable<object?> values)
    {
        foreach (var value in values)
            if (value is IReadOnlyList<object?> list)
                foreach (var item in Flat(list)) yield return item;
            else yield return value;
    }

    private static string Capped(string text) => text.Length <= MaxTextLength ? text : text[..MaxTextLength];

    private sealed class FormulaException(RuleText problem) : Exception(problem.ToString())
    {
        public RuleText Problem { get; } = problem;
    }

    // ---- the tree --------------------------------------------------------------------------------------------------

    private abstract class Node
    {
        public abstract object? Eval(Func<string, object?> read);
    }

    private sealed class Literal(object? value) : Node
    {
        public override object? Eval(Func<string, object?> read) => value;
    }

    private sealed class Reference(string key) : Node
    {
        public override object? Eval(Func<string, object?> read) => read(key);
    }

    private sealed class Unary(string op, Node operand) : Node
    {
        public override object? Eval(Func<string, object?> read)
        {
            var value = operand.Eval(read);
            return op == "not" ? !Truthy(value) : ToNumber(value) is { } n ? -n : null;
        }
    }

    private sealed class Binary(string op, Node left, Node right) : Node
    {
        public override object? Eval(Func<string, object?> read)
        {
            var a = left.Eval(read);
            if (op == "and") return Truthy(a) && Truthy(right.Eval(read));
            if (op == "or") return Truthy(a) || Truthy(right.Eval(read));
            var b = right.Eval(read);
            switch (op)
            {
                case "=": return Same(a, b);
                case "!=": return !Same(a, b);
                case "<": return Order(a, b) is { } lt && lt < 0;
                case "<=": return Order(a, b) is { } le && le <= 0;
                case ">": return Order(a, b) is { } gt && gt > 0;
                case ">=": return Order(a, b) is { } ge && ge >= 0;
                case "+":
                    if (a is DateOnly date && ToNumber(b) is { } later) return AddDays(date, later);
                    if (b is DateOnly other && ToNumber(a) is { } more) return AddDays(other, more);
                    if (a is string || b is string) return a is null && b is null ? null : Capped(ToText(a) + ToText(b));
                    return ToNumber(a) is { } x && ToNumber(b) is { } y ? x + y : null;
                case "-":
                    if (a is DateOnly from && b is DateOnly to) return (decimal)(from.DayNumber - to.DayNumber);
                    if (a is DateOnly day && ToNumber(b) is { } back) return AddDays(day, -back);
                    return ToNumber(a) is { } l && ToNumber(b) is { } r ? l - r : null;
                case "*":
                    return ToNumber(a) is { } p && ToNumber(b) is { } q ? p * q : null;
                case "/":
                    return ToNumber(a) is { } n && ToNumber(b) is { } d && d != 0 ? n / d : null;
                case "%":
                    return ToNumber(a) is { } m && ToNumber(b) is { } k && k != 0 ? m % k : null;
                default:
                    return null;
            }
        }

        private static bool Same(object? a, object? b)
        {
            if (IsEmpty(a) || IsEmpty(b)) return IsEmpty(a) && IsEmpty(b);
            if (a is bool || b is bool) return Truthy(a) == Truthy(b);
            if ((a is decimal || b is decimal) && ToNumber(a) is { } x && ToNumber(b) is { } y) return x == y;
            if ((a is DateOnly || b is DateOnly) && ToDate(a) is { } d && ToDate(b) is { } e) return d == e;
            return string.Equals(ToText(a).Trim(), ToText(b).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static int? Order(object? a, object? b)
        {
            if (IsEmpty(a) || IsEmpty(b)) return null;
            if (a is DateTimeOffset s && b is DateTimeOffset t) return s.CompareTo(t);
            if ((a is DateOnly or DateTimeOffset || b is DateOnly or DateTimeOffset) && ToDate(a) is { } d && ToDate(b) is { } e) return d.CompareTo(e);
            if (ToNumber(a) is { } x && ToNumber(b) is { } y) return x.CompareTo(y);
            return string.Compare(ToText(a), ToText(b), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static object? AddDays(DateOnly date, decimal days)
    {
        var moved = date.DayNumber + decimal.Truncate(days);
        return moved < DateOnly.MinValue.DayNumber || moved > DateOnly.MaxValue.DayNumber ? null : DateOnly.FromDayNumber((int)moved);
    }

    private sealed class Call(string name, IReadOnlyList<Node> args) : Node
    {
        public override object? Eval(Func<string, object?> read)
        {
            // "if" and "coalesce" only compute the branch they take.
            if (name == "if") return Truthy(args[0].Eval(read)) ? args[1].Eval(read) : args[2].Eval(read);
            if (name == "coalesce")
            {
                foreach (var arg in args)
                    if (arg.Eval(read) is var value && !IsEmpty(value)) return value;
                return null;
            }

            var values = args.Select(a => a.Eval(read)).ToList();
            var first = values.Count > 0 ? values[0] : null;
            switch (name)
            {
                case "concat": return Capped(string.Concat(values.Select(ToText)));
                case "join": return Capped(string.Join(ToText(first), Flat(values.Skip(1)).Where(v => !IsEmpty(v)).Select(v => ToText(v).Trim())));
                case "empty": return IsEmpty(first);
                case "sum": return Numbers(values) is { Count: > 0 } all ? all.Sum() : null;
                case "avg": return Numbers(values) is { Count: > 0 } some ? some.Average() : null;
                case "min": return Extreme(values, smallest: true);
                case "max": return Extreme(values, smallest: false);
                case "count": return (decimal)Flat(values).Count(v => !IsEmpty(v));
                case "round":
                    if (ToNumber(first) is not { } rounded) return null;
                    var places = values.Count > 1 ? (int)Math.Clamp(ToNumber(values[1]) ?? 0, 0, 12) : 0;
                    return Math.Round(rounded, places, MidpointRounding.AwayFromZero);
                case "floor": return ToNumber(first) is { } down ? Math.Floor(down) : null;
                case "ceil": return ToNumber(first) is { } up ? Math.Ceiling(up) : null;
                case "abs": return ToNumber(first) is { } signed ? Math.Abs(signed) : null;
                case "number": return ToNumber(first);
                case "text": return IsEmpty(first) ? null : ToText(first);
                case "len": return (decimal)new StringInfo(ToText(first)).LengthInTextElements;
                case "words": return (decimal)ToText(first).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
                case "upper": return ToText(first).ToUpperInvariant();
                case "lower": return ToText(first).ToLowerInvariant();
                case "trim": return ToText(first).Trim();
                case "left": return Cut(ToText(first), ToNumber(values[1]), fromEnd: false);
                case "right": return Cut(ToText(first), ToNumber(values[1]), fromEnd: true);
                case "replace":
                    var find = ToText(values[1]);
                    return find.Length == 0 ? ToText(first) : Capped(ToText(first).Replace(find, ToText(values[2]), StringComparison.Ordinal));
                case "days": return ToDate(first) is { } start && ToDate(values[1]) is { } end ? (decimal)(end.DayNumber - start.DayNumber) : null;
                case "addDays": return ToDate(first) is { } origin && ToNumber(values[1]) is { } add ? AddDays(origin, add) : null;
                case "year": return ToDate(first) is { } y ? (decimal)y.Year : null;
                case "month": return ToDate(first) is { } m ? (decimal)m.Month : null;
                case "day": return ToDate(first) is { } d ? (decimal)d.Day : null;
                default: return null;
            }
        }

        private static List<decimal> Numbers(IEnumerable<object?> values) =>
            Flat(values).Select(ToNumber).Where(n => n is not null).Select(n => n!.Value).ToList();

        private static object? Extreme(IReadOnlyList<object?> values, bool smallest)
        {
            var present = Flat(values).Where(v => !IsEmpty(v)).ToList();
            if (present.Count > 0 && present.All(v => v is DateOnly or DateTimeOffset))
            {
                var dates = present.Select(v => ToDate(v)!.Value).ToList();
                return smallest ? dates.Min() : dates.Max();
            }
            var numbers = Numbers(present);
            return numbers.Count == 0 ? null : smallest ? numbers.Min() : numbers.Max();
        }

        private static string Cut(string text, decimal? count, bool fromEnd)
        {
            var info = new StringInfo(text);
            var n = (int)Math.Clamp(count ?? 0, 0, info.LengthInTextElements);
            if (n == 0) return "";
            return fromEnd ? info.SubstringByTextElements(info.LengthInTextElements - n) : info.SubstringByTextElements(0, n);
        }
    }

    // ---- reading the text ------------------------------------------------------------------------------------------

    private enum TokenKind { Number, Text, Name, Symbol, End }

    private readonly record struct Token(TokenKind Kind, string Value, int At);

    private static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (Digit(c) is not null || (c is '.' or '٫' && i + 1 < source.Length && Digit(source[i + 1]) is not null))
            {
                var start = i;
                var digits = new StringBuilder();
                var dot = false;
                while (i < source.Length)
                {
                    if (Digit(source[i]) is { } digit) digits.Append(digit);
                    else if (source[i] is '.' or '٫' && !dot) { dot = true; digits.Append('.'); }
                    else break;
                    i++;
                }
                tokens.Add(new(TokenKind.Number, digits.ToString(), start));
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                tokens.Add(new(TokenKind.Name, source[start..i], start));
                continue;
            }
            if (Closing(c) is { } close)
            {
                var start = i++;
                var text = new StringBuilder();
                while (i < source.Length && source[i] != close)
                {
                    if (source[i] == '\\' && i + 1 < source.Length)
                    {
                        i++;
                        text.Append(source[i] switch { 'n' => '\n', 't' => '\t', var other => other });
                    }
                    else text.Append(source[i]);
                    i++;
                }
                if (i >= source.Length) throw new FormulaException(new("A text in quotes is not closed."));
                i++;
                tokens.Add(new(TokenKind.Text, text.ToString(), start));
                continue;
            }
            var two = i + 1 < source.Length ? source.Substring(i, 2) : "";
            if (two is "==" or "!=" or "<>" or "<=" or ">=" or "&&" or "||")
            {
                tokens.Add(new(TokenKind.Symbol, two switch { "==" => "=", "<>" => "!=", "&&" => "and", "||" => "or", _ => two }, i));
                i += 2;
                continue;
            }
            if ("+-*/%(),=<>!،×÷−".Contains(c))
            {
                tokens.Add(new(TokenKind.Symbol, c switch { '،' => ",", '!' => "not", '×' => "*", '÷' => "/", '−' => "-", _ => c.ToString() }, i));
                i++;
                continue;
            }
            throw new FormulaException(new("'{0}' can't be used in a formula (position {1}).", c.ToString(), i + 1));
        }
        tokens.Add(new(TokenKind.End, "", source.Length));
        return tokens;
    }

    /// <summary>A digit as ASCII: Arabic-Indic and Persian digits are read as numbers too.</summary>
    private static char? Digit(char c) => c switch
    {
        >= '0' and <= '9' => c,
        >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
        >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
        _ => null
    };

    private static char? Closing(char c) => c switch
    {
        '"' => '"',
        '\'' => '\'',
        '“' => '”',
        '«' => '»',
        _ => null
    };

    private sealed class Parser(List<Token> tokens)
    {
        private int _at;
        private int _depth;
        private readonly List<string> _references = [];

        public IReadOnlyList<string> References => _references;

        private Token Peek => tokens[_at];
        private Token Take() => tokens[_at++];

        private bool Is(string symbol) => Peek is { Kind: TokenKind.Symbol } t && t.Value == symbol;
        private bool IsWord(string word) => Peek is { Kind: TokenKind.Name } t && string.Equals(t.Value, word, StringComparison.OrdinalIgnoreCase);

        public Node ParseAll()
        {
            var node = Or();
            if (Peek.Kind != TokenKind.End) throw Unexpected(Peek);
            return node;
        }

        private static FormulaException Unexpected(Token t) => t.Kind == TokenKind.End
            ? new FormulaException(new("The formula ends too soon."))
            : new FormulaException(new("'{0}' is not expected here (position {1}).", t.Value, t.At + 1));

        private void Deeper()
        {
            if (++_depth > MaxDepth) throw new FormulaException(new("The formula has too many brackets inside each other."));
        }

        private Node Or()
        {
            Deeper();
            var node = And();
            while (Is("or") || IsWord("or"))
            {
                Take();
                node = new Binary("or", node, And());
            }
            _depth--;
            return node;
        }

        private Node And()
        {
            var node = Compare();
            while (Is("and") || IsWord("and"))
            {
                Take();
                node = new Binary("and", node, Compare());
            }
            return node;
        }

        private Node Compare()
        {
            var node = Add();
            while (Peek.Kind == TokenKind.Symbol && Peek.Value is "=" or "!=" or "<" or "<=" or ">" or ">=")
            {
                var op = Take().Value;
                node = new Binary(op, node, Add());
            }
            return node;
        }

        private Node Add()
        {
            var node = Multiply();
            while (Is("+") || Is("-"))
            {
                var op = Take().Value;
                node = new Binary(op, node, Multiply());
            }
            return node;
        }

        private Node Multiply()
        {
            var node = Signed();
            while (Is("*") || Is("/") || Is("%"))
            {
                var op = Take().Value;
                node = new Binary(op, node, Signed());
            }
            return node;
        }

        private Node Signed()
        {
            if (Is("-"))
            {
                Take();
                Deeper();
                var node = new Unary("-", Signed());
                _depth--;
                return node;
            }
            if (Is("not") || (IsWord("not") && !(tokens[_at + 1] is { Kind: TokenKind.Symbol, Value: "(" })))
            {
                Take();
                Deeper();
                var node = new Unary("not", Signed());
                _depth--;
                return node;
            }
            return Primary();
        }

        private Node Primary()
        {
            var token = Take();
            switch (token.Kind)
            {
                case TokenKind.Number:
                    if (!decimal.TryParse(token.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                        throw new FormulaException(new("'{0}' is too large for a number.", token.Value));
                    return new Literal(number);
                case TokenKind.Text:
                    return new Literal(token.Value);
                case TokenKind.Symbol when token.Value == "(":
                    var inner = Or();
                    if (!Is(")")) throw Unexpected(Peek);
                    Take();
                    return inner;
                case TokenKind.Name:
                    if (Is("(")) return Function(token);
                    switch (token.Value.ToLowerInvariant())
                    {
                        case "true": return new Literal(true);
                        case "false": return new Literal(false);
                        case "null": return new Literal(null);
                        case "and" or "or" or "not": throw Unexpected(token);
                    }
                    if (!_references.Contains(token.Value)) _references.Add(token.Value);
                    return new Reference(token.Value);
                default:
                    throw Unexpected(token);
            }
        }

        private Node Function(Token name)
        {
            Take(); // (
            // not(x) is the operator, written as a function.
            if (string.Equals(name.Value, "not", StringComparison.OrdinalIgnoreCase))
            {
                var operand = Or();
                if (!Is(")")) throw Unexpected(Peek);
                Take();
                return new Unary("not", operand);
            }
            if (!ByName.TryGetValue(name.Value, out var function))
                throw new FormulaException(new("There is no function called '{0}'.", name.Value));
            var args = new List<Node>();
            if (!Is(")"))
            {
                args.Add(Or());
                while (Is(","))
                {
                    Take();
                    args.Add(Or());
                }
            }
            if (!Is(")")) throw Unexpected(Peek);
            Take();
            if (args.Count < function.MinArgs || args.Count > function.MaxArgs)
                throw new FormulaException(new("Write it as {0}.", function.Signature));
            return new Call(function.Name, args);
        }
    }
}
