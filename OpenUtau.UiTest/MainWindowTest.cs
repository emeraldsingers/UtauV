using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Classic;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// Smoke tests that launch the real main window on the headless platform.
    /// Checks are meant to survive UI redesigns: no errors, the right app state (from view models),
    /// key parts present with real size (by type or x:Name, not text or position), and a non-blank frame.
    /// </summary>
    public class MainWindowTest {
        static bool coreInitialized;

        // What SplashWindow.Start does before showing the main window, minus audio. The splash itself
        // can't run headless: it waits for screens, which the headless platform doesn't report.
        internal static void InitCore() {
            if (coreInitialized) {
                return;
            }
            coreInitialized = true;
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            UpdaterDialog.CheckForUpdateEnabled = false;
            ToolsManager.Inst.Initialize();
            SingerManager.Inst.Initialize();
            DocManager.Inst.Initialize(
                Thread.CurrentThread,
                action => Avalonia.Threading.Dispatcher.UIThread.Post(action));
            DocManager.Inst.AddSubscriber(HeadlessUi.Errors);
        }

        // Opens the main window as the splash window would, runs the test, then saves a screenshot
        // of the final state (also when the test fails) and closes the window.
        static void WithMainWindow(string name, Action<MainWindow> test) {
            HeadlessUi.Run(() => {
                InitCore();
                HeadlessUi.Errors.Clear();
                Preferences.Default.UseSingerFlyout = true;
                var window = new MainWindow { Width = 1280, Height = 800 };
                try {
                    window.Show();
                    window.InitProject();
                    HeadlessUi.Flush();
                    test(window);
                    HeadlessUi.Flush();
                    var errors = HeadlessUi.Errors.Snapshot();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    HeadlessUi.Flush();
                    HeadlessUi.SaveScreenshot(window, name);
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Core.Format.Ustx.Create())));
                    var stopwatch = Stopwatch.StartNew();
                    while (!DocManager.Inst.FlushHistoryAsync().IsCompleted && stopwatch.Elapsed < TimeSpan.FromSeconds(10)) {
                        Thread.Sleep(5);
                        HeadlessUi.Flush();
                    }
                    window.Close();
                    Preferences.Default.RecoveryPath = string.Empty;
                }
            });
        }

        static void AssertHasSize(Control? control) {
            Assert.NotNull(control);
            Assert.True(control.IsEffectivelyVisible, $"{control} is not visible");
            Assert.True(control.Bounds.Width > 0 && control.Bounds.Height > 0, $"{control} has no size");
        }

        static void AssertRendered(Window window) {
            // A blank window has one or two colors; the smallest drawn page has dozens.
            Assert.True(HeadlessUi.CountRenderedColors(window) > 10, "The window looks blank");
        }

        static void Click(Window window, Control target) {
            var center = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window);
            Assert.NotNull(center);
            window.MouseDown(center.Value, MouseButton.Left);
            window.MouseUp(center.Value, MouseButton.Left);
            HeadlessUi.Flush();
        }

        // Finds a button by its localized label's resource key, so it survives text and layout changes.
        static Button FindButtonWithText(Window window, string resourceKey) {
            var text = window.FindResource(resourceKey) as string;
            Assert.False(string.IsNullOrEmpty(text));
            var button = window.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.IsEffectivelyVisible &&
                    b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));
            Assert.NotNull(button);
            return button;
        }

        static MainWindowViewModel ViewModelOf(Window window) => Assert.IsType<MainWindowViewModel>(window.DataContext);

        [Fact]
        public void LaunchShowsStartPage() {
            WithMainWindow(nameof(LaunchShowsStartPage), window => {
                Assert.Equal(0, ViewModelOf(window).Page);
                AssertHasSize(window.GetVisualDescendants().OfType<Menu>().FirstOrDefault());
                AssertHasSize(FindButtonWithText(window, "welcome.new"));
                AssertRendered(window);
            });
        }

        [Fact]
        public void NewProjectOpensEditor() {
            WithMainWindow(nameof(NewProjectOpensEditor), window => {
                Click(window, FindButtonWithText(window, "welcome.new"));

                Assert.Equal(1, ViewModelOf(window).Page);
                var trackCount = DocManager.Inst.ProjectDoc.Tracks.Length;
                Assert.True(trackCount > 0);
                // One header per track in the new project.
                var headers = window.GetVisualDescendants().OfType<TrackHeader>().ToList();
                Assert.Equal(trackCount, headers.Count);
                Assert.All(headers, header => AssertHasSize(header));
                AssertHasSize(window.FindControl<Control>("partsCanvas"));
                AssertRendered(window);
            });
        }

        [Fact]
        public void OpeningAPartGivesThePianoRollTheKeyboard() {
            WithMainWindow(nameof(OpeningAPartGivesThePianoRollTheKeyboard), window => {
                bool detach = Preferences.Default.DetachPianoRoll;
                bool preRender = Preferences.Default.PreRender;
                Preferences.Default.DetachPianoRoll = false;
                Preferences.Default.PreRender = false;
                try {
                    Click(window, FindButtonWithText(window, "welcome.new"));
                    var part = new VoicePartDoc(
                        Id: Guid.NewGuid(),
                        Name: "New Part",
                        Comment: string.Empty,
                        TrackNo: 0,
                        Position: 0,
                        Duration: 3840,
                        Notes: ImmutableArray.Create(NoteDoc.CreateDefault(60, 480, 480)),
                        Curves: ImmutableArray<CurveDoc>.Empty,
                        MaskedCurves: ImmutableArray<MaskedCurveDoc>.Empty);
                    DocManager.Inst.StartUndoGroup("command.part.add");
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(part));
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();

                    var partControl = window.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "PartControl");
                    var point = partControl.TranslatePoint(new Point(20, 10), window)!.Value;
                    for (int i = 0; i < 2; i++) {
                        window.MouseDown(point, MouseButton.Left);
                        window.MouseUp(point, MouseButton.Left);
                    }
                    NotesViewModel? NotesVm() => (window.GetVisualDescendants().OfType<PianoRoll>().FirstOrDefault()
                        ?.DataContext as PianoRollViewModel)?.NotesViewModel;
                    var stopwatch = Stopwatch.StartNew();
                    while (NotesVm()?.PartId != part.Id) {
                        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), "The piano roll did not open");
                        Thread.Sleep(5);
                        HeadlessUi.Flush();
                    }
                    HeadlessUi.Flush();
                    HeadlessUi.Errors.Clear();

                    void Press(Key key, RawInputModifiers modifiers) {
                        window.KeyPress(key, modifiers, PhysicalKey.None, null);
                        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
                        HeadlessUi.Flush();
                    }
                    NoteDoc[] Notes() => DocManager.Inst.ProjectDoc.TryGetVoicePart(part.Id, out var live)
                        ? live!.Notes.ToArray() : Array.Empty<NoteDoc>();
                    Press(Key.A, RawInputModifiers.Control);
                    Press(Key.Right, RawInputModifiers.Control);
                    Assert.True(Notes().Single().Position > 480);
                    Press(Key.Up, RawInputModifiers.Control);
                    Assert.Equal(72, Notes().Single().Tone);
                    Press(Key.Delete, RawInputModifiers.None);
                    Assert.True(DocManager.Inst.ProjectDoc.TryGetVoicePart(part.Id, out _));
                    Assert.Empty(Notes());
                } finally {
                    Preferences.Default.DetachPianoRoll = detach;
                    Preferences.Default.PreRender = preRender;
                }
            });
        }

        [Fact]
        public void SplittingAndMergingKeepsTakeLocksAndPitchOverrides() => WithMainWindow(nameof(SplittingAndMergingKeepsTakeLocksAndPitchOverrides), window => {
            var override0 = MaskedCurveDoc.WithLine(Core.Format.Ustx.PITO, null, 100, 6000, 1900, 6180);
            var part = new VoicePartDoc(
                Id: Guid.NewGuid(),
                Name: "New Part",
                Comment: string.Empty,
                TrackNo: 0,
                Position: 480,
                Duration: 1920,
                Notes: ImmutableArray.Create(NoteDoc.CreateDefault(60, 0, 480), NoteDoc.CreateDefault(62, 1440, 480)),
                Curves: ImmutableArray<CurveDoc>.Empty,
                MaskedCurves: ImmutableArray.Create(override0),
                PreservedRanges: ImmutableArray.Create(new TickRangeDoc(200, 400), new TickRangeDoc(600, 1300)));
            void Run(string command, PartDoc on) {
                var field = typeof(MainWindow).GetField(command, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                ((System.Windows.Input.ICommand)field!.GetValue(window)!).Execute(on);
                HeadlessUi.Flush();
            }
            VoicePartDoc[] Parts() => DocManager.Inst.ProjectDoc.Parts.OfType<VoicePartDoc>().OrderBy(p => p.Position).ToArray();
            DocManager.Inst.StartUndoGroup("test");
            DocManager.Inst.ExecuteCmd(new AddPartCommand(part));
            DocManager.Inst.EndUndoGroup();
            DocManager.Inst.ExecuteCmd(new SetPlayPosTickNotification(480 + 960));
            Run("PartSplitCommand", Parts().Single());

            var halves = Parts();
            Assert.Equal(new[] { 480, 1440 }, halves.Select(p => p.Position));
            Assert.Equal(new[] { new TickRangeDoc(200, 400), new TickRangeDoc(600, 960) }, halves[0].PreservedRanges);
            Assert.Equal(new[] { new TickRangeDoc(0, 340) }, halves[1].PreservedRanges);
            Assert.True(halves[0].FindMaskedCurve(Core.Format.Ustx.PITO)!.TrySample(500, out float left));
            Assert.Equal(6040, left, 1);
            Assert.False(halves[0].FindMaskedCurve(Core.Format.Ustx.PITO)!.TrySample(1000, out _));
            Assert.True(halves[1].FindMaskedCurve(Core.Format.Ustx.PITO)!.TrySample(540, out float right));
            Assert.Equal(6140, right, 1);

            foreach (var half in halves) {
                ViewModelOf(window).TracksViewModel.SelectPart(half.Id);
            }
            Run("PartMergeCommand", halves[0]);
            var merged = Parts().Single();
            Assert.Equal(part.PreservedRanges, merged.PreservedRanges);
            Assert.Equal(override0.Runs.Single().X, merged.FindMaskedCurve(Core.Format.Ustx.PITO)!.Runs.Single().X);
            Assert.Equal(override0.Runs.Single().Ys, merged.FindMaskedCurve(Core.Format.Ustx.PITO)!.Runs.Single().Ys);
        });

        [Fact]
        public void OpeningAPartWithALostReleaseLeavesNoPartDragBehind() => WithMainWindow(nameof(OpeningAPartWithALostReleaseLeavesNoPartDragBehind), window => {
            bool detach = Preferences.Default.DetachPianoRoll;
            bool preRender = Preferences.Default.PreRender;
            Preferences.Default.DetachPianoRoll = false;
            Preferences.Default.PreRender = false;
            try {
                Click(window, FindButtonWithText(window, "welcome.new"));
                var part = new VoicePartDoc(
                    Id: Guid.NewGuid(),
                    Name: "New Part",
                    Comment: string.Empty,
                    TrackNo: 0,
                    Position: 0,
                    Duration: 3840,
                    Notes: ImmutableArray.Create(NoteDoc.CreateDefault(60, 480, 480)),
                    Curves: ImmutableArray<CurveDoc>.Empty,
                    MaskedCurves: ImmutableArray<MaskedCurveDoc>.Empty);
                DocManager.Inst.StartUndoGroup("command.part.add");
                DocManager.Inst.ExecuteCmd(new AddPartCommand(part));
                DocManager.Inst.EndUndoGroup();
                HeadlessUi.Flush();

                var partControl = window.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "PartControl");
                var point = partControl.TranslatePoint(new Point(20, 10), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.MouseDown(point, MouseButton.Left);
                var stopwatch = Stopwatch.StartNew();
                while ((window.GetVisualDescendants().OfType<PianoRoll>().FirstOrDefault()
                        ?.DataContext as PianoRollViewModel)?.NotesViewModel.PartId != part.Id) {
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), "The piano roll did not open");
                    Thread.Sleep(5);
                    HeadlessUi.Flush();
                }
                HeadlessUi.Flush();
                Assert.Null(typeof(MainWindow).GetField("partEditState",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window));
                Assert.False(DocManager.Inst.HasOpenUndoGroup);
                Assert.DoesNotContain(HeadlessUi.Errors.Snapshot(), e => e.Contains("undoGroup"));
                HeadlessUi.Errors.Clear();
            } finally {
                Preferences.Default.DetachPianoRoll = detach;
                Preferences.Default.PreRender = preRender;
            }
        });

        [Theory]
        [InlineData(null)]
        [InlineData("button.cancel")]
        [InlineData("button.yes")]
        public void ClosingTheRecoveryQuestionKeepsTheUnsavedEdits(string? answer) => WithMainWindow(nameof(ClosingTheRecoveryQuestionKeepsTheUnsavedEdits), window => {
            void WaitFor(Task task) {
                var stopwatch = Stopwatch.StartNew();
                while (!task.IsCompleted) {
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), "Timed out");
                    Thread.Sleep(5);
                    HeadlessUi.Flush();
                }
                task.GetAwaiter().GetResult();
            }
            string root = System.IO.Directory.CreateTempSubdirectory("recovery-test").FullName;
            try {
                string path = System.IO.Path.Combine(root, "song.ustx");
                WaitFor(DocManager.Inst.SaveProjectAsync(path));
                DocManager.Inst.StartUndoGroup("command.part.add");
                DocManager.Inst.ExecuteCmd(new AddPartCommand(new VoicePartDoc(
                    Id: Guid.NewGuid(),
                    Name: "Unsaved",
                    Comment: string.Empty,
                    TrackNo: 0,
                    Position: 0,
                    Duration: 1920,
                    Notes: ImmutableArray<NoteDoc>.Empty,
                    Curves: ImmutableArray<CurveDoc>.Empty,
                    MaskedCurves: ImmutableArray<MaskedCurveDoc>.Empty)));
                DocManager.Inst.EndUndoGroup();
                WaitFor(DocManager.Inst.FlushHistoryAsync());
                string copy = System.IO.Path.Combine(root, "copy", "song.ustx");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(copy)!);
                foreach (string file in System.IO.Directory.GetFiles(root)) {
                    using var from = new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read,
                        System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
                    using var to = System.IO.File.Create(System.IO.Path.Combine(root, "copy", System.IO.Path.GetFileName(file)));
                    from.CopyTo(to);
                }
                Assert.True(Core.Format.Formats.HasUncommittedHistory(copy));

                var viewModel = ViewModelOf(window);
                viewModel.Page = 0;
                var opening = viewModel.OpenRecentAsync(copy);
                HeadlessUi.Flush();
                var box = window.OwnedWindows.OfType<MessageBox>().Single();
                if (answer == null) {
                    box.Close();
                } else {
                    Click(box, FindButtonWithText(box, answer));
                }
                WaitFor(opening);

                if (answer == "button.yes") {
                    Assert.Equal(1, viewModel.Page);
                    Assert.Equal("Unsaved", DocManager.Inst.ProjectDoc.Parts.Single().Name);
                } else {
                    Assert.Equal(0, viewModel.Page);
                    Assert.True(Core.Format.Formats.HasUncommittedHistory(copy));
                }
            } finally {
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Core.Format.Ustx.Create())));
                WaitFor(DocManager.Inst.FlushHistoryAsync());
                try {
                    System.IO.Directory.Delete(root, true);
                } catch (System.IO.IOException) { }
            }
        });

        [Theory]
        [InlineData(true, "lost.ustx.history")]
        [InlineData(false, "")]
        public void ClosingKeepsAnUnansweredRecoveryOffer(bool offered, string kept) => WithMainWindow(nameof(ClosingKeepsAnUnansweredRecoveryOffer), window => {
            var viewModel = ViewModelOf(window);
            viewModel.RecoveryPath = "lost.ustx.history";
            viewModel.HasRecovery = offered;
            Preferences.Default.RecoveryPath = "newer.ustx.history";
            typeof(MainWindow).GetMethod("FinishClosingCleanup",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
            Assert.Equal(kept, Preferences.Default.RecoveryPath);
            viewModel.HasRecovery = false;
        });

        class SilentOutput : OpenUtau.Audio.IAudioOutput {
            public NAudio.Wave.PlaybackState PlaybackState { get; private set; } = NAudio.Wave.PlaybackState.Stopped;
            public int DeviceNumber => 0;
#pragma warning disable CS0067
            public event EventHandler? DevicesChanged;
#pragma warning restore CS0067
            public void SelectDevice(Guid guid, int deviceNumber) { }
            public List<OpenUtau.Audio.AudioOutputDevice> GetOutputDevices() => new();
            public void Init(NAudio.Wave.ISampleProvider sampleProvider) { }
            public void Play() => PlaybackState = NAudio.Wave.PlaybackState.Playing;
            public void Pause() => PlaybackState = NAudio.Wave.PlaybackState.Paused;
            public void Stop() => PlaybackState = NAudio.Wave.PlaybackState.Stopped;
            public long GetPosition() => 0;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PlayStartsForAPartWithoutASinger(bool withNote) => WithMainWindow(nameof(PlayStartsForAPartWithoutASinger), window => {
            var playback = PlaybackManager.Inst;
            var previousOutput = playback.AudioOutput;
            var output = new SilentOutput();
            try {
                playback.AudioOutput = output;
                var project = Core.Format.Ustx.Create();
                var part = new UVoicePart { trackNo = 0, Duration = 1920 };
                if (withNote) {
                    part.notes.Add(project.CreateNote(60, 0, 480));
                }
                project.parts.Add(part);
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
                DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
                playback.PlayOrPause(0);
                var stopwatch = Stopwatch.StartNew();
                while (output.PlaybackState != NAudio.Wave.PlaybackState.Playing) {
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), "Play waits for phonemes that never come");
                    Thread.Sleep(5);
                    HeadlessUi.Flush();
                }
            } finally {
                playback.StopPlayback();
                playback.AudioOutput = previousOutput;
            }
        });

        class FakeSinger : USinger {
            readonly string name;
            readonly USingerType type;
            public FakeSinger(string name, USingerType type = USingerType.Classic) {
                this.name = name;
                this.type = type;
                found = true;
            }
            public override string Id => name;
            public override string Name => name;
            public override USingerType SingerType => type;
            public override IList<string> SearchTerms { get; } = new List<string>();
        }

        class AvatarSinger : FakeSinger {
            byte[] avatar;
            public AvatarSinger(string name, byte[] avatar) : base(name) {
                this.avatar = avatar;
                loaded = true;
            }
            public override byte[] AvatarData => avatar;
            public void ReplaceAvatar(byte[] data) => avatar = data;
        }

        static byte[] PngOf(int size) {
            using var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
            using var stream = new System.IO.MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        }

        [Fact]
        public void MixingATrackDoesNotDecodeTheAvatarsAgain() => WithMainWindow(nameof(MixingATrackDoesNotDecodeTheAvatarsAgain), window => {
            var singers = new[] { new AvatarSinger("Avatar Singer A", PngOf(64)), new AvatarSinger("Avatar Singer B", PngOf(32)) };
            try {
                foreach (var singer in singers) {
                    SingerManager.Inst.Singers[singer.Id] = singer;
                }
                var project = Core.Format.Ustx.Create();
                project.tracks.Clear();
                for (int i = 0; i < 2; i++) {
                    project.tracks.Add(new UTrack($"Track {i}") { TrackNo = i, singer = singers[i].Id, Singer = singers[i] });
                }
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
                ViewModelOf(window).Page = 1;
                HeadlessUi.Flush();
                HeadlessUi.Errors.Clear();
                var tracks = DocManager.Inst.ProjectDoc.Tracks;
                Bitmap?[] Avatars() => window.GetVisualDescendants().OfType<TrackHeader>()
                    .Select(header => (TrackHeaderViewModel)header.DataContext!)
                    .OrderBy(header => header.TrackNo).Select(header => header.Avatar).ToArray();
                var before = Avatars();
                Assert.Equal(2, before.Length);
                Assert.All(before, avatar => Assert.Equal(100, avatar!.PixelSize.Width));

                void Edit(UCommand command) {
                    DocManager.Inst.StartUndoGroup("test");
                    DocManager.Inst.ExecuteCmd(command);
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();
                }
                Edit(new SetTrackVolumeCommand(tracks[0].Id, -3));
                Edit(new SetTrackPanCommand(tracks[1].Id, 20));
                Assert.Equal(before, Avatars());

                singers[1].ReplaceAvatar(PngOf(48));
                Edit(new SetTrackVolumeCommand(tracks[0].Id, -4));
                var reloaded = Avatars();
                Assert.Same(before[0], reloaded[0]);
                Assert.NotSame(before[1], reloaded[1]);
                Assert.Equal(100, reloaded[1]!.PixelSize.Width);
            } finally {
                foreach (var singer in singers) {
                    SingerManager.Inst.Singers.Remove(singer.Id);
                }
            }
        });

        // Adds singers that aren't loadable, so the test must not select them.
        static void WithFakeSingers(int count, IEnumerable<int> favorites, IEnumerable<int> recents, Action<List<FakeSinger>> test) {
            var singers = Enumerable.Range(0, count).Select(i => new FakeSinger($"Fake Singer {i:00}")).ToList();
            var manager = SingerManager.Inst;
            var prefs = Preferences.Default;
            var (oldFavorites, oldRecents) = (prefs.FavoriteSingers, prefs.RecentSingers);
            manager.SingerGroups.TryGetValue(USingerType.Classic, out var oldGroup);
            try {
                singers.ForEach(singer => manager.Singers[singer.Id] = singer);
                manager.SingerGroups[USingerType.Classic] = (oldGroup ?? new List<USinger>()).Concat(singers).ToList();
                prefs.FavoriteSingers = favorites.Select(i => singers[i].Id).ToList();
                prefs.RecentSingers = recents.Select(i => singers[i].Id).ToList();
                test(singers);
            } finally {
                singers.ForEach(singer => manager.Singers.Remove(singer.Id));
                if (oldGroup == null) {
                    manager.SingerGroups.Remove(USingerType.Classic);
                } else {
                    manager.SingerGroups[USingerType.Classic] = oldGroup;
                }
                (prefs.FavoriteSingers, prefs.RecentSingers) = (oldFavorites, oldRecents);
            }
        }

        [Fact]
        public void SingerFlyoutFiltersByType() {
            WithMainWindow(nameof(SingerFlyoutFiltersByType), window => WithSingersOfTypes(
                    new[] { USingerType.Classic, USingerType.DiffSinger, USingerType.DiffSinger }, singers => {
                Click(window, FindButtonWithText(window, "welcome.new"));
                var header = window.GetVisualDescendants().OfType<TrackHeader>().First();
                Click(window, header.FindControl<Button>("SingerButton")!);

                var flyout = window.GetVisualDescendants().OfType<SingerFlyout>().SingleOrDefault();
                AssertHasSize(flyout);
                var viewModel = Assert.IsType<SingerFlyoutViewModel>(flyout.DataContext);
                var chipsRow = flyout.FindControl<ItemsControl>("TypeChips");
                var grid = flyout.FindControl<ScrollViewer>("TileScroller");
                AssertHasSize(chipsRow);
                AssertHasSize(grid);
                // The chips are rebuilt on every click, so look them up again rather than keeping them.
                List<Button> Chips() => flyout.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.Classes.Contains("typeChip")).ToList();
                USingerType? TypeOf(Button button) => ((SingerTypeChipViewModel) button.DataContext!).Type;
                bool Lit(Button button) => button.Classes.Contains("on");

                // All-hot: the All chip and every type chip are lit.
                Assert.True(viewModel.ShowTypeFilter);
                var types = Chips().Select(TypeOf).ToList();
                Assert.Contains(null, types);
                Assert.Contains(USingerType.Classic, types);
                Assert.Contains(USingerType.DiffSinger, types);
                Assert.All(Chips(), chip => Assert.True(Lit(chip)));
                var allCount = viewModel.GridTileCount;
                var allTiles = viewModel.Tiles.Select(tile => tile.Singer).ToList();

                // One-hot: a picked type leaves only its chip lit and only its singers in the grid.
                var diffsinger = Chips().Single(chip => TypeOf(chip) == USingerType.DiffSinger);
                Click(window, diffsinger);
                Assert.Equal(USingerType.DiffSinger, viewModel.TypeFilter);
                Assert.Equal(new[] { singers[1], singers[2] },
                    viewModel.Tiles.Select(tile => tile.Singer).Where(allTiles.Contains));
                Assert.All(viewModel.Tiles, tile => Assert.Equal(USingerType.DiffSinger, tile.Singer.SingerType));
                Assert.All(Chips(), chip => Assert.Equal(TypeOf(chip) == USingerType.DiffSinger, Lit(chip)));
                // The grid shrinks to the filtered singers, while the chips row still fits beside it.
                Assert.True(viewModel.GridTileCount < allCount);
                Assert.True(chipsRow.Bounds.Width <= grid.Bounds.Width, "The filter row is cut off");
                AssertRendered(window);

                // Clicking the lit type goes back to all-hot.
                Click(window, Chips().Single(chip => TypeOf(chip) == USingerType.DiffSinger));
                Assert.Null(viewModel.TypeFilter);
                Assert.Equal(allCount, viewModel.GridTileCount);
                Assert.Equal(allTiles, viewModel.Tiles.Select(tile => tile.Singer));
                Assert.All(Chips(), chip => Assert.True(Lit(chip)));

                // The search narrows within the filter, and the All chip is a way back from a one-hot filter.
                var classic = Chips().Single(chip => TypeOf(chip) == USingerType.Classic);
                Click(window, classic);
                viewModel.SearchText = "diffsinger";
                HeadlessUi.Flush();
                Assert.DoesNotContain(singers[0], viewModel.Tiles.Select(tile => tile.Singer));
                Assert.All(viewModel.Tiles, tile => Assert.Equal(USingerType.DiffSinger, tile.Singer.SingerType));
                Click(window, Chips().Single(chip => TypeOf(chip) == null));
                Assert.Null(viewModel.TypeFilter);
                Assert.Contains(singers[1], viewModel.Tiles.Select(tile => tile.Singer));
                Assert.Contains(singers[2], viewModel.Tiles.Select(tile => tile.Singer));
                Assert.DoesNotContain(singers[0], viewModel.Tiles.Select(tile => tile.Singer));
                Assert.False(viewModel.NoMatch);
                AssertRendered(window);
            }));
        }

        [Fact]
        public void SingerFlyoutScrollsWithWheel() {
            WithMainWindow(nameof(SingerFlyoutScrollsWithWheel), window => WithFakeSingers(40, new int[0], new int[0], singers => {
                Click(window, FindButtonWithText(window, "welcome.new"));
                var header = window.GetVisualDescendants().OfType<TrackHeader>().First();
                Click(window, header.FindControl<Button>("SingerButton")!);

                var flyout = window.GetVisualDescendants().OfType<SingerFlyout>().SingleOrDefault();
                AssertHasSize(flyout);
                // The headless platform reports no screens, so set what FitToScreen would work out.
                flyout.LimitGrid(3, 4);
                HeadlessUi.Flush();

                var grid = flyout.FindControl<ScrollViewer>("TileScroller");
                AssertHasSize(grid);
                Assert.True(grid.Bounds.Width <= 4 * 180, $"The grid is {grid.Bounds.Width} wide, past its column limit");
                Assert.True(grid.Extent.Width > grid.Viewport.Width, "The grid has nothing to scroll");

                var center = grid.TranslatePoint(new Point(grid.Bounds.Width / 2, grid.Bounds.Height / 2), window);
                Assert.NotNull(center);
                window.MouseWheel(center.Value, new Vector(0, -1));
                HeadlessUi.Flush();
                Assert.True(grid.Offset.X > 0, "The wheel did not scroll the grid");
            }));
        }

        // Adds singers of the given types, one per entry, so the flyout has types to filter by.
        static void WithSingersOfTypes(IEnumerable<USingerType> types, Action<List<FakeSinger>> test) {
            var singers = types.Select((type, i) => new FakeSinger($"Fake Singer {type} {i}", type)).ToList();
            var manager = SingerManager.Inst;
            var oldGroups = types.Distinct().Select(type => {
                manager.SingerGroups.TryGetValue(type, out var group);
                return (type, group);
            }).ToList();
            try {
                singers.ForEach(singer => manager.Singers[singer.Id] = singer);
                foreach (var (type, group) in oldGroups) {
                    manager.SingerGroups[type] = (group ?? new List<USinger>())
                        .Concat(singers.Where(singer => singer.SingerType == type)).ToList();
                }
                test(singers);
            } finally {
                singers.ForEach(singer => manager.Singers.Remove(singer.Id));
                foreach (var (type, group) in oldGroups) {
                    if (group == null) {
                        manager.SingerGroups.Remove(type);
                    } else {
                        manager.SingerGroups[type] = group;
                    }
                }
            }
        }

        [Fact]
        public void SingerFlyoutSearches() {
            WithMainWindow(nameof(SingerFlyoutSearches), window => WithFakeSingers(11, new[] { 0, 1, 2 }, new[] { 5, 6, 7 }, singers => {
                singers[4].SearchTerms.Add("kasane teto");
                Click(window, FindButtonWithText(window, "welcome.new"));
                var header = window.GetVisualDescendants().OfType<TrackHeader>().First();
                Click(window, header.FindControl<Button>("SingerButton")!);

                var flyout = window.GetVisualDescendants().OfType<SingerFlyout>().SingleOrDefault();
                AssertHasSize(flyout);
                var viewModel = Assert.IsType<SingerFlyoutViewModel>(flyout.DataContext);
                var searchBox = flyout.FindControl<TextBox>("SearchBox");
                var grid = flyout.FindControl<ScrollViewer>("TileScroller");
                Assert.NotNull(searchBox);
                AssertHasSize(grid);
                // Favorites, recents, then the rest (with any real singers after the fake ones).
                Assert.Equal(new[] { 3, 6 }, viewModel.SectionStarts);
                // Typing searches right away.
                Assert.Same(searchBox, window.FocusManager?.GetFocusedElement());
                var gridSize = grid.Bounds.Size;

                window.KeyTextInput("fake singer 1");
                HeadlessUi.Flush();
                Assert.Equal(new[] { singers[10] }, viewModel.Tiles.Select(tile => tile.Singer));
                Assert.Empty(viewModel.SectionStarts);
                // Sections without matches get no divider.
                viewModel.SearchText = "FAKE SINGER 0";
                HeadlessUi.Flush();
                Assert.Equal(new[] { 0, 1, 2, 5, 6, 7, 3, 4, 8, 9 }.Select(i => singers[i]), viewModel.Tiles.Select(tile => tile.Singer));
                Assert.Equal(new[] { 3, 6 }, viewModel.SectionStarts);
                viewModel.SearchText = "fake singer 01";
                HeadlessUi.Flush();
                Assert.Equal(new[] { singers[1] }, viewModel.Tiles.Select(tile => tile.Singer));
                Assert.Empty(viewModel.SectionStarts);
                // The flyout keeps its size while searching.
                Assert.Equal(gridSize, grid.Bounds.Size);

                // Search terms from the voicebank config find the singer and show in its tip.
                viewModel.SearchText = "kasane";
                HeadlessUi.Flush();
                var tile = Assert.Single(viewModel.Tiles);
                Assert.Same(singers[4], tile.Singer);
                Assert.Contains("kasane teto", tile.ToolTipText);

                viewModel.SearchText = "no such singer";
                HeadlessUi.Flush();
                Assert.Empty(viewModel.Tiles);
                Assert.True(viewModel.NoMatch);

                // Escape clears the search before closing the flyout.
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                HeadlessUi.Flush();
                Assert.Equal(string.Empty, viewModel.SearchText);
                Assert.Equal(viewModel.GridTileCount, viewModel.Tiles.Count);
                Assert.True(flyout.IsEffectivelyVisible);
                AssertRendered(window);

                // Right-clicking a tile offers to open its location and edit its search terms,
                // and to remove it from recent singers only when it is one.
                List<object?> MenuHeaders(FakeSinger singer) {
                    var tileControl = flyout.GetVisualDescendants().OfType<Border>()
                        .First(b => b.Classes.Contains("singerTile") && (b.DataContext as SingerTileViewModel)?.Singer == singer);
                    var point = tileControl.TranslatePoint(new Point(10, 10), window)!.Value;
                    window.MouseDown(point, MouseButton.Right);
                    window.MouseUp(point, MouseButton.Right);
                    HeadlessUi.Flush();
                    var headers = window.GetVisualDescendants().OfType<MenuItem>().Select(item => item.Header).ToList();
                    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    HeadlessUi.Flush();
                    return headers;
                }
                var headers = MenuHeaders(singers[0]);
                Assert.Contains(window.FindResource("tracks.openlocation"), headers);
                Assert.Contains(window.FindResource("tracks.searchterms.edit"), headers);
                Assert.DoesNotContain(window.FindResource("tracks.removefromrecent"), headers);
                Assert.Contains(window.FindResource("tracks.removefromrecent"), MenuHeaders(singers[5]));
            }));
        }
    }
}
