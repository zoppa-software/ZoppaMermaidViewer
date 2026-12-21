# ZoppaMermaidViewer

Windows で Mermaid のコードと図を並べて編集・確認できる WPF アプリです。図を PNG 画像や編集可能な Excel 図形として保存できます。コマンドラインでは、画面を開かずに SVG または Excel ブックに変換できます。

## 主な機能

- **ライブプレビュー** — コードや設定の入力が止まると、右側の図を自動更新します。再描画中は前の図を表示し、更新後も拡大率を維持します。
- **コードの入力補完** — 25 種類の図の宣言に対応し、図に合わせてキーワード、図形、接続線の候補と日本語の説明を表示します。
- **設定の入力補完** — JSON の階層に合わせて設定項目や値を提案します。コードと設定の両方で文字列や数値などを色分けします。
- **Tips タブ** — フローチャート、シーケンス図、状態遷移図、クラス図、ガントチャート、円グラフの記述例を開いてコピーできます。入力補完、テーマ変更、保存方法のヒントも確認できます。
- **テーマ設定** — JSON でテーマなどを指定し、コードと一緒に MMD ファイルに保存できます。
- **拡大・縮小** — 画面下の「−」「＋」とスライダーで 25% ～ 400% に調整できます。倍率の数字を押すと 100% に戻ります。

## ビルドと起動

Windows、.NET 10 SDK、Microsoft Edge WebView2 ランタイム、Git が必要です。リポジトリをクローンしたら、ルートディレクトリで PowerShell を開きます。

```powershell
dotnet build src/ZoppaMermaidViewer.slnx -c Release
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build
```

## 最初の図を作る

「コード」タブに次の例を貼り付けると、右側にフローチャートが表示されます。既存の図を編集するときは「ファイルを開く」から `.mmd` または `.mermaid` を選びます。

```text
flowchart LR
    A[申請] --> B{承認された？}
    B -->|はい| C[完了]
    B -->|いいえ| D[修正]
    D --> A
```

### プレビュー例

```mermaid
flowchart LR
    A[申請] --> B{承認された？}
    B -->|はい| C[完了]
    B -->|いいえ| D[修正]
    D --> A
```

## 入力補完（インテリセンス）

「コード」と「設定」の両タブで、入力中に候補が表示されます。**Ctrl + Space** を押すと、現在のカーソル位置で使える候補を手動で呼び出せます。

| キー | 操作 |
| --- | --- |
| Ctrl + Space | 候補を表示 |
| ← / → または PageUp / PageDown | 複数のカテゴリがあるときにタブを切り替え |
| ↑ / ↓ | 候補を選択 |
| Enter / Tab | 候補の表示中は選択した候補を挿入 |
| Esc | 候補を閉じる |
| Tab | 候補を閉じているときは半角スペースを 4 つ挿入 |

「コード」と「設定」では、最後に選んだ補完タブをウィンドウを閉じるまで個別に記憶します。入力中にそのカテゴリの候補がなくなっても、候補が戻ると再び選択されます。

### コードで図形と接続線を挿入する

1. 「コード」タブの先頭で `fl` と入力し、`flowchart` を確定します。半角スペースに続けて `LR` と入力し、改行します。
2. **Ctrl + Space** で候補を開き、「図形」タブの `id["text"]` を選んで **Tab** で確定します。
3. そのまま **Ctrl + Space** を押し、「接続線」から `-->` を選びます。
4. もう一度 **Ctrl + Space** を押して「図形」から `id{"text"}` を選び、2 つの `text` を表示したい名前に書き換えます。

```text
flowchart LR
    id1["申請"] --> id2{"承認された？"}
```

図形と接続線の末尾には半角スペースが 1 つ入ります。自動採番に対応した図形では、編集中の図にある `id` 番号の最大値に 1 を足します。既存の番号がなければ `id1` から始まります。

候補のあるカテゴリだけが表示されます。たとえば、シーケンス図では参加者やメッセージの矢印、ER 図ではエンティティや多重度、円グラフでは項目名と値を挿入できます。接続先やラベルを含むテンプレートは、挿入後に実際の図に合わせて書き換えてください。

### 設定でテーマや表示を変更する

「設定」タブで初期値の `default` を選択し、**Ctrl + Space** を押します。候補から `dark` を選んで **Enter** を押すと、テーマが切り替わります。

設定項目を追加するときは、中かっこの中で **Ctrl + Space** を押します。たとえば次の設定では、`flowchart` の内側で `nodeSpacing` や `curve` が候補に出ます。`curve` の値には `linear` や `basis` などを選べます。

```json
{
    "theme": "dark",
    "flowchart": {
        "nodeSpacing": 80,
        "curve": "linear"
    }
}
```

「Tips」タブの「テーマの例」では、標準・ダーク・フォレスト・モノトーン・パステルブルーの5種類を試せます。「表示設定の例」には、文字サイズ、フローチャートの間隔と線の形、シーケンス図の連番の設定があります。使いたい例の JSON 全体をコピーして「設定」タブの内容と置き換えてください。

## 図を保存する

| 用途 | 形式 | 操作 |
| --- | --- | --- |
| 後からコードと設定を編集する | MMD | 「ファイルの保存」 |
| 図全体を画像として共有する | PNG | 「画像出力」 |
| Excel で図形や文字を編集する | XLSX | 「Excel出力」または `--excel-output` |
| 拡大しても鮮明なベクター画像を作る | SVG | `--svg-output` |

「ファイルの保存」では、設定を Mermaid の `init` 指示としてコードに組み込みます。保存したファイルを開くと、設定とコードがそれぞれのタブに戻ります。画像出力と Excel 出力は、プレビューの描画が成功すると使えます。

### Excel で図形を編集する

「Excel出力」で保存先を選ぶと、SVG の要素を Excel の図形に変換し、`Mermaid` シートに配置します。たとえば、上の申請フローでは、処理は長方形、判断はひし形、矢印は直線や折れ線のコネクタになります。出力に Excel のインストールは不要です。

複雑な輪郭やループはフリーフォームになることがあり、線の経路や文字の配置がプレビューと異なる場合があります。Excel 側の編集は元の MMD に反映されないため、再編集用に MMD も保存してください。

> [!NOTE]
> 以前の出力で Excel が図形描画の修復を求めた場合は、最新版で元の MMD から別名で再出力してください。標準コネクタへの変更後、Excel 本体で修復警告が解消したかは未確認です。

## コマンドライン操作

### ヘルプを表示する

引数の使い方と実行例は `--help` または `-h` で確認できます。ビューアーを開かずにヘルプを標準出力に表示し、終了コード `0` で終了します。

実行ファイルのあるフォルダで PowerShell を開いた場合は、次のように実行します。

```powershell
.\ZoppaMermaidViewer.exe --help
.\ZoppaMermaidViewer.exe -h
```

リポジトリのルートで Release ビルド後に実行する場合は、`--` の後にアプリの引数を指定します。

```powershell
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build -- --help
```

### 図を開く・変換する

上の例を `sample.mmd` としてリポジトリのルートに保存し、Release ビルド後に実行します。引数は **出力オプション → 出力ファイル → 入力ファイル** の順です。

```powershell
# SVG に変換
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build -- --svg-output sample.svg sample.mmd

# Excel ブックに変換
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build -- --excel-output sample.xlsx sample.mmd

# ビューアーで開く
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build -- sample.mmd
```

- 1 回の実行で入力ファイルを 1 つ指定します。空白を含むファイル名は二重引用符で囲んでください。
- 出力先の拡張子は SVG なら `.svg`、Excel なら `.xlsx` を指定します。同名の出力ファイルは確認なしで上書きされます。
- 成功時の終了コードは `0` です。失敗時は標準エラーに理由を出力し、終了コード `1` を返します。

> [!NOTE]
> プレビューとコマンドライン変換の入力上限は 40,000 文字です。プレビューでは設定を結合した後の文字数で判定します。

## 補完候補をカスタマイズする

実行ファイルと同じフォルダにある `KeywordCompletion.json` を編集し、アプリを再起動すると、再ビルドせずに候補を変更できます。配布するアプリの初期値を変更する場合は、プロジェクト内の同名ファイルを編集してビルドします。

| 定義 | 内容 |
| --- | --- |
| `Diagrams` / `Directions` | 図の宣言と配置方向 |
| `Aliases` | 同じ候補を使う図の対応関係。たとえば `graph` は `flowchart` の候補を使用 |
| `Groups` | 図ごとのキーワード、図形、接続線、挿入テンプレート |
| `Settings` | 設定項目の説明と値の候補。`$` は JSON の最上位を表し、各項目の `Values` の先頭が新規挿入時の値になる |

図形のテンプレートでは `{id}` が次の ID に、`{nextId}` がその次の ID に置き換わります。外部ファイルが見つからない場合や JSON の解析に失敗した場合は、アプリに組み込まれた標準定義を使います。

## 開発者向け

文法の定義と照合には [ABNF](src/BNF/ABNF/README.md) と [EBNF](src/BNF/EBNF/README.md)、設定ファイルの読み込みには [TOML](src/BNF/Toml/README.md) の利用例があります。TOML の解説には、[型付きの値取得](src/BNF/Toml/README.md#型を指定して値を読む) と [旧 API からの移行](src/BNF/Toml/README.md#旧-api-からの移行) を掲載しています。参照の追加方法と検索式は [Bnf の共通 README](src/BNF/README.md) を参照してください。

設計の背景、構成図、プレビューの処理順序、入出力仕様、テストと配布の手順は[設計書](design_doc.md)にまとめています。

### ソースの構成

| 分類 | 役割 |
| --- | --- |
| Models | Mermaid のコードと設定の分離・結合 |
| ViewModels | 編集中の文書、未保存判定、保存・出力の可否、ステータスの管理 |
| Views | WPF の画面、ダイアログ、キー操作、補完候補の表示 |
| Services | 起動引数の処理、図の描画、Excel 出力 |
| Services/Editor | コードと設定の入力補完、構文の色分け |
| Web | WebView2 内での Mermaid の描画、PNG 変換、Excel 用の図形情報の抽出 |

### テスト

```powershell
dotnet test src/ZoppaMermaidViewer.slnx -c Release
dotnet test src/Bnf.slnx -c Release
```

## ライセンス

本プロジェクトは [Apache License 2.0](LICENSE) のもとで公開されています。描画に使用する Mermaid には [Mermaid のライセンス](src/ZoppaMermaidViewer/Web/Mermaid-LICENSE.txt) が適用されます。
