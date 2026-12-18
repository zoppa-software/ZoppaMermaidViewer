using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ZoppaMermaidViewer
{
    public partial class MainWindow : Window
    {
        private readonly CancellationTokenSource lifetime = new();
        private readonly System.Windows.Threading.DispatcherTimer editTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        private MermaidDocument savedDocument = new("", MermaidDocument.DefaultSettings);
        private MermaidDocument CurrentDocument => new(SourceText.Text, SettingsText.Text);
        private int revision;
        private bool rendering;
        private bool rendererReady;
        private KeywordCompletion? completion;

        public MainWindow()
        {
            InitializeComponent();
            SettingsText.Text = MermaidDocument.DefaultSettings;
            SettingsText.TextChanged += (_, _) => QueuePreview();
            ZoomSlider.ValueChanged += ZoomChanged;
            SourceText.TextChanged += (_, _) => QueuePreview();
            SourceText.PreviewKeyDown += HandleCompletionKey;
            SourceText.PreviewTextInput += (_, e) =>
            {
                if (e.Text.Length == 1 && char.IsAsciiLetterOrDigit(e.Text[0]))
                {
                    Dispatcher.InvokeAsync(() => ShowKeywords(false));
                }
            };
            SourceText.SelectionChanged += (_, _) => Suggestions.IsOpen = false;
            SourceText.LostKeyboardFocus += (_, _) => Suggestions.IsOpen = false;
            SourceText.PreviewMouseDown += (_, _) => Suggestions.IsOpen = false;
            SourceText.PreviewMouseWheel += (_, _) => Suggestions.IsOpen = false;
            LocationChanged += (_, _) => Suggestions.IsOpen = false;
            SizeChanged += (_, _) => Suggestions.IsOpen = false;
            Deactivated += (_, _) => Suggestions.IsOpen = false;
            editTimer.Tick += RenderPreview;
        }

        private void ShowKeywords(bool manual)
        {
            Suggestions.IsOpen = false;
            if (!SourceText.IsKeyboardFocused || SourceText.SelectionLength != 0) return;

            completion = KeywordCompletion.Find(SourceText.Text, SourceText.CaretIndex, manual);
            if (completion == null) return;

            var rect = SourceText.GetRectFromCharacterIndex(completion.Start);
            if (rect.IsEmpty) return;
            Suggestions.HorizontalOffset = Math.Max(0, rect.Left);
            Suggestions.VerticalOffset = rect.Bottom + 2;
            Keywords.ItemsSource = completion.Items;
            Keywords.SelectedIndex = 0;
            Keywords.ScrollIntoView(Keywords.SelectedItem);
            Suggestions.IsOpen = true;
        }

        private void HandleCompletionKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ShowKeywords(true);
                e.Handled = true;
                return;
            }
            if (!Suggestions.IsOpen || Keyboard.Modifiers != ModifierKeys.None) return;

            switch (e.Key)
            {
                case Key.Up:
                case Key.Down:
                    int delta = e.Key == Key.Up ? -1 : 1;
                    Keywords.SelectedIndex = (Keywords.SelectedIndex + delta + Keywords.Items.Count) % Keywords.Items.Count;
                    Keywords.ScrollIntoView(Keywords.SelectedItem);
                    break;
                case Key.Tab:
                case Key.Enter:
                    InsertKeyword((string)Keywords.SelectedItem);
                    break;
                case Key.Escape:
                    Suggestions.IsOpen = false;
                    break;
                case Key.Back:
                    Dispatcher.InvokeAsync(() => ShowKeywords(false));
                    return;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void ChooseKeyword(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(Keywords, e.OriginalSource as DependencyObject) is ListBoxItem item)
            {
                e.Handled = true;
                InsertKeyword((string)item.Content);
            }
        }

        private void InsertKeyword(string keyword)
        {
            Suggestions.IsOpen = false;
            if (completion == null) return;
            SourceText.Select(completion.Start, completion.Length);
            SourceText.SelectedText = keyword;
            SourceText.CaretIndex = completion.Start + keyword.Length;
        }

        private void OpenFile(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Mermaid (*.mmd;*.mermaid)|*.mmd;*.mermaid|すべてのファイル (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            var input = StartupInput.Load([dialog.FileName]);
            if (input.Error != null)
            {
                NotificationDialog.ShowError(this, "読み込みエラー", input.Error);
            }
            else if (ConfirmDiscard())
            {
                ShowInput(input);
            }
        }

        private async void SaveMmd(object sender, RoutedEventArgs e)
        {
            var document = CurrentDocument;
            string source;
            try
            {
                source = document.Compose();
            }
            catch (FormatException ex)
            {
                NotificationDialog.ShowError(this, "設定エラー", ex.Message);
                return;
            }
            await SaveFileAsync("mmd", "Mermaid", async path =>
            {
                await File.WriteAllTextAsync(path, source);
                savedDocument = document;
                FileLabel.Text = Path.GetFileName(path);
                Title = $"{FileLabel.Text} - ZoppaMermaidViewer";
            });
        }

        private async void SaveImage(object sender, RoutedEventArgs e)
        {
            await SaveFileAsync("png", "PNG 画像", async path =>
            {
                var png = await WebRenderer.ExportPngAsync(Preview.CoreWebView2);
                await File.WriteAllBytesAsync(path, png);
            });
        }

        private async void SaveExcel(object sender, RoutedEventArgs e)
        {
            await SaveFileAsync("xlsx", "Excel ブック", path => ExcelExport.SaveAsync(Preview.CoreWebView2, path));
        }

        private async Task SaveFileAsync(string extension, string format, Func<string, Task> save)
        {
            var dialog = new SaveFileDialog
            {
                FileName = Path.ChangeExtension(FileLabel.Text.Length == 0 ? "diagram" : FileLabel.Text, extension),
                DefaultExt = "." + extension,
                Filter = $"{format} (*.{extension})|*.{extension}",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            FileButtons.IsEnabled = false;
            try
            {
                await save(dialog.FileName);
                StatusText.Text = $"保存しました：{dialog.SafeFileName}";
            }
            catch (Exception ex)
            {
                if (!lifetime.IsCancellationRequested)
                {
                    NotificationDialog.ShowError(this, "保存エラー", $"ファイルを保存できませんでした。\n{ex.Message}");
                }
            }
            finally
            {
                FileButtons.IsEnabled = true;
            }
        }

        internal void ShowInput(StartupInput input)
        {
            if (input.Error != null)
            {
                ShowError(input.Error);
            }
            else if (input.FileName != null && input.Source != null)
            {
                ShowSource(input.FileName, input.Source);
            }
        }

        private void ShowSource(string fileName, string source)
        {
            Title = $"{fileName} - ZoppaMermaidViewer";
            FileLabel.Text = fileName;
            var document = MermaidDocument.Parse(source);
            SourceText.IsUndoEnabled = false;
            SettingsText.IsUndoEnabled = false;
            SourceText.Text = document.Code;
            SettingsText.Text = document.Settings;
            SettingsText.IsUndoEnabled = true;
            SourceText.IsUndoEnabled = true;
            savedDocument = CurrentDocument;
            SourceText.ScrollToHome();
            QueuePreview();
        }

        private void QueuePreview()
        {
            revision++;
            editTimer.Stop();
            SaveMmdButton.IsEnabled = SourceText.Text.Length > 0 || FileLabel.Text.Length > 0;
            SaveImageButton.IsEnabled = false;
            ZoomControls.IsEnabled = false;
            StatusText.Text = "編集中";
            editTimer.Start();
        }

        private async void RenderPreview(object? sender, EventArgs e)
        {
            if (rendering)
            {
                return;
            }

            editTimer.Stop();
            rendering = true;
            int current = revision;
            var document = CurrentDocument;
            ShowMessage("図を描画しています…", "描画中");
            try
            {
                string source = document.Compose();
                if (string.IsNullOrWhiteSpace(document.Code) || source.Length > 40000)
                {
                    ShowMessage("空のファイルや 40,000 文字を超える図は表示できません。");
                    return;
                }

                var core = Preview.CoreWebView2;
                if (core == null)
                {
                    var environment = await DiagramRenderer.CreateEnvironmentAsync();
                    lifetime.Token.ThrowIfCancellationRequested();
                    await Preview.EnsureCoreWebView2Async(environment);
                    core = Preview.CoreWebView2 ?? throw new InvalidOperationException("WebView2 を初期化できませんでした。");
                    WebRenderer.Configure(core);
                    core.Settings.IsZoomControlEnabled = false;
                }

                if (!rendererReady)
                {
                    await WebRenderer.LoadAsync(core);
                    rendererReady = true;
                }
                lifetime.Token.ThrowIfCancellationRequested();
                if (current != revision)
                {
                    return;
                }
                await DiagramRenderer.RenderAsync(core, source, lifetime.Token);
                await ApplyZoomAsync();
                if (current != revision || lifetime.IsCancellationRequested)
                {
                    return;
                }
                MessagePanel.Visibility = Visibility.Collapsed;
                Preview.Visibility = Visibility.Visible;
                ZoomControls.IsEnabled = true;
                SaveImageButton.IsEnabled = true;
                StatusText.Text = "表示中";
            }
            catch (Exception ex)
            {
                if (current == revision && !lifetime.IsCancellationRequested)
                {
                    ShowMessage($"図を表示できませんでした。\n{ex.Message}");
                }
            }
            finally
            {
                rendering = false;
            }
        }

        private void ShowError(string message)
        {
            Title = "起動エラー - ZoppaMermaidViewer";
            FileLabel.Text = "";
            SourceText.Clear();
            SaveMmdButton.IsEnabled = false;
            ShowMessage(message);
        }

        private void ZoomOut(object sender, RoutedEventArgs e) => ZoomSlider.Value -= 10;

        private void ZoomIn(object sender, RoutedEventArgs e) => ZoomSlider.Value += 10;

        private void ResetZoom(object sender, RoutedEventArgs e) => ZoomSlider.Value = 100;

        private async void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ZoomControls.IsEnabled)
            {
                return;
            }

            try
            {
                await ApplyZoomAsync();
            }
            catch (Exception) when (lifetime.IsCancellationRequested)
            {
                // ウィンドウを閉じたため、実行中の処理を終了する。
            }
            catch (Exception ex)
            {
                ShowMessage($"倍率を変更できませんでした。\n{ex.Message}");
            }
        }

        private Task<string> ApplyZoomAsync()
        {
            // Mermaid の幅の自動調整を維持し、表示領域より大きい図も拡大できるようにする。
            return Preview.ExecuteScriptAsync($$"""
                (() => {
                    const svg = document.querySelector('#preview > svg');
                    const percent = {{(int)ZoomSlider.Value}};
                    const width = svg.viewBox.baseVal.width;
                    svg.style.width = percent + '%';
                    svg.style.maxWidth = width > 0 ? width * percent / 100 + 'px' : 'none';
                    svg.style.height = 'auto';
                })();
                """);
        }

        private void ShowMessage(string message, string status = "表示できません")
        {
            StatusText.Text = status;
            ZoomControls.IsEnabled = false;
            SaveImageButton.IsEnabled = false;
            Preview.Visibility = Visibility.Hidden;
            Message.Text = message;
            MessagePanel.Visibility = Visibility.Visible;
        }

        private bool ConfirmDiscard()
        {
            return CurrentDocument == savedDocument || NotificationDialog.ConfirmDiscard(this);
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !ConfirmDiscard())
            {
                e.Cancel = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            editTimer.Stop();
            lifetime.Cancel();
            Preview.Dispose();
            base.OnClosed(e);
        }
    }
}

