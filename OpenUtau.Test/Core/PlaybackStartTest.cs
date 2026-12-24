using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;
using OpenUtau.Audio;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class PlaybackStartTest {
        class SilentOutput : IAudioOutput {
            public PlaybackState PlaybackState { get; private set; } = PlaybackState.Stopped;
            public int DeviceNumber => 0;
#pragma warning disable CS0067
            public event EventHandler? DevicesChanged;
#pragma warning restore CS0067
            public void SelectDevice(Guid guid, int deviceNumber) { }
            public List<AudioOutputDevice> GetOutputDevices() => new();
            public int Inits;
            public void Init(ISampleProvider sampleProvider) => Inits++;
            public void Play() => PlaybackState = PlaybackState.Playing;
            public void Pause() => PlaybackState = PlaybackState.Paused;
            public void Stop() => PlaybackState = PlaybackState.Stopped;
            public long GetPosition() => 0;
        }

        static bool WaitUntil(Func<bool> condition, int timeoutMs) {
            var watch = Stopwatch.StartNew();
            while (!condition()) {
                if (watch.ElapsedMilliseconds > timeoutMs) {
                    return false;
                }
                Thread.Sleep(1);
            }
            return true;
        }

        static void WithProject(Action<SilentOutput> test) {
            var playback = PlaybackManager.Inst;
            var previousOutput = playback.AudioOutput;
            bool preRender = Preferences.Default.PreRender;
            var output = new SilentOutput();
            try {
                Preferences.Default.PreRender = true;
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Format.Ustx.Create())));
                playback.AudioOutput = output;
                test(output);
            } finally {
                playback.StopPlayback();
                playback.AudioOutput = previousOutput;
                Preferences.Default.PreRender = preRender;
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Format.Ustx.Create())));
            }
        }

        [Fact]
        public void APreRenderScheduledWhileStartingDoesNotCancelPlay() => WithProject(output => {
            var playback = PlaybackManager.Inst;
            for (int i = 0; i < 30; i++) {
                playback.PlayOrPause();
                DocManager.Inst.ExecuteCmd(new PreRenderNotification());
                Assert.True(WaitUntil(() => !playback.StartingToPlay, 30000), $"attempt {i} never started");
                Assert.Equal(PlaybackState.Playing, output.PlaybackState);
                playback.StopPlayback();
            }
        });

        [Fact]
        public void StopWhileStartingKeepsSilence() => WithProject(output => {
            var playback = PlaybackManager.Inst;
            Preferences.Default.PreRender = false;
            for (int i = 0; i < 5; i++) {
                playback.PlayOrPause();
                playback.StopPlayback();
                Assert.False(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 300), $"attempt {i} started after Stop");
            }
        });

        [Fact]
        public void APhraseThatNoLongerExistsDoesNotHoldPlayback() {
            var planner = new MixPlanner();
            var (voice, wave) = (Guid.NewGuid(), Guid.NewGuid());
            planner.BeginSession(new[] {
                new MixPlanner.SlotSpec(voice, 0, 42, 0, 100, 1),
                new MixPlanner.SlotSpec(wave, 1, 0, 0, 100, 1),
            });
            Assert.False(planner.GetTrackSource(0).IsReady(0, 4410));
            var doc = MutableProjectBridge.FromMutable(Format.Ustx.Create());
            CancellationTokenSource? cancellation = null;
            new Render.RenderEngine(doc).PreRenderProject(ref cancellation!, planner);
            Assert.True(WaitUntil(() => planner.GetTrackSource(0).IsReady(0, 4410), 5000), "Playback would wait for ever");
            Assert.False(planner.GetTrackSource(1).IsReady(0, 4410));
            var pcm = new float[4410];
            Array.Fill(pcm, 0.25f);
            planner.RegisterPcm(voice, 42, 0, 100, 1, pcm);
            var buffer = new float[4410];
            planner.GetTrackSource(0).Mix(0, buffer, 0, buffer.Length);
            Assert.Equal(0.25f, buffer[100]);
        }

        class NotificationLog : ICmdSubscriber {
            public readonly System.Collections.Concurrent.ConcurrentQueue<UCommand> Commands = new();
            public void OnNext(UCommand cmd, bool isUndo) => Commands.Enqueue(cmd);
        }

        static void WithLog(Action<NotificationLog> test) {
            var log = new NotificationLog();
            DocManager.Inst.AddSubscriber(log);
            try {
                test(log);
            } finally {
                DocManager.Inst.RemoveSubscriber(log);
            }
        }

        [Fact]
        public void AFaultOfASupersededPassStaysQuiet() => WithLog(log => {
            var handle = typeof(Render.RenderEngine).GetMethod("HandleRenderFaultAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            void Fault(bool superseded) => ((Task)handle.Invoke(null, new object[] {
                Task.FromException(new InvalidOperationException("fault")), new CancellationToken(superseded),
            })!).Wait(5000);
            Fault(superseded: true);
            Assert.DoesNotContain(log.Commands, c => c is ErrorMessageNotification);
            Fault(superseded: false);
            Assert.Contains(log.Commands, c => c is ErrorMessageNotification);
        });

        static void WithStalePhonemes(Action<ProjectDoc, WorkGraph.PartPhonemeState, string> test) {
            var workGraph = Execution.AppSession.Current.WorkGraph;
            bool background = workGraph.BackgroundDocWorkerEnabled;
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".wav");
            var project = Format.Ustx.Create();
            project.parts.Add(new Ustx.UVoicePart { trackNo = 0, Duration = 480 });
            var doc = MutableProjectBridge.FromMutable(project);
            try {
                workGraph.BackgroundDocWorkerEnabled = true;
                var state = workGraph.GetOrCreatePartState(doc.Parts[0].Id);
                state.NotesTimestamp = 1;
                test(doc, state, path);
            } finally {
                workGraph.BackgroundDocWorkerEnabled = background;
                workGraph.ClearAll();
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void ExportWaitsForPhonemizers() => WithStalePhonemes((doc, state, path) => {
            var export = Task.Run(() => PlaybackManager.Inst.RenderMixdown(doc, path));
            Assert.False(export.Wait(500), "Exported without the part that is being phonemized");
            state.PhonemesTimestamp = 1;
            Assert.True(export.Wait(10000));
            Assert.True(System.IO.File.Exists(path));
        });

        [Fact]
        public void ACancelledExportWritesNothingAndReportsNoError() => WithStalePhonemes((doc, state, path) => WithLog(log => {
            var export = Task.Run(() => PlaybackManager.Inst.RenderMixdown(doc, path));
            Assert.False(export.Wait(200));
            PlaybackManager.Inst.CancelAllRenders();
            Assert.True(export.Wait(10000));
            Assert.False(System.IO.File.Exists(path));
            Assert.DoesNotContain(log.Commands, c => c is ErrorMessageNotification);
            Assert.Contains(log.Commands, c => c is ProgressBarNotification { Info: "Export cancelled." });
        }));

        static void WithOutput(Action<SilentOutput> test) {
            var playback = PlaybackManager.Inst;
            var previousOutput = playback.AudioOutput;
            var output = new SilentOutput();
            try {
                playback.AudioOutput = output;
                test(output);
            } finally {
                playback.StopPlayback();
                playback.AudioOutput = previousOutput;
            }
        }

        [Fact]
        public void PlayWaitsForPhonemizers() => WithOutput(output => WithStalePhonemes((doc, state, path) => {
            PlaybackManager.Inst.Play(doc, 0);
            Assert.False(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 500), "Played without the part that is being phonemized");
            state.PhonemesTimestamp = 1;
            Assert.True(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 10000));
        }));

        [Fact]
        public void PlayDoesNotWaitForPartsOutsideItsRange() => WithOutput(output => WithStalePhonemes((doc, state, path) => {
            PlaybackManager.Inst.Play(doc, 960, 1920);
            Assert.True(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 10000));
        }));

        [Fact]
        public void PausingWhilePlayWaitsLetsItStartAgain() => WithOutput(output => WithStalePhonemes((doc, state, path) => {
            PlaybackManager.Inst.Play(doc, 240);
            PlaybackManager.Inst.PausePlayback();
            Assert.Equal(240, PlaybackManager.Inst.StartTick);
            state.PhonemesTimestamp = 1;
            Assert.False(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 500), "Started after a pause");
            PlaybackManager.Inst.Play(doc, 0);
            Assert.True(WaitUntil(() => !PlaybackManager.Inst.StartingToPlay && output.Inits > 0, 10000), "Resumed a playback that never started");
        }));

        [Fact]
        public void PlayUsesTheEditsMadeWhileItWaits() => WithOutput(output => {
            var workGraph = Execution.AppSession.Current.WorkGraph;
            bool background = workGraph.BackgroundDocWorkerEnabled;
            var project = Format.Ustx.Create();
            project.parts.Add(new Ustx.UVoicePart { trackNo = 0, Duration = 480 });
            var playback = PlaybackManager.Inst;
            try {
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
                playback.AudioOutput = output;
                workGraph.BackgroundDocWorkerEnabled = true;
                var part = DocManager.Inst.ProjectDoc.Parts[0];
                var state = workGraph.GetOrCreatePartState(part.Id);
                state.NotesTimestamp = state.PhonemesTimestamp + 1;
                playback.PlayOrPause(240);
                Assert.False(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 200));
                DocManager.Inst.ExecuteDocEdit(d => ProjectDocReducers.ResizePart(
                    ProjectDocReducers.SetTempo(d, 0, 60), part.Id, 1920));
                int end = DocManager.Inst.ProjectDoc.EndTick;
                Assert.True(end > 480);
                state.PhonemesTimestamp = state.NotesTimestamp;
                Assert.True(WaitUntil(() => output.PlaybackState == PlaybackState.Playing, 10000));
                Assert.Equal(240, playback.StartTick);
                Assert.Equal(end, typeof(PlaybackManager).GetField("playbackEndTick",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(playback));
            } finally {
                playback.StopPlayback();
                workGraph.BackgroundDocWorkerEnabled = background;
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Format.Ustx.Create())));
            }
        });
    }
}
