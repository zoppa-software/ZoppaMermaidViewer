# ZoppaMermaidViewer

Windows で Mermaid の図を編集し、プレビューしながら PNG に保存できる WPF アプリです。コマンドラインからは、画面を開かずに Mermaid ファイルを SVG に変換できます。

## 主な機能

- **ライブプレビュー** — コードや設定の入力が止まると、右側の図を自動更新します。
- **入力補完と色分け** — 図の種類に合わせてキーワードを提案し、文字列、数値、コメントなどを色分けします。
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

「mmdファイルの保存」で、設定を Mermaid の `init` 指示としてコードに組み込みます。保存したファイルを開くと、設定とコードがそれぞれのタブに戻ります。「画像ファイルの保存」では、図全体を PNG に書き出せます。

## コマンドラインで SVG に変換する

上の例を `sample.mmd` としてリポジトリのルートに保存し、Release ビルド後に実行します。

```powershell
dotnet run --project src/ZoppaMermaidViewer -c Release --no-build -- sample.mmd --output sample.svg
```

- `--output` を省略すると、指定したファイルをビューアーで開きます。
- 出力先に同名の SVG がある場合は上書きします。空白を含むファイル名は二重引用符で囲んでください。
- 成功時の終了コードは `0` です。失敗時は標準エラーに理由を出力し、終了コード `1` を返します。

> [!NOTE]
> プレビューと SVG 変換の入力上限は 40,000 文字です。プレビューでは設定を結合した後の文字数で判定します。

## テスト

```powershell
dotnet test src/ZoppaMermaidViewer.slnx -c Release
```

## ライセンス

本プロジェクトは [Apache License 2.0](LICENSE) のもとで公開されています。Mermaid のライセンスは、描画用ファイルに含まれる `Mermaid-LICENSE.txt` を参照してください。
