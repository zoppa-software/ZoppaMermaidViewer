using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZoppaMermaidViewer
{
    internal sealed record MermaidDocument(string Code, string Settings)
    {
        public const string DefaultSettings = "{\r\n  \"theme\": \"default\"\r\n}";

        private static int HeaderLength(string code)
        {
            // YAML フロントマターはファイルの先頭に残す。
            return Regex.Match(code, @"\A---[ \t]*\r?\n.*?^---[ \t]*\r?\n",
                RegexOptions.Singleline | RegexOptions.Multiline).Length;
        }

        public static MermaidDocument Parse(string source)
        {
            int offset = HeaderLength(source);
            var match = Regex.Match(source[offset..], @"\A%%\{init:\s*(\{.*?\})\s*\}%%[ \t]*(?:\r?\n|$)",
                RegexOptions.Singleline);
            if (match.Success)
            {
                try
                {
                    using var settings = JsonDocument.Parse(match.Groups[1].Value);
                    string json = JsonSerializer.Serialize(settings.RootElement, new JsonSerializerOptions { WriteIndented = true });
                    return new(source.Remove(offset, match.Length), json);
                }
                catch (JsonException)
                {
                    // JSON 以外の Mermaid ディレクティブはコード内に保持する。
                }
            }
            // 読み込んだ図に設定を追加せず、元のフロントマターや指示を優先する。
            return new(source, "{}");
        }

        public string Compose()
        {
            try
            {
                using var settings = JsonDocument.Parse(Settings);
                if (settings.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("設定には JSON オブジェクトを入力してください。");
                }
                if (!settings.RootElement.EnumerateObject().MoveNext())
                {
                    return Code;
                }

                string json = JsonSerializer.Serialize(settings.RootElement).Replace("%", @"\u0025");
                return Code.Insert(HeaderLength(Code), "%%{init: " + json + "}%%\r\n");
            }
            catch (JsonException ex)
            {
                throw new FormatException($"設定の JSON が正しくありません（{ex.LineNumber + 1} 行目）。", ex);
            }
        }
    }
}
