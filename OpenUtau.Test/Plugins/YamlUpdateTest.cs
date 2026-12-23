using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using OpenUtau.Core.Ustx;
using OpenUtau.Plugin.Builtin;
using Xunit;

namespace OpenUtau.Plugins {
    public class YamlUpdateTest {
        class FolderSinger : USinger {
            readonly string location;
            public FolderSinger(string location) {
                this.location = location;
                found = true;
                loaded = true;
            }
            public override string Id => "yaml-update-test";
            public override string Name => Id;
            public override string Location => location;
            public override bool TryGetOto(string phoneme, out UOto oto) {
                oto = UOto.OfDummy(phoneme);
                return true;
            }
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

        static T Get<T>(object phonemizer, string name) => (T)phonemizer.GetType()
            .GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(phonemizer)!;

        public static IEnumerable<object[]> Phonemizers() => typeof(SyllableBasedPhonemizer).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(SyllableBasedPhonemizer)))
            .Where(type => {
                var phonemizer = Activator.CreateInstance(type)!;
                return Get<string>(phonemizer, "YamlFileName") != null && Get<byte[]>(phonemizer, "YamlTemplate") != null;
            })
            .SelectMany(type => new[] { null, "0.1", "99", "99.0" }.Select(version => new object[] { type, version! }));

        [Theory]
        [MemberData(nameof(Phonemizers))]
        public void UpdatingADictionarySettlesAtOnce(Type type, string? version) {
            var dir = Directory.CreateTempSubdirectory("yaml-update-").FullName;
            try {
                var phonemizer = (SyllableBasedPhonemizer)Activator.CreateInstance(type)!;
                var file = Path.Combine(dir, Get<string>(phonemizer, "YamlFileName"));
                var lines = Encoding.UTF8.GetString(Get<byte[]>(phonemizer, "YamlTemplate")).TrimStart('\uFEFF')
                    .Split('\n').Where(line => !line.StartsWith("version:"));
                File.WriteAllText(file, (version == null ? "" : $"version: {version}\n") + string.Join("\n", lines));

                phonemizer.SetSinger(new FolderSinger(dir));
                var first = File.ReadAllText(file);
                File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                ((SyllableBasedPhonemizer)Activator.CreateInstance(type)!).SetSinger(new FolderSinger(dir));

                Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(file));
                Assert.Equal(first, File.ReadAllText(file));
            } finally {
                DeleteWhenReleased(dir);
            }
        }
    }
}
