using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class BlendCacheTest {
        static readonly ConcurrentDictionary<string, float[]> Cache = (ConcurrentDictionary<string, float[]>)typeof(RenderEngine)
            .GetField("XsyBlendCache", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        static RenderPhrase Phrase() {
            var project = Format.Ustx.Create();
            var part = new UVoicePart { trackNo = 0, duration = 480 };
            part.notes.Add(project.CreateNote(60, 0, 480));
            project.parts.Add(part);
            return TestPhrases.Build(project, project.tracks[0], part).Single();
        }

        [Fact]
        public void ClearingAPhraseDropsItsBlendsOnly() {
            var phrase = Phrase();
            Cache.Clear();
            Cache[$"{phrase.hash:x16}|a:b"] = new float[1];
            Cache[$"XPB|{phrase.hash:x16}|0-1"] = new float[1];
            Cache[$"{phrase.hash + 1:x16}|a:b"] = new float[1];
            phrase.DeleteCacheFiles();
            Assert.Equal(new[] { $"{phrase.hash + 1:x16}|a:b" }, Cache.Keys);
            Cache.Clear();
        }

        [Fact]
        public void AnOtoEditDropsAllBlends() {
            Cache["x"] = new float[1];
            DocManager.Inst.ExecuteCmd(new OtoChangedNotification());
            Assert.Empty(Cache);
        }
    }
}
