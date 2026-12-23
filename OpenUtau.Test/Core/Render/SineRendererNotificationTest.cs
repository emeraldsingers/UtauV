using System.Linq;
using System.Threading;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class SineRendererNotificationTest {
        [Fact]
        public void RenderingAPhraseDoesNotAnnounceTheWaveform() {
            var project = Format.Ustx.Create();
            var track = project.tracks[0];
            var part = new UVoicePart { trackNo = 0, duration = 480 };
            part.notes.Add(project.CreateNote(60, 0, 480));
            project.parts.Add(part);
            var phrase = TestPhrases.Build(project, track, part).Single();
            int thread = System.Environment.CurrentManagedThreadId;
            int announced = 0;
            var previousProject = DocManager.Inst.TakeProjectForTest(project);
            DocManager.Inst.CommandSink = cmd => {
                if (cmd is WaveformReadyNotification && System.Environment.CurrentManagedThreadId == thread) {
                    announced++;
                }
            };
            try {
                var result = SineRenderer.Instance.Render(phrase, new Progress(1), 0, new CancellationTokenSource());
                Assert.NotEmpty(result.samples);
            } finally {
                DocManager.Inst.CommandSink = null!;
                DocManager.Inst.TakeProjectForTest(previousProject);
            }
            Assert.Equal(0, announced);
        }
    }
}
