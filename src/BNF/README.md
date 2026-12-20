# Bnf

ABNF、EBNF、TOML を一つの .NET Standard 2.0 ライブラリで扱います。プロジェクト参照は Bnf 一つで、出力は `Bnf.dll` です。

## 機能別 README

- [ABNF](ABNF/README.md) でバイト列やコマンドライン引数の文法を定義する
- [EBNF](EBNF/README.md) で文字列、繰り返し、予約語の除外、特殊列を扱う
- [TOML](Toml/README.md) で設定ファイルを読み込み、キーを検索して型付きの値を取得する

リポジトリのルートで次のコマンドを実行し、利用側プロジェクトに参照を追加します。`MyApp` は自分のプロジェクトに置き換えてください。

```powershell
dotnet add MyApp reference src/BNF/Bnf.csproj
```

各 README の C# 例は .NET 10 のコンソールプロジェクトで、暗黙の using を有効にして個別に実行できます。

| 名前空間 | 主な型 | 役割 |
|---|---|---|
| `Bnf` | `BnfRule`、`BnfExpression`、`BnfByteParser`、`BnfByteMatch`、`BnfByteMatchList`、`BnfParseException` | 規則、式、照合、結果検索、エラー位置 |
| `Abnf` | `AbnfParser`、`AbnfByteParser`、`AbnfCommandParser` | ABNF の文法解析と組み込み規則 |
| `Ebnf` | `EbnfParser`、`EbnfByteParser`、`EbnfCommandParser`、`EbnfSyntaxMode` | EBNF の文法解析と特殊列 |
| `Toml` | `TomlParser`、`TomlDocument`、`TomlNode` | TOML の読み込みとツリー検索 |

## ABNF と EBNF の共通処理

```csharp
using Abnf;
using Bnf;
using Ebnf;

BnfByteParser abnf = new AbnfByteParser(AbnfParser.Parse("root = item\r\nitem = \"abc\"\r\n"));
BnfByteParser ebnf = new EbnfByteParser(EbnfParser.Parse("root = item; item = 'abc';"));

foreach (var parser in new[] { abnf, ebnf })
{
    BnfByteMatch? result = parser.Parse("root", "abc");
    Console.WriteLine(result?.ToTreeString());
}
```

ABNF の規則名は大文字・小文字を区別せず、EBNF では区別します。文法の構文エラーは `BnfParseException` で一括して処理でき、必要に応じて `AbnfParseException` と `EbnfParseException` を個別に扱えます。

### 旧ライブラリからの移行

旧プロジェクトの参照を Bnf に置き換え、共通型を明示するコードには `using Bnf;` を追加してください。`AbnfRule` は `BnfRule`、`AbnfByteMatch` は `BnfByteMatch` のように、共通型の接頭辞を変更しました。文法ごとのパーサーの名前は維持しています。旧アセンブリを参照するアプリは再ビルドしてください。

## 検索式

`BnfByteMatch` のインデクサーは子孫の規則名を、TOML の `ITomlSearch` を実装する文書・ノード・検索結果では、文字列のインデクサーと `FindByKey` が子孫のキーを検索します。起点自身は含みません。結果は親から子への深さ優先順で、該当なしなら空の一覧です。

| 式 | 検索対象 |
|---|---|
| `item` | 階層を問わず名前が一致するもの |
| `>item` | 起点の直下だけ |
| `item>name` | 各 item の直下にある name |
| `^item`、`$item`、`*item` | 前方一致、後方一致、部分一致 |
| `item:1..3` | その段の検索結果全体の 2 件目と 3 件目 |
| `item:..1>name` | 最初の item の直下にある name |
| 空文字列 | 全子孫。TOML ではキーを持つノードのみ |

範囲は 0 始まりで終了位置を含みません。開始・終了のどちらも省略できます。検索式の構文が不正な場合や、評価する範囲の開始位置が終了位置を超える場合は `FormatException` が発生します。解析済みの検索式は文法ごとにキャッシュされ、結果は呼び出しごとに取得します。

## テスト

リポジトリのルートから、確認する機能に合わせて実行します。

```powershell
dotnet test src/Bnf.Tests
dotnet test src/TomlAbnf.Tests
dotnet run --project src/TomlAbnfCheck -c Release
```
