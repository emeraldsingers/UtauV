using System;
using System.Linq;
using System.Collections.Immutable;
using System.Threading.Tasks;
using OpenUtau.Core.Doc;
using Xunit;

namespace OpenUtau.Core {
    public class VibratoVariationTest {
        static readonly NoteDoc Note = new NoteDoc(Guid.NewGuid(), 0, 480, 60, 0, "a", null!, default, null,
            ImmutableArray<NoteExpressionDoc>.Empty, ImmutableArray<PhonemeOverrideDoc>.Empty);

        static VibratoDoc Vibrato(int seed) => new VibratoDoc(100, 175, 50, 10, 10, 0, 0, 0, 1, 1, 1, seed);

        static float[] Curve(VibratoDoc vibrato) {
            var ys = new float[500];
            for (int i = 0; i < ys.Length; i++) {
                ys[i] = vibrato.Evaluate(i / 500f, 0.1f, Note).Y;
            }
            return ys;
        }

        [Fact]
        public void EvaluatingDoesNotAllocate() {
            var vibrato = Vibrato(11);
            Curve(vibrato);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) {
                vibrato.Evaluate(i / 1000f, 0.1f, Note);
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void ParallelEvaluationMatchesSerial() {
            var expected = new float[8][];
            for (int s = 0; s < expected.Length; s++) {
                expected[s] = Curve(Vibrato(s));
            }
            Parallel.For(0, 800, i => Assert.Equal(expected[i % 8], Curve(Vibrato(i % 8))));
        }

        [Fact]
        public void NewNotesHaveTheirOwnVariation() {
            var seeds = Enumerable.Range(0, 8)
                .Select(i => NoteDoc.CreateDefault(60, i * 480, 480, "a").Vibrato.VariationSeed)
                .ToHashSet();
            Assert.True(seeds.Count > 1);
        }
    }
}
