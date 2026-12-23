using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using ReactiveUI.Builder;
using Xunit;

namespace OpenUtau.App {
    [Collection(RenderSingletonCollection.Name)]
    public class TrackHeaderBatchTest : IDisposable {
        readonly UProject previousProject;
        ProjectDoc doc;

        static TrackHeaderBatchTest() {
            RxAppBuilder.CreateReactiveUIBuilder().WithCoreServices().BuildApp();
        }

        public TrackHeaderBatchTest() {
            var project = new UProject();
            Core.Format.Ustx.AddDefaultExpressions(project);
            for (int i = 1; i < 3; i++) {
                project.tracks.Add(new UTrack(project) { TrackNo = i });
            }
            for (int i = 0; i < 3; i++) {
                project.tracks[i].singer = $"missing-{i}";
                project.tracks[i].Volume = -i;
                project.tracks[i].Pan = i * 10;
                project.tracks[i].TrackColor = new[] { "Pink", "Blue", "Green" }[i];
            }
            previousProject = DocManager.Inst.TakeProjectForTest(project);
            doc = DocManager.Inst.ProjectDoc;
            DocManager.Inst.CommandSink = cmd => {
                if (cmd is DocEditCommand edit) {
                    doc = edit.Reduce(doc);
                }
            };
        }

        public void Dispose() {
            DocManager.Inst.CommandSink = null!;
            DocManager.Inst.TakeProjectForTest(previousProject);
        }

        TrackHeaderViewModel FirstTrackHeader() {
            var header = (TrackHeaderViewModel)RuntimeHelpers.GetUninitializedObject(typeof(TrackHeaderViewModel));
            typeof(TrackHeaderViewModel).GetField("trackId", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(header, doc.Tracks[0].Id);
            return header;
        }

        [Fact]
        public void StandardizeSettingsCopiesTheTrackToTheOthers() {
            var header = FirstTrackHeader();
            header.StandardizeSettings();
            Assert.All(doc.Tracks, track => {
                Assert.Equal("missing-0", track.SingerId);
                Assert.Equal(0, track.Volume);
                Assert.Equal(0, track.Pan);
                Assert.Equal("Pink", track.TrackColor);
            });
        }

        [Fact]
        public void RotateSelectedTrackSingersShiftsThemByOneTrack() {
            var header = FirstTrackHeader();
            header.RotateSelectedTrackSingers();
            Assert.Equal(new[] { "missing-1", "missing-2", "missing-0" }, doc.Tracks.Select(t => t.SingerId));
        }

        [Fact]
        public void EveryCommandInTheHeaderMenuExists() {
            var names = Regex.Matches(File.ReadAllText(HeaderPath()), "Command=\"\\{Binding (\\w+)\\}\"")
                .Select(m => m.Groups[1].Value).Distinct().ToArray();
            Assert.NotEmpty(names);
            Assert.All(names, name => Assert.NotEmpty(typeof(TrackHeaderViewModel).GetMember(name)));
        }

        static string HeaderPath([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "OpenUtau", "Controls", "TrackHeader.axaml");
    }
}
