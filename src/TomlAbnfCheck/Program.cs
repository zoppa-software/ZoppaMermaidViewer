using Toml;

namespace TomlAbnfCheck;

internal static class Program
{
    private static int Main(string[] args)
    {
        try {
            var file = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples"), "example.toml");
            if (file.Length == 0) {
                throw new FileNotFoundException("検証用の TOML ファイルがありません。");
            }
            var parser = TomlParser.Create();
            var document = parser.ParseFile(file[0]);

            Console.WriteLine(document["title"].Single().Value);
            Console.WriteLine(document["server > host"].Single().Value);

        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
            or KeyNotFoundException or ArgumentException or InvalidOperationException or NotSupportedException) {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        try
        {
            var parser = TomlParser.Create();
            Console.WriteLine("組み込み TOML ABNF を読み込みました。");

            var samples = args.Length == 0;
            var files = samples
                ? Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples"), "*.toml").Order().ToArray()
                : args;
            if (files.Length == 0)
            {
                throw new FileNotFoundException("検証用の TOML ファイルがありません。");
            }
            var success = true;
            foreach (var file in files)
            {
                // 改行や BOM を変換せず、入力と同じバイト列で照合します。
                using var input = File.OpenRead(file);
                var name = Path.GetFileName(file);
                Console.WriteLine($"\n{name} ({input.Length} bytes)");
                success &= Check("照合", parser, input, samples ? name : null);
            }

            Console.WriteLine("\n構文照合のみ。キーの重複や日付の妥当性は判定しません。");
            return success ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
            or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static bool Check(string label, TomlParser parser, Stream input, string? sample)
    {
        long pairs = 0, tables = 0, comments = 0;
        var keys = new List<string>();
        var values = new List<string>();
        var commentTexts = new List<string>();
        bool valid = parser.TryParseStatements(input, (match, _) =>
        {
            var keyvals = match["keyval"];
            pairs += keyvals.Count;
            tables += match["table"].Count;
            var notes = match["comment"];
            comments += notes.Count;
            if (sample != null)
            {
                keys.AddRange(match["keyval>key"].Select(k => k.Value));
                values.AddRange(match["keyval>val"].Select(v => v.Value));
                commentTexts.AddRange(notes.Select(c => c.Value));
            }
        }, out long offset);

        Console.WriteLine(valid
            ? $"  {label}　全体一致　keyval={pairs}, table={tables}, comment={comments}"
            : $"  {label}　不一致　最遠一致位置 {offset} バイト");
        if (sample is null)
        {
            return valid;
        }
        var ok = sample switch
        {
            "plain.toml" => valid && keys is ["answer", "enabled"],
            "example.toml" => valid && keys is ["title", "server.host", "enabled", "ports", "ratio", "created", "limits", "min", "max", "name", "name"]
                && tables == 3 && commentTexts is ["# Configuration"],
            "japanese.toml" => valid && keys is ["title", "message", "\"名前\""]
                && values is ["\"日本語\"", "\"猫🐈\"", "'東京'"],
            "invalid.toml" => !valid,
            "duplicate.toml" => valid && keys is ["port", "port"],
            _ => false
        };
        Console.WriteLine(ok ? "    期待どおり" : "    期待と異なる結果");
        return ok;
    }
}
