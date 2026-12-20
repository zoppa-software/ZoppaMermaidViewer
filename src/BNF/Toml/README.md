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
| `TomlTable` | `table.Values["port"]` で直下の値を取得。省略可能なキーは `table.TryGetValue` で確認。`Count`、`Keys`、`ContainsKey`、`foreach` も利用可能 |
| `TomlArray` | `array[0]` は先頭要素。`Count` と `foreach` で要素数の取得と列挙ができます。`Items` は全要素。`IsTableArray` で配列テーブルを判別 |
| `TomlScalar` | `Kind` は種類、`Raw` は引用符などを含む原文、`Value` は変換後の値 |
| `TomlNode` | 全ノードの基底型。`Key` は親テーブル内の名前。ルートと配列要素では `null` |

`Value` の型は文字列が `string`、真偽値が `bool`、整数が `long`、浮動小数点数が `double` です。日時は精度や時差を保持するため原文の文字列で返します。`Kind` で `OffsetDateTime`、`LocalDateTime`、`LocalDate`、`LocalTime` を区別できます。

## 型を指定して値を読む

文書・ノード・検索結果から 1 件の値を直接取得できます。次の例では冒頭の設定を使います。

```csharp
long portNumber = document.Get<long>(">server>port");
long retries = document.GetOrDefault(">server>retries", 3L);
if (document.TryGet<bool>(">server>tls>enabled", out var tlsEnabled))
{
    Console.WriteLine(tlsEnabled);
}
```

`Get<T>` は 0 件または複数件で `InvalidOperationException`、型不一致で `InvalidCastException` を送出します。`TryGet<T>` はこれらの場合に `false` を返します。`GetOrDefault<T>` は 0 件のときだけ既定値を返します。検索式のエラーはどのメソッドでも `FormatException` として伝わります。

検索結果の件数と、値の使い方に合わせてメソッドを選びます。型は TOML の値に対応する .NET 型を指定します。たとえば整数の `8080` は `long` で、`int` への暗黙変換は行いません。

| 取得したい値 | メソッド | 条件を満たさない場合 |
|---|---|---|
| 必ず 1 件の検索結果 | `GetSingleValue<T>()` | 0 件・複数件は `InvalidOperationException`、型不一致は `InvalidCastException` |
| 1 件で型が合うときだけ | `TryGetSingleValue<T>(out var value)` | 0 件・複数件・型不一致は `false` |
| 全件を配列で取得 | `GetValues<T>()` | 0 件は空配列、型不一致は `InvalidCastException` |
| 全件を順に処理 | `EnumerateValues<T>()` | 0 件は列挙なし、型不一致はその要素の列挙時に `InvalidCastException` |
| 取得済みのノードの値 | `GetValue<T>()`、`TryGetValue<T>(out var value)` | 型不一致はそれぞれ `InvalidCastException`、`false` |

単一の `TomlNode` には `GetValue<T>()` または `TryGetValue<T>()` を使います。検索結果の `Value` は 1 件でも `object[]` です。1 件の値を取得するには `GetSingleValue<T>()` または `TryGetSingleValue<T>()`、全件を取得するには `GetValues<T>()` を使います。次の例では、先ほどの文書から同じポート番号を検索と直接参照で取得します。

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

文書の読み込みは、どの入力形式でも先頭の文から順に構文を確認し、値とキーを検証します。複数の文に誤りがある場合は、最初に失敗した文のエラーを返します。複数行の文字列や配列は一つの文として扱います。

### 解析エラーの位置を取得する

`TryParseDocument` の各入力形式と `TryParseFile` には、失敗時に `TomlParseError` を返すオーバーロードがあります。成功時の `error` は `null` です。

```csharp
using Toml;

if (!TomlParser.Default.TryParseDocument("a=1\na=2", out _, out var error))
{
    Console.WriteLine($"{error.Kind} {error.Line}行 {error.Column}列");
    Console.WriteLine(error.Message);
    // DuplicateKey 2行 1列
}
```

`ByteOffset` は読み込み開始位置を 0 とした UTF-8 バイト位置です。`Line` と `Column` は 1 始まりで、列は Unicode スカラー値単位です。構文エラーは照合が進んだ最遠位置、文字コードエラーは不正な文字の位置、値やキーのエラーは該当トークンの開始位置を示します。

| Kind | 内容 |
|---|---|
| `Syntax` | 文法に一致しない入力 |
| `InvalidEncoding` | 不正な UTF-8 または対にならないサロゲート |
| `DuplicateKey` | キーまたはテーブルの定義の競合 |
| `InvalidDateTime` | 暦日、時刻、時差の範囲外 |
| `NumericOverflow` | 整数または浮動小数点数の範囲超過 |
| `InvalidEscape` | デコードできない Unicode エスケープ |

## キーを検索する

`TomlDocument.IsValidQuery(query)` は文書を読み込まずに検索式の全段を検証します。たとえば `missing>x:3..1` は範囲が逆なので `false` です。通常の検索は到達した段だけ範囲とエスケープを評価します。空文字列は有効で、`null` は無効です。

文書、ノード、検索結果は共通の `ITomlSearch` を実装します。文字列の添字と `FindByKey(query)` はどちらも `ITomlNodeList` を返します。検索式の前後では半角スペースだけを取り除きます。全角空白はキーの一部です。大文字と小文字を区別し、配列内のテーブルを要素順にたどります。該当なしの場合は空の一覧です。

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

`table["name"]` は子孫を検索します。直下のキーを直接参照するには `table.Values["name"]` を使います。キーがなければ `KeyNotFoundException` が発生します。`IReadOnlyDictionary<string, TomlNode>` 型でテーブルを参照した場合も添字は直下のキーを対象にします。不正なサロゲートを含む検索式は `FormatException` になります。[共通の検索式](../README.md#検索式)も参照してください。

## 旧 API からの移行

| 以前の書き方 | 現在の書き方 |
|---|---|
| `using Tom;` | `using Toml;` |
| `document.Root["server"]` | `document.Values["server"]` |
| `table["port"]` で直下のキーを直接参照 | `table.Values["port"]` |
| `document["title"].Value` で単一の文字列を取得 | `document["title"].GetSingleValue<string>()` |

## 構文の検査とエラー処理

コメントに DEL（U+007F）が含まれる場合は構文エラーになります。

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

`Parse` は構文木を返し、文法に一致しない場合は `null` を返します。バイト列を受け取る `Parse` と `ParseOrThrow` は入力をコピーするため、呼び出し後に元のバッファーを再利用できます。`TomlDocument.FromMatch` は `TomlParser` が返したルート構文木と `TryParseStatements` が通知した構文木を受け付けます。別のパーサーで作成した構文木は `ArgumentException` になります。

`ParseDocument` と `ParseFile` は構文エラーやキーの競合で `FormatException` を送出します。不正なサロゲートを含む文字列は構文エラーとして扱います。整数が `long` の範囲を超えた場合や、通常の浮動小数点表記が無限大に変換された場合は `OverflowException` が発生します。`inf`、`+inf`、`-inf` は受理します。文書化の際にうるう年、月ごとの日数、時分秒と時差を検証します。秒の 60 はうるう秒候補として扱い、時差付きの場合は UTC の 23 時 59 分に限ります。実際のうるう秒の挿入履歴は照合しません。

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
