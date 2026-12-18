using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZoppaMermaidViewer
{
    internal static class CommandLineHelp
    {
        private const string Usage = """
            ZoppaMermaidViewer - Mermaid 図の編集と変換

            使い方
              ZoppaMermaidViewer.exe [入力ファイル]
              ZoppaMermaidViewer.exe --svg-output 出力.svg 入力.mmd
              ZoppaMermaidViewer.exe --excel-output 出力.xlsx 入力.mmd
              ZoppaMermaidViewer.exe --help

            引数なしで起動すると空のビューアーを開きます。
            入力ファイルを 1 つ指定すると、その図をビューアーで開きます。

            オプション
              --svg-output     画面を開かずに SVG 画像を保存します。
              --excel-output   画面を開かずに編集可能な Excel 図形を保存します。
              --help, -h       このヘルプを表示して終了します。

            実行例
              ZoppaMermaidViewer.exe "申請 フロー.mmd"
              ZoppaMermaidViewer.exe --svg-output sample.svg sample.mmd
              ZoppaMermaidViewer.exe --excel-output sample.xlsx sample.mmd

            変換時は出力ファイルを先に指定します。同名のファイルは確認なしで上書きします。
            空白を含むファイル名は二重引用符で囲んでください。
            入力の上限は 40,000 文字です。終了コードは成功時 0、変換失敗時 1 です。
            """;

        public static void Print()
        {
            // WinExe には通常コンソールがない。パイプやファイルへのリダイレクトは維持する。
            const int standardOutput = -11;
            const uint parentProcess = 0xFFFFFFFF;
            var handle = GetStdHandle(standardOutput);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                AttachConsole(parentProcess);
            }

            if (Console.IsOutputRedirected)
            {
                using var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.WriteLine(Usage);
            }
            else
            {
                Console.WriteLine(Usage);
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint processId);
    }
}
