# TomlAbnfCheck

埋め込みの TOML ABNF を使い、ファイルをストリームから文単位で構文検査します。キーの重複や日付の妥当性は判定しません。値の型変換やキーの検索は [TOML の読み込みと検索](../BNF/Toml/README.md) を参照してください。

## 実行例

引数なしの場合は、UTF-8 対応済みの TOML ABNF を埋め込みリソースから読み込み、同梱のサンプルを使用します。

```powershell
dotnet run --project src/TomlAbnfCheck -c Release
dotnet run --project src/TomlAbnfCheck -c Release -- "C:\example\settings.toml"
dotnet run --project src/TomlAbnfCheck -c Release -- "C:\example\one.toml" "C:\example\two.toml"
```

引数には検査する TOML ファイルを指定します。引数がない場合は、同梱サンプルの期待結果と照合します。

## UTF-8 照合

埋め込み文法の `non-ascii` は有効な UTF-8 バイト列を定義します。ABNF の基本規則 `ALPHA`、`DIGIT`、`HEXDIG` は別定義せず、Bnf ライブラリの組み込み規則を使います。

検査対象の文法は常に埋め込みリソースです。独自の ABNF ファイルを指定する引数はありません。

| サンプル | 検証する結果 |
|---|---|
| plain | 2 組のキーと値 |
| example | 先頭コメント 1 件、テーブル 3 件、インラインテーブル内を含むキーと値 11 組 |
| japanese | 日本語のキー、文字列、絵文字を含む 3 組 |
| invalid | 配列の閉じ括弧が欠けているため不一致 |
| duplicate | 同じキーが 2 件とも構文に一致することを確認。意味上は不正 |

終了コードは 0 が期待どおり、1 が期待との相違または指定入力の不一致、2 が読み込みや文法などのエラーです。
