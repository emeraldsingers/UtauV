using System;
using System.IO;
using System.Threading;
using OpenUtau.Api;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Ustx;
using OpenUtau.Plugin.Builtin;
using Xunit;

namespace OpenUtau.Core.Classic {
    [Collection(TimingSensitiveCollection.Name)]
    public class YamlReloadTest : IDisposable {
        class FolderSinger : USinger {
            readonly string location;
            public FolderSinger(string location) {
                this.location = location;
                found = true;
                loaded = true;
            }
            public override string Id => "yaml-reload-test";
            public override string Name => Id;
            public override string Location => location;
        }

        class TestDiffSingerPhonemizer : DiffSingerBasePhonemizer { }

        readonly string dir = Path.Combine(Path.GetTempPath(), "yaml-reload-" + Guid.NewGuid().ToString("N"));
        int refreshes;

        public YamlReloadTest() {
            Directory.CreateDirectory(Path.Combine(dir, "dsdur"));
            DocManager.Inst.CommandSink = cmd => {
                if (cmd is SingersRefreshedNotification) {
                    Interlocked.Increment(ref refreshes);
                }
            };
        }

        public void Dispose() {
            DocManager.Inst.CommandSink = null!;
            DeleteWhenReleased(dir);
        }

        static void DeleteWhenReleased(string dir) {
            for (int attempt = 0; ; attempt++) {
                try {
                    Directory.Delete(dir, true);
                    return;
                } catch (Exception e) when (attempt < 100 && (e is IOException or UnauthorizedAccessException)) {
                    Thread.Sleep(50);
                }
            }
        }

        int RefreshesAfter(Action change, bool expected) {
            Interlocked.Exchange(ref refreshes, 0);
            change();
            if (expected) {
                SpinWait.SpinUntil(() => Volatile.Read(ref refreshes) > 0, 5000);
            }
            Thread.Sleep(700);
            return Volatile.Read(ref refreshes);
        }

        [Fact]
        public void SavingADiffSingerDictionaryRefreshesOnce() {
            var dict = Path.Combine(dir, "dsdur", "dsdict.yaml");
            File.WriteAllText(dict, "symbols: []\n");
            Assert.NotNull(Record.Exception(() => new TestDiffSingerPhonemizer().SetSinger(new FolderSinger(dir))));

            Assert.Equal(1, RefreshesAfter(() => {
                File.WriteAllText(dict, "symbols: []\nentries: []\n");
                File.AppendAllText(dict, "replacements: []\n");
            }, true));
            Assert.Equal(0, RefreshesAfter(() => File.WriteAllText(Path.Combine(dir, "character.yaml"), "name: a\n"), false));
        }

        [Fact]
        public void SavingASyllablePhonemizerDictionaryRefreshes() {
            var dict = Path.Combine(dir, "arpasing.yaml");
            var singer = new FolderSinger(dir);
            Phonemizer phonemizer = new ArpasingPlusPhonemizer();
            phonemizer.SetSinger(singer);

            Assert.Equal(1, RefreshesAfter(() => File.WriteAllText(dict, "version: 99.0\nsymbols: []\n"), true));
            Assert.Equal(0, RefreshesAfter(() => new ArpasingPlusPhonemizer().SetSinger(singer), false));
        }
    }
}
