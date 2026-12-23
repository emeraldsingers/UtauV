using System;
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
    }
}
