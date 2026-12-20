using Bnf;

namespace Ebnf;

/// <summary>EBNF 文法のエラーと、文法内での発生位置を表します。</summary>
public sealed class EbnfParseException : BnfParseException
{
    internal EbnfParseException(string key, int line, int column, params object[] arguments)
        : base(BnfMessages.Format(key, arguments), line, column)
    {
    }
}
