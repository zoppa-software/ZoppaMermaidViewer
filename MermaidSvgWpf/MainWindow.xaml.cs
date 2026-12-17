using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace MermaidSvgWpf;

public partial class MainWindow : Window
{
    private bool _started;
    private bool _ready;
    private string? _svg;
    private string? _activeId;
    private TaskCompletionSource<RenderResult>? _pending;

    public MainWindow()
    {
        InitializeComponent();
        SourceText.Text = """
            flowchart LR
                A["申請を提出"] --> B{"承認する？"}
                B -->|はい| C["結果を通知"]
                B -->|いいえ| D["申請を修正"]
                D --> A
            """;
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        try
        {
            var environment = await WebRenderer.CreateEnvironmentAsync();
            await Preview.EnsureCoreWebView2Async(environment);
            var core = Preview.CoreWebView2;
            WebRenderer.Configure(core);
            core.WebMessageReceived += OnWebMessage;
            await WebRenderer.LoadAsync(core);

            _ready = true;
            await RenderAsync();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Status.Text = "Microsoft Edge WebView2 Runtime をインストールして、起動し直してください。";
        }
        catch (Exception ex)
        {
            Status.Text = "初期化に失敗しました: " + ex.Message;
        }
    }

    private void SourceChanged(object sender, TextChangedEventArgs e)
    {
        _svg = null;
        if (!_ready) return;
        SaveButton.IsEnabled = SavePngButton.IsEnabled = false;
        Status.Text = "編集後は「プレビュー更新」を押してください。";
    }

    private async void RenderClick(object sender, RoutedEventArgs e) => await RenderAsync();

    private async Task RenderAsync()
    {
        if (!_ready || _pending is not null) return;
        string source = SourceText.Text;
        if (string.IsNullOrWhiteSpace(source))
        {
            Status.Text = "Mermaid のコードを入力してください。";
            RenderButton.IsEnabled = true;
            return;
        }

        _svg = null;
        SaveButton.IsEnabled = SavePngButton.IsEnabled = RenderButton.IsEnabled = SourceText.IsEnabled = false;
        Status.Text = "変換中…";
        _activeId = "diagram_" + Guid.NewGuid().ToString("N");
        var pending = new TaskCompletionSource<RenderResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = pending;
        try
        {
            // 入力を JavaScript のコードに埋め込まず、JSON メッセージとして渡す。
            Preview.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { id = _activeId, source }));
            var result = await pending.Task.WaitAsync(TimeSpan.FromSeconds(20));
            if (!result.Ok || string.IsNullOrEmpty(result.Svg))
            {
                Status.Text = "変換できませんでした: " + result.Error;
                return;
            }
            _svg = result.Svg;
            Status.Text = "変換できました。SVG または PNG で保存できます。";
        }
        catch (TimeoutException)
        {
            Status.Text = "変換が時間内に終わりませんでした。図を小さくして再試行してください。";
        }
        catch (Exception ex)
        {
            Status.Text = "変換に失敗しました: " + ex.Message;
        }
        finally
        {
            _activeId = null;
            _pending = null;
            RenderButton.IsEnabled = SourceText.IsEnabled = true;
            SaveButton.IsEnabled = SavePngButton.IsEnabled = _svg is not null;
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != WebRenderer.Page || _pending is not { } pending) return;
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var data = document.RootElement;
            if (data.GetProperty("id").GetString() != _activeId) return;
            bool ok = data.GetProperty("ok").GetBoolean();
            string? Read(string key) => data.TryGetProperty(key, out var field) ? field.GetString() : null;
            pending.TrySetResult(new RenderResult(ok, Read("svg"), Read("error")));
        }
        catch (JsonException) { }
        catch (KeyNotFoundException) { }
        catch (InvalidOperationException) { }
    }

    private async void SaveClick(object sender, RoutedEventArgs e)
    {
        if (_svg is not { } svg) return;
        var dialog = new SaveFileDialog
        {
            Filter = "SVG ファイル (*.svg)|*.svg",
            DefaultExt = ".svg", AddExtension = true, FileName = "diagram.svg"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string exportSvg = SvgExport.PrepareForOffice(svg);
            await Task.Run(() => File.WriteAllText(dialog.FileName, exportSvg, new UTF8Encoding(false)));
            Status.Text = "保存しました: " + Path.GetFileName(dialog.FileName);
        }
        catch (Exception ex)
        {
            Status.Text = "保存できませんでした: " + ex.Message;
        }
    }

    private async void SavePngClick(object sender, RoutedEventArgs e)
    {
        if (_svg is null) return;
        var dialog = new SaveFileDialog
        {
            Filter = "PNG ファイル (*.png)|*.png",
            DefaultExt = ".png", AddExtension = true, FileName = "diagram.png"
        };
        if (dialog.ShowDialog(this) != true) return;

        SaveButton.IsEnabled = SavePngButton.IsEnabled = RenderButton.IsEnabled = SourceText.IsEnabled = false;
        Status.Text = "PNG に変換中…";
        try
        {
            byte[] png = await WebRenderer.ExportPngAsync(Preview.CoreWebView2);
            await Task.Run(() => File.WriteAllBytes(dialog.FileName, png));
            Status.Text = "保存しました: " + Path.GetFileName(dialog.FileName);
        }
        catch (Exception ex)
        {
            Status.Text = "PNG を保存できませんでした: " + ex.Message;
        }
        finally
        {
            RenderButton.IsEnabled = SourceText.IsEnabled = true;
            SaveButton.IsEnabled = SavePngButton.IsEnabled = _svg is not null;
        }
    }

    private sealed class RenderResult(bool ok, string? svg, string? error)
    {
        public bool Ok { get; } = ok;
        public string? Svg { get; } = svg;
        public string? Error { get; } = error;
    }
}
