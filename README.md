# ZoppaMermaidViewer

Windows で Mermaid のコードと図を並べて編集・確認できる WPF アプリです。図を PNG 画像や編集可能な Excel 図形として保存できます。コマンドラインでは、画面を開かずに SVG または Excel ブックに変換できます。

## 主な機能

- **ライブプレビュー** — コードや設定の入力が止まると、右側の図を自動更新します。
- **入力補完と色分け** — 図の種類に合わせてキーワードを提案し、文字列、数値、コメントなどを色分けします。
- **Tips タブ** — フローチャート、シーケンス図、状態遷移図、クラス図、ガントチャート、円グラフの記述例を開いてコピーできます。入力補完、テーマ変更、保存方法のヒントも確認できます。
- **テーマ設定** — JSON でテーマなどを指定し、コードと一緒に MMD ファイルに保存できます。
- **拡大・縮小** — 画面下のスライダーで倍率を変更し、倍率の数字を押すと 100% に戻せます。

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

### キーワードを補完する

行頭で `fl` と入力すると、候補に `flowchart` が表示されます。

| キー | 操作 |
| --- | --- |
| Ctrl + Space | 候補を表示 |
| ↑ / ↓ | 候補を選択 |
| Enter / Tab | 選択した候補を挿入 |
| Esc | 候補を閉じる |

### テーマを変更する

「設定」タブの初期値は次のとおりです。`default` を `dark` に変更すると、暗いテーマを試せます。

```json
{
  "theme": "default"
}
```

「Tips」タブの「テーマの例」では、標準・ダーク・フォレスト・モノトーン・パステルブルーの5種類を試せます。「表示設定の例」には、文字サイズ、フローチャートの間隔と線の形、シーケンス図の連番の設定があります。使いたい例の JSON 全体をコピーして「設定」タブの内容と置き換えてください。

## 図を保存する

| 用途 | 形式 | 操作 |
| --- | --- | --- |
| 後からコードと設定を編集する | MMD | 「ファイルの保存」 |
| 図全体を画像として共有する | PNG | 「画像出力」 |
| Excel で図形や文字を編集する | XLSX | 「Excel出力…」または `--excel-output` |
| 拡大しても鮮明なベクター画像を作る | SVG | `--svg-output` |

「ファイルの保存」では、設定を Mermaid の `init` 指示としてコードに組み込みます。保存したファイルを開くと、設定とコードがそれぞれのタブに戻ります。画像出力と Excel 出力は、プレビューの描画が成功すると使えます。

### Excel で図形を編集する

「Excel出力…」で保存先を選ぶと、SVG の要素を Excel の図形に変換し、`Mermaid` シートに配置します。たとえば、上の申請フローでは、処理は長方形、判断はひし形、矢印は直線や折れ線のコネクタになります。出力に Excel のインストールは不要です。

複雑な輪郭やループはフリーフォームになることがあり、線の経路や文字の配置がプレビューと異なる場合があります。Excel 側の編集は元の MMD に反映されないため、再編集用に MMD も保存してください。

> [!NOTE]
> 以前の出力で Excel が図形描画の修復を求めた場合は、最新版で元の MMD から別名で再出力してください。標準コネクタへの変更後、Excel 本体で修復警告が解消したかは未確認です。

## コマンドラインで変換する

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

## テスト

```powershell
dotnet test src/ZoppaMermaidViewer.slnx -c Release
```

## ライセンス

本プロジェクトは [Apache License 2.0](LICENSE) のもとで公開されています。描画に使用する Mermaid には [Mermaid のライセンス](src/ZoppaMermaidViewer/Web/Mermaid-LICENSE.txt) が適用されます。
