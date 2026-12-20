using System.Diagnostics.CodeAnalysis;

namespace Toml;

/// <summary>文書の構築が完了した場合だけ、呼び出し元に文書を渡します。</summary>
internal readonly struct TomlParseResult
{
    private readonly TomlDocument? _document;
    private readonly TomlParseError? _error;

    internal TomlParseResult(TomlDocument document) => _document = document ?? throw new ArgumentNullException(nameof(document));
    internal TomlParseResult(TomlParseError error) => _error = error ?? throw new ArgumentNullException(nameof(error));

    private TomlParseError Failure => _error ?? throw new InvalidOperationException("解析結果が初期化されていません。");

    internal TomlDocument GetDocument() => _document ?? throw Failure.ToException();

    internal bool TryGetDocument([NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
    {
        document = _document;
        if (document is null)
        {
            error = Failure;
            return false;
        }
        error = null;
        return true;
    }
}
