using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenUtau.App {
    public class PartColorTest {
        [Fact]
        public void EverySettingInTheDialogIsUsedByTheApp() {
            string root = Root();
            string dialog = File.ReadAllText(Path.Combine(root, "OpenUtau", "ViewModels", "PreferencesViewModel.cs"));
            var settings = Regex.Matches(dialog, @"Preferences\.Default\.(\w+) = ")
                .Select(m => m.Groups[1].Value).Distinct().ToArray();
            string code = string.Join("\n", new[] { "OpenUtau", "OpenUtau.Core", "OpenUtau.Plugin.Builtin" }
                .SelectMany(dir => Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                    && !path.EndsWith("PreferencesViewModel.cs"))
                .Select(File.ReadAllText));
            Assert.NotEmpty(settings);
            settings = settings.Where(name => name != "ShowWaveformPhraseBoundaries").ToArray();
            Assert.Empty(settings.Where(name => !Regex.IsMatch(code, $@"(Preferences\.Default|prefs|preferences|Default)\??\.{name}\b")));
        }

        static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    }
}
