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
        private bool updatingKeywords;

        public MainWindow()
        {
            InitializeComponent();
            SettingsText.Text = MermaidDocument.DefaultSettings;
            SettingsText.TextChanged += (_, _) => QueuePreview();
            ZoomSlider.ValueChanged += ZoomChanged;
            SourceText.TextChanged += (_, _) => QueuePreview();
            SourceText.PreviewKeyDown += HandleCompletionKey;
            // 補完で処理されなかった Tab だけをインデントに使う。
            SourceText.PreviewKeyDown += InsertIndent;
            SettingsText.PreviewKeyDown += InsertIndent;
            SourceText.PreviewTextInput += (_, e) =>
            {
                if (e.Text.Length == 1 && (char.IsAsciiLetterOrDigit(e.Text[0]) || e.Text[0] == '-'))
                {
                    QueueKeywords();
                }
            };
            SourceText.SelectionChanged += (_, _) =>
            {
                if (!updatingKeywords) Suggestions.IsOpen = false;
            };
            SourceText.LostKeyboardFocus += (_, _) => Suggestions.IsOpen = false;
            SourceText.PreviewMouseDown += (_, _) => Suggestions.IsOpen = false;
            SourceText.PreviewMouseWheel += (_, _) => Suggestions.IsOpen = false;
            LocationChanged += (_, _) => Suggestions.IsOpen = false;
            SizeChanged += (_, _) => Suggestions.IsOpen = false;
            Deactivated += (_, _) => Suggestions.IsOpen = false;
            editTimer.Tick += RenderPreview;
        }

        private static void InsertIndent(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return;

            const string indent = "    ";
            var editor = (TextBox)sender;
            int start = editor.SelectionStart;
            editor.SelectedText = indent;
            editor.CaretIndex = start + indent.Length;
            e.Handled = true;
        }

        private void QueueKeywords()
        {
            if (updatingKeywords) return;
            updatingKeywords = true;
            Dispatcher.InvokeAsync(() =>
            {
                updatingKeywords = false;
                ShowKeywords(false);
            });
        }

        private void ShowKeywords(bool manual)
        {
            completion = SourceText.IsKeyboardFocused && SourceText.SelectionLength == 0
                ? KeywordCompletion.Find(SourceText.Text, SourceText.CaretIndex, manual)
                : null;
            if (completion == null)
            {
                Suggestions.IsOpen = false;
                return;
            }

            var rect = SourceText.GetRectFromCharacterIndex(completion.Start);
            if (rect.IsEmpty)
            {
                Suggestions.IsOpen = false;
                return;
            }
            Suggestions.HorizontalOffset = Math.Max(0, rect.Left);
            Suggestions.VerticalOffset = rect.Bottom + 2;
            var previous = Suggestions.IsOpen ? CategoryTabs.SelectedValue as string : null;
            CategoryTabs.ItemsSource = completion.Suggestions.GroupBy(item => item.Category).ToArray();
            CategoryTabs.SelectedValue = previous;
            if (CategoryTabs.SelectedIndex < 0) CategoryTabs.SelectedIndex = 0;
            Suggestions.IsOpen = true;
        }

        private void SelectCategory(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(CategoryTabs, e.OriginalSource as DependencyObject) is TabItem tab)
            {
                // タブをクリックしても入力フォーカスはエディターに残す。
                e.Handled = true;
                tab.IsSelected = true;
            }
        }

        private void CategoryChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CategoryTabs.SelectedItem is not IGrouping<string, KeywordCompletion.Suggestion> group) return;
            Keywords.ItemsSource = group;
            Keywords.SelectedIndex = 0;
            Keywords.ScrollIntoView(Keywords.SelectedItem);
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
                case Key.Left:
                case Key.Right:
                case Key.PageUp:
                case Key.PageDown:
                    int count = CategoryTabs.Items.Count;
                    if (count < 2) return;
                    int step = e.Key is Key.Right or Key.PageDown ? 1 : -1;
                    CategoryTabs.SelectedIndex = (CategoryTabs.SelectedIndex + step + count) % count;
                    break;
                case Key.Up:
                case Key.Down:
                    int delta = e.Key == Key.Up ? -1 : 1;
                    Keywords.SelectedIndex = (Keywords.SelectedIndex + delta + Keywords.Items.Count) % Keywords.Items.Count;
                    Keywords.ScrollIntoView(Keywords.SelectedItem);
                    break;
                case Key.Tab:
                case Key.Enter:
                    InsertKeyword(((KeywordCompletion.Suggestion)Keywords.SelectedItem).Keyword);
                    break;
                case Key.Escape:
                    Suggestions.IsOpen = false;
                    break;
                case Key.Back:
                    QueueKeywords();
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
                InsertKeyword(((KeywordCompletion.Suggestion)item.Content).Keyword);
            }
        }

        private void InsertKeyword(string keyword)
        {
            Suggestions.IsOpen = false;
            if (completion == null) return;
            string insertion = completion.InsertionText(keyword, SourceText.Text);
            SourceText.Select(completion.Start, completion.Length);
            SourceText.SelectedText = insertion;
            SourceText.CaretIndex = completion.Start + insertion.Length;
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
            if (!rendererReady)
            {
                ShowMessage("図を描画しています…", "描画中");
            }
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
                string id = $"diagram_{Guid.NewGuid():N}";
                await DiagramRenderer.RenderAsync(core, source, lifetime.Token, id);
                if (current != revision || lifetime.IsCancellationRequested) return;
                if (await core.ExecuteScriptAsync($"window.showDiagram('{id}', {(int)ZoomSlider.Value})") != "true")
                {
                    throw new InvalidOperationException("図を更新できませんでした。");
                }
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
            return Preview.ExecuteScriptAsync($"window.zoomDiagram({(int)ZoomSlider.Value})");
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

