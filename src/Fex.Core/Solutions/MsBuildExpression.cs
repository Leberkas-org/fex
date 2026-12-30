using System.Text;

namespace Fex.Core.Solutions;

/// <summary>Where the values in an expression come from.</summary>
internal interface IMsBuildScope
{
    /// <summary>Null if the value is unknown, empty if there is none.</summary>
    string? Property(string name);

    /// <summary>Null if that is unknown.</summary>
    bool? Exists(string path);

    /// <summary>Empty if there is none.</summary>
    string? PathOfFileAbove(string name, string? folder);
}

/// <summary>
/// The part of MSBuild's language that is common in projects. Everything else is unknown, and so is what contains it. Runs
/// nothing.
/// </summary>
internal static class MsBuildExpression
{
    /// <summary>Properties that contain each other could double in size again and again.</summary>
    private const int MaxLength = 64 * 1024;

    /// <summary>Deeper nesting would need too much of the stack.</summary>
    private const int MaxDepth = 40;

    /// <summary>Replaces the properties in a text. Null if a part is unknown.</summary>
    public static string? Expand(string text, IMsBuildScope scope) => Expand(text, scope, 0);

    private static string? Expand(string text, IMsBuildScope scope, int depth)
    {
        if (depth > MaxDepth || text.Contains("@(", StringComparison.Ordinal) || text.Contains("%(", StringComparison.Ordinal))
            return null;
        var start = text.IndexOf("$(", StringComparison.Ordinal);
        if (start < 0)
            return text;
        var result = new StringBuilder();
        var position = 0;
        for (; start >= 0; start = text.IndexOf("$(", position, StringComparison.Ordinal))
        {
            result.Append(text, position, start - position);
            var end = EndOf(text, start + 1);
            if (end < 0 || Value(text[(start + 2)..end].Trim(), scope, depth + 1) is not { } value || result.Length + value.Length > MaxLength)
                return null;
            result.Append(value);
            position = end + 1;
        }

        return result.Append(text, position, text.Length - position).ToString();
    }

    /// <summary>The closing parenthesis that belongs to an opening one, or -1.</summary>
    private static int EndOf(string text, int open)
    {
        var (level, quote) = (0, '\0');
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
                quote = c == quote ? '\0' : quote;
            else if (c is '\'' or '"' or '`')
                quote = c;
            else if (c == '(')
                level++;
            else if (c == ')' && --level == 0)
                return i;
        }

        return -1;
    }

    private static string? Value(string inner, IMsBuildScope scope, int depth)
    {
        if (IsName(inner))
            return scope.Property(inner);
        var open = inner.IndexOf('(');
        if (open < 0 || EndOf(inner, open) != inner.Length - 1 || Arguments(inner[(open + 1)..^1], scope, depth) is not { } arguments)
            return null;
        var function = inner[..open].Trim();
        if (function.Equals("[MSBuild]::GetPathOfFileAbove", StringComparison.OrdinalIgnoreCase) && arguments.Count is 1 or 2)
            return scope.PathOfFileAbove(arguments[0], arguments.Count > 1 ? arguments[1] : null);
        var dot = function.IndexOf('.');
        if (dot < 0 || !IsName(function[..dot]) || arguments.Count != 1 || scope.Property(function[..dot]) is not { } value)
            return null;
        bool? found = function[(dot + 1)..].ToLowerInvariant() switch
        {
            "endswith" => value.EndsWith(arguments[0], StringComparison.Ordinal),
            "startswith" => value.StartsWith(arguments[0], StringComparison.Ordinal),
            "contains" => value.Contains(arguments[0], StringComparison.Ordinal),
            _ => null,
        };
        return found?.ToString();
    }

    private static List<string>? Arguments(string text, IMsBuildScope scope, int depth)
    {
        var parts = new List<string>();
        var (level, quote, begin) = (0, '\0', 0);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
                quote = c == quote ? '\0' : quote;
            else if (c is '\'' or '"' or '`')
                quote = c;
            else if (c is '(' or ')')
                level += c == '(' ? 1 : -1;
            else if (c == ',' && level == 0)
            {
                parts.Add(text[begin..i]);
                begin = i + 1;
            }
        }

        parts.Add(text[begin..]);
        var values = new List<string>();
        foreach (var part in parts.Select(p => p.Trim()))
        {
            var bare = part.Length > 1 && part[0] is '\'' or '"' or '`' && part[^1] == part[0] ? part[1..^1] : part;
            if (Expand(bare, scope, depth) is not { } value)
                return null;
            values.Add(value);
        }

        return values;
    }

    private static bool IsName(string text) =>
        text.Length > 0 && (char.IsAsciiLetter(text[0]) || text[0] == '_') && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    /// <summary>Whether a condition is met. Null if that is unknown.</summary>
    public static bool? Evaluate(string? condition, IMsBuildScope scope) =>
        string.IsNullOrWhiteSpace(condition) ? true : new Condition(condition, scope).Evaluate();

    public static bool? And(bool? a, bool? b) => a == false || b == false ? false : a is null || b is null ? null : true;

    public static bool? Not(bool? a) => a is null ? null : !a;

    private static bool? Or(bool? a, bool? b) => Not(And(Not(a), Not(b)));

    /// <summary>Unescapes what MSBuild writes as "%3B".</summary>
    public static string Unescape(string text)
    {
        if (!text.Contains('%'))
            return text;
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '%' && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]))
            {
                result.Append((char)Convert.ToInt32(text.Substring(i + 1, 2), 16));
                i += 2;
            }
            else
            {
                result.Append(text[i]);
            }
        }

        return result.ToString();
    }

    /// <summary>Reads a condition from left to right.</summary>
    private sealed class Condition(string text, IMsBuildScope scope)
    {
        private int _position, _depth;
        private bool _isBroken;

        public bool? Evaluate()
        {
            var result = ReadOr();
            SkipSpace();
            return _isBroken || _position < text.Length ? null : result;
        }

        private bool? ReadOr()
        {
            var result = ReadAnd();
            while (TakeWord("or"))
                result = Or(result, ReadAnd());
            return result;
        }

        private bool? ReadAnd()
        {
            var result = ReadNot();
            while (TakeWord("and"))
                result = And(result, ReadNot());
            return result;
        }

        private bool? ReadNot()
        {
            var isNegated = false;
            SkipSpace();
            while (_position < text.Length && text[_position] == '!' && !IsAt("!="))
            {
                isNegated = !isNegated;
                _position++;
                SkipSpace();
            }

            var result = ReadTerm();
            return isNegated ? Not(result) : result;
        }

        private bool? ReadTerm()
        {
            if (++_depth > MaxDepth)
                return Break();
            try
            {
                if (Take("("))
                {
                    var inner = ReadOr();
                    return Take(")") ? inner : Break();
                }

                var left = ReadOperand(out var isCall);
                if (_isBroken)
                    return null;
                if (isCall)
                    return left is null ? null : left.Equals("true", StringComparison.OrdinalIgnoreCase);
                if (Take("=="))
                    return IsEqual(left, ReadOperand(out _));
                if (Take("!="))
                    return Not(IsEqual(left, ReadOperand(out _)));

                // Numbers and versions can be compared as well, which is rare.
                if (Take("<=") || Take(">=") || Take("<") || Take(">"))
                {
                    ReadOperand(out _);
                    return null;
                }

                return left?.ToLowerInvariant() switch
                {
                    "true" or "on" or "yes" => true,
                    "false" or "off" or "no" => false,
                    _ => null,
                };
            }
            finally
            {
                _depth--;
            }
        }

        private static bool? IsEqual(string? left, string? right) =>
            left is null || right is null ? null : Unescape(left).Equals(Unescape(right), StringComparison.OrdinalIgnoreCase);

        /// <summary>A text, a property, a word, or the result of a function as "True" or "False".</summary>
        private string? ReadOperand(out bool isCall)
        {
            isCall = false;
            SkipSpace();
            if (_position >= text.Length)
            {
                _isBroken = true;
                return null;
            }

            var start = _position;
            if (text[start] == '\'')
            {
                var end = EndOfText(start + 1);
                if (end < 0)
                {
                    _isBroken = true;
                    return null;
                }

                _position = end + 1;
                return Expand(text[(start + 1)..end], scope);
            }

            if (IsAt("$("))
            {
                var end = EndOf(text, start + 1);
                if (end < 0)
                {
                    _isBroken = true;
                    return null;
                }

                _position = end + 1;
                return Expand(text[start.._position], scope);
            }

            while (_position < text.Length && (char.IsLetterOrDigit(text[_position]) || text[_position] is '_' or '.' or '-' or '+'))
                _position++;
            var word = text[start.._position];
            if (word.Length == 0)
            {
                _isBroken = true;
                return null;
            }

            SkipSpace();
            if (_position >= text.Length || text[_position] != '(')
                return word;
            isCall = true;
            var close = EndOf(text, _position);
            if (close < 0)
            {
                _isBroken = true;
                return null;
            }

            var argument = text[(_position + 1)..close].Trim();
            _position = close + 1;
            if (!word.Equals("Exists", StringComparison.OrdinalIgnoreCase))
                return null;
            return Expand(argument.Trim('\''), scope) is { } path ? scope.Exists(path)?.ToString() : null;
        }

        /// <summary>A text can contain expressions with quotes of their own.</summary>
        private int EndOfText(int from)
        {
            for (var i = from; i < text.Length; i++)
            {
                if (text[i] == '\'')
                    return i;
                if (text[i] == '$' && i + 1 < text.Length && text[i + 1] == '(' && EndOf(text, i + 1) is >= 0 and var end)
                    i = end;
            }

            return -1;
        }

        private bool? Break()
        {
            _isBroken = true;
            _position = text.Length;
            return null;
        }

        private void SkipSpace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
                _position++;
        }

        private bool IsAt(string token) => string.CompareOrdinal(text, _position, token, 0, token.Length) == 0;

        private bool Take(string token)
        {
            SkipSpace();
            if (!IsAt(token))
                return false;
            _position += token.Length;
            return true;
        }

        private bool TakeWord(string word)
        {
            SkipSpace();
            var end = _position + word.Length;
            if (string.Compare(text, _position, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0
                || end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
                return false;
            _position = end;
            return true;
        }
    }
}
