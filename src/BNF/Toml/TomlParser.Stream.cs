using System.Diagnostics.CodeAnalysis;
using Bnf;

namespace Toml;

public sealed partial class TomlParser
{
    /// <summary>文書の解析に失敗すると false を返します。ファイルの入出力例外は呼び出し元に伝播します。</summary>
    public bool TryParseFile(string path, [NotNullWhen(true)] out TomlDocument? document)
        => TryParseFile(path, out document, out _);

    /// <summary>現在位置から解析し、失敗すると false を返します。ストリームは閉じません。</summary>
    public bool TryParseDocument(Stream source, [NotNullWhen(true)] out TomlDocument? document)
        => TryParseDocument(source, out document, out _);

    public bool TryParseDocument(Stream source, [NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
        => ReadDocument(source).TryGetDocument(out document, out error);

    public bool TryParseFile(string path, [NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
    {
        using var input = File.OpenRead(path);
        return TryParseDocument(input, out document, out error);
    }

    /// <summary>UTF-8 ファイルを文ごとに読み込み、TOML のツリーを構築します。</summary>
    public TomlDocument ParseFile(string path)
    {
        using var input = File.OpenRead(path);
        return ParseDocument(input);
    }

    /// <summary>現在位置から UTF-8 の文書を読み込みます。ストリームは閉じません。</summary>
    /// <remarks>結果のツリーに加え、処理中の文とその構文木をメモリに保持します。</remarks>
    public TomlDocument ParseDocument(Stream source) => ReadDocument(source).GetDocument();

    private TomlParseResult ReadDocument(Stream source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var document = new TomlDocument();
        TomlTable? current = null;
        long offset = 0;
        long previousLines = 0;
        foreach (var statement in ReadStatements(source))
        {
            var match = _parser.Parse("toml", statement, out int consumed);
            var error = match is null
                ? SyntaxError(statement, consumed, offset)
                : document.Append(match, ref current, offset);
            if (error != null)
            {
                error.AddPreviousLines(previousLines);
                return new TomlParseResult(error);
            }
            offset += statement.Length;
            foreach (byte b in statement)
            {
                if (b == '\n') previousLines++;
            }
        }
        return new TomlParseResult(document);
    }

    /// <summary>各文の構文木と読み込み開始点からのバイト位置を順に通知します。</summary>
    /// <remarks>構文エラー時は false と最遠一致位置を返します。先読みがあり、ストリームは閉じません。
    /// 既に通知した文は取り消しません。キーの重複などの意味検査は行いません。</remarks>
    public bool TryParseStatements(Stream source, Action<BnfByteMatch, long> onStatement, out long offset)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }
        if (onStatement is null)
        {
            throw new ArgumentNullException(nameof(onStatement));
        }

        offset = 0;
        foreach (var statement in ReadStatements(source))
        {
            var match = Register(_parser.Parse("toml", statement, out int consumed));
            if (match is null)
            {
                offset += consumed;
                return false;
            }
            onStatement(match, offset);
            offset += statement.Length;
        }
        return true;
    }

    private static IEnumerable<byte[]> ReadStatements(Stream source)
    {
        var buffer = new byte[8192];
        using var statement = new MemoryStream();
        var state = new StatementBoundary();
        int lineStart = 0;
        int count;
        while ((count = source.Read(buffer, 0, buffer.Length)) != 0)
        {
            int start = 0;
            while (start < count)
            {
                int lf = Array.IndexOf(buffer, (byte)'\n', start, count - start);
                int end = lf < 0 ? count : lf + 1;
                statement.Write(buffer, start, end - start);
                start = end;
                if (lf < 0)
                {
                    break;
                }

                int length = (int)statement.Length;
                if (state.EndsStatement(statement.GetBuffer(), lineStart, length))
                {
                    // 通知先が保持する構文木の入力を次の読み込みで上書きしない。
                    yield return statement.ToArray();
                    statement.SetLength(0);
                    lineStart = 0;
                }
                else
                {
                    lineStart = length;
                }
            }
        }
        if (statement.Length > 0)
        {
            yield return statement.ToArray();
        }
    }

    // 行の境界だけを判定する。UTF-8、改行、値の妥当性は元の ABNF に委ねる。
    private sealed class StatementBoundary
    {
        private int _depth;
        private byte _quote;
        private bool _multiline;

        internal bool EndsStatement(byte[] bytes, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                byte c = bytes[i];
                if (_quote != 0)
                {
                    if (_quote == '"' && c == '\\')
                    {
                        i++;
                    }
                    else if (c == _quote)
                    {
                        if (!_multiline)
                        {
                            _quote = 0;
                        }
                        else if (i + 2 < end && bytes[i + 1] == c && bytes[i + 2] == c)
                        {
                            // 閉じる引用符の直前には同じ引用符を最大 2 個含められる。
                            i += 2;
                            while (i + 1 < end && bytes[i + 1] == c)
                            {
                                i++;
                            }
                            _quote = 0;
                            _multiline = false;
                        }
                    }
                    continue;
                }

                if (c == '#')
                {
                    break;
                }
                if (c == '"' || c == '\'')
                {
                    _quote = c;
                    _multiline = i + 2 < end && bytes[i + 1] == c && bytes[i + 2] == c;
                    if (_multiline)
                    {
                        i += 2;
                    }
                }
                else if (c == '[')
                {
                    _depth++;
                }
                else if (c == ']')
                {
                    _depth--;
                }
            }
            return !_multiline && (_depth <= 0 || _quote != 0);
        }
    }
}
