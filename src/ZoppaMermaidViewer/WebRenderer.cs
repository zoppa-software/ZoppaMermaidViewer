using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ZoppaMermaidViewer
{
internal static class WebRenderer
{
    private const string Host = "mermaid-app.example";
    public const string Page = "https://" + Host + "/index.html";

    public static Task<CoreWebView2Environment> CreateEnvironmentAsync() =>
        CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MermaidSvgWpf", "WebView2"));

    public static void Configure(CoreWebView2 core)
    {
        core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "Web"),
            CoreWebView2HostResourceAccessKind.Deny);
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.NavigationStarting += (_, args) => args.Cancel = args.Uri != Page;
        core.NewWindowRequested += (_, args) => args.Handled = true;
    }

    public static async Task LoadAsync(CoreWebView2 core)
    {
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void NavigationDone(object? sender, CoreWebView2NavigationCompletedEventArgs args) =>
            loaded.TrySetResult(args.IsSuccess);
        core.NavigationCompleted += NavigationDone;
        try
        {
            core.Navigate(Page);
            if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(15)) ||
                await core.ExecuteScriptAsync("window.rendererReady === true") != "true")
                throw new InvalidOperationException("変換ページを読み込めませんでした。");
        }
        finally
        {
            core.NavigationCompleted -= NavigationDone;
        }
    }

    public static async Task<byte[]> ExportPngAsync(CoreWebView2 core, string? source = null)
    {
        const string export = "window.exportPreviewPng()";
        string expression = source is null
            ? export
            : $"convert('diagram_{Guid.NewGuid():N}', {JsonSerializer.Serialize(source)}).then(() => {export})";
        var parameters = JsonSerializer.Serialize(new { expression, awaitPromise = true, returnByValue = true });
        var result = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", parameters)
            .WaitAsync(TimeSpan.FromSeconds(20));
        using var response = JsonDocument.Parse(result);
        var evaluated = response.RootElement.GetProperty("result");
        if (response.RootElement.TryGetProperty("exceptionDetails", out _))
        {
            throw new InvalidDataException(evaluated.TryGetProperty("description", out var detail)
                ? detail.GetString() : "PNG に変換できませんでした。");
        }

        const string prefix = "data:image/png;base64,";
        string? png = evaluated.TryGetProperty("value", out var value) ? value.GetString() : null;
        if (png is null || !png.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException("プレビューを PNG に変換できませんでした。");

        return Convert.FromBase64String(png.Substring(prefix.Length));
    }
}
}
