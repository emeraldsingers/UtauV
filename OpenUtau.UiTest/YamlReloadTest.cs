using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Threading;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Execution;
using OpenUtau.Core.Ustx;
using OpenUtau.Plugin.Builtin;
using Xunit;

namespace OpenUtau.UiTest {
    public class YamlReloadTest {
        class FolderSinger : USinger {
            readonly string location;
            public FolderSinger(string location) {
                this.location = location;
                found = true;
                loaded = true;
            }
            public override string Id => "yaml-reload-ui-test";
            public override string Name => Id;
            public override string Location => location;
            public override USingerType SingerType => USingerType.Classic;
            public override IList<string> SearchTerms { get; } = new List<string>();
            public override IList<USubbank> Subbanks { get; } = new List<USubbank>();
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

        static string Phonemes(Guid partId) =>
            AppSession.Current.WorkGraph.TryGetLivePhonemes(partId, out var live)
                ? string.Join(" ", live.Phonemes.Select(p => p.Phoneme)) : string.Empty;

        static void WaitUntil(Func<bool> done) {
            var stopwatch = Stopwatch.StartNew();
            while (!done() && stopwatch.Elapsed < TimeSpan.FromSeconds(15)) {
                Thread.Sleep(10);
                Dispatcher.UIThread.RunJobs();
                DocManager.Inst.FlushValidation();
            }
        }

        [Fact]
        public void EditingADictionaryChangesThePhonemesOfTheOpenProject() => HeadlessUi.Run(() => {
            MainWindowTest.InitCore();
            var dir = Directory.CreateTempSubdirectory("yaml-reload-").FullName;
            var dict = Path.Combine(dir, "arpasing.yaml");
            string Dictionary(string phonemes) => "version: 99.0\nsymbols:\n- {symbol: aa, type: vowel}\n- {symbol: iy, type: vowel}\n"
                + "- {symbol: t, type: stop}\n- {symbol: k, type: stop}\nentries:\n- grapheme: zzq\n  phonemes: [" + phonemes + "]\n";
            File.WriteAllText(dict, Dictionary("t, aa"));
            var singer = new FolderSinger(dir);
            var preRender = Core.Util.Preferences.Default.PreRender;
            Core.Util.Preferences.Default.PreRender = false;
            SingerManager.Inst.Singers[singer.Id] = singer;
            try {
                var project = Core.Format.Ustx.Create();
                project.tracks[0].Singer = singer;
                project.tracks[0].singer = singer.Id;
                project.tracks[0].Phonemizer = new ArpasingPlusPhonemizer();
                project.tracks[0].phonemizer = typeof(ArpasingPlusPhonemizer).FullName;
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
                var part = new VoicePartDoc(Guid.NewGuid(), "Part", string.Empty, 0, 0, 1920,
                    ImmutableArray.Create(NoteDoc.CreateDefault(60, 480, 480) with { Lyric = "zzq" }),
                    ImmutableArray<CurveDoc>.Empty, ImmutableArray<MaskedCurveDoc>.Empty);
                DocManager.Inst.StartUndoGroup();
                DocManager.Inst.ExecuteCmd(new AddPartCommand(part));
                DocManager.Inst.EndUndoGroup();
                WaitUntil(() => Phonemes(part.Id).Contains("aa"));
                var before = Phonemes(part.Id);
                Assert.Contains("aa", before);
                Assert.DoesNotContain("iy", before);

                File.WriteAllText(dict, Dictionary("k, iy"));
                WaitUntil(() => Phonemes(part.Id).Contains("iy"));

                var after = Phonemes(part.Id);
                Assert.Contains("iy", after);
                Assert.DoesNotContain("aa", after);
            } finally {
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Core.Format.Ustx.Create())));
                SingerManager.Inst.Singers.Remove(singer.Id);
                Core.Util.Preferences.Default.PreRender = preRender;
                DeleteWhenReleased(dir);
            }
        });
    }
}
