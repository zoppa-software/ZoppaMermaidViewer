namespace Toml;

public sealed class TomlScalar : TomlNode
{
    internal TomlScalar(TomlKind kind, string raw, object value)
    {
        Kind = kind;
        Raw = raw;
        Value = value;
    }

    public TomlKind Kind { get; }
    public string Raw { get; }
    /// <summary>文字列、bool、long、double のいずれか。日時は精度と時差を保つため原文の文字列です。</summary>
    public override object Value { get; }
}
