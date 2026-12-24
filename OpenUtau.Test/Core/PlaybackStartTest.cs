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
            public void Init(ISampleProvider sampleProvider) { }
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
    }
}
