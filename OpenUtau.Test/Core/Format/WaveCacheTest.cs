using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenUtau.Core.Format {
    public class WaveCacheTest : IDisposable {
        readonly string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(root, true);

        [Fact]
        public void SamplesSurviveTheCache() {
            string path = Path.Combine(root, "a.wav");
            Wave.WriteMono16Wav(path, Enumerable.Repeat(0.25f, 1000).ToArray());
            Wave.WriteMono16Wav(path, Enumerable.Repeat(0.5f, 2000).ToArray());
            var samples = Wave.TryReadCache(path);
            Assert.Equal(2000, samples.Length);
            Assert.Equal(0.5f, samples[1000], 3);
            Assert.Single(Directory.GetFiles(root));
        }

        [Fact]
        public void AFailedWriteKeepsTheOldFile() {
            string path = Path.Combine(root, "a.wav");
            Wave.WriteMono16Wav(path, Enumerable.Repeat(0.25f, 1000).ToArray());
            Assert.ThrowsAny<Exception>(() => Wave.WriteMono16Wav(path, null));
            Assert.Equal(1000, Wave.TryReadCache(path).Length);
            Assert.Single(Directory.GetFiles(root));
        }

        [Fact]
        public void UnfinishedFilesAreNotUsed() {
            string path = Path.Combine(root, "a.wav");
            Assert.Null(Wave.TryReadCache(path));
            File.WriteAllBytes(path, new byte[0]);
            Assert.Null(Wave.TryReadCache(path));
            Wave.WriteMono16Wav(path, Enumerable.Repeat(0.25f, 1000).ToArray());
            var bytes = File.ReadAllBytes(path);
            int data = bytes.Length - 2000;
            Array.Clear(bytes, 4, 4);
            Array.Clear(bytes, data - 4, 4);
            File.WriteAllBytes(path, bytes);
            Assert.Null(Wave.TryReadCache(path));
        }
    }
}
