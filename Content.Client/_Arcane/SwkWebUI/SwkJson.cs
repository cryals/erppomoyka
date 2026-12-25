using System.Globalization;
using System.Text;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Sandbox-safe, zero-reflection JSON builder for C# -> WebView state payloads.
/// </summary>
public sealed class SwkJsonWriter
{
    private readonly StringBuilder _sb;
    private readonly Stack<bool> _needsComma = new();

    public SwkJsonWriter(int capacity = 512)
    {
        _sb = new StringBuilder(capacity);
    }

    public SwkJsonWriter StartObject()
    {
        WriteValuePrefix();
        _sb.Append('{');
        _needsComma.Push(false);
        return this;
    }

    public SwkJsonWriter EndObject()
    {
        _needsComma.Pop();
        _sb.Append('}');
        return this;
    }

    public SwkJsonWriter StartArray()
    {
        WriteValuePrefix();
        _sb.Append('[');
        _needsComma.Push(false);
        return this;
    }

    public SwkJsonWriter EndArray()
    {
        _needsComma.Pop();
        _sb.Append(']');
        return this;
    }

    public SwkJsonWriter Property(string name)
    {
        if (_needsComma.Count > 0)
        {
            if (_needsComma.Pop())
                _sb.Append(',');
            _needsComma.Push(false);
        }

        WriteEscapedString(name);
        _sb.Append(':');
        return this;
    }

    public SwkJsonWriter String(string? value)
    {
        WriteValuePrefix();
        if (value == null)
            _sb.Append("null");
        else
            WriteEscapedString(value);
        return this;
    }

    public SwkJsonWriter Number(int value)
    {
        WriteValuePrefix();
        _sb.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public SwkJsonWriter Number(uint value)
    {
        WriteValuePrefix();
        _sb.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public SwkJsonWriter Number(long value)
    {
        WriteValuePrefix();
        _sb.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public SwkJsonWriter Number(float value)
    {
        WriteValuePrefix();
        _sb.Append(float.IsFinite(value) ? value.ToString("G", CultureInfo.InvariantCulture) : "0");
        return this;
    }

    public SwkJsonWriter Number(double value)
    {
        WriteValuePrefix();
        _sb.Append(double.IsFinite(value) ? value.ToString("G", CultureInfo.InvariantCulture) : "0");
        return this;
    }

    public SwkJsonWriter Bool(bool value)
    {
        WriteValuePrefix();
        _sb.Append(value ? "true" : "false");
        return this;
    }

    public SwkJsonWriter Null()
    {
        WriteValuePrefix();
        _sb.Append("null");
        return this;
    }

    public SwkJsonWriter RawJson(string rawJson)
    {
        WriteValuePrefix();
        _sb.Append(rawJson);
        return this;
    }

    public SwkJsonWriter Prop(string name, string? value) => Property(name).String(value);
    public SwkJsonWriter Prop(string name, int value) => Property(name).Number(value);
    public SwkJsonWriter Prop(string name, uint value) => Property(name).Number(value);
    public SwkJsonWriter Prop(string name, long value) => Property(name).Number(value);
    public SwkJsonWriter Prop(string name, float value) => Property(name).Number(value);
    public SwkJsonWriter Prop(string name, double value) => Property(name).Number(value);
    public SwkJsonWriter Prop(string name, bool value) => Property(name).Bool(value);
    public SwkJsonWriter PropNull(string name) => Property(name).Null();
    public SwkJsonWriter PropRaw(string name, string rawJson) => Property(name).RawJson(rawJson);

    public SwkJsonWriter PropColor(string name, Color color)
        => Prop(name, color.ToHexNoAlpha());

    public override string ToString() => _sb.ToString();

    /// <summary>
    /// Escapes an arbitrary string as a JS-safe JSON string literal (including quotes).
    /// </summary>
    public static string QuoteForJs(string value)
    {
        var w = new SwkJsonWriter(value.Length + 16);
        w.String(value);
        return w.ToString();
    }

    private void WriteValuePrefix()
    {
        if (_needsComma.Count == 0)
            return;

        if (_needsComma.Pop())
            _sb.Append(',');

        _needsComma.Push(true);
    }

    private void WriteEscapedString(string value)
    {
        _sb.Append('"');
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '"': _sb.Append("\\\""); break;
                case '\\': _sb.Append("\\\\"); break;
                case '\b': _sb.Append("\\b"); break;
                case '\f': _sb.Append("\\f"); break;
                case '\n': _sb.Append("\\n"); break;
                case '\r': _sb.Append("\\r"); break;
                case '\t': _sb.Append("\\t"); break;
                case '<': _sb.Append("\\u003C"); break;
                case '>': _sb.Append("\\u003E"); break;
                case '&': _sb.Append("\\u0026"); break;
                case '\u2028': _sb.Append("\\u2028"); break;
                case '\u2029': _sb.Append("\\u2029"); break;
                default:
                    if (ch < 0x20)
                    {
                        _sb.Append("\\u");
                        _sb.Append(((int) ch).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        _sb.Append(ch);
                    }
                    break;
            }
        }
        _sb.Append('"');
    }
}

public enum SwkJsonKind : byte
{
    Null,
    Bool,
    Number,
    String,
    Array,
    Object,
}

/// <summary>
/// Sandbox-safe JSON DOM node for WebView -> C# action payloads.
/// </summary>
public sealed class SwkJsonNode
{
    public static readonly SwkJsonNode Empty = new(SwkJsonKind.Object, null, false, 0, null, null, new Dictionary<string, SwkJsonNode>());

    public SwkJsonKind Kind { get; }
    public string? StringValue { get; }
    public bool BoolValue { get; }
    public double NumberValue { get; }
    public List<SwkJsonNode>? ArrayValue { get; }
    public Dictionary<string, SwkJsonNode>? ObjectValue { get; }

    private SwkJsonNode(
        SwkJsonKind kind,
        string? str,
        bool b,
        double num,
        List<SwkJsonNode>? arr,
        Dictionary<string, SwkJsonNode>? obj,
        Dictionary<string, SwkJsonNode>? objFallback = null)
    {
        Kind = kind;
        StringValue = str;
        BoolValue = b;
        NumberValue = num;
        ArrayValue = arr;
        ObjectValue = obj ?? objFallback;
    }

    public static SwkJsonNode NullNode() => new(SwkJsonKind.Null, null, false, 0, null, null);
    public static SwkJsonNode BoolNode(bool b) => new(SwkJsonKind.Bool, null, b, 0, null, null);
    public static SwkJsonNode NumberNode(double n) => new(SwkJsonKind.Number, null, false, n, null, null);
    public static SwkJsonNode StringNode(string s) => new(SwkJsonKind.String, s, false, 0, null, null);
    public static SwkJsonNode ArrayNode(List<SwkJsonNode> arr) => new(SwkJsonKind.Array, null, false, 0, arr, null);
    public static SwkJsonNode ObjectNode(Dictionary<string, SwkJsonNode> obj) => new(SwkJsonKind.Object, null, false, 0, null, obj);

    public SwkJsonNode? Get(string key)
        => ObjectValue != null && ObjectValue.TryGetValue(key, out var node) ? node : null;

    public string GetString(string key, string fallback = "")
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        return node.Kind switch
        {
            SwkJsonKind.String => node.StringValue ?? fallback,
            SwkJsonKind.Number => node.NumberValue.ToString(CultureInfo.InvariantCulture),
            SwkJsonKind.Bool => node.BoolValue ? "true" : "false",
            _ => fallback,
        };
    }

    public int GetInt(string key, int fallback = 0)
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        if (node.Kind == SwkJsonKind.Number)
            return (int) Math.Round(node.NumberValue);

        if (node.Kind == SwkJsonKind.String && int.TryParse(node.StringValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;

        return fallback;
    }

    public uint GetUInt(string key, uint fallback = 0)
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        if (node.Kind == SwkJsonKind.Number && node.NumberValue >= 0)
            return (uint) Math.Round(node.NumberValue);

        if (node.Kind == SwkJsonKind.String && uint.TryParse(node.StringValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;

        return fallback;
    }

    public float GetFloat(string key, float fallback = 0f)
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        if (node.Kind == SwkJsonKind.Number)
            return (float) node.NumberValue;

        if (node.Kind == SwkJsonKind.String && float.TryParse(node.StringValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            return parsed;

        return fallback;
    }

    public double GetDouble(string key, double fallback = 0.0)
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        if (node.Kind == SwkJsonKind.Number)
            return node.NumberValue;

        if (node.Kind == SwkJsonKind.String && double.TryParse(node.StringValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            return parsed;

        return fallback;
    }

    public bool GetBool(string key, bool fallback = false)
    {
        var node = Get(key);
        if (node == null)
            return fallback;

        if (node.Kind == SwkJsonKind.Bool)
            return node.BoolValue;

        if (node.Kind == SwkJsonKind.String && bool.TryParse(node.StringValue, out var parsed))
            return parsed;

        return fallback;
    }

    public List<SwkJsonNode> GetArray(string key)
        => Get(key)?.ArrayValue ?? [];

    public SwkJsonNode GetObject(string key)
        => Get(key) is { Kind: SwkJsonKind.Object } obj ? obj : Empty;
}

/// <summary>
/// Minimal recursive-descent JSON parser with depth limit (zero reflection, SS14 sandbox-safe).
/// </summary>
public static class SwkJsonParser
{
    private const int MaxDepth = 32;

    public static SwkJsonNode Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return SwkJsonNode.Empty;

        var parser = new Parser(text);
        try
        {
            return parser.ParseValue(0);
        }
        catch
        {
            return SwkJsonNode.Empty;
        }
    }

    private ref struct Parser
    {
        private readonly string _text;
        private int _pos;

        public Parser(string text)
        {
            _text = text;
            _pos = 0;
        }

        public SwkJsonNode ParseValue(int depth)
        {
            if (depth > MaxDepth)
                return SwkJsonNode.NullNode();

            SkipWhitespace();
            if (_pos >= _text.Length)
                return SwkJsonNode.NullNode();

            return _text[_pos] switch
            {
                '{' => ParseObject(depth + 1),
                '[' => ParseArray(depth + 1),
                '"' => SwkJsonNode.StringNode(ParseString()),
                't' => ParseLiteral("true", SwkJsonNode.BoolNode(true)),
                'f' => ParseLiteral("false", SwkJsonNode.BoolNode(false)),
                'n' => ParseLiteral("null", SwkJsonNode.NullNode()),
                _ => ParseNumber(),
            };
        }

        private SwkJsonNode ParseObject(int depth)
        {
            _pos++; // '{'
            var dict = new Dictionary<string, SwkJsonNode>(StringComparer.Ordinal);
            SkipWhitespace();
            if (_pos < _text.Length && _text[_pos] == '}')
            {
                _pos++;
                return SwkJsonNode.ObjectNode(dict);
            }

            while (_pos < _text.Length)
            {
                SkipWhitespace();
                if (_pos >= _text.Length || _text[_pos] != '"')
                    break;

                var key = ParseString();
                SkipWhitespace();
                if (_pos >= _text.Length || _text[_pos] != ':')
                    break;

                _pos++;
                var value = ParseValue(depth);
                dict[key] = value;

                SkipWhitespace();
                if (_pos < _text.Length && _text[_pos] == ',')
                {
                    _pos++;
                    continue;
                }

                if (_pos < _text.Length && _text[_pos] == '}')
                    _pos++;
                break;
            }

            return SwkJsonNode.ObjectNode(dict);
        }

        private SwkJsonNode ParseArray(int depth)
        {
            _pos++; // '['
            var list = new List<SwkJsonNode>();
            SkipWhitespace();
            if (_pos < _text.Length && _text[_pos] == ']')
            {
                _pos++;
                return SwkJsonNode.ArrayNode(list);
            }

            while (_pos < _text.Length)
            {
                list.Add(ParseValue(depth));
                SkipWhitespace();
                if (_pos < _text.Length && _text[_pos] == ',')
                {
                    _pos++;
                    continue;
                }

                if (_pos < _text.Length && _text[_pos] == ']')
                    _pos++;
                break;
            }

            return SwkJsonNode.ArrayNode(list);
        }

        private string ParseString()
        {
            _pos++; // opening '"'
            var sb = new StringBuilder();
            while (_pos < _text.Length)
            {
                var ch = _text[_pos++];
                if (ch == '"')
                    return sb.ToString();

                if (ch != '\\')
                {
                    sb.Append(ch);
                    continue;
                }

                if (_pos >= _text.Length)
                    break;

                var esc = _text[_pos++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (_pos + 4 <= _text.Length &&
                            int.TryParse(_text.AsSpan(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            sb.Append((char) code);
                            _pos += 4;
                        }
                        break;
                    default:
                        sb.Append(esc);
                        break;
                }
            }

            return sb.ToString();
        }

        private SwkJsonNode ParseNumber()
        {
            var start = _pos;
            if (_pos < _text.Length && (_text[_pos] == '-' || _text[_pos] == '+'))
                _pos++;

            while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] is '.' or 'e' or 'E' or '+' or '-'))
                _pos++;

            var span = _text.AsSpan(start, _pos - start);
            return double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                ? SwkJsonNode.NumberNode(number)
                : SwkJsonNode.NumberNode(0);
        }

        private SwkJsonNode ParseLiteral(string literal, SwkJsonNode result)
        {
            if (_pos + literal.Length <= _text.Length &&
                _text.AsSpan(_pos, literal.Length).SequenceEqual(literal))
            {
                _pos += literal.Length;
                return result;
            }

            _pos++;
            return SwkJsonNode.NullNode();
        }

        private void SkipWhitespace()
        {
            while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos]))
                _pos++;
        }
    }
}
