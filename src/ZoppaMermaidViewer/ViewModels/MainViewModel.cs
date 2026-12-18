using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ZoppaMermaidViewer
{
    internal sealed class MainViewModel : INotifyPropertyChanged
    {
        private MermaidDocument savedDocument = new("", MermaidDocument.DefaultSettings);
        private bool startupError;

        public event PropertyChangedEventHandler? PropertyChanged;

        public MermaidDocument Document { get; private set; } = new("", MermaidDocument.DefaultSettings);
        public bool HasChanges => Document != savedDocument;
        public bool CanSave => Document.Code.Length > 0 || FileName.Length > 0;
        public string FileName { get; private set; } = "";
        public string Title => startupError ? "起動エラー - ZoppaMermaidViewer"
            : FileName.Length == 0 ? "ZoppaMermaidViewer" : $"{FileName} - ZoppaMermaidViewer";

        public string Status
        {
            get;
            set => Set(ref field, value);
        } = "準備完了";

        public bool CanExport
        {
            get;
            private set => Set(ref field, value);
        }

        public bool CanZoom
        {
            get;
            private set => Set(ref field, value);
        }

        public void Edit(MermaidDocument document)
        {
            bool couldSave = CanSave;
            Document = document;
            Notify(nameof(Document));
            Notify(nameof(HasChanges));
            if (couldSave != CanSave) Notify(nameof(CanSave));
            CanExport = false;
            Status = "編集中";
        }

        // 非同期保存中に編集された内容は、保存済みの文書に含めない。
        public void MarkSaved(string fileName, MermaidDocument document)
        {
            savedDocument = document;
            FileName = fileName;
            startupError = false;
            Notify(nameof(FileName));
            Notify(nameof(Title));
            Notify(nameof(HasChanges));
            Notify(nameof(CanSave));
        }

        public void SetStartupError()
        {
            startupError = true;
            FileName = "";
            Notify(nameof(FileName));
            Notify(nameof(Title));
            Notify(nameof(CanSave));
        }

        public void PreviewReady()
        {
            CanZoom = true;
            CanExport = true;
            Status = "表示中";
        }

        public void PreviewUnavailable(string status)
        {
            CanZoom = false;
            CanExport = false;
            Status = status;
        }

        private void Set<T>(ref T storage, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(storage, value)) return;
            storage = value;
            Notify(name);
        }

        private void Notify(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
