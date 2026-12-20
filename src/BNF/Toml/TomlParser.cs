using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using Abnf;
using Bnf;

namespace Toml;

/// <summary>組み込み TOML ABNF を使って入力全体を照合する共有パーサーです。</summary>
public sealed partial class TomlParser
{
    private const string GrammarResourceName = "Bnf.Resources.toml.abnf";

    private static readonly Lazy<TomlParser> Singleton =
        new(() => new TomlParser(), LazyThreadSafetyMode.ExecutionAndPublication);

    internal static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly AbnfByteParser _parser;

    private TomlParser()
    {
        using var stream = typeof(TomlParser).Assembly.GetManifestResourceStream(GrammarResourceName)
            ?? throw new InvalidOperationException(BnfMessages.Get("MissingTomlGrammarResource"));
        using var reader = new StreamReader(stream);
        _parser = new AbnfByteParser(AbnfParser.Parse(reader.ReadToEnd()));
    }

    /// <summary>組み込み TOML 文法を一度だけ読み込む共有インスタンスを取得します。</summary>
    public static TomlParser Default => Singleton.Value;

    /// <summary>Default と同じ共有インスタンスを取得します。</summary>
    public static TomlParser Create() => Default;

    /// <summary>TOML 本文の解析に失敗した場合は false を返し、document に null を設定します。</summary>
    public bool TryParseDocument(string source, [NotNullWhen(true)] out TomlDocument? document)
        => TryParseDocument(source, out document, out _);

    /// <summary>UTF-8 の TOML 文書を解析します。構文エラー、キーの競合、数値の範囲超過では false を返します。</summary>
    public bool TryParseDocument(ReadOnlyMemory<byte> source, [NotNullWhen(true)] out TomlDocument? document)
        => TryParseDocument(source, out document, out _);

    public bool TryParseDocument(string source, [NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
        => ReadDocument(source).TryGetDocument(out document, out error);

    public bool TryParseDocument(ReadOnlyMemory<byte> source, [NotNullWhen(true)] out TomlDocument? document,
        [NotNullWhen(false)] out TomlParseError? error)
        => ReadDocument(source).TryGetDocument(out document, out error);

    /// <summary>TOML 文書を階層化します。構文エラーやキーの競合時は FormatException を送出します。</summary>
    public TomlDocument ParseDocument(string source)
        => ReadDocument(source).GetDocument();

    /// <summary>UTF-8 の TOML 文書を階層化します。</summary>
    public TomlDocument ParseDocument(ReadOnlyMemory<byte> source)
        => ReadDocument(source).GetDocument();

    // 構文木の寿命を延ばさずに、組み込み文法から得たルートを識別する。
    private static readonly ConditionalWeakTable<BnfByteMatch, TomlParser> Roots = new();

    internal static bool IsTomlRoot(BnfByteMatch match) => Roots.TryGetValue(match, out _);

    private BnfByteMatch? Register(BnfByteMatch? match)
    {
        if (match != null) Roots.Add(match, this);
        return match;
    }

    /// <summary>入力をコピーして照合します。呼び出し元は解析後にバッファーを再利用できます。</summary>
    public BnfByteMatch? Parse(ReadOnlyMemory<byte> source)
        => Register(_parser.Parse("toml", source.ToArray()));

    /// <summary>入力をコピーして照合し、失敗時は最遠一致位置をバイト単位で返します。</summary>
    public BnfByteMatch? Parse(ReadOnlyMemory<byte> source, out int furthestOffset)
        => Register(_parser.Parse("toml", source.ToArray(), out furthestOffset));

    public BnfByteMatch? Parse(string source) => Parse(source, out _);

    public BnfByteMatch? Parse(string source, out int furthestOffset)
        => Register(ParseText(source, out furthestOffset));

    private BnfByteMatch? ParseText(string source, out int offset)
    {
        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(source);
        }
        catch (EncoderFallbackException ex)
        {
            bytes = StrictUtf8.GetBytes(source.Substring(0, ex.Index));
            _parser.Parse("toml", bytes, out offset);
            return null;
        }
        return _parser.Parse("toml", bytes, out offset);
    }

    private TomlParseResult ReadDocument(string source)
    {
        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(source);
        }
        catch (EncoderFallbackException ex)
        {
            // 不正な文字の位置に UTF-8 で使用できないバイトを置き、先行する文を優先して検証する。
            var prefix = source.Substring(0, ex.Index);
            bytes = new byte[StrictUtf8.GetByteCount(prefix) + 1];
            StrictUtf8.GetBytes(prefix, 0, prefix.Length, bytes, 0);
            bytes[bytes.Length - 1] = 0xFF;
        }
        return ReadDocument(bytes);
    }

    private TomlParseResult ReadDocument(ReadOnlyMemory<byte> source)
    {
        using var stream = System.Runtime.InteropServices.MemoryMarshal.TryGetArray(source, out var segment)
            && segment.Array != null
            ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(source.ToArray(), writable: false);
        return ReadDocument(stream);
    }

    private static TomlParseError SyntaxError(byte[] source, int offset, long start)
    {
        // ABNF が不一致のときだけ UTF-8 の破損位置を調べる。
        try
        {
            StrictUtf8.GetCharCount(source);
        }
        catch (DecoderFallbackException ex)
        {
            if (ex.Index <= offset)
            {
                return new TomlParseError(TomlErrorKind.InvalidEncoding,
                    BnfMessages.Format("InvalidTomlEncoding", start + ex.Index), source, ex.Index, start);
            }
        }
        return new TomlParseError(TomlErrorKind.Syntax,
            BnfMessages.Format("TomlSyntaxError", start + offset), source, offset, start);
    }

    public BnfByteMatch ParseOrThrow(ReadOnlyMemory<byte> source)
        => Register(_parser.ParseOrThrow("toml", source.ToArray()))!;
}
