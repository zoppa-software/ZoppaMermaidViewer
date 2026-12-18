using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Text.Json;

namespace ZoppaMermaidViewer
{
    internal static class DiagramRenderer
    {
        internal static Task<CoreWebView2Environment> CreateEnvironmentAsync()
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ZoppaMermaidViewer", "WebView2");
            return CoreWebView2Environment.CreateAsync(userDataFolder: folder);
        }

        internal static async Task<string> RenderAsync(CoreWebView2 core, string source, CancellationToken token,
            string? previewId = null)
        {
            string id = previewId ?? $"diagram_{Guid.NewGuid():N}";
            var completed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
            {
                if (args.Source != WebRenderer.Page)
                {
                    return;
                }

                using var document = JsonDocument.Parse(args.WebMessageAsJson);
                var result = document.RootElement;
                if (result.GetProperty("id").GetString() != id)
                {
                    return;
                }

                if (result.GetProperty("ok").GetBoolean())
                {
                    completed.TrySetResult(result.GetProperty("svg").GetString()
                        ?? throw new InvalidDataException("SVG を取得できませんでした。"));
                }
                else
                {
                    completed.TrySetException(new InvalidDataException(result.GetProperty("error").GetString()));
                }
            }

            core.WebMessageReceived += OnMessage;
            try
            {
                core.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, source, deferDisplay = previewId != null }));
                return await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
            }
            finally
            {
                core.WebMessageReceived -= OnMessage;
            }
        }
    }
}
