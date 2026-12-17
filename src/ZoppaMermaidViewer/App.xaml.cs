using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Text;

namespace ZoppaMermaidViewer
{
    public partial class App : Application
    {
        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var input = StartupInput.Load(e.Args);
            if (e.Args.Contains("--output"))
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try
                {
                    if (input.Error != null || input.Source == null || input.OutputPath == null)
                    {
                        throw new InvalidDataException(input.Error);
                    }
                    await ExportSvgAsync(input.Source, input.OutputPath);
                    Shutdown(0);
                }
                catch (Exception ex)
                {
                    Console.OutputEncoding = new UTF8Encoding(false);
                    Console.Error.WriteLine($"SVG 出力エラー: {ex.Message}");
                    Shutdown(1);
                }
                return;
            }

            var window = new MainWindow();
            window.Show();
            window.ShowInput(input);
        }

        private static async Task ExportSvgAsync(string source, string outputPath)
        {
            if (string.IsNullOrWhiteSpace(source) || source.Length > 40000)
            {
                throw new InvalidDataException("空のファイルや 40,000 文字を超える図は変換できません。");
            }

            var host = new Window { ShowInTaskbar = false };
            var handle = new WindowInteropHelper(host).EnsureHandle();
            var environment = await DiagramRenderer.CreateEnvironmentAsync();
            var controller = await environment.CreateCoreWebView2ControllerAsync(handle);
            try
            {
                controller.Bounds = new System.Drawing.Rectangle(0, 0, 1280, 900);
                var core = controller.CoreWebView2;
                WebRenderer.Configure(core);
                await WebRenderer.LoadAsync(core);
                string svg = await DiagramRenderer.RenderAsync(core, source, CancellationToken.None);
                await File.WriteAllTextAsync(outputPath, svg);
            }
            finally
            {
                controller.Close();
                host.Close();
            }
        }
    }
}
