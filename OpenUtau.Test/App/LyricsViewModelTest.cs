using System.Linq;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using ReactiveUI.Builder;
using Xunit;

namespace OpenUtau.App {
    [Collection(RenderSingletonCollection.Name)]
    public class LyricsViewModelTest {
        static LyricsViewModelTest() {
            RxAppBuilder.CreateReactiveUIBuilder().WithCoreServices().BuildApp();
        }

        static VoicePartDoc Part => DocManager.Inst.ProjectDoc.Parts.OfType<VoicePartDoc>().Single();

        static string[] Lyrics => Part.Notes.Select(n => n.Lyric).ToArray();

        static LyricsViewModel Open() {
            var project = Core.Format.Ustx.Create();
            var part = new UVoicePart { trackNo = 0, position = 0, duration = 1920 };
            foreach (var (lyric, i) in new[] { "a", "b" }.Select((l, i) => (l, i))) {
                var note = project.CreateNote(60, i * 480, 480);
                note.lyric = lyric;
                part.notes.Add(note);
            }
            project.parts.Add(part);
            DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
            var vm = new LyricsViewModel { LivePreview = true, ApplySelection = false };
            var notes = Part.Notes.ToArray();
            vm.Start(Part.Id, notes, notes);
            return vm;
        }

        [Fact]
        public void ClosingTheWindowEndsTheEditAndKeepsThePreview() {
            var vm = Open();
            Assert.True(DocManager.Inst.HasOpenUndoGroup);
            vm.Text = "x y";
            vm.Close();
            Assert.False(DocManager.Inst.HasOpenUndoGroup);
            Assert.Equal(new[] { "x", "y" }, Lyrics);
            DocManager.Inst.Undo();
            Assert.Equal(new[] { "a", "b" }, Lyrics);
        }

        [Fact]
        public void AClosedWindowNoLongerEditsNotes() {
            var vm = Open();
            vm.Close();
            vm.Close();
            vm.Text = "x y";
            Assert.False(DocManager.Inst.HasOpenUndoGroup);
            Assert.Equal(new[] { "a", "b" }, Lyrics);
        }
    }
}
