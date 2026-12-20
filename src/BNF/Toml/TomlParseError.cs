namespace Toml;

/// <summary>入力先頭からのバイト位置は 0 始まり、行と列は 1 始まりです。列は Unicode スカラー値で数えます。</summary>
public sealed class TomlParseError
{
    public TomlErrorKind Kind { get; }
    public string Message { get; }
    public long ByteOffset { get; }
    public long Line { get; private set; } = 1;
    public int Column { get; } = 1;

    internal TomlParseError(TomlErrorKind kind, string message, ReadOnlyMemory<byte> source, int index, long start)
    {
        Kind = kind;
        Message = message;
        ByteOffset = start + index;
        foreach (byte b in source.Span.Slice(0, index))
        {
            if (b == '\n')
            {
                Line++;
                Column = 1;
            }
            else if ((b & 0xC0) != 0x80)
            {
                Column++;
            }
        }
    }

    internal void AddPreviousLines(long count) => Line += count;

    internal Exception ToException()
        => Kind == TomlErrorKind.NumericOverflow
            ? new OverflowException(Message)
            : new FormatException(Message);
}
