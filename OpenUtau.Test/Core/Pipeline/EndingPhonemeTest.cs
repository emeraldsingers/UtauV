using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Render;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.Core.WorkGraph;
using Xunit;

namespace OpenUtau.Core.Pipeline {
    [Collection(TimingSensitiveCollection.Name)]
    public class EndingPhonemeTest : IDisposable {
        class TestSinger : USinger {
            public TestSinger() {
                found = true;
                loaded = true;
            }
            public override string Id => "ending-phoneme-test-singer";
            public override IList<USubbank> Subbanks => new USubbank[0];
            public override bool TryGetOto(string phoneme, out UOto oto) {
                oto = UOto.OfDummy(phoneme);
                oto.Preutter = 100;
                oto.Consonant = 150;
                oto.Cutoff = -300;
                return true;
            }
        }

        readonly bool previous = Preferences.Default.ExtendEndingPhonemes;

        public void Dispose() {
            Preferences.Default.ExtendEndingPhonemes = previous;
        }

        static int[] Durations(bool extend, int nextNotePosition) {
            Preferences.Default.ExtendEndingPhonemes = extend;
            var project = new UProject();
            Format.Ustx.AddDefaultExpressions(project);
            var track = project.tracks[0];
            track.Singer = new TestSinger();
            var part = new UVoicePart();
            project.parts.Add(part);
            part.notes.Add(UProject.CreateDefaultNote(60, 0, 480));
            part.notes.Add(UProject.CreateDefaultNote(60, nextNotePosition, 480));
            var notes = part.notes.ToArray();
            return TestPhrases.Phonemes(project, track, part,
                TestPhrases.Raw(notes[0]),
                new RawPhonemeEntry { NoteId = notes[0].Id, PhonemeIndex = 1, RawPosition = 420, RawPhoneme = "A" },
                TestPhrases.Raw(notes[1])).Phonemes.Select(p => p.Duration).ToArray();
        }

        [Theory]
        [InlineData(false, 960, 60)]
        [InlineData(true, 960, 192)]
        [InlineData(true, 500, 80)]
        public void EndingPhonemeKeepsItsTailOnlyWhenAsked(bool extend, int nextNotePosition, int expected) {
            Assert.Equal(new[] { 420, expected, 480 }, Durations(extend, nextNotePosition));
        }
    }
}
