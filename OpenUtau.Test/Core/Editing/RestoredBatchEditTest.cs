using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.Editing {
    [Collection(RenderSingletonCollection.Name)]
    public class RestoredBatchEditTest : IDisposable {
        readonly UProject previousProject;
        ProjectDoc doc;

        public RestoredBatchEditTest() {
            var project = new UProject();
            Format.Ustx.AddDefaultExpressions(project);
            var part = new UVoicePart { trackNo = 0, position = 0, duration = 480 * 8 };
            int[] tones = { 60, 64, 67, 65 };
            for (int i = 0; i < tones.Length; i++) {
                var note = project.CreateNote(tones[i], i * 480, 480);
                note.lyric = "a";
                note.pitch.data = Enumerable.Range(0, 9)
                    .Select(k => new PitchPoint(-40 + k * 10, k == 4 ? 0.05f : 0)).ToList();
                part.notes.Add(note);
            }
            project.parts.Add(part);
            previousProject = DocManager.Inst.TakeProjectForTest(project);
            doc = DocManager.Inst.ProjectDoc;
            DocManager.Inst.CommandSink = cmd => {
                if (cmd is DocEditCommand edit) {
                    doc = edit.Reduce(doc);
                }
            };
        }

        public void Dispose() {
            DocManager.Inst.CommandSink = null!;
            DocManager.Inst.TakeProjectForTest(previousProject);
        }

        VoicePartDoc Part => (VoicePartDoc)doc.Parts[0];

        void Run(BatchEdit edit) =>
            edit.Run(doc, Part.Id, Part.Notes.Select(n => n.Id).ToList(), DocManager.Inst);

        [Fact]
        public void BakePointsToPitdMovesTheBendsIntoTheCurve() {
            Run(new BakePointsToPITD());
            Assert.NotEmpty(Part.FindCurve(Format.Ustx.PITD)!.Xs);
            Assert.All(Part.Notes, n => Assert.Equal(2, n.Pitch.Data.Length));
        }

        [Fact]
        public void SimplifyPitchPointsRemovesPoints() {
            int before = Part.Notes.Sum(n => n.Pitch.Data.Length);
            Run(new SimplifyPitchPoints());
            Assert.InRange(Part.Notes.Sum(n => n.Pitch.Data.Length), 1, before - 1);
        }

        [Fact]
        public void RandomPitchDeviationWritesTheCurve() {
            Run(new RandomPitchDeviation(1, 1));
            Assert.Contains(Part.FindCurve(Format.Ustx.PITD)!.Ys, y => y != 0);
        }

        [Fact]
        public void HarmGenAddsTracksThroughTheDocument() {
            Run(new HarmGenEdit(new HarmGenConfig {
                TrackIndexes = new List<int> { 0 },
                NumVoices = 2,
                StyleName = "Pop",
                UseManualKey = true,
                ManualMode = "major",
                UseDefaultRanges = true,
                RangesRelative = true,
            }));
            Assert.Equal(3, doc.Tracks.Length);
            Assert.All(doc.Parts.Skip(1), p => Assert.NotEmpty(((VoicePartDoc)p).Notes));
        }

        [Theory]
        [InlineData("HarmGenEdit")]
        [InlineData("AutoPitchEdit")]
        [InlineData("AutoPitchEditLegacy")]
        [InlineData("AutoPitchUnload")]
        [InlineData("BakePointsToPITD")]
        [InlineData("SimplifyPitchPoints")]
        [InlineData("RandomPitchDeviation")]
        [InlineData("RegenerateDiffSingerPhrase")]
        [InlineData("RerollTakeLockCommand")]
        public void ThePianoRollStillOffersTheEdit(string name) {
            Assert.Contains(name, File.ReadAllText(PianoRollPath()));
        }

        static string PianoRollPath([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "OpenUtau", "Controls", "PianoRoll.axaml.cs");
    }
}
