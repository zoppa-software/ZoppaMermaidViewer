using System.Diagnostics.CodeAnalysis;

namespace Toml;

/// <summary>文書の構築が完了した場合だけ、呼び出し元に文書を渡します。</summary>
internal readonly struct TomlParseResult
{
    private readonly TomlDocument? _document;
    private readonly TomlParseError? _error;

    internal TomlParseResult(TomlDocument document) => _document = document;
    internal TomlParseResult(TomlParseError error) => _error = error;

    internal TomlDocument GetDocument() => _document ?? throw _error!.ToException();

    internal bool TryGetDocument([NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
    {
        document = _document;
        error = _error;
        return error is null;
    }
}
