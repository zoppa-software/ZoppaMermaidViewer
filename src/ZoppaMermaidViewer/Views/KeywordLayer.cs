using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ZoppaMermaidViewer
{
    // TextBox に入力、選択、IME、Undo を任せ、表示中のキーワードだけを重ねて描く。
    public sealed class KeywordLayer : FrameworkElement
    {
        public static readonly DependencyProperty EditorProperty = DependencyProperty.Register(
            nameof(Editor), typeof(TextBox), typeof(KeywordLayer), new PropertyMetadata(null, EditorChanged));

        public TextBox? Editor
        {
            get => (TextBox?)GetValue(EditorProperty);
            set => SetValue(EditorProperty, value);
        }

        public bool IsJson { get; init; }

        private Dictionary<int, List<Highlight>>? highlights;

        private static void EditorChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var layer = (KeywordLayer)sender;
            if (e.OldValue is TextBox old)
            {
                old.TextChanged -= layer.TextChanged;
                old.SelectionChanged -= layer.Redraw;
                old.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(layer.Redraw));
            }
            if (e.NewValue is TextBox editor)
            {
                editor.TextChanged += layer.TextChanged;
                editor.SelectionChanged += layer.Redraw;
                editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(layer.Redraw), true);
            }
            layer.highlights = null;
            layer.InvalidateVisual();
        }

        private void TextChanged(object sender, TextChangedEventArgs e)
        {
            highlights = null;
            InvalidateVisual();
        }

        private void Redraw(object sender, RoutedEventArgs e) => InvalidateVisual();

        protected override void OnRender(DrawingContext context)
        {
            if (Editor is not { } editor || !editor.IsVisible || editor.LineCount < 1) return;
            int first = editor.GetFirstVisibleLineIndex();
            int last = editor.GetLastVisibleLineIndex();
            if (first < 0 || last < first) return;

            highlights ??= IsJson ? JsonHighlighting.Scan(editor.Text) : MermaidHighlighting.Scan(editor.Text);
            var face = new Typeface(editor.FontFamily, editor.FontStyle, editor.FontWeight, editor.FontStretch);
            var dpi = VisualTreeHelper.GetDpi(editor).PixelsPerDip;
            var padding = editor.Padding;
            context.PushClip(new RectangleGeometry(new Rect(padding.Left, padding.Top,
                editor.ViewportWidth, editor.ViewportHeight)));
            for (int i = first; i <= last; i++)
            {
                if (!highlights.TryGetValue(i, out var tokens)) continue;
                int lineStart = editor.GetCharacterIndexFromLineIndex(i);
                foreach (var token in tokens)
                {
                    int start = lineStart + token.Start;
                    if (editor.SelectionLength > 0 && start < editor.SelectionStart + editor.SelectionLength &&
                        start + token.Length > editor.SelectionStart) continue;
                    var rect = editor.GetRectFromCharacterIndex(start);
                    if (rect.IsEmpty) continue;
                    var brush = token.Kind switch
                    {
                        TokenKind.Direction or TokenKind.Constant => Brushes.DarkViolet,
                        TokenKind.Comment => Brushes.ForestGreen,
                        TokenKind.String => Brushes.Firebrick,
                        TokenKind.Number => Brushes.Teal,
                        _ => Brushes.RoyalBlue
                    };
                    var text = new FormattedText(editor.Text.Substring(start, token.Length),
                        CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, editor.FontSize, brush, dpi);
                    context.DrawText(text, rect.TopLeft);
                }
            }
            context.Pop();
        }
    }
}
