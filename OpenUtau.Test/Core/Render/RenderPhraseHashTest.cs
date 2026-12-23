using System.IO;
using System.Linq;
using System.Reflection;
using K4os.Hash.xxHash;
using OpenUtau.Classic;
using OpenUtau.Core.Pipeline;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.Render {
    public class RenderPhraseHashTest {
        static ulong Reference(RenderPhrase phrase, bool postEffect) {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(phrase.singer?.Id ?? string.Empty);
            writer.Write(phrase.renderer?.ToString() ?? "");
            writer.Write(phrase.wavtool ?? "");
            writer.Write(phrase.timeAxis.Timestamp);
            foreach (var phone in phrase.phones) {
                writer.Write(phone.hash);
            }
            if (postEffect) {
                foreach (var array in new[] { phrase.pitches, phrase.dynamics, phrase.gender, phrase.breathiness, phrase.toneShift, phrase.tension, phrase.voicing, phrase.xsy }) {
                    if (array == null) {
                        writer.Write("null");
                    } else {
                        foreach (var v in array) {
                            writer.Write(v);
                        }
                    }
                }
                foreach (var curve in phrase.curves) {
                    writer.Write(curve.Item1);
                    foreach (var v in curve.Item2) {
                        writer.Write(v);
                    }
                }
                if (phrase.xpbRatio != null) {
                    foreach (var v in phrase.xpbRatio) {
                        writer.Write(v);
                    }
                    foreach (var v in phrase.xpbLowerBank) {
                        writer.Write(v);
                    }
                    foreach (var bank in phrase.xpbBanks) {
                        writer.Write($"{bank.Prefix}|{bank.Suffix}");
                    }
                }
            }
            return XXH64.DigestOf(stream.ToArray());
        }

        static ulong Hash(RenderPhrase phrase, bool postEffect) => (ulong)typeof(RenderPhrase)
            .GetMethod("Hash", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(bool) })
            .Invoke(phrase, new object[] { postEffect });

        static void Set(RenderPhrase phrase, string field, object value) =>
            typeof(RenderPhrase).GetField(field).SetValue(phrase, value);

        static void AssertMatches(RenderPhrase phrase) {
            Assert.Equal(Reference(phrase, true), Hash(phrase, true));
            Assert.Equal(Reference(phrase, false), Hash(phrase, false));
        }

        static RenderPhrase[] Phrases() {
            var (project, track, part) = PhraseSourceHashTest.BuildFixture();
            return TestPhrases.Build(project, track, part).ToArray();
        }

        [Fact]
        public void MatchesTheReferenceBytes() {
            foreach (var phrase in Phrases()) {
                AssertMatches(phrase);
                Set(phrase, "gender", new[] { 1f, -2.5f, float.NaN });
                Set(phrase, "voicing", null);
                AssertMatches(phrase);
            }
        }

        [Fact]
        public void MatchesTheReferenceBytesWithCrossPitchBlend() {
            foreach (var phrase in Phrases()) {
                Set(phrase, "xpbRatio", Enumerable.Range(0, phrase.pitches.Length).Select(i => i * 0.01f).ToArray());
                Set(phrase, "xpbLowerBank", Enumerable.Range(0, phrase.pitches.Length).Select(i => i % 3).ToArray());
                Set(phrase, "xpbBanks", new[] {
                    new USubbank(new Subbank { Prefix = "あ", Suffix = "C4" }),
                    new USubbank(new Subbank { Prefix = "", Suffix = "F4" }),
                });
                AssertMatches(phrase);
            }
        }
    }
}
