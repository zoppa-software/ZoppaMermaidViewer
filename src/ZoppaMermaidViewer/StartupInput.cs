using Abnf;
using System.IO;
using System.Runtime.CompilerServices;
using System.Data;

[assembly: InternalsVisibleTo("ZoppaMermaidViewer.Tests")]

namespace ZoppaMermaidViewer
{
    internal sealed record StartupInput(string? FileName = null, string? Source = null, string? Error = null,
        string? OutputPath = null)
    {
        internal const string CommandRule = """
            arguments = option-only / option-pattern / file-pattern
            option-only = option *(NUL option)
            option-pattern = option *(NUL option) *(NUL mermaid-file)
            file-pattern = mermaid-file *(NUL mermaid-file)
            mermaid-file = file-name
            option = help
            help   = %s"--help" / %s"-h"
            file-name-char = name-ascii / name-utf8
            file-name = unc-path / [drive-prefix path-separator] relative-path
            relative-path = 1*file-name-char *(path-separator 1*file-name-char)
            unc-path = unc-prefix 1*file-name-char path-separator 1*file-name-char path-separator relative-path
            unc-prefix = %x5C.5C / %x2F.2F
            path-separator = %x5C / %x2F
            drive-prefix = ALPHA %x3A
            ; Exclude controls and " * / : < > ? \ |
            name-ascii = %x20-21 / %x23-29 / %x2B-2E / %x30-39 / %x3B / %x3D / %x40-5B / %x5D-7B / %x7D-7F
            ; One non-ASCII Unicode scalar encoded as UTF-8.
            name-utf8 = %xC2-DF tail-byte
                      / %xE0 %xA0-BF tail-byte
                      / %xE1-EC 2tail-byte
                      / %xED %x80-9F tail-byte
                      / %xEE-EF 2tail-byte
                      / %xF0 %x90-BF 2tail-byte
                      / %xF1-F3 3tail-byte
                      / %xF4 %x80-8F 2tail-byte
            tail-byte = %x80-BF
            NUL       = %x00
            """;

        public static StartupInput Load(string[] args)
        {
            if (args.Length == 0)
            {
                return new();
            }

            int outputIndex = Array.IndexOf(args, "--output");
            if (outputIndex >= 0)
            {
                if (args.Length != 3 || outputIndex > 1 || args.LastIndexOf("--output") != outputIndex)
                {
                    return new(Error: "ファイルは1つだけ指定してください。使い方: ZoppaMermaidViewer 入力.mmd --output 出力.svg");
                }
                string output = args[outputIndex + 1];
                string input = args[outputIndex == 0 ? 2 : 0];
                if (!string.Equals(Path.GetExtension(output), ".svg", StringComparison.OrdinalIgnoreCase))
                {
                    return new(Error: "出力ファイルの拡張子は .svg を指定してください。");
                }
                try
                {
                    if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    {
                        return new(Error: "入力と出力には別のファイルを指定してください。");
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
                {
                    return new(Error: ex.Message);
                }
                return Load([input]) with { OutputPath = output };
            }

            try
            {
                var parsed = AbnfCommandParser.ParseOrThrow(CommandRule, "arguments", args);
                if (parsed["help"].Any()) {
                    return new(Error: "ヘルプを表示します。");
                }
                if (parsed["mermaid-file"].Any()) {
                    if (parsed["mermaid-file"].Count == 1) {
                        return LoadFile(parsed["mermaid-file"].First().Value);
                    }
                    return new(Error: "ファイルは1つだけ指定してください。空白を含むパスは二重引用符で囲んでください。");
                }
                return new(Error: "ファイルを指定してください。");
            }
            catch (DataException ex)
            {
                return new(Error: ex.Message);
            }
        }

        // ファイル選択ダイアログからのパスをコマンドの引数として再解析しない。
        internal static StartupInput LoadFile(string path)
        {
            try
            {
                return new(Path.GetFileName(path), File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                return new(Error: $"ファイルを読み込めませんでした。\n{ex.Message}");
            }
        }
    }
}
