using System.Globalization;

namespace tPoseidon.Core.Translator;

public static class LayoutExpr
{
    public static bool IsKey(string expression) => expression.Length > 0 && !expression.Any(c => c is '+' or '-' or '*' or ' ') && !char.IsDigit(expression[0]);

    public static int? Eval(string expression, IReadOnlyDictionary<string, int> values)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(values);
        var sum = 0;
        var sign = 1;
        var product = 1;
        var term = true;
        foreach (var token in Tokens(expression))
        {
            switch (token)
            {
                case "+":
                case "-":
                    sum += sign * product;
                    sign = token == "-" ? -1 : 1;
                    product = 1;
                    term = true;
                    break;
                case "*":
                    break;
                default:
                    var number = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var literal) ? literal : values.TryGetValue(token, out var found) ? found : (int?)null;
                    if (number is null)
                    {
                        return null;
                    }

                    product = term ? number.Value : product * number.Value;
                    term = false;
                    break;
            }
        }

        return sum + sign * product;
    }

    private static IEnumerable<string> Tokens(string expression)
    {
        var current = new System.Text.StringBuilder();
        foreach (var c in expression)
        {
            if (c is '+' or '-' or '*')
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }

                yield return c.ToString();
            }
            else if (!char.IsWhiteSpace(c))
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }
}
