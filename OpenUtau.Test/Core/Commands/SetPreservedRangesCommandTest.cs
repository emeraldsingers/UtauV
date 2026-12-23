using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core {
    public class SetPreservedRangesCommandTest {
        static VoicePartDoc PartOf(ProjectDoc doc) => doc.Parts.OfType<VoicePartDoc>().Single();

        static ProjectDoc ProjectWithoutRanges() {
            var project = Format.Ustx.Create();
            project.parts.Add(new UVoicePart { trackNo = 0, position = 0, duration = 1920 });
            return MutableProjectBridge.FromMutable(project);
        }

        [Fact]
        public void SetsTheFirstRangeOfAPart() {
            var doc = ProjectWithoutRanges();
            var result = new SetPreservedRangesCommand(PartOf(doc).Id, new List<UTickRange> { new UTickRange(120, 480) }).Reduce(doc);
            Assert.Equal(new TickRangeDoc(120, 480), Assert.Single(PartOf(result).PreservedRanges));
        }

        [Fact]
        public void ClearingAPartWithoutRangesChangesNothing() {
            var doc = ProjectWithoutRanges();
            var result = new SetPreservedRangesCommand(PartOf(doc).Id, null).Reduce(doc);
            Assert.Same(PartOf(doc), PartOf(result));
        }

        [Fact]
        public void ClearingRemovesExistingRanges() {
            var doc = ProjectWithoutRanges();
            var id = PartOf(doc).Id;
            doc = new SetPreservedRangesCommand(id, new List<UTickRange> { new UTickRange(120, 480) }).Reduce(doc);
            doc = new SetPreservedRangesCommand(id, null).Reduce(doc);
            Assert.True(PartOf(doc).PreservedRanges.IsDefaultOrEmpty);
        }
    }
}
