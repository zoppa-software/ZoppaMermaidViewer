# ABNF パーサー

[Bnf ライブラリ](../README.md) の `Abnf` 名前空間を使って、文字列やバイト列が文法全体に一致するか確認します。`AbnfParser.Parse` は文法を規則の一覧に変換し、`AbnfByteParser` はその規則で入力を照合します。入力が変わっても、同じ文法なら照合器を再利用できます。

## カンマ区切りの識別子を読む

```csharp
using Abnf;

var rules = AbnfParser.Parse("""
    list = item *("," item)
    item = ALPHA *(ALPHA / DIGIT / "-")
    """);
var parser = new AbnfByteParser(rules);

foreach (var input in new[] { "red,blue-2", "red,2" })
{
    var match = parser.Parse("list", input, out int offset);
    if (match is null)
    {
        Console.WriteLine($"不一致（バイト位置 {offset}）");
        continue;
    }

    foreach (var item in match[">item"])
    {
        Console.WriteLine($"{item.Value} ({item.Offset}, {item.Length})");
    }
}
```

```text
red (0, 3)
blue-2 (4, 6)
不一致（バイト位置 4）
```

`item` の先頭には英字が必要です。`red,2` はコンマまで一致し、数字の位置で止まります。規則間の空白は入力の空白を消費しません。コンマの後に空白を許すなら `list = item *("," *WSP item)` と書きます。

## 文法の早見表

| 記法 | 意味 |
|---|---|
| `name = expr`、`name =/ expr` | 規則の定義、既存規則への選択肢の追加 |
| `a b`、`a / b`、`(a / b) c` | 連結、選択、グループ化 |
| `[a]`、`*a`、`1*a` | 省略可能、0 回以上、1 回以上 |
| `2a`、`2*4a` | ちょうど 2 回、2～4 回 |
| `"GET"`、`%i"GET"`、`%s"GET"` | 最初の二つは ASCII の大小を区別しない。最後は区別する |
| `%x30-39`、`%d48`、`%b00110000` | 16 進数の範囲、10 進数、2 進数 |
| `%x0D.0A` | CR と LF を順に照合 |
| `; 説明` | 行末までコメント |

規則名は大文字と小文字を区別しません。`ALPHA`、`DIGIT`、`HEXDIG`、`SP`、`WSP`、`CRLF`、`OCTET` などは組み込み規則です。`ALPHA` の対象は ASCII 英字です。自由記述の `<...>` に到達すると `NotSupportedException` が発生します。

## バイナリと UTF-8

```csharp
using Abnf;

var parser = new AbnfByteParser(AbnfParser.Parse("packet = %xFF payload\r\npayload = 2OCTET"));
byte[] bytes = { 0xFF, 0x00, 0x7F };
var match = parser.Parse("packet", bytes);
if (match != null)
{
    Console.WriteLine(Convert.ToHexString(match[">payload"][0].Raw.Span)); // 007F
}
```

文字列入力は UTF-8 に変換されます。`Offset`、`Length`、`furthestOffset` はすべてバイト単位です。バイナリには `Raw`、UTF-8 テキストには `Value` を使います。構文木を保持している間は入力のバイト配列を書き換えないでください。

この実装では 1 個の数値を最大 8 バイトまで扱えます。複数バイトの値はビッグエンディアンで照合し、範囲の幅は上限の値で決まります。`%xFF` と `%x00.FF` は消費するバイト数が異なります。

## コマンドライン引数

```csharp
using Abnf;

var grammar = """
    command = %s"--port" %x00 port
    port = 1*5DIGIT
    """;
var match = AbnfCommandParser.ParseOrThrow(grammar, "command", new[] { "--port", "8080" });
Console.WriteLine(match[">port"][0].Value); // 8080
```

引数の間には NUL が 1 個入ります。引数内の NUL は拒否されます。この例は桁数だけを検査するので、ポート番号の有効範囲は呼び出し側で確認してください。照合器を再利用する場合は `ParseArguments` または `ParseArgumentsOrThrow` を使えます。

## エラーの扱い

- 文法自体の構文エラーは `AbnfParseException` で確認します。
- 入力全体が一致しなければ `Parse` は `null` を返します。`out` 引数は最も先まで一致した位置です。入力末尾で後続要素が不足する場合もあります。
- バイト列を受け取る `ParseOrThrow` と引数用の `ParseArgumentsOrThrow` は、不一致時に `System.Data.DataException` を送出します。

一致結果からの絞り込みは[共通の検索式](../README.md#検索式)を参照してください。
