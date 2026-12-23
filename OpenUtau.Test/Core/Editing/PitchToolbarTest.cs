using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core.Editing {
    public class PitchToolbarTest {
        [Fact]
        public void EveryToolbarButtonSelectsItsOwnTool() {
            var xaml = File.ReadAllText(ControlPath("PianoRoll.axaml"));
            int start = xaml.IndexOf("SelectedIndex=\"{Binding ToolIndex}\"");
            int end = xaml.IndexOf("overwritepitch", start);
            var items = Regex.Matches(Regex.Replace(xaml.Substring(start, end - start), "(?s)<Flyout.*?</Flyout>", ""),
                "<ListBoxItem Classes=\"toolbar (\\w+)\"").Select(m => m.Groups[1].Value).ToArray();
            Assert.Equal(11, items.Length);
            for (int i = 0; i < items.Length; i++) {
                if (items[i] == "hasSubTool") {
                    continue;
                }
                Assert.Equal(items[i], new EditTool { BaseTool = i }.CurrentTool.ToString(), ignoreCase: true);
            }
        }

        static string ControlPath(string file, [CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "OpenUtau", "Controls", file);
    }
}
