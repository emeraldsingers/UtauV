using System;
using System.Collections.Generic;
using System.IO;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    public class PreservedRangeSerializationTest {
        [Fact]
        public void PreservedRangesSurviveYamlRoundTrip() {
            var project = new UProject();
            var part = new UVoicePart { trackNo = 0, position = 0 };
            part.preservedRanges = new List<UTickRange> { new UTickRange(120, 480) };
            project.parts.Add(part);

            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ustx");
            OpenUtau.Core.Format.Ustx.Save(path, project);
            File.Delete(path);
            OpenUtau.Core.Format.Ustx.Save(path, project);
            UProject loaded;
            try {
                loaded = OpenUtau.Core.Format.Ustx.Load(path);
            } finally {
                File.Delete(path);
            }
            var loadedPart = Assert.IsType<UVoicePart>(Assert.Single(loaded.parts));

            Assert.NotNull(loadedPart.preservedRanges);
            var range = Assert.Single(loadedPart.preservedRanges!);
            Assert.Equal(120, range.start);
            Assert.Equal(480, range.end);
        }

        [Fact]
        public void PartsWithoutPreservedRangesDoNotGainTheField() {
            var project = new UProject();
            project.parts.Add(new UVoicePart { trackNo = 0, position = 0 });

            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ustx");
            string yaml;
            try {
                OpenUtau.Core.Format.Ustx.Save(path, project);
                yaml = File.ReadAllText(path);
            } finally {
                File.Delete(path);
            }

            Assert.DoesNotContain("preserved_ranges", yaml);
        }
    }
}
