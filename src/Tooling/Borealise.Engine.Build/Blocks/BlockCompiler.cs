// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

#pragma warning disable CA1305 // what is put into the code is text and whole numbers; Digits writes the others

namespace Borealise.Engine.Build.Blocks;

/// <param name="Block">The id of the block it is about; null: the whole file.</param>
public sealed record BlockProblem(string? Block, string What);

/// <summary>
/// Makes C# of the blocks of one object: <c>Player.blocks.json</c>, as Blockly keeps a workspace, becomes <c>Player.cs</c>, a component
/// like any other. What a block is in C# stands in the table (<c>page/blocks.json</c>), next to its words; methods with a
/// <c>[Block]</c> of the game's own scripts join the table.
/// </summary>
public sealed partial class BlockCompiler
{
    private enum Kind
    {
        Number,
        Text,
        Bool,
        Object,
        None,
    }

    private const int MaxDepth = 12000;

    private readonly Dictionary<string, JObject> _table;
    private readonly List<BlockProblem> _problems = [];
    private readonly Dictionary<string, (string Name, string Type)> _variables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal); // C# names of what people named, by kind and name
    private readonly SortedDictionary<string, List<string>> _events = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Name, bool Returns, List<string> Inputs)> _functions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);
    private readonly List<string> _fields = [];
    private readonly StringBuilder _body = new();
    private int _count;
    private bool _waits;

    private sealed record Scope(bool Other, string? Made, IReadOnlyDictionary<string, string> Inputs, bool Returns);

    private BlockCompiler(IEnumerable<JObject> table) => _table = table.ToDictionary(r => r.Value<string>("type")!, StringComparer.Ordinal);

    /// <summary>The blocks everybody has.</summary>
    public static JArray Table { get; } = JArray.Parse(BlockPage.Text("blocks.json"));

    /// <summary>The class under them all.</summary>
    public static string Base { get; } = BlockPage.Text("BlockObject.txt");

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,59}$")]
    public static partial Regex ValidName();

    /// <param name="json">The workspace.</param>
    /// <param name="own">The game's own blocks (<see cref="OwnBlocks"/>).</param>
    /// <returns>The script, or null with what is wrong.</returns>
    public static string? Compile(string name, string json, IEnumerable<JObject> own, out IReadOnlyList<BlockProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(own);
        var compiler = new BlockCompiler(Table.OfType<JObject>().Concat(own).DistinctBy(r => r.Value<string>("type")));
        problems = compiler._problems;
        JObject file;
        try
        {
            using var reader = new JsonTextReader(new StringReader(json)) { MaxDepth = MaxDepth };
            file = JObject.Load(reader);
        }
        catch (JsonException ex)
        {
            compiler._problems.Add(new BlockProblem(null, "The file cannot be read: " + ex.Message));
            return null;
        }

        var code = compiler.Write(name, file);
        return compiler._problems.Count == 0 ? code : null;
    }

    private string Write(string name, JObject file)
    {
        foreach (var variable in (file["variables"] as JArray ?? []).OfType<JObject>())
        {
            _variables[variable.Value<string>("id") ?? ""] = (variable.Value<string>("name") ?? "", variable.Value<string>("type") ?? "");
        }

        var stacks = (file["blocks"]?["blocks"] as JArray ?? []).OfType<JObject>().Where(b => !Disabled(b)).ToList();
        foreach (var own in stacks.Where(IsFunction))
        {
            _functions[Field(own, "NAME")] = (Name("block", Field(own, "NAME")), Type(own) == "procedures_defreturn", [.. (own["extraState"]?["params"] as JArray ?? []).OfType<JObject>().Select(p => p.Value<string>("id") ?? "").Distinct()]);
        }

        FindWaiting(stacks);
        foreach (var stack in stacks)
        {
            Stack(stack);
        }

        var code = new StringBuilder($"// Made of blocks: {name}.blocks.json. The Blocks page writes this file again whenever they change.\nusing System;\nusing System.Collections.Generic;\nusing System.Threading.Tasks;\nusing Borealise.Engine;\nusing Borealise.Engine.Mathematics;\n\n#pragma warning disable CS0162 // blocks under a \"stop\"\n\nnamespace Blocks;\n\npublic sealed class {name} : BlockObject\n{{\n");
        foreach (var (id, (variable, type)) in _variables)
        {
            code.Append(type switch
            {
                "" when _names.TryGetValue("my:" + variable, out var number) => $"    public float {number};\n",
                "Numbers" when _names.TryGetValue("list:" + variable, out var list) => $"    private readonly List<float> {list} = [];\n",
                "Texts" when _names.TryGetValue("list:" + variable, out var list) => $"    private readonly List<string> {list} = [];\n",
                _ => "",
            });
        }

        code.Append(string.Concat(_fields));
        foreach (var (at, parameters) in new[] { ("Begin", ""), ("Frame", ""), ("Touched", "GameObject other"), ("Parted", "GameObject other"), ("Heard", "string message, GameObject? sender"), ("Named", "string frame") })
        {
            if (_events.TryGetValue(at, out var lines))
            {
                code.Append($"\n    protected override void {at}({parameters})\n    {{\n{string.Concat(lines)}    }}\n");
            }
        }

        return code.Append(_body).Append("}\n").ToString();
    }

    private void FindWaiting(List<JObject> stacks)
    {
        var bodies = stacks.Where(IsFunction).DistinctBy(b => Field(b, "NAME")).ToDictionary(b => Field(b, "NAME"), b => Under(b).ToList(), StringComparer.Ordinal);
        for (var more = true; more;)
        {
            more = false;
            foreach (var (name, inside) in bodies)
            {
                if (!_waiting.Contains(name) && inside.Any(b => Waits(b) || (Type(b) == "procedures_callnoreturn" && _waiting.Contains(b["extraState"]?.Value<string>("name") ?? ""))))
                {
                    more = _waiting.Add(name);
                }
            }
        }
    }

    private bool Waits(JObject block) => Type(block) == "controls_whileUntil" || (_table.TryGetValue(Type(block), out var row) && row.Value<string>("cs")!.Contains("await ", StringComparison.Ordinal));

    private static IEnumerable<JObject> Under(JObject block)
    {
        var open = new Stack<JObject>([block]);
        while (open.TryPop(out var one))
        {
            if (one != block)
            {
                yield return one;
            }

            foreach (var input in (one["inputs"] as JObject)?.Properties() ?? [])
            {
                if ((input.Value["block"] ?? input.Value["shadow"]) is JObject inner)
                {
                    open.Push(inner);
                }
            }

            if (Next(one) is { } next)
            {
                open.Push(next);
            }
        }
    }

    private void Stack(JObject hat)
    {
        if (IsFunction(hat))
        {
            Function(hat);
            return;
        }

        if (!_table.TryGetValue(Type(hat), out var row) || row.Value<string>("kind") != "hat")
        {
            if (!_table.ContainsKey(Type(hat)) && Type(hat).StartsWith("be_", StringComparison.Ordinal))
            {
                Wrong(hat, "This block is not there any more.");
            }

            return; // put aside: it does nothing
        }

        if (Next(hat) is not { } first)
        {
            return;
        }

        var at = row.Value<string>("at")!;
        var other = at is "Touched" or "Parted" or "Heard";
        var method = $"When{++_count}";
        var scope = new Scope(other, null, new Dictionary<string, string>(), false);
        Method(method, other ? "GameObject? other" : "", first, scope, "void");
        var call = $"{method}({(at == "Heard" ? "sender" : other ? "other" : "")});";
        var condition = Fill(hat, row, scope, 0);
        (_events.TryGetValue(at, out var lines) ? lines : _events[at] = []).Add(condition.Length == 0 ? $"        {call}\n" : $"        if ({condition})\n        {{\n            {call}\n        }}\n\n");
    }

    private void Method(string name, string parameters, JObject? first, Scope scope, string returns, string last = "")
    {
        var before = _waits;
        _waits = false;
        var inside = new StringBuilder();
        Statements(inside, first, scope, 2);
        var kind = _waits ? returns == "void" ? "async void" : "async Task" : returns == "Task" ? "async Task" : returns;
        _body.Append($"\n    private {kind} {name}({parameters})\n    {{\n{(_waits ? "        var run = Run;\n" : "")}{inside}{last}    }}\n");
        _waits = before;
    }

    private void Function(JObject block)
    {
        var (name, returns, inputs) = _functions[Field(block, "NAME")];
        var own = inputs.Select((id, i) => (id, Name: $"in{i + 1}")).ToDictionary(i => i.id, i => i.Name, StringComparer.Ordinal);
        var scope = new Scope(true, null, own, returns);
        var parameters = "GameObject? other" + string.Concat(own.Values.Select(i => $", float {i}"));
        var waits = _waiting.Contains(Field(block, "NAME"));
        if (returns && waits)
        {
            Wrong(block, "A block that gives a value back cannot wait.");
        }

        Method(name, parameters, Input(block, "STACK"), scope, returns ? "float" : waits ? "Task" : "void", returns ? $"        return {Value(block, "RETURN", Kind.Number, scope, "0f")};\n" : "");
    }

    // ---- what is done

    private void Statements(StringBuilder to, JObject? first, Scope scope, int deep)
    {
        for (var block = first; block is not null; block = Next(block))
        {
            if (!Disabled(block))
            {
                Statement(to, block, scope, deep);
            }
        }
    }

    private string Inside(JObject block, string input, Scope scope, int deep)
    {
        var inside = new StringBuilder();
        Statements(inside, Input(block, input), scope, deep + 1);
        var pad = new string(' ', deep * 4);
        return $"{pad}{{\n{inside}{pad}}}\n";
    }

    private void Statement(StringBuilder to, JObject b, Scope scope, int deep)
    {
        var pad = new string(' ', deep * 4);
        string N(string input, string otherwise) => Value(b, input, Kind.Number, scope, otherwise);
        void After()
        {
            _waits = true;
            to.Append($"{pad}if (run != Run)\n{pad}{{\n{pad}    return;\n{pad}}}\n\n");
        }

        switch (Type(b))
        {
            case "controls_repeat_ext":
                var i = $"i{++_count}";
                to.Append($"{pad}for (var {i} = {N("TIMES", "1f")}; {i} >= 1f; {i}--)\n{Inside(b, "DO", scope, deep)}\n");
                return;
            case "controls_whileUntil":
                _waits = true;
                to.Append($"{pad}for (; run == Run && {(Field(b, "MODE") == "UNTIL" ? "!" : "")}{Value(b, "BOOL", Kind.Bool, scope, "false")}; await NextFrame())\n{Inside(b, "DO", scope, deep)}\n");
                return;
            case "controls_for":
                var (from, end, by, counter) = ($"from{++_count}", $"to{_count}", $"by{_count}", Number(b, scope));
                to.Append($"{pad}var ({from}, {end}, {by}) = ({N("FROM", "1f")}, {N("TO", "10f")}, MathF.Max(MathF.Abs({N("BY", "1f")}), 0.001f));\n{pad}for ({counter} = {from}; {from} <= {end} ? {counter} <= {end} : {counter} >= {end}; {counter} += {from} <= {end} ? {by} : -{by})\n{Inside(b, "DO", scope, deep)}\n");
                return;
            case "controls_flow_statements": to.Append(Field(b, "FLOW") == "CONTINUE" ? $"{pad}continue;\n" : $"{pad}break;\n"); return;
            case "controls_if":
                for (var k = 0; k <= Math.Min(b["extraState"]?.Value<int?>("elseIfCount") ?? 0, 50); k++)
                {
                    to.Append($"{pad}{(k > 0 ? "else " : "")}if ({Value(b, $"IF{k}", Kind.Bool, scope, "false")})\n{Inside(b, $"DO{k}", scope, deep)}");
                }

                to.Append(Input(b, "ELSE") is null ? "\n" : $"{pad}else\n{Inside(b, "ELSE", scope, deep)}\n");
                return;
            case "variables_set": to.Append($"{pad}{Number(b, scope)} = {N("VALUE", "0f")};\n"); return;
            case "math_change": to.Append($"{pad}{Number(b, scope)} += {N("DELTA", "1f")};\n"); return;
            case "procedures_callnoreturn":
                var waits = _waiting.Contains(b["extraState"]?.Value<string>("name") ?? "");
                to.Append($"{pad}{(waits ? "await " : "")}{Call(b, scope)};\n");
                if (waits)
                {
                    After();
                }

                return;
            case "procedures_ifreturn":
                to.Append($"{pad}if ({Value(b, "CONDITION", Kind.Bool, scope, "false")})\n{pad}{{\n{pad}    return{(scope.Returns ? " " + N("VALUE", "0f") : "")};\n{pad}}}\n\n");
                return;
        }

        if (!_table.TryGetValue(Type(b), out var row))
        {
            Wrong(b, "This block is not there any more.");
            return;
        }

        var code = Fill(b, row, scope, deep);
        if (scope.Returns && code.Contains("return;", StringComparison.Ordinal))
        {
            code = code.Replace("return;", "return 0f;", StringComparison.Ordinal);
        }

        to.Append(pad).Append(code.TrimEnd('\n').Replace("\n", "\n", StringComparison.Ordinal)).Append('\n');
        if (code.Contains("await ", StringComparison.Ordinal))
        {
            After();
        }
    }

    // ---- values

    private string Value(JObject block, string input, Kind wanted, Scope scope, string? otherwise)
    {
        if (Input(block, input) is not { } inner)
        {
            if (otherwise is null)
            {
                Wrong(block, "Something is missing in it: drag a value into the empty place.");
            }

            return otherwise ?? "null";
        }

        var (code, kind) = Expression(inner, scope);
        return As(inner, code, kind, wanted);
    }

    private string As(JObject block, string code, Kind kind, Kind wanted)
    {
        if (kind == wanted || kind == Kind.None)
        {
            return code;
        }

        switch (wanted, kind)
        {
            case (Kind.Text, _): return $"Str({code})";
            case (Kind.Bool, Kind.Object): return $"Is({code})";
            case (Kind.Number, Kind.Bool): return $"({code} ? 1f : 0f)";
            default:
                static string Say(Kind k) => k switch { Kind.Number => "a number", Kind.Text => "a text", Kind.Bool => "a yes or no", _ => "an object" };
                Wrong(block, $"This is {Say(kind)}, and {Say(wanted)} belongs here.");
                return "default";
        }
    }

    private (string Code, Kind Kind) Expression(JObject b, Scope scope)
    {
        string N(string input, string otherwise = "0f") => Value(b, input, Kind.Number, scope, otherwise);
        string B(string input) => Value(b, input, Kind.Bool, scope, "false");
        switch (Type(b))
        {
            case "math_number": return (Digits(double.TryParse(Field(b, "NUM"), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0), Kind.Number);
            case "logic_boolean": return (Field(b, "BOOL") == "TRUE" ? "true" : "false", Kind.Bool);
            case "logic_negate": return ($"!{B("BOOL")}", Kind.Bool);
            case "logic_operation": return ($"({B("A")} {(Field(b, "OP") == "OR" ? "||" : "&&")} {B("B")})", Kind.Bool);
            case "logic_compare": return (Compare(b, scope), Kind.Bool);
            case "logic_ternary":
                var (yes, kind) = Input(b, "THEN") is { } then ? Expression(then, scope) : ("0f", Kind.Number);
                return ($"({B("IF")} ? {yes} : {Value(b, "ELSE", kind, scope, kind switch { Kind.Text => "\"\"", Kind.Bool => "false", Kind.Object => "null", _ => "0f" })})", kind);
            case "math_arithmetic":
                var (x, y) = (N("A"), N("B"));
                return (Field(b, "OP") switch { "ADD" => $"({x} + {y})", "MINUS" => $"({x} - {y})", "MULTIPLY" => $"({x} * {y})", "DIVIDE" => $"Over({x}, {y})", _ => $"MathF.Pow({x}, {y})" }, Kind.Number);
            case "math_single":
                var one = N("NUM");
                return (Field(b, "OP") switch { "ROOT" => $"MathF.Sqrt(MathF.Max({one}, 0f))", "ABS" => $"MathF.Abs({one})", "NEG" => $"(-({one}))", "LN" => $"MathF.Log(MathF.Max({one}, 0.000001f))", "LOG10" => $"MathF.Log10(MathF.Max({one}, 0.000001f))", "EXP" => $"MathF.Exp({one})", _ => $"MathF.Pow(10f, {one})" }, Kind.Number);
            case "math_trig":
                var turn = N("NUM");
                return (Field(b, "OP") switch { "SIN" => $"MathF.Sin({turn} * Mathf.Deg2Rad)", "COS" => $"MathF.Cos({turn} * Mathf.Deg2Rad)", "TAN" => $"MathF.Tan({turn} * Mathf.Deg2Rad)", "ASIN" => $"(MathF.Asin(Math.Clamp({turn}, -1f, 1f)) * Mathf.Rad2Deg)", "ACOS" => $"(MathF.Acos(Math.Clamp({turn}, -1f, 1f)) * Mathf.Rad2Deg)", _ => $"(MathF.Atan({turn}) * Mathf.Rad2Deg)" }, Kind.Number);
            case "math_round": return ($"MathF.{Field(b, "OP") switch { "ROUNDUP" => "Ceiling", "ROUNDDOWN" => "Floor", _ => "Round" }}({N("NUM")})", Kind.Number);
            case "math_modulo": return ($"Rest({N("DIVIDEND")}, {N("DIVISOR")})", Kind.Number);
            case "math_random_int": return ($"Any({N("FROM")}, {N("TO")})", Kind.Number);
            case "math_constrain": return ($"MathF.Min(MathF.Max({N("VALUE")}, {N("LOW")}), {N("HIGH")})", Kind.Number);
            case "text": return (Quote(Field(b, "TEXT")), Kind.Text);
            case "text_join":
                var parts = Enumerable.Range(0, Math.Clamp(b["extraState"]?.Value<int?>("itemCount") ?? 2, 0, 50)).Select(i => Value(b, $"ADD{i}", Kind.Text, scope, "\"\"")).ToList();
                return (parts.Count == 0 ? "\"\"" : $"({string.Join(" + ", parts)})", Kind.Text);
            case "text_length": return ($"((float){Value(b, "VALUE", Kind.Text, scope, "\"\"")}.Length)", Kind.Number);
            case "variables_get": return (Number(b, scope), Kind.Number);
            case "procedures_callreturn": return (Call(b, scope), Kind.Number);
        }

        if (!_table.TryGetValue(Type(b), out var row))
        {
            Wrong(b, "This block is not there any more.");
            return ("default", Kind.None);
        }

        if (Type(b) == "be_other" && !scope.Other)
        {
            Wrong(b, "There is no other object here: use it under \"touches\" or \"I receive\".");
        }

        if (Type(b) == "be_made")
        {
            if (scope.Made is null)
            {
                Wrong(b, "Use it inside \"make a new\".");
            }

            return (scope.Made ?? "null", Kind.Object);
        }

        var gives = row.Value<string>("out") switch { "Number" => Kind.Number, "Text" => Kind.Text, "Bool" => Kind.Bool, "Object" => Kind.Object, _ => ListType(b) == "Texts" ? Kind.Text : Kind.Number };
        return (Fill(b, row, scope, 0), gives);
    }

    /// <summary>A row's C# with everything in its places.</summary>
    private string Fill(JObject b, JObject row, Scope scope, int deep)
    {
        var number = ++_count;
        var arguments = row["args"] as JObject ?? [];
        var given = new Dictionary<string, string>(StringComparer.Ordinal) { ["#"] = number.ToString(CultureInfo.InvariantCulture), ["none"] = ListType(b) == "Texts" ? "\"\"" : "0f" };
        var code = row.Value<string>("cs")!;
        foreach (var (name, value) in arguments)
        {
            var arg = (JObject)value!;
            if (arg["do"] is not null)
            {
                continue;
            }

            if (arg["in"] is { } type)
            {
                var kind = type.Type == JTokenType.Null ? ListType(b) == "Texts" ? Kind.Text : Kind.Number : type.Value<string>() switch { "Number" => Kind.Number, "Text" => Kind.Text, "Bool" => Kind.Bool, _ => Kind.Object };
                given[name] = Value(b, name, kind, scope, kind switch { Kind.Number => "0f", Kind.Text => "\"\"", Kind.Bool => "false", _ => null });
            }
            else if (arg["var"] is not null)
            {
                given[name] = Variable(b, Field(b, name));
            }
            else if (arg["num"] is not null)
            {
                given[name] = Digits(double.TryParse(Field(b, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0);
            }
            else if (arg["pick"] is JArray pick)
            {
                var chosen = Field(b, name);
                if (!pick.Any(p => p[0]!.Value<string>() == chosen))
                {
                    chosen = pick[0]![0]!.Value<string>()!; // only what the table has goes into the code
                }

                given[name] = code.Contains("{" + name + "}(", StringComparison.Ordinal) || code.Contains("." + "{" + name + "}", StringComparison.Ordinal) || Raw(chosen) ? chosen : Quote(chosen);
            }
            else
            {
                given[name] = Quote(Field(b, name));
                if (arg["asset"] is not null && Field(b, name).Length == 0)
                {
                    Wrong(b, "Pick a file in it. The project has none of this kind yet, or it was removed.");
                }
            }
        }

        return Places().Replace(code, m =>
        {
            var key = m.Groups[1].Value;
            if (key.StartsWith("DO", StringComparison.Ordinal))
            {
                var made = m.Groups[2].Success ? "made" + number : null;
                return Inside(b, "DO", made is null ? scope : scope with { Made = made }, deep).TrimEnd('\n');
            }

            return given.TryGetValue(key, out var code) ? code : m.Value;
        }).Replace("\n{", "\n{", StringComparison.Ordinal);
    }

    // Words of C# the table picks between, as they are.
    private static bool Raw(string chosen) => chosen is "true" or "false" || chosen.EndsWith(';') || chosen.EndsWith('f') && char.IsDigit(chosen[0]);

    [GeneratedRegex(@"\{(#|none|[A-Z]+)(:made\{#\})?\}")]
    private static partial Regex Places();

    private string Compare(JObject b, Scope scope)
    {
        var op = Field(b, "OP") switch { "EQ" => "==", "NEQ" => "!=", "LT" => "<", "LTE" => "<=", "GT" => ">", _ => ">=" };
        if (Input(b, "A") is not { } a || Input(b, "B") is not { } c)
        {
            Wrong(b, "Something is missing in it: drag a value into the empty place.");
            return "false";
        }

        var ((left, one), (right, two)) = (Expression(a, scope), Expression(c, scope));
        var both = one == Kind.Text || two == Kind.Text ? Kind.Text : one == two ? one : Kind.Number;
        if (both is Kind.Text or Kind.Object or Kind.Bool && op is not ("==" or "!="))
        {
            Wrong(b, "Only numbers are smaller or larger.");
        }

        return $"({As(a, left, one, both)} {op} {As(c, right, two, both)})";
    }

    private string ListType(JObject block) => _variables.TryGetValue(Field(block, "VAR"), out var variable) ? variable.Type : "";

    /// <summary>A variable of this object, or an input of a block of one's own.</summary>
    private string Number(JObject block, Scope scope) => scope.Inputs.TryGetValue(Field(block, "VAR"), out var input) ? input : Variable(block, Field(block, "VAR"));

    private string Variable(JObject block, string id)
    {
        if (!_variables.TryGetValue(id, out var variable))
        {
            Wrong(block, "Its variable is gone.");
            return "default";
        }

        return variable.Type switch
        {
            "Game" or "Text" => Quote(variable.Name),
            "Numbers" or "Texts" => Name("list", variable.Name),
            _ => Name("my", variable.Name),
        };
    }

    private string Call(JObject b, Scope scope)
    {
        var name = b["extraState"]?.Value<string>("name") ?? "";
        if (!_functions.TryGetValue(name, out var function))
        {
            Wrong(b, $"There is no block \"{name}\" of your own any more.");
            return "default";
        }

        return $"{function.Name}({(scope.Other ? "other" : "null")}{string.Concat(function.Inputs.Select((_, i) => ", " + Value(b, $"ARG{i}", Kind.Number, scope, "0f")))})";
    }

    /// <summary>A name people gave as one C# takes, with a word before it so that it meets nothing else: "life points" is <c>MyLifePoints</c>.</summary>
    private string Name(string kind, string name)
    {
        if (_names.TryGetValue($"{kind}:{name}", out var known))
        {
            return known;
        }

        var plain = new StringBuilder(char.ToUpperInvariant(kind[0]) + kind[1..]);
        var start = true;
        foreach (var c in name.Replace('ł', 'l').Replace('Ł', 'L').Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                plain.Append(start ? char.ToUpperInvariant(c) : c);
                start = false;
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                start = true;
            }
        }

        var free = plain.ToString();
        for (var n = 2; _names.ContainsValue(free) || free.Length == kind.Length; n++)
        {
            free = plain + n.ToString(CultureInfo.InvariantCulture);
        }

        return _names[$"{kind}:{name}"] = free;
    }

    // ---- reading

    private static string Type(JObject block) => block.Value<string>("type") ?? "";

    private static bool IsFunction(JObject block) => Type(block).StartsWith("procedures_def", StringComparison.Ordinal);

    private static bool Disabled(JObject block) => block["disabledReasons"] is JArray { Count: > 0 } || block["enabled"]?.Value<bool>() == false;

    private static JObject? Next(JObject block) => block["next"]?["block"] as JObject;

    private static JObject? Input(JObject block, string name) => (block["inputs"]?[name]?["block"] ?? block["inputs"]?[name]?["shadow"]) as JObject;

    private static string Field(JObject block, string name) => block["fields"]?[name] switch
    {
        JObject variable => variable.Value<string>("id") ?? "",
        JValue value => Convert.ToString(value.Value, CultureInfo.InvariantCulture) ?? "",
        _ => "",
    };

    private void Wrong(JObject block, string what) => _problems.Add(new BlockProblem(block.Value<string>("id"), what));

    private static string Quote(string text) => JsonConvert.ToString(text);

    private static string Digits(double number) => double.IsFinite(number) ? ((float)number).ToString("0.######", CultureInfo.InvariantCulture) + "f" : "0f";

    // ---- the game's own blocks

    [GeneratedRegex(@"\[Block\(""((?:[^""\\]|\\.)*)""\)\]\s*public\s+(static\s+)?(?:async\s+)?(void|float|int|string|bool|GameObject\??)\s+(\w+)\s*\(([^)]*)\)")]
    private static partial Regex OwnBlock();

    [GeneratedRegex(@"\bclass\s+(\w+)")]
    private static partial Regex ClassName();

    [GeneratedRegex(@"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline)]
    private static partial Regex Namespace();

    /// <summary>Rows for the methods with a <c>[Block]</c> in the scripts. Read from the text: the scripts may not compile right now.</summary>
    public static IReadOnlyList<JObject> OwnBlocks(IEnumerable<string> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        var rows = new List<JObject>();
        foreach (var script in scripts)
        {
            foreach (Match method in OwnBlock().Matches(script))
            {
                if (ClassName().Matches(script).LastOrDefault(c => c.Index < method.Index) is not { } owner)
                {
                    continue;
                }

                var type = "global::" + (Namespace().Match(script) is { Success: true } space ? space.Groups[1].Value + "." : "") + owner.Groups[1].Value;
                var (words, isStatic, gives, name) = (Regex.Unescape(method.Groups[1].Value), method.Groups[2].Success, method.Groups[3].Value.TrimEnd('?'), method.Groups[4].Value);
                var (arguments, passed) = (new JObject(), new List<string>());
                var known = true;
                foreach (var parameter in method.Groups[5].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = parameter.Split('=')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var place = "P" + (char)('A' + passed.Count);
                    var kind = parts.Length == 2 ? parts[0].TrimEnd('?') switch { "float" or "int" => "Number", "string" => "Text", "bool" => "Bool", "GameObject" => "Object", _ => null } : null;
                    known &= kind is not null && passed.Count < 26;
                    if (!known)
                    {
                        break;
                    }

                    arguments[place] = new JObject { ["in"] = kind };
                    passed.Add(parts[0] == "int" ? $"(int){{{place}}}" : $"{{{place}}}");
                    var spot = new Regex("%" + Regex.Escape(parts[1]) + @"\b");
                    words = spot.IsMatch(words) ? spot.Replace(words, "%" + place, 1) : $"{words} %{place}";
                }

                if (!known)
                {
                    continue;
                }

                var target = type;
                if (!isStatic)
                {
                    arguments["O"] = new JObject { ["in"] = "Object" };
                    words = "%O: " + words;
                    target = $"{{O}}?.GetComponent<{type}>()?";
                }

                var call = $"{target}.{name}({string.Join(", ", passed)})";
                var row = new JObject { ["cat"] = "mine", ["type"] = $"be_own_{owner.Groups[1].Value}_{name}", ["kind"] = gives == "void" ? "do" : "value", ["en"] = words, ["pl"] = words };
                if (gives != "void")
                {
                    row["out"] = gives switch { "string" => "Text", "bool" => "Bool", "GameObject" => "Object", _ => "Number" };
                    call = isStatic ? call : gives switch { "string" => $"({call} ?? \"\")", "bool" => $"({call} ?? false)", "GameObject" => $"({call})", _ => $"((float)({call} ?? 0))" };
                }

                (row["cs"], row["args"]) = (gives == "void" ? call + ";" : call, arguments);
                rows.Add(row);
            }
        }

        return rows;
    }
}
