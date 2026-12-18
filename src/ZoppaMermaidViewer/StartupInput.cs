using Abnf;
using System;
using System.Data;
using System.IO;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("ZoppaMermaidViewer.Tests")]

namespace ZoppaMermaidViewer
{
    internal sealed record StartupInput(string? FileName = null, string? Source = null, string? Error = null,
        string? OutputPath = null)
    {
        internal static bool IsOutputOption(string arg) => arg is "--output" or "--svg-output" or "--excel-output";

        public static StartupInput Load(string[] args)
        {
            if (args.Length == 0)
            {
                return new();
            }

            const string commandRule = """
            arguments = export-pattern / help-pattern / file-pattern
            export-pattern = (svg-output / excel-output) NUL mermaid-file
            help-pattern = help *(NUL mermaid-file)
            file-pattern = mermaid-file *(NUL mermaid-file)
            mermaid-file = file-name
            help = %s"--help" / %s"-h"
            svg-output = %s"--svg-output" NUL file-name
            excel-output = %s"--excel-output" NUL file-name

            file-name-char = name-ascii / name-utf8
            file-name = [drive-prefix path-separator] 1*file-name-char *(path-separator 1*file-name-char)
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

            try
            {
                var parsed = AbnfCommandParser.ParseOrThrow(commandRule, "arguments", args);
                if (parsed["help"].Any())
                {
                    return new(Error: "ヘルプを表示します。");
                }

                var files = parsed["mermaid-file"];
                bool excel = parsed["excel-output"].Any();
                var outputs = parsed[excel ? "excel-output > file-name" : "svg-output > file-name"];
                if (files.Count != 1 || args.Count(IsOutputOption) != outputs.Count)
                {
                    return new(Error: "ファイルは1つだけ指定してください。空白を含むパスは二重引用符で囲んでください。");
                }

                string input = files[0].Value;
                string? output = outputs.SingleOrDefault()?.Value;
                if (output != null)
                {
                    string extension = excel ? ".xlsx" : ".svg";
                    if (!string.Equals(Path.GetExtension(output), extension, StringComparison.OrdinalIgnoreCase))
                    {
                        return new(Error: $"出力ファイルの拡張子は {extension} を指定してください。");
                    }
                    if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    {
                        return new(Error: "入力と出力には別のファイルを指定してください。");
                    }
                }
                return new(Path.GetFileName(input), File.ReadAllText(input), OutputPath: output);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                return new(Error: $"ファイルを読み込めませんでした。\n{ex.Message}");
            }
            catch (DataException ex)
            {
                return new(Error: ex.Message);
            }
        }
    }
}
