using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenUtau.Core.DiffSinger;
using Xunit;

namespace OpenUtau.Core {
    public class DiffSingerCacheTest : IDisposable {
        readonly DiffSingerCache cache;
        readonly string path;

        public DiffSingerCacheTest() {
            Directory.CreateDirectory(PathManager.Inst.CachePath);
            cache = new DiffSingerCache((ulong)Random.Shared.NextInt64(), new List<NamedOnnxValue>());
            path = Path.Join(PathManager.Inst.CachePath, cache.Filename);
        }

        public void Dispose() {
            File.Delete(path);
        }

        static List<NamedOnnxValue> Outputs() => new() {
            NamedOnnxValue.CreateFromTensor("mel", new DenseTensor<float>(new[] { 1f, 2f, 3f, 4f }, new[] { 1, 4 })),
            NamedOnnxValue.CreateFromTensor("mask", new DenseTensor<bool>(new[] { true, false, true }, new[] { 3 })),
        };

        [Fact]
        public void ReturnsWhatWasSaved() {
            cache.Save(Outputs());
            var loaded = cache.Load()!;
            Assert.Equal(new[] { "mel", "mask" }, loaded.Select(v => v.Name));
            Assert.Equal(new[] { 1f, 2f, 3f, 4f }, loaded.First().AsTensor<float>().ToArray());
            Assert.Equal(new[] { true, false, true }, loaded.Last().AsTensor<bool>().ToArray());
            Assert.Empty(Directory.GetFiles(PathManager.Inst.CachePath, cache.Filename + ".*.tmp"));
        }

        [Fact]
        public void EveryTruncatedFileIsDroppedAndCanBeSavedAgain() {
            cache.Save(Outputs());
            var full = File.ReadAllBytes(path);
            for (int length = 0; length < full.Length; length++) {
                File.WriteAllBytes(path, full[..length]);
                Assert.Null(cache.Load());
                Assert.False(File.Exists(path));
            }
            cache.Save(Outputs());
            Assert.Equal(full, File.ReadAllBytes(path));
            Assert.NotNull(cache.Load());
        }
    }
}
