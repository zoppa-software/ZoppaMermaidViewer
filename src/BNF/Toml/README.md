# TOML の読み込みと検索

[Bnf ライブラリ](../README.md) の `Tom` 名前空間を使います。`TomlParser.Create()` は組み込みの TOML 文法を読み込んだ共有インスタンスを返します。

## 設定値を読む

```csharp
using Tom;

var parser = TomlParser.Create();
var document = parser.ParseDocument("""
    server.host = "localhost"
    server.port = 8080
    [server.tls]
    enabled = true

    [[products]]
    name = "鉛筆"

    [[products]]
    name = "ノート"
    """);

var server = (TomlTable)document.Root["server"];
var port = (TomlScalar)server["port"];
Console.WriteLine((long)port.Value); // 8080

foreach (var name in document[">products>name"].OfType<TomlScalar>())
{
    Console.WriteLine(name.Value); // 鉛筆、ノートの順に出力
}

var enabled = server.FindByKey(">tls>enabled").Single();
Console.WriteLine(((TomlScalar)enabled).Value); // True
```

`Root` は文書全体のテーブルです。ドット付きキーは階層を作り、`[[products]]` ごとに新しいテーブルが配列に追加されます。配列テーブルの子ヘッダーは直近の要素に属します。

| 型 | 読み取り方 |
|---|---|
| `TomlTable` | `table["port"]` で直下の値を取得。省略可能なキーは `table.Values.TryGetValue` で確認 |
| `TomlArray` | `array[0]` は先頭要素。`Items` は全要素。`IsTableArray` で配列テーブルを判別 |
| `TomlScalar` | `Kind` は種類、`Raw` は引用符などを含む原文、`Value` は変換後の値 |
| `TomlNode` | 全ノードの基底型。`Key` は親テーブル内の名前。ルートと配列要素では `null` |

`Value` の型は文字列が `string`、真偽値が `bool`、整数が `long`、浮動小数点数が `double` です。日時は精度や時差を保持するため原文の文字列で返します。`Kind` で `OffsetDateTime`、`LocalDateTime`、`LocalDate`、`LocalTime` を区別できます。

## ファイルとストリーム

次の例は、実行時の引数で UTF-8 ファイルを指定すると読み込み、引数なしならメモリ上の例を使います。

```csharp
using Tom;

var parser = TomlParser.Create();
using var input = new MemoryStream("title = 'サンプル'"u8.ToArray());
var document = args.Length > 0
    ? parser.ParseFile(args[0])
    : parser.ParseDocument(input);

foreach (var key in document.Root.Values.Keys)
{
    Console.WriteLine(key);
}
```

- `ParseFile` はファイルを開き、読み込み後に閉じます。
- `ParseDocument(Stream)` は現在位置から読み、呼び出し元のストリームを開いたままにします。シークは不要です。複数行の文字列や配列は一つの文として処理します。結果のツリーと、処理中の文に応じたメモリが必要です。
- `ParseDocument(string)` は TOML 本文を受け取ります。UTF-8 の `ReadOnlyMemory<byte>` も渡せます。

## キーを検索する

文書全体は `document[query]`、特定のノード以下は `node.FindByKey(query)` で検索します。戻り値は `IReadOnlyList<TomlNode>` です。大文字と小文字を区別し、配列内のテーブルを要素順にたどります。

| 検索式 | 対象 |
|---|---|
| `name` | 全階層の name |
| `>server>port` | ルート直下の server の直下にある port |
| `products>name:..1` | products 内で最初に一致した name |
| `^host`、`$port`、`*tls` | 前方一致、後方一致、部分一致 |
| `'a.b'`、`"a>b"` | 記号を含む一つのキー |
| 空文字列 | 起点を除く、キーを持つ全子孫 |

**変数の型によって添字の意味が変わります。** `TomlTable` 型の `table["name"]` は直接参照で、キーがなければ `KeyNotFoundException` が発生します。`TomlNode` 型の `node["name"]` は検索で、該当なしなら空の一覧です。どの型でも検索する場合は `FindByKey` を使えます。[共通の検索式](../README.md#検索式)も参照してください。

## 構文の検査とエラー処理

```csharp
using Tom;

var parser = TomlParser.Create();
var match = parser.Parse("port = 80\nport = 443", out int offset);
if (match is null)
{
    Console.WriteLine($"構文エラー（バイト位置 {offset}）");
}
else
{
    try
    {
        var document = TomlDocument.FromMatch(match);
        Console.WriteLine(document.Root.Values.Count);
    }
    catch (FormatException ex)
    {
        Console.WriteLine(ex.Message); // port の重複
    }
}
```

`Parse` は構文木を返し、文法に一致しない場合は `null` を返します。`TomlDocument.FromMatch` は解析済みの構文木を再利用します。`ParseDocument` と `ParseFile` は構文エラーやキーの競合で `FormatException` を送出します。整数が `long` の範囲を超えると `OverflowException` が発生する場合があります。暦上の日付の妥当性は別途確認してください。

構文だけを文単位で調べる場合は `TryParseStatements` を使います。コールバックには各文の構文木と、読み込み開始点からのバイト位置が渡されます。後続の文が不正でも、通知済みの処理は取り消されません。

```csharp
using Tom;

using var input = new MemoryStream("x=1\ny=2"u8.ToArray());
bool ok = TomlParser.Create().TryParseStatements(input, (match, start) =>
{
    Console.WriteLine($"{start} バイト目から {match["keyval"].Count} 件");
}, out long offset);
Console.WriteLine($"成功={ok}, 位置={offset}"); // 成功=True, 位置=7
```

複数ファイルの構文検査には [TomlAbnfCheck](../../TomlAbnfCheck/README.md) を利用できます。
