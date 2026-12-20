using Bnf;

namespace Abnf;

/// <summary>
/// ABNF の構文エラーと、その発生位置を示す例外です。
/// </summary>
public sealed class AbnfParseException : BnfParseException
{
    /// <summary>
    /// 指定された行と列での ABNF 解析エラーを示す例外を初期化します。
    /// </summary>
    /// <param name="message">エラーメッセージ。</param>
    /// <param name="line">エラーが発生した行の 1 始まりの番号。</param>
    /// <param name="column">エラーが発生した列の 1 始まりの番号。</param>
    internal AbnfParseException(string message, int line, int column)
        : base(message, line, column)
    {
    }
}
