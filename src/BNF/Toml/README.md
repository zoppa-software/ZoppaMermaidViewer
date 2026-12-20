# TOML の読み込みと検索

[Bnf ライブラリ](../README.md) の `Toml` 名前空間を使います。`TomlParser.Default` は組み込みの TOML 文法を読み込んだ共有インスタンスを返します。`TomlParser.Create()` も同じインスタンスを返します。

## 設定値を読む

```csharp
using Toml;

var parser = TomlParser.Default;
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

long port = document[">server>port"].GetSingleValue<long>();
Console.WriteLine(port); // 8080

if (document[">server>tls>enabled"].TryGetSingleValue<bool>(out var enabled))
{
    Console.WriteLine(enabled); // True
}

foreach (var name in document["products>name"].EnumerateValues<string>())
{
    Console.WriteLine(name); // 鉛筆、ノートの順に出力
}
```

`document.Values` は文書直下のキーとノードを保持する読み取り専用の辞書です。ドット付きキーは階層を作り、`[[products]]` ごとに新しいテーブルが配列に追加されます。配列テーブルの子ヘッダーは直近の要素に属します。

| 型 | 読み取り方 |
|---|---|
| `TomlTable` | `table.Values["port"]` で直下の値を取得。省略可能なキーは `table.Values.TryGetValue` で確認 |
| `TomlArray` | `array[0]` は先頭要素。`Count` と `foreach` で要素数の取得と列挙ができます。`Items` は全要素。`IsTableArray` で配列テーブルを判別 |
| `TomlScalar` | `Kind` は種類、`Raw` は引用符などを含む原文、`Value` は変換後の値 |
| `TomlNode` | 全ノードの基底型。`Key` は親テーブル内の名前。ルートと配列要素では `null` |

`Value` の型は文字列が `string`、真偽値が `bool`、整数が `long`、浮動小数点数が `double` です。日時は精度や時差を保持するため原文の文字列で返します。`Kind` で `OffsetDateTime`、`LocalDateTime`、`LocalDate`、`LocalTime` を区別できます。

## 型を指定して値を読む

検索結果の件数と、値の使い方に合わせてメソッドを選びます。型は TOML の値に対応する .NET 型を指定します。たとえば整数の `8080` は `long` で、`int` への暗黙変換は行いません。

| 取得したい値 | メソッド | 条件を満たさない場合 |
|---|---|---|
| 必ず 1 件の検索結果 | `GetSingleValue<T>()` | 0 件・複数件は `InvalidOperationException`、型不一致は `InvalidCastException` |
| 1 件で型が合うときだけ | `TryGetSingleValue<T>(out var value)` | 0 件・複数件・型不一致は `false` |
| 全件を配列で取得 | `GetValues<T>()` | 0 件は空配列、型不一致は `InvalidCastException` |
| 全件を順に処理 | `EnumerateValues<T>()` | 0 件は列挙なし、型不一致はその要素の列挙時に `InvalidCastException` |
| 取得済みのノードの値 | `GetValue<T>()`、`TryGetValue<T>(out var value)` | 型不一致はそれぞれ `InvalidCastException`、`false` |

検索結果の `Value` は 1 件でも `object[]` です。`GetValue<T>()` は呼び出し元の `Value` をそのままキャストします。次の例では、先ほどの文書から同じポート番号を検索と直接参照で取得します。

```csharp
ITomlNodeList ports = document[">server>port"];
long fromSearch = ports.GetSingleValue<long>();
var server = (TomlTable)document.Values["server"];
long fromNode = server.Values["port"].GetValue<long>();
```

## ファイルとストリーム

ファイルのパスをコマンドライン引数で渡す例です。引数がなければメモリ上の設定を読み込みます。

```csharp
using Toml;

var parser = TomlParser.Default;
TomlDocument? document;
bool parsed = args.Length > 0
    ? parser.TryParseFile(args[0], out document)
    : parser.TryParseDocument("title = 'サンプル'", out document);

if (parsed && document is not null)
{
    foreach (var key in document.Values.Keys)
    {
        Console.WriteLine(key);
    }
}
else
{
    Console.Error.WriteLine("TOML の内容を確認してください。");
}
```

- `ParseFile` はファイルを開き、読み込み後に閉じます。
- `ParseDocument(Stream)` は現在位置から読み、呼び出し元のストリームを開いたままにします。シークは不要です。複数行の文字列や配列は一つの文として処理します。結果のツリーと、処理中の文に応じたメモリが必要です。
- `ParseDocument(string)` は TOML 本文を受け取ります。UTF-8 の `ReadOnlyMemory<byte>` も渡せます。

`TryParseDocument(source, out var result)` は文字列、UTF-8 バイト列、ストリームに対応します。ファイルには `TryParseFile(path, out var result)` を使います。構文エラー、キーの競合、数値の範囲超過では `false` を返し、結果は `null` になります。入出力エラーや引数の誤りは例外として呼び出し元に伝わります。

## キーを検索する

文書、ノード、検索結果は共通の `ITomlSearch` を実装します。文字列の添字と `FindByKey(query)` はどちらも `ITomlNodeList` を返します。大文字と小文字を区別し、配列内のテーブルを要素順にたどります。該当なしの場合は空の一覧です。

一覧の `Key` は件数にかかわらず常に `null` です。個々のキーは `results[i].Key` で取得できます。

`document["products"]["name"]` のように続けて検索すると、一覧の各ノードの子孫を検索し、同じノードは最初の 1 回だけ残してから範囲指定を適用します。値が等しい別のノードはそれぞれ残ります。

`products>name` は products の直下を検索します。`document["products"]["name"]` は products 以下の全階層を検索します。範囲は 0 始まりで終了位置を含みません。

| 検索式 | 対象 |
|---|---|
| `name` | 全階層の name |
| `>server>port` | ルート直下の server の直下にある port |
| `products>name:..1` | products 内で最初に一致した name |
| `^host`、`$port`、`*tls` | 前方一致、後方一致、部分一致 |
| `'a.b'`、`"a>b"` | 記号を含む一つのキー |
| 空文字列 | 起点を除く、キーを持つ全子孫 |

`table["name"]` は子孫を検索します。直下のキーを直接参照するには `table.Values["name"]` を使います。キーがなければ `KeyNotFoundException` が発生します。[共通の検索式](../README.md#検索式)も参照してください。

## 旧 API からの移行

| 以前の書き方 | 現在の書き方 |
|---|---|
| `using Tom;` | `using Toml;` |
| `document.Root["server"]` | `document.Values["server"]` |
| `table["port"]` で直下のキーを直接参照 | `table.Values["port"]` |
| `document["title"].Value` で単一の文字列を取得 | `document["title"].GetSingleValue<string>()` |

## 構文の検査とエラー処理

```csharp
using Toml;

var parser = TomlParser.Default;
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
        Console.WriteLine(document.Values.Count);
    }
    catch (FormatException ex)
    {
        Console.WriteLine(ex.Message); // port の重複
    }
}
```

`Parse` は構文木を返し、文法に一致しない場合は `null` を返します。`TomlDocument.FromMatch` は解析済みの構文木を再利用します。`ParseDocument` と `ParseFile` は構文エラーやキーの競合で `FormatException` を送出します。不正なサロゲートを含む文字列は構文エラーとして扱います。整数が `long` の範囲を超えた場合や、通常の浮動小数点表記が無限大に変換された場合は `OverflowException` が発生します。`inf`、`+inf`、`-inf` は受理します。暦上の日付の妥当性は別途確認してください。

構文だけを文単位で調べる場合は `TryParseStatements` を使います。コールバックには各文の構文木と、読み込み開始点からのバイト位置が渡されます。後続の文が不正でも、通知済みの処理は取り消されません。

```csharp
using Toml;

using var input = new MemoryStream("x=1\ny=2"u8.ToArray());
bool ok = TomlParser.Default.TryParseStatements(input, (match, start) =>
{
    Console.WriteLine($"{start} バイト目から {match["keyval"].Count} 件");
}, out long offset);
Console.WriteLine($"成功={ok}, 位置={offset}"); // 成功=True, 位置=7
```

複数ファイルの構文検査には [TomlAbnfCheck](../../TomlAbnfCheck/README.md) を利用できます。
