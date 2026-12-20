using Bnf;

namespace Abnf;

/// <summary>
/// ABNF 形式で定義された規則に従ってコマンドライン引数を解析します。
/// </summary>
public sealed class AbnfCommandParser
{
    /// <summary>
    /// 指定した ABNF 文法の開始規則に従ってコマンドライン引数を解析します。
    /// </summary>
    /// <param name="ruleString">ABNF 形式で記述した文法。</param>
    /// <param name="ruleName">開始規則の名前。</param>
    /// <param name="args">解析するコマンドライン引数。</param>
    /// <returns>入力全体が一致した場合は <see cref="BnfByteMatch"/>、一致しない場合は <see langword="null"/>。</returns>
    public static BnfByteMatch? Parse(string ruleString, string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseCore(() => new AbnfByteParser(AbnfParser.Parse(ruleString)), ruleName, args, false, out _);

    /// <summary>引数が規則に一致しない場合は停止位置を含む DataException を送出します。</summary>
    public static BnfByteMatch ParseOrThrow(string ruleString, string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseOrThrow(() => new AbnfByteParser(AbnfParser.Parse(ruleString)), ruleName, args);

}
