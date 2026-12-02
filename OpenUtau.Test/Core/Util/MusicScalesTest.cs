using System.Linq;
using Xunit;

namespace OpenUtau.Core.Util {
    public class MusicScalesTest {
        static int[] TonesInOctave(string scaleId, int key) {
            var scale = MusicScales.Get(scaleId);
            // MIDI 60..71 = C4..B4
            return Enumerable.Range(60, 12)
                .Where(tone => MusicScales.Contains(scale.Mask, key, tone))
                .Select(tone => tone % 12)
                .ToArray();
        }

        [Fact]
        public void CMajorIsWhiteKeys() {
            Assert.Equal(new[] { 0, 2, 4, 5, 7, 9, 11 }, TonesInOctave("major", 0));
        }

        [Fact]
        public void ADorianHasRaisedSixth() {
            // A dorian: A B C D E F# G
            Assert.Equal(new[] { 0, 2, 4, 6, 7, 9, 11 }, TonesInOctave("dorian", 9));
        }

        [Fact]
        public void RelativeModesShareNotes() {
            // D dorian, E phrygian, F lydian, G mixolydian, A minor, B locrian == C major
            var cMajor = TonesInOctave("major", 0);
            Assert.Equal(cMajor, TonesInOctave("dorian", 2));
            Assert.Equal(cMajor, TonesInOctave("phrygian", 4));
            Assert.Equal(cMajor, TonesInOctave("lydian", 5));
            Assert.Equal(cMajor, TonesInOctave("mixolydian", 7));
            Assert.Equal(cMajor, TonesInOctave("minor", 9));
            Assert.Equal(cMajor, TonesInOctave("locrian", 11));
        }

        [Fact]
        public void TonicWrapsAcrossOctaves() {
            Assert.True(MusicScales.IsTonic(7, 43));
            Assert.True(MusicScales.IsTonic(7, 115)); // G8
            Assert.False(MusicScales.IsTonic(7, 44));
        }

        [Fact]
        public void BMajorDoesNotContainC() {
            Assert.DoesNotContain(0, TonesInOctave("major", 11));
            Assert.Equal(7, TonesInOctave("major", 11).Length);
        }

        [Fact]
        public void UnknownOrEmptyScaleIsOff() {
            Assert.True(MusicScales.IsOff(null));
            Assert.True(MusicScales.IsOff(""));
            Assert.True(MusicScales.IsOff("not-a-scale"));
            Assert.Empty(TonesInOctave("", 0));
        }

        [Fact]
        public void IdsAreUnique() {
            var ids = MusicScales.All.Select(s => s.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }
    }
}
