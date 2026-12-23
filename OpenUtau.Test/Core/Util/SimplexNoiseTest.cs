using System;
using SimplexNoise;
using Xunit;

namespace OpenUtau.Core.Util {
    [Collection(RenderSingletonCollection.Name)]
    public class SimplexNoiseTest {
        [Fact]
        public void SeededNoiseMatchesTheSharedSeed() {
            var random = new Random(1);
            var seeds = new[] { 0, 1, 2, 11, 64, 65, 75, -1, int.MinValue, int.MaxValue, 0 };
            try {
                foreach (int seed in seeds) {
                    Noise.Seed = seed;
                    for (int i = 0; i < 2000; i++) {
                        float x = (float)(random.NextDouble() * 1200 - 600);
                        Assert.Equal(BitConverter.SingleToInt32Bits(Noise.Generate(x)), BitConverter.SingleToInt32Bits(Noise.Generate(seed, x)));
                    }
                }
            } finally {
                Noise.Seed = 0;
            }
        }
    }
}
