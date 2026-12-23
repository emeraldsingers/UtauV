using System;
using System.IO;
using Xunit;

namespace OpenUtau.Core.Util {
    public class PathResolverTest : IDisposable {
        readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        readonly string project;

        public PathResolverTest() {
            project = Path.Combine(root, "project");
            Directory.CreateDirectory(project);
            File.WriteAllText(Path.Combine(root, "tone.wav"), "");
        }

        public void Dispose() => Directory.Delete(root, true);

        [Theory]
        [InlineData("..\\tone.wav")]
        [InlineData("../tone.wav")]
        public void FindsAFileSavedWithEitherSeparator(string relative) {
            var path = PathResolver.Resolve(project, relative);
            Assert.True(File.Exists(path));
            Assert.Equal("tone.wav", Path.GetFileName(path));
        }

        [Fact]
        public void KeepsThePathOfAMissingFile() {
            Assert.Equal(Path.Combine(project, "..\\gone.wav"), PathResolver.Resolve(project, "..\\gone.wav"));
        }
    }
}
