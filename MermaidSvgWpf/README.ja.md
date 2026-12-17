# WPF で Mermaid を SVG に変換する

左側の欄に Mermaid を貼り付け、［プレビュー更新］→［SVG を保存］。
起動時は日本語の申請フローが入っています。Mermaid の描画に Node.js やサーバーは不要です。

## 実行方法

実行には Windows、.NET Framework 4.8.1、Microsoft Edge WebView2 Runtime が必要です。
ビルドには .NET 8 以降の SDK と .NET Framework 4.8.1 Developer Pack が必要です。
[WebView2 Runtime 配布ページ](https://developer.microsoft.com/microsoft-edge/webview2/#download-section)

ZIP を展開し、`MermaidSvgWpf.csproj` のあるフォルダーで PowerShell から実行します。

```powershell
dotnet run --project .\MermaidSvgWpf.csproj
```

初回の NuGet 復元にはネット接続が必要です。WebView2 Runtime を導入済みで
ビルド済みなら、変換のたびに外部サイトへ接続する必要はありません。
WebView2 の実行ファイルは ZIP に含めていません。

## 標準入力から PNG を保存する

プロジェクトのフォルダーで PowerShell 7 から実行します。入力は UTF-8 の Mermaid ソースです。
画面を表示せず、透過 PNG を指定したファイルに書き出します。

```powershell
Get-Content -Raw -Encoding utf8 .\examples\approval.mmd |
    dotnet run --project .\MermaidSvgWpf.csproj -- --stdin-png approval.png
```

ファイルから直接読み込む場合は、`--file-png` に入力ファイルと出力ファイルを指定します。

```powershell
dotnet run --project .\MermaidSvgWpf.csproj -- --file-png .\examples\approval.mmd approval.png
```

PNG のバイト列を標準出力に流す場合は、リダイレクト可能な端末や呼び出し元から
ビルド済みの `MermaidSvgWpf.exe` を実行し、出力ファイルの指定を省略します。
エラーは標準エラーに出力し、
終了コードは成功時が 0、変換・保存失敗時が 1、引数の誤りが 2 です。
このモードでも Windows と WebView2 Runtime が必要です。

## 既存の WPF アプリに組み込む場合

1. `Microsoft.Web.WebView2` の NuGet 参照と、XAML の `WebView2` コントロールを追加。
2. `Web` フォルダーをプロジェクトに取り込み、ビルド／公開時に出力先へコピー。
3. `MainWindow.xaml.cs` の初期化、JSON メッセージ送受信、SVG 保存処理を移植。

C# からは `PostWebMessageAsJson` でソースを渡します。WebView2 内の
`Web/render.js` が `await mermaid.render(id, source)` で SVG を生成し、
同じ SVG をプレビューに表示して `WebMessageReceived` で C# に返します。
保存は UTF-8 です。外部の CDN に Mermaid ソースを送る構成ではありません。

## 補足

- `htmlLabels: false` は、主にフローチャートのラベルを SVG テキストとして
  書き出すための指定です。すべての図種やすべての SVG アプリでの互換を保証する
  設定ではありません。文字はパスに変換していないので、表示先のフォントに依存します。
- 変換エラーは画面下に表示します。入力を変更した後は、変換し直すまで保存できません。
- 標準の Mermaid 構文を想定し、外部画像・外部スクリプト・リンク動作は対象外です。
  第三者が作った SVG は、それを開くアプリの安全性に注意してください。
- このサンプルは Mermaid **12.4.1** を同梱しています。
  ライセンスは `Web/Mermaid-LICENSE.txt` を参照してください。

### 参考

- [Microsoft Learn: WPF で WebView2 を使う](https://learn.microsoft.com/en-us/microsoft-edge/webview2/get-started/wpf)
- [Mermaid: 使用方法と render API](https://mermaid.js.org/config/usage.html)

### サンプルと確認範囲

`examples/approval.mmd` は開始時の図、`examples/approval.svg` はその変換例です。
Chromium では日本語のフローチャートと
シーケンス図の変換、構文エラー表示、エラー後の再変換、SVG の生成を確認しました。
Chromium の確認では WebView2 のメッセージの受け渡しを模擬しています。
Windows 上での WPF 起動と保存ダイアログの操作は未確認です。
