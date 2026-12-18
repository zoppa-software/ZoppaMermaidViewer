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
        private readonly MainViewModel viewModel = new();
        private int revision;
        private bool rendering;
        private bool rendererReady;
        private KeywordCompletion? completion;
        private readonly Dictionary<TextBox, string> preferredCategories = new();
        private bool updatingKeywords;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = viewModel;
            SettingsText.Text = viewModel.Document.Settings;
            SettingsText.TextChanged += (_, _) => QueuePreview();
            ZoomSlider.ValueChanged += ZoomChanged;
            SourceText.TextChanged += (_, _) => QueuePreview();
            AttachEditor(SourceText);
            AttachEditor(SettingsText);
            LocationChanged += (_, _) => Suggestions.IsOpen = false;
            SizeChanged += (_, _) => Suggestions.IsOpen = false;
            Deactivated += (_, _) => Suggestions.IsOpen = false;
            editTimer.Tick += RenderPreview;
        }

        private void AttachEditor(TextBox editor)
        {
            editor.PreviewKeyDown += HandleCompletionKey;
            // 補完で処理されなかった Tab だけをインデントに使う。
            editor.PreviewKeyDown += InsertIndent;
            editor.PreviewTextInput += (_, e) =>
            {
                if (e.Text.Length == 1 && (char.IsAsciiLetterOrDigit(e.Text[0]) || e.Text[0] == '-' ||
                    (editor == SettingsText && e.Text[0] is '"' or ':' or '#')))
                {
                    QueueKeywords(editor);
                }
            };
            editor.SelectionChanged += (_, _) =>
            {
                if (!updatingKeywords) Suggestions.IsOpen = false;
            };
            editor.LostKeyboardFocus += (_, _) => Suggestions.IsOpen = false;
            editor.PreviewMouseDown += (_, _) => Suggestions.IsOpen = false;
            editor.PreviewMouseWheel += (_, _) => Suggestions.IsOpen = false;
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

        private void QueueKeywords(TextBox editor)
        {
            if (updatingKeywords) return;
            updatingKeywords = true;
            Dispatcher.InvokeAsync(() =>
            {
                updatingKeywords = false;
                ShowKeywords(editor, false);
            });
        }

        private void ShowKeywords(TextBox editor, bool manual)
        {
            completion = null;
            if (editor.IsKeyboardFocused && (editor == SettingsText || editor.SelectionLength == 0))
            {
                completion = editor == SettingsText
                    ? KeywordCompletion.FindSettings(editor.Text, editor.SelectionStart, manual, editor.SelectionLength)
                    : KeywordCompletion.Find(editor.Text, editor.CaretIndex, manual);
            }
            if (completion == null)
            {
                Suggestions.IsOpen = false;
                return;
            }

            Suggestions.PlacementTarget = editor;
            var rect = editor.GetRectFromCharacterIndex(completion.Start);
            if (rect.IsEmpty)
            {
                Suggestions.IsOpen = false;
                return;
            }
            Suggestions.HorizontalOffset = Math.Max(0, rect.Left);
            Suggestions.VerticalOffset = rect.Bottom + 2;
            var groups = completion.Suggestions.GroupBy(item => item.Category).ToArray();
            CategoryTabs.ItemsSource = groups;
            var preferred = preferredCategories.GetValueOrDefault(editor);
            CategoryTabs.SelectedIndex = Math.Max(0, Array.FindIndex(groups, group => group.Key == preferred));
            Suggestions.IsOpen = true;
        }

        // 絞り込みによる一時的なタブ変更は記憶せず、利用者の選択だけを残す。
        private void ChooseCategory(int index)
        {
            CategoryTabs.SelectedIndex = index;
            if (Suggestions.PlacementTarget is TextBox editor && CategoryTabs.SelectedValue is string category)
            {
                preferredCategories[editor] = category;
            }
        }

        private void SelectCategory(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(CategoryTabs, e.OriginalSource as DependencyObject) is TabItem tab)
            {
                // タブをクリックしても入力フォーカスはエディターに残す。
                e.Handled = true;
                ChooseCategory(CategoryTabs.ItemContainerGenerator.IndexFromContainer(tab));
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
                ShowKeywords((TextBox)sender, true);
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
                    ChooseCategory((CategoryTabs.SelectedIndex + step + count) % count);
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
                    QueueKeywords((TextBox)sender);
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
            if (completion == null || Suggestions.PlacementTarget is not TextBox editor) return;
            string insertion = completion.InsertionText(keyword, editor.Text);
            editor.Select(completion.Start, completion.Length);
            editor.SelectedText = insertion;
            editor.CaretIndex = completion.Start + insertion.Length;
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
            var document = viewModel.Document;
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
                viewModel.MarkSaved(Path.GetFileName(path), document);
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
                FileName = Path.ChangeExtension(viewModel.FileName.Length == 0 ? "diagram" : viewModel.FileName, extension),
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
                viewModel.Status = $"保存しました：{dialog.SafeFileName}";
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
            var document = MermaidDocument.Parse(source);
            SourceText.IsUndoEnabled = false;
            SettingsText.IsUndoEnabled = false;
            SourceText.Text = document.Code;
            SettingsText.Text = document.Settings;
            SettingsText.IsUndoEnabled = true;
            SourceText.IsUndoEnabled = true;
            SourceText.ScrollToHome();
            QueuePreview();
            viewModel.MarkSaved(fileName, viewModel.Document);
        }

        private void QueuePreview()
        {
            revision++;
            editTimer.Stop();
            viewModel.Edit(new MermaidDocument(SourceText.Text, SettingsText.Text));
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
            var document = viewModel.Document;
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
                viewModel.PreviewReady();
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
            SourceText.Clear();
            viewModel.SetStartupError();
            ShowMessage(message);
        }

        private void ZoomOut(object sender, RoutedEventArgs e) => ZoomSlider.Value -= 10;

        private void ZoomIn(object sender, RoutedEventArgs e) => ZoomSlider.Value += 10;

        private void ResetZoom(object sender, RoutedEventArgs e) => ZoomSlider.Value = 100;

        private async void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!viewModel.CanZoom)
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
            viewModel.PreviewUnavailable(status);
            Preview.Visibility = Visibility.Hidden;
            Message.Text = message;
            MessagePanel.Visibility = Visibility.Visible;
        }

        private bool ConfirmDiscard()
        {
            return !viewModel.HasChanges || NotificationDialog.ConfirmDiscard(this);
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

