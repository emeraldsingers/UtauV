using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenUtau.Classic {
    public class VoicebankFilesTest : IDisposable {
        readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        readonly string source;
        readonly string temp;
        readonly string sourceFrq;
        readonly string tempFrq;

        public VoicebankFilesTest() {
            string bank = Directory.CreateDirectory(Path.Combine(root, "bank")).FullName;
            string cache = Directory.CreateDirectory(Path.Combine(root, "cache")).FullName;
            source = Path.Combine(bank, "a.wav");
            temp = Path.Combine(cache, "src.wav");
            sourceFrq = Path.Combine(bank, "a_wav.frq");
            tempFrq = Path.Combine(cache, "src_wav.frq");
            File.WriteAllBytes(source, new byte[100]);
        }

        public void Dispose() => Directory.Delete(root, true);

        [Fact]
        public void FrequencyFilesReachTheVoicebankOnlyOnceNoResamplerUsesThem() {
            var files = VoicebankFiles.Inst;
            files.CopySourceTemp(source, temp, null);
            files.CopySourceTemp(source, temp, null);
            File.WriteAllBytes(tempFrq, new byte[10]);

            files.CopyBackMetaFiles(source, temp, null);
            Assert.False(File.Exists(sourceFrq));

            File.WriteAllBytes(tempFrq, new byte[1000]);
            files.CopyBackMetaFiles(source, temp, null);
            Assert.Equal(1000, new FileInfo(sourceFrq).Length);
            Assert.Equal(new[] { "a.wav", "a_wav.frq" },
                Directory.GetFiles(Path.GetDirectoryName(source)!).Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal));
        }

        [Fact]
        public void AFailedResamplerLeavesNoFrequencyFiles() {
            var files = VoicebankFiles.Inst;
            files.CopySourceTemp(source, temp, null);
            File.WriteAllBytes(tempFrq, new byte[10]);
            files.CopyBackMetaFiles(source, temp, null, succeeded: false);
            Assert.False(File.Exists(sourceFrq));
            Assert.False(File.Exists(tempFrq));
        }

        [Fact]
        public void AFailedResamplerKeepsTheVoicebanksOwnFiles() {
            var files = VoicebankFiles.Inst;
            File.WriteAllBytes(sourceFrq, new byte[500]);
            files.CopySourceTemp(source, temp, null);
            files.CopyBackMetaFiles(source, temp, null, succeeded: false);
            Assert.Equal(500, new FileInfo(sourceFrq).Length);
            Assert.Equal(500, new FileInfo(tempFrq).Length);
        }
    }
}
