using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace MermaidSvgWpf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 0)
        {
            MainWindow = new MainWindow();
            MainWindow.Show();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int outputIndex = e.Args[0] switch
        {
            "--stdin-png" when e.Args.Length <= 2 => 1,
            "--file-png" when e.Args.Length is 2 or 3 => 2,
            _ => 0
        };
        if (outputIndex == 0)
        {
            Console.Error.WriteLine("Usage: MermaidSvgWpf --stdin-png [output.png]");
            Console.Error.WriteLine("       MermaidSvgWpf --file-png input.mmd [output.png]");
            Shutdown(2);
            return;
        }

        try
        {
            string? inputPath = outputIndex == 2 ? e.Args[1] : null;
            string? outputPath = e.Args.Length > outputIndex ? e.Args[outputIndex] : null;
            if (inputPath is not null && outputPath is not null &&
                string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("入力と出力には別のファイルを指定してください。");

            string source = await ReadMermaidAsync(inputPath);
            byte[] png = await RenderPngAsync(source);
            if (outputPath is not null)
                await Task.Run(() => File.WriteAllBytes(outputPath, png));
            else
            {
                using var output = Console.OpenStandardOutput();
                await output.WriteAsync(png, 0, png.Length);
            }
            Shutdown();
        }
        catch (Exception ex)
        {
            using var error = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false));
            error.WriteLine(ex.Message);
            error.Flush();
            Shutdown(1);
        }
    }

    private static async Task<string> ReadMermaidAsync(string? inputPath)
    {
        using var stream = inputPath is null ? Console.OpenStandardInput() : File.OpenRead(inputPath);
        using var input = new StreamReader(stream, new UTF8Encoding(false, true));
        var buffer = new char[40001];
        int length = await input.ReadBlockAsync(buffer, 0, buffer.Length);
        string source = new(buffer, 0, length);
        if (length > 40000 || string.IsNullOrWhiteSpace(source))
            throw new InvalidDataException("Mermaid の入力は 1～40000 文字で指定してください。");

        return source;
    }

    private static async Task<byte[]> RenderPngAsync(string source)
    {
        using var host = new HwndSource(new HwndSourceParameters("Mermaid PNG")
        {
            Width = 800, Height = 600, WindowStyle = 0
        });
        var environment = await WebRenderer.CreateEnvironmentAsync().WaitAsync(TimeSpan.FromSeconds(20));
        var controller = await environment.CreateCoreWebView2ControllerAsync(host.Handle)
            .WaitAsync(TimeSpan.FromSeconds(20));
        try
        {
            controller.IsVisible = false;
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 800, 600);
            var core = controller.CoreWebView2;
            WebRenderer.Configure(core);
            await WebRenderer.LoadAsync(core);
            return await WebRenderer.ExportPngAsync(core, source);
        }
        finally
        {
            controller.Close();
        }
    }
}
