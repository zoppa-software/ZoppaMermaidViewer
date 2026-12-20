namespace Toml;

public enum TomlErrorKind
{
    Syntax,
    InvalidEncoding,
    DuplicateKey,
    InvalidDateTime,
    NumericOverflow,
    InvalidEscape
}
