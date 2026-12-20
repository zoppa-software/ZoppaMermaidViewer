using Bnf;

namespace Ebnf;

/// <summary>引数を NUL で区切り、EBNF の開始規則で UTF-8 バイト列全体を照合します。</summary>
public static class EbnfCommandParser
{
    /// <summary>文法に一致しない場合や引数に NUL が含まれる場合は null を返します。</summary>
    public static BnfByteMatch? Parse(string ruleString, string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseCore(() => CreateParser(ruleString), ruleName, args, false, out _);

    /// <summary>不一致の場合は、解析が停止した引数と位置を含む例外を送出します。</summary>
    /// <exception cref="System.Data.DataException">引数に NUL が含まれるか、文法に一致しない場合。</exception>
    public static BnfByteMatch ParseOrThrow(string ruleString, string ruleName, IEnumerable<string> args)
        => BnfCommandParser.ParseOrThrow(() => CreateParser(ruleString), ruleName, args);

    private static EbnfByteParser CreateParser(string grammar)
        => new(EbnfParser.Parse(grammar));
}
