using System.Diagnostics.CodeAnalysis;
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

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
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
        => TryReadDocument(() => ParseDocument(source), out document);

    /// <summary>UTF-8 の TOML 文書を解析します。構文エラー、キーの競合、数値の範囲超過では false を返します。</summary>
    public bool TryParseDocument(ReadOnlyMemory<byte> source, [NotNullWhen(true)] out TomlDocument? document)
        => TryReadDocument(() => ParseDocument(source), out document);

    private static bool TryReadDocument(Func<TomlDocument> read, [NotNullWhen(true)] out TomlDocument? document)
    {
        try
        {
            document = read();
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            document = null;
            return false;
        }
    }

    /// <summary>TOML 文書を階層化します。構文エラーやキーの競合時は FormatException を送出します。</summary>
    public TomlDocument ParseDocument(string source)
        => TomlDocument.FromMatch(Parse(source, out int offset)
            ?? throw new FormatException(BnfMessages.Format("TomlSyntaxError", offset)));

    /// <summary>UTF-8 の TOML 文書を階層化します。</summary>
    public TomlDocument ParseDocument(ReadOnlyMemory<byte> source)
        => TomlDocument.FromMatch(Parse(source, out int offset)
            ?? throw new FormatException(BnfMessages.Format("TomlSyntaxError", offset)));

    /// <summary>UTF-8 のバイト列を TOML 文法で照合します。</summary>
    /// <param name="source">照合する TOML 文書。</param>
    /// <returns>入力全体に一致した構文木。不一致の場合は <see langword="null"/>。</returns>
    public BnfByteMatch? Parse(ReadOnlyMemory<byte> source)
        => _parser.Parse("toml", source);

    /// <summary>UTF-8 のバイト列を照合し、失敗時には最遠一致位置を返します。</summary>
    /// <param name="source">照合する TOML 文書。</param>
    /// <param name="furthestOffset">失敗時に先頭から一致した最大バイト数。成功時は入力のバイト数。</param>
    /// <returns>入力全体に一致した構文木。不一致の場合は <see langword="null"/>。</returns>
    public BnfByteMatch? Parse(ReadOnlyMemory<byte> source, out int furthestOffset)
        => _parser.Parse("toml", source, out furthestOffset);

    /// <summary>文字列を UTF-8 に変換して TOML 文法で照合します。</summary>
    /// <param name="source">照合する TOML 文書。</param>
    /// <returns>入力全体に一致した構文木。不一致の場合は <see langword="null"/>。</returns>
    public BnfByteMatch? Parse(string source)
        => Parse(source, out _);

    /// <summary>文字列を UTF-8 に変換して照合し、失敗時には最遠一致位置を返します。</summary>
    /// <param name="source">照合する TOML 文書。</param>
    /// <param name="furthestOffset">失敗時に先頭から一致した最大バイト数。成功時は UTF-8 のバイト数。</param>
    /// <returns>入力全体に一致した構文木。不一致の場合は <see langword="null"/>。</returns>
    public BnfByteMatch? Parse(string source, out int furthestOffset)
    {
        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(source);
        }
        catch (EncoderFallbackException ex)
        {
            furthestOffset = StrictUtf8.GetByteCount(source.Substring(0, ex.Index));
            return null;
        }
        return Parse(bytes, out furthestOffset);
    }

    public BnfByteMatch ParseOrThrow(ReadOnlyMemory<byte> source)
        => _parser.ParseOrThrow("toml", source);
}
