# EBNF パーサー

[Bnf ライブラリ](../README.md) の EBNF パーサーは .NET Standard 2.0 で動作します。文法を一度解析し、同じ照合器を複数の入力に使えます。入力の空白も照合対象になるため、必要な空白は規則に記述します。

## 文字列を照合する

```csharp
using Ebnf;

var rules = EbnfParser.Parse("""
    (* コンマ区切りで一つ以上の項目を受け取る *)
    list = item, { ",", item };
    item = "a" | "猫";
    """);
var parser = new EbnfByteParser(rules);
var result = parser.Parse("list", "a,猫", out var furthestOffset);
if (result is not null)
{
    Console.WriteLine(result.ToTreeString());
    Console.WriteLine(result[">item"][1].Value);
}
```

```text
list [0, 5) a,猫
  item [0, 1) a
  item [2, 5) 猫
猫
```

入力には文字列または `ReadOnlyMemory<byte>` を渡せます。文字列は UTF-8 で照合し、位置と長さはバイト単位です。入力全体に一致しない場合は null を返します。`furthestOffset` は先頭から一致した最大バイト数です。後続要素が不足すると、入力末尾まで一致していても失敗します。

結果から規則名を検索するには [共通の検索式](../README.md#検索式) を使います。上の例で `result[">item:1.."]` は直下の 2 件目以降を返します。`result["Item"]` は大文字と小文字が違うため空になります。

## 既定の拡張モードで使える記法

| 操作 | 例 | 意味 |
|---|---|---|
| 定義 | `name = "A";` | 定義には `::=`、終端にはピリオドも使用可能 |
| 文字列 | `"abc"`、`'猫'`、`''` | 大文字・小文字を区別。空文字列は 0 バイトに一致 |
| 引用符 | `'it''s'` | 同じ引用符を重ねて 1 文字を表す |
| 選択 | `a \| b` | いずれかに一致 |
| 連結 | `a, b`、`a b` | 記述順に照合。選択より優先 |
| グループ | `(a, b)` | 括弧の中を一つの式として扱う |
| 省略 | `[a]`、`a?` | 0 回または 1 回 |
| 反復 | `{a}`、`a*`、`a+` | 前二つは 0 回以上、最後は 1 回以上 |
| 回数指定 | `3 * a` | ちょうど 3 回 |
| 例外 | `a - b` | a に一致し、同じ区間が b に一致しない場合だけ受理 |
| 特殊列 | `? digit ?` | 名前で登録した照合処理を呼び出す |
| コメント | `(* 説明 *)` | 入れ子に対応 |

規則名は ASCII 英字またはアンダースコアで始め、以降は数字とハイフンも使えます。規則名の参照と検索は大文字・小文字を区別します。前方参照、左再帰、右再帰に対応します。ABNF の組み込み規則は自動追加しません。

## 例外演算子と特殊列

```csharp
using Ebnf;

var rules = EbnfParser.Parse("""
    identifier = name - reserved;
    name = letter, { letter | digit };
    letter = ? letter ?;
    digit = ? digit ?;
    reserved = "if" | "else" | "while";
    """, EbnfSyntaxMode.Iso);
var parser = new EbnfByteParser(rules);
parser.RegisterSpecialSequence("letter", char.IsLetter);
parser.RegisterSpecialSequence("digit", char.IsDigit);

var reserved = parser.Parse("identifier", "if");   // null
var longer = parser.Parse("identifier", "if2");   // 一致
var unicode = parser.Parse("identifier", "猫3");  // 一致
```

### 例外演算子

`-` は回数指定の後、連結や選択の前に評価します。複数の要素をまとめて除外するときは `name - ("if" | "else")` のように括弧を使います。右辺と開始・終了位置が両方一致した候補だけを除くので、予約語で始まる別の名前は残ります。結果ツリーには左辺の子規則だけが入ります。

除外側は、規則参照を再帰なしで展開できる式に限定しています。前方参照や反復は使えます。直接・間接の再帰は文法解析時にエラーになります。左辺には再帰規則を使えます。

### 特殊列

特殊列の名前は両端の空白を除き、大文字と小文字を区別します。組み込みの判定はありません。照合前にパーサーごとに登録します。未登録の特殊列を評価すると `InvalidOperationException` が発生します。同じ名前を再登録すると判定が置き換わります。候補を再利用するので、照合中は登録を変更せず、同じ入力には同じ判定を返してください。

`RegisterSpecialSequence` は、UTF-8 の先頭が単一の C# `char` で表せる場合に文字を判定します。補助平面の文字や複数文字に対応するには `RegisterSpecialSequenceMatcher` を使います。

```csharp
using Ebnf;

var parser = new EbnfByteParser(EbnfParser.Parse("root = ? cat ?;"));
parser.RegisterSpecialSequenceMatcher("cat", input =>
    input.Span.StartsWith("🐈"u8) ? 4 : -1);
var result = parser.Parse("root", "🐈");
```

入力は照合開始位置から末尾までのバイト列です。不一致は -1、空一致は 0、一致は消費したバイト数を返します。入力長を超える値と -2 以下の値はエラーです。空一致を返すときは、入力末尾でも判定が呼び出されることに注意してください。

### モードの選択

| 項目 | `Extended`（既定） | `Iso` |
|---|---|---|
| 定義 | `=` または `::=` | `=` |
| 連結 | コンマまたは隣接 | コンマ必須 |
| 選択 | 縦棒 | 縦棒、`/`、`!` |
| 省略・反復 | 括弧と後置の `?`、`*`、`+` | `[ ]`、`{ }`、前置の回数指定 |
| 規則名 | 英数字、ハイフン、アンダースコア | ASCII 英字で始まる英数字列 |
| 空の式 | `''` と明示 | 空の因子も許可。例として `{a} -` は空文字列を除外 |

両モードで特殊列と例外演算子を使用できます。拡張モードでは、要素の直後の `?` は省略を意味します。特殊列を後ろにつなぐ場合は `"x", ? digit ?` とコンマを挟んでください。`a-b` は一つの規則名になるため、除外は `a - b` のように空白を挟んでください。

## 文法のエラーと制限

構文エラー、重複定義、未定義の参照は `EbnfParseException` の `Line` と `Column` で確認できます。どちらも 1 始まりです。括弧の入れ子は 256 段までです。

ISO モードも ISO EBNF のサブセットです。空白を含む規則名や代替の括弧表記には対応していません。バックスラッシュによるエスケープは解釈しません。

式モデルと一致結果は ABNF と共通です。`EbnfParser.Parse` は `IReadOnlyList<BnfRule>` を返します。非 ASCII 文字を含むリテラルは UTF-8 バイト列に対応する `BnfNumeric` で表します。照合には EBNF の規則名の扱いを維持する `EbnfByteParser` を使います。

## コマンドライン引数を照合する

```csharp
using Ebnf;

const string grammar = "command = '--name', '\0', name; name = '猫';";
var command = EbnfCommandParser.ParseOrThrow(grammar, "command", new[] { "--name", "猫" });
```

ISO モードや登録済みの特殊列を使う場合は、作成した照合器の `ParseArguments` または `ParseArgumentsOrThrow` に規則名と引数を渡します。

引数間は NUL で区切ります。この例では C# の文字列リテラルが `\0` を NUL に変換します。引数自体に NUL を含む場合や照合できない場合、`Parse` は null を返し、`ParseOrThrow` は停止位置を含む `DataException` を送出します。
