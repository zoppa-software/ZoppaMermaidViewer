namespace Bnf;

/// <summary>ABNF と EBNF に共通の文法エラーと発生位置を表します。</summary>
public abstract class BnfParseException : FormatException
{
    /// <summary>エラーが発生した行の 1 始まりの番号を取得します。</summary>
    public int Line { get; }

    /// <summary>エラーが発生した列の 1 始まりの番号を取得します。</summary>
    public int Column { get; }

    private protected BnfParseException(string message, int line, int column)
        : base(BnfMessages.Format("ParseErrorWithLocation", line, column, message))
    {
        Line = line;
        Column = column;
    }
}
