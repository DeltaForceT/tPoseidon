using System.Globalization;
using System.Text;

namespace tPoseidon.Core.Content;

public enum JsonKind
{
    Record,
    List,
    Text,
    Number,
    Flag,
    Nothing,
}

public sealed record JsonMember(string Name, int Line, int Column, JsonNode Value);

public sealed class JsonNode
{
    public JsonNode(JsonKind kind, int line, int column)
    {
        Kind = kind;
        Line = line;
        Column = column;
    }

    public JsonKind Kind { get; }

    public int Line { get; }

    public int Column { get; }

    public string Text { get; init; } = string.Empty;

    public List<JsonNode> Items { get; } = [];

    public List<JsonMember> Members { get; } = [];

    public JsonMember? Find(string name) => Members.Find(member => string.Equals(member.Name, name, StringComparison.Ordinal));
}

public sealed class JsonSyntaxException(string key, string[] args, int line, int column) : Exception(key)
{
    public string Key { get; } = key;

    public IReadOnlyList<string> Args { get; } = args;

    public int Line { get; } = line;

    public int Column { get; } = column;
}

public static class PackJson
{
    private const int MaxDepth = 32;

    public static JsonNode Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parser = new Parser(text);
        return parser.ParseDocument();
    }

    private sealed class Parser(string text)
    {
        private int _position;
        private int _line = 1;
        private int _column = 1;

        public JsonNode ParseDocument()
        {
            if (text.Length > 0 && text[0] == '﻿')
            {
                _position = 1;
            }

            SkipSpace();
            var value = ParseValue(0);
            SkipSpace();
            if (_position < text.Length)
            {
                throw Fail(ContentMessages.JsonTrailing);
            }

            return value;
        }

        private JsonSyntaxException Fail(string key, params string[] args) => new(key, args, _line, _column);

        private char Peek() => _position < text.Length ? text[_position] : '\0';

        private bool AtEnd => _position >= text.Length;

        private char Next()
        {
            var c = text[_position++];
            if (c == '\n')
            {
                _line++;
                _column = 1;
            }
            else
            {
                _column++;
            }

            return c;
        }

        private void SkipSpace()
        {
            while (!AtEnd && Peek() is ' ' or '\t' or '\r' or '\n')
            {
                Next();
            }
        }

        private JsonNode ParseValue(int depth)
        {
            if (AtEnd)
            {
                throw Fail(ContentMessages.JsonUnexpectedEnd);
            }

            if (depth > MaxDepth)
            {
                throw Fail(ContentMessages.JsonTooDeep);
            }

            var c = Peek();
            return c switch
            {
                '{' => ParseObject(depth),
                '[' => ParseArray(depth),
                '"' => ParseStringNode(),
                't' or 'f' => ParseLiteral(),
                'n' => ParseNull(),
                _ when c == '-' || char.IsAsciiDigit(c) => ParseNumber(),
                _ => throw Fail(ContentMessages.JsonUnexpectedCharacter, c.ToString()),
            };
        }

        private JsonNode ParseObject(int depth)
        {
            var node = new JsonNode(JsonKind.Record, _line, _column);
            Next();
            SkipSpace();
            if (Peek() == '}' && !AtEnd)
            {
                Next();
                return node;
            }

            while (true)
            {
                SkipSpace();
                if (AtEnd)
                {
                    throw Fail(ContentMessages.JsonUnexpectedEnd);
                }

                if (Peek() != '"')
                {
                    throw Fail(ContentMessages.JsonExpectedName, Peek().ToString());
                }

                var line = _line;
                var column = _column;
                var name = ReadString();
                SkipSpace();
                if (AtEnd || Peek() != ':')
                {
                    throw Fail(ContentMessages.JsonExpectedColon);
                }

                Next();
                SkipSpace();
                var value = ParseValue(depth + 1);
                node.Members.Add(new JsonMember(name, line, column, value));
                SkipSpace();
                if (AtEnd)
                {
                    throw Fail(ContentMessages.JsonUnexpectedEnd);
                }

                var separator = Next();
                if (separator == '}')
                {
                    return node;
                }

                if (separator != ',')
                {
                    throw new JsonSyntaxException(ContentMessages.JsonExpectedCommaOrEnd, ["}"], _line, _column - 1);
                }
            }
        }

        private JsonNode ParseArray(int depth)
        {
            var node = new JsonNode(JsonKind.List, _line, _column);
            Next();
            SkipSpace();
            if (Peek() == ']' && !AtEnd)
            {
                Next();
                return node;
            }

            while (true)
            {
                SkipSpace();
                node.Items.Add(ParseValue(depth + 1));
                SkipSpace();
                if (AtEnd)
                {
                    throw Fail(ContentMessages.JsonUnexpectedEnd);
                }

                var separator = Next();
                if (separator == ']')
                {
                    return node;
                }

                if (separator != ',')
                {
                    throw new JsonSyntaxException(ContentMessages.JsonExpectedCommaOrEnd, ["]"], _line, _column - 1);
                }
            }
        }

        private JsonNode ParseStringNode()
        {
            var line = _line;
            var column = _column;
            var value = ReadString();
            return new JsonNode(JsonKind.Text, line, column) { Text = value };
        }

        private string ReadString()
        {
            Next();
            var builder = new StringBuilder();
            while (true)
            {
                if (AtEnd)
                {
                    throw Fail(ContentMessages.JsonUnterminatedString);
                }

                var at = (Line: _line, Column: _column);
                var c = Next();
                if (c == '"')
                {
                    return builder.ToString();
                }

                if (c < ' ')
                {
                    throw new JsonSyntaxException(ContentMessages.JsonControlCharacter, [], at.Line, at.Column);
                }

                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                if (AtEnd)
                {
                    throw Fail(ContentMessages.JsonUnterminatedString);
                }

                var escape = Next();
                switch (escape)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        builder.Append(ReadUnicode());
                        break;
                    default:
                        throw new JsonSyntaxException(ContentMessages.JsonBadEscape, [escape.ToString()], _line, _column - 1);
                }
            }
        }

        private char ReadUnicode()
        {
            var value = 0;
            for (var i = 0; i < 4; i++)
            {
                if (AtEnd || !char.IsAsciiHexDigit(Peek()))
                {
                    throw Fail(ContentMessages.JsonBadEscape, "u");
                }

                value = (value * 16) + Convert.ToInt32(Next().ToString(), 16);
            }

            return (char)value;
        }

        private JsonNode ParseLiteral()
        {
            var line = _line;
            var column = _column;
            var word = Peek() == 't' ? "true" : "false";
            Consume(word);
            return new JsonNode(JsonKind.Flag, line, column) { Text = word };
        }

        private JsonNode ParseNull()
        {
            var line = _line;
            var column = _column;
            Consume("null");
            return new JsonNode(JsonKind.Nothing, line, column);
        }

        private void Consume(string word)
        {
            foreach (var expected in word)
            {
                if (AtEnd || Peek() != expected)
                {
                    throw Fail(ContentMessages.JsonUnexpectedCharacter, AtEnd ? string.Empty : Peek().ToString());
                }

                Next();
            }
        }

        private JsonNode ParseNumber()
        {
            var line = _line;
            var column = _column;
            var start = _position;
            if (Peek() == '-')
            {
                Next();
            }

            if (AtEnd || !char.IsAsciiDigit(Peek()))
            {
                throw Fail(ContentMessages.JsonBadNumber);
            }

            while (!AtEnd && char.IsAsciiDigit(Peek()))
            {
                Next();
            }

            if (!AtEnd && Peek() == '.')
            {
                Next();
                if (AtEnd || !char.IsAsciiDigit(Peek()))
                {
                    throw Fail(ContentMessages.JsonBadNumber);
                }

                while (!AtEnd && char.IsAsciiDigit(Peek()))
                {
                    Next();
                }
            }

            if (!AtEnd && Peek() is 'e' or 'E')
            {
                Next();
                if (!AtEnd && Peek() is '+' or '-')
                {
                    Next();
                }

                if (AtEnd || !char.IsAsciiDigit(Peek()))
                {
                    throw Fail(ContentMessages.JsonBadNumber);
                }

                while (!AtEnd && char.IsAsciiDigit(Peek()))
                {
                    Next();
                }
            }

            var literal = text.Substring(start, _position - start);
            if (!double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                throw new JsonSyntaxException(ContentMessages.JsonBadNumber, [], line, column);
            }

            return new JsonNode(JsonKind.Number, line, column) { Text = literal };
        }
    }
}
