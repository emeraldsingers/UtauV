using System;
using System.IO;
using System.Reflection;
using OpenUtau.Api;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.DiffSinger {
    public class DiffSingerG2pPrefixTest : IDisposable {
        class FolderSinger : USinger {
            readonly string location;
            public FolderSinger(string location) {
                this.location = location;
                found = true;
                loaded = true;
            }
            public override string Id => "g2p-prefix-test";
            public override string Name => Id;
            public override string Location => location;
        }

        class TestPhonemizer : DiffSingerG2pPhonemizer {
            public override string GetLangCode() => "xx";
            protected override string[] GetBaseG2pVowels() => new[] { "a" };
            protected override string[] GetBaseG2pConsonants() => new[] { "k" };
            protected override IG2p LoadBaseG2p() => G2pDictionary.NewBuilder()
                .AddSymbol("a", true)
                .AddSymbol("k", false)
                .AddEntry("ka", new[] { "k", "a" })
                .Build();
        }

        readonly string dir = Path.Combine(Path.GetTempPath(), "g2p-prefix-" + Guid.NewGuid().ToString("N"));

        public void Dispose() => Directory.Delete(dir, true);

        string[] Query(bool langId, params string[] phonemes) {
            var dsdur = Path.Combine(dir, "dsdur");
            Directory.CreateDirectory(dsdur);
            File.WriteAllText(Path.Combine(dsdur, "dsconfig.yaml"),
                "phonemes: phonemes.txt\nlinguistic: missing.onnx\ndur: missing.onnx\n"
                + (langId ? "use_lang_id: true\nlanguages: languages.json\n" : ""));
            File.WriteAllText(Path.Combine(dsdur, "languages.json"), "{\"xx\": 1}");
            File.WriteAllText(Path.Combine(dsdur, "dsdict.yaml"), "symbols: []\nentries: []\n");
            File.WriteAllLines(Path.Combine(dsdur, "phonemes.txt"), phonemes);
            var phonemizer = new TestPhonemizer();
            var error = Record.Exception(() => phonemizer.SetSinger(new FolderSinger(dir)));
            Assert.Contains("missing.onnx", error?.Message);
            var g2p = (IG2p)typeof(DiffSingerBasePhonemizer)
                .GetField("g2p", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(phonemizer)!;
            return g2p.Query("ka");
        }

        [Fact]
        public void PlainPhonemesAreUsedWhenTheBankHasNoPrefixedOnes() {
            Assert.Equal(new[] { "k", "a" }, Query(false, "SP", "AP", "a", "k"));
        }

        [Fact]
        public void PrefixedPhonemesAreStillPreferred() {
            Assert.Equal(new[] { "xx/k", "xx/a" }, Query(true, "SP", "AP", "a", "k", "xx/a", "xx/k"));
        }

        [Fact]
        public void EachPhonemeIsResolvedOnItsOwn() {
            Assert.Equal(new[] { "k", "xx/a" }, Query(true, "SP", "AP", "k", "xx/a"));
        }
    }
}
