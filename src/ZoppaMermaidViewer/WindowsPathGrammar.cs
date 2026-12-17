namespace ZoppaMermaidViewer
{
    /// <summary>Windows の通常のファイルパス用の UTF-8 ABNF 規則です。</summary>
    internal static class WindowsPathGrammar
    {
        // 文字と区切りの定義のみ。予約デバイス名や末尾の空白・ピリオドは検査しません。
        public const string Rules = """
            file-name-char = name-ascii / name-utf8
            file-name = 1*file-name-char
            path-separator = %x5C / %x2F
            drive-prefix = ALPHA %x3A

            ; Exclude controls and " * / : < > ? \ |
            name-ascii = %x20-21 / %x23-29 / %x2B-2E / %x30-39 / %x3B / %x3D / %x40-5B / %x5D-7B / %x7D-7F

            ; One non-ASCII Unicode scalar encoded as UTF-8.
            name-utf8 = %xC2-DF tail-byte
                      / %xE0 %xA0-BF tail-byte
                      / %xE1-EC 2tail-byte
                      / %xED %x80-9F tail-byte
                      / %xEE-EF 2tail-byte
                      / %xF0 %x90-BF 2tail-byte
                      / %xF1-F3 3tail-byte
                      / %xF4 %x80-8F 2tail-byte
            tail-byte = %x80-BF
            """ + "\r\n";
    }
}
