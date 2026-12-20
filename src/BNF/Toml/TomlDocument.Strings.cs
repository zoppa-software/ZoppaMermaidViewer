using Bnf;
using System.Globalization;
using System.Text;

namespace Toml;

public sealed partial class TomlDocument
{
    private static string? DecodeToken(BnfByteMatch token, long offset, out TomlParseError? error)
    {
        error = null;
        try
        {
            return Decode(token.Value);
        }
        catch (FormatException ex)
        {
            error = new TomlParseError(TomlErrorKind.InvalidEscape, ex.Message, token.Source, token.Offset, offset);
            return null;
        }
    }

    private static string Decode(string text)
    {
        if (text[0] != '"' && text[0] != '\'')
        {
            return text;
        }
        int quotes = text.StartsWith("\"\"\"", StringComparison.Ordinal)
            || text.StartsWith("'''", StringComparison.Ordinal) ? 3 : 1;
        string body = text.Substring(quotes, text.Length - 2 * quotes);
        if (quotes == 3)
        {
            body = body.Replace("\r\n", "\n");
            if (body.StartsWith("\n", StringComparison.Ordinal))
            {
                body = body.Substring(1);
            }
        }
        if (text[0] == '\'' || !body.Contains("\\"))
        {
            return body;
        }

        var result = new StringBuilder();
        for (int i = 0; i < body.Length; i++)
        {
            if (body[i] != '\\')
            {
                result.Append(body[i]);
                continue;
            }
            char escape = body[++i];
            if (escape is 'u' or 'U')
            {
                int digits = escape == 'u' ? 4 : 8;
                int code = int.Parse(body.Substring(i + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (code < 0 || code > 0x10FFFF || code is >= 0xD800 and <= 0xDFFF)
                {
                    throw new FormatException(BnfMessages.Get("InvalidTomlUnicodeEscape"));
                }
                result.Append(char.ConvertFromUtf32(code));
                i += digits;
            }
            else if (escape is ' ' or '\t' or '\n')
            {
                while (i + 1 < body.Length && body[i + 1] is ' ' or '\t' or '\n')
                {
                    i++;
                }
            }
            else
            {
                result.Append(escape switch
                {
                    'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t',
                    '"' => '"', '\\' => '\\',
                    _ => throw new FormatException(BnfMessages.Format("InvalidTomlEscape", escape))
                });
            }
        }
        return result.ToString();
    }
}
