using Xunit;

namespace ZoppaMermaidViewer.Tests
{
    public class MainViewModelTests
    {
        [Fact]
        public void MarkSaved_EditedDuringSave_KeepsLaterEditsUnsaved()
        {
            var model = new MainViewModel();
            var original = new MermaidDocument("graph TD\nA", MermaidDocument.DefaultSettings);
            model.Edit(original);
            model.Edit(original with { Code = "graph TD\nA --> B" });
            model.MarkSaved("sample.mmd", original);

            Assert.True(model.HasChanges);
            Assert.Equal("sample.mmd - ZoppaMermaidViewer", model.Title);
            model.Edit(original);
            Assert.False(model.HasChanges);
            model.Edit(original with { Settings = "{}" });
            Assert.True(model.HasChanges);
        }

        [Fact]
        public void Edit_PreviewVisible_DisablesExportAndKeepsZoom()
        {
            var model = new MainViewModel();
            Assert.False(model.CanSave);
            model.Edit(new MermaidDocument("graph TD\nA", MermaidDocument.DefaultSettings));
            Assert.True(model.CanSave);
            model.PreviewReady();
            Assert.True(model.CanExport);

            model.Edit(model.Document with { Code = "graph TD\nB" });
            Assert.False(model.CanExport);
            Assert.True(model.CanZoom);
            model.PreviewUnavailable("表示できません");
            Assert.False(model.CanZoom);
            Assert.False(model.CanExport);
        }

        [Fact]
        public void MarkSaved_EmptyFileAfterStartupError_RestoresTitleAndSave()
        {
            var model = new MainViewModel();
            model.SetStartupError();
            Assert.Contains("起動エラー", model.Title);
            model.MarkSaved("empty.mmd", model.Document);
            Assert.True(model.CanSave);
            Assert.False(model.HasChanges);
            Assert.Equal("empty.mmd - ZoppaMermaidViewer", model.Title);
        }
    }
}
