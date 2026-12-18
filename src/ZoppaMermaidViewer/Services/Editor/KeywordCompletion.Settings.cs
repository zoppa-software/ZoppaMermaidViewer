using System.Text;
using System.Text.Json;

namespace ZoppaMermaidViewer
{
    internal sealed partial record KeywordCompletion
    {
        private sealed record Setting(string Description, JsonElement[] Values);
        private sealed record Choice(Suggestion Suggestion, string Insertion);
        private Dictionary<string, Choice>? SettingsChoices { get; init; }

        private static bool IsSettingChar(char c) => IsWord(c) || c is '#' or '.' or '_';

        internal static KeywordCompletion? FindSettings(string text, int caret, bool manual, int selectionLength = 0)
        {
            if (Data.Settings == null) return null;
            if (selectionLength > 0)
            {
                if (!manual || text.AsSpan(caret, selectionLength).IndexOfAny('\r', '\n') >= 0) return null;
                var selected = FindSettings(text.Remove(caret, selectionLength), caret, true);
                return selected == null ? null : selected with { Length = selected.Length + selectionLength };
            }
            int start = caret;
            while (start > 0 && IsSettingChar(text[start - 1])) start--;
            string prefix = text[start..caret];
            bool quoted = start > 0 && text[start - 1] == '"';
            if (quoted) start--;
            var before = text.AsSpan(0, start).TrimEnd();
            if (before.IsEmpty || before[^1] is not ('{' or ',' or ':')) return null;
            bool value = before[^1] == ':';
            if (!manual && !quoted && !value && prefix.Length < 2) return null;

            // 編集中のトークンを除いた部分だけを読み、未完成の JSON でも親キーを特定する。
            var scopes = new Stack<string>();
            string property = "";
            try
            {
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text[..start]), false, default);
                while (reader.Read())
                {
                    switch (reader.TokenType)
                    {
                        case JsonTokenType.PropertyName:
                            property = reader.GetString()!;
                            break;
                        case JsonTokenType.StartObject:
                            scopes.Push(scopes.Count == 0 ? "$" : property);
                            break;
                        case JsonTokenType.EndObject:
                            scopes.Pop();
                            break;
                        case JsonTokenType.StartArray:
                            scopes.Push("");
                            break;
                        case JsonTokenType.EndArray:
                            scopes.Pop();
                            break;
                    }
                }
            }
            catch (JsonException)
            {
                return null;
            }
            if (!scopes.TryPeek(out string? scope) || !Data.Settings.TryGetValue(scope, out var settings)) return null;

            int end = caret;
            if (value && !quoted && prefix.Length == 0 && manual)
            {
                while (end < text.Length && text[end] is ' ' or '\t') end++;
                start = end;
            }
            if (!quoted && prefix.Length == 0 && end < text.Length && text[end] == '"')
            {
                quoted = true;
                end++;
            }
            while (end < text.Length && IsSettingChar(text[end])) end++;
            if (quoted && end < text.Length && text[end] == '"') end++;
            var after = text.AsSpan(end).TrimStart();
            var choices = new Dictionary<string, Choice>();
            if (value)
            {
                if (after.StartsWith("{") || after.StartsWith("[")) return null;
                if (!settings.TryGetValue(property, out var setting)) return null;
                foreach (var option in setting.Values)
                {
                    string label = option.ValueKind == JsonValueKind.String ? option.GetString()! : option.GetRawText();
                    if (!label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    choices[label] = new(new(label, setting.Description, "設定値"), option.GetRawText());
                }
            }
            else
            {
                foreach (var (key, setting) in settings)
                {
                    if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    string insertion = JsonSerializer.Serialize(key);
                    if (!after.StartsWith(":"))
                    {
                        insertion += ": " + setting.Values[0].GetRawText();
                        if (after.StartsWith("\"")) insertion += ",";
                    }
                    choices[key] = new(new(key, setting.Description, "設定項目"), insertion);
                }
            }
            if (choices.Count == 0 || (!manual && value && choices.TryGetValue(prefix, out var match) &&
                match.Insertion == text[start..end])) return null;
            return new(start, end - start, choices.Keys.ToArray()) { SettingsChoices = choices };
        }
    }
}
