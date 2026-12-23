using Xunit;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using OpenUtau.App;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

public class TestAppBuilder {
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

namespace OpenUtau.App {
    public class AppTest {
        [Fact]
        public void BuildTest() {
            Assert.False(typeof(App).IsAbstract);
            Assert.False(typeof(Program).IsAbstract);
        }

        [Fact]
        public void StringsTest() {
            var appBuilder = TestAppBuilder.BuildAvaloniaApp()
                .SetupWithoutStarting();
            var app = appBuilder.Instance as App;
            Assert.NotNull(app);

            var languages = App.GetLanguages();
            Assert.True(languages.Count > 1);
            Assert.Contains("en-US", languages.Keys);
            Assert.Contains("zh-CN", languages.Keys);
            Assert.Contains("ja-JP", languages.Keys);
            foreach (var pair in languages) {
                Assert.NotNull(pair.Value);
            }
            foreach (var key in new[] {
                "button.cancel",
                "command.batch.simplify_pitch",
                "command.batch.transfer_pitch_to_pitd",
                "command.track.mixfx",
                "command.track.mute",
                "command.track.pan",
                "command.track.solo",
                "command.track.volume",
                "dialogs.recovery.prompt",
                "errors.failed.installdependency",
                "prefs.rendering.onnx.default",
                "prefs.rendering.onnx.defaultcpu.tip",
                "prefs.rendering.onnx.override.tip",
                "prefs.rendering.onnx.workload.diffsinger.acoustic",
                "prefs.rendering.onnx.workload.diffsinger.pitch",
                "prefs.rendering.onnx.workload.diffsinger.variance",
                "prefs.rendering.onnx.workload.diffsinger.vocoder",
                "tracks.nosingermatch",
                "tracks.openlocation",
                "tracks.removefromrecent",
            }) {
                Assert.True(languages["en-US"].TryGetResource(key, ThemeVariant.Default, out _), key);
            }
        }
    }
}
