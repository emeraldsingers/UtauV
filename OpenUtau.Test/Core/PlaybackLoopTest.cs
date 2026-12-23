using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;
using OpenUtau.Audio;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class PlaybackLoopTest {
        class PumpedOutput : IAudioOutput {
            ISampleProvider? source;
            long frames;
            public PlaybackState PlaybackState { get; private set; } = PlaybackState.Stopped;
            public int DeviceNumber => 0;
#pragma warning disable CS0067
            public event EventHandler? DevicesChanged;
#pragma warning restore CS0067
            public void SelectDevice(Guid guid, int deviceNumber) { }
            public List<AudioOutputDevice> GetOutputDevices() => new();
            public void Init(ISampleProvider sampleProvider) {
                source = sampleProvider;
                frames = 0;
            }
            public void Play() => PlaybackState = PlaybackState.Playing;
            public void Pause() => PlaybackState = PlaybackState.Paused;
            public void Stop() => PlaybackState = PlaybackState.Stopped;
            public long GetPosition() => frames * sizeof(float);
            public void Pump(int ms) {
                if (PlaybackState != PlaybackState.Playing || source == null) {
                    return;
                }
                var buffer = new float[44100 * ms / 1000 * 2];
                int read = source.Read(buffer, 0, buffer.Length);
                frames += read / 2;
                if (read == 0) {
                    PlaybackState = PlaybackState.Stopped;
                }
            }
        }

        static void WaitForStart() {
            var watch = Stopwatch.StartNew();
            while (PlaybackManager.Inst.StartingToPlay && watch.ElapsedMilliseconds < 10000) {
                Thread.Sleep(1);
            }
            Assert.False(PlaybackManager.Inst.StartingToPlay);
        }

        static (int wraps, int maxTick) Run(PumpedOutput output, int ms, Action<int>? onStep = null) {
            int wraps = 0;
            int maxTick = 0;
            int previous = DocManager.Inst.playPosTick;
            for (int t = 0; t < ms && PlaybackManager.Inst.PlayingMaster; t += 20) {
                WaitForStart();
                output.Pump(20);
                PlaybackManager.Inst.UpdatePlayPos();
                int tick = DocManager.Inst.playPosTick;
                if (tick < previous - 100) {
                    wraps++;
                }
                previous = tick;
                maxTick = Math.Max(maxTick, tick);
                onStep?.Invoke(wraps);
            }
            return (wraps, maxTick);
        }

        static void WithLoopedProject(Action<PumpedOutput> test) {
            var playback = PlaybackManager.Inst;
            var previousOutput = playback.AudioOutput;
            bool preRender = Preferences.Default.PreRender;
            var output = new PumpedOutput();
            try {
                Preferences.Default.PreRender = false;
                var project = Format.Ustx.Create();
                project.tempos[0].bpm = 240;
                project.parts.Add(new UVoicePart { name = "part", trackNo = 0, position = 0, duration = 1920 });
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(project)));
                DocManager.Inst.ExecuteCmd(new SetPlayPosTickNotification(0));
                playback.AudioOutput = output;
                playback.LoopPlayback = true;
                playback.PlayOrPause();
                test(output);
            } finally {
                playback.LoopPlayback = false;
                playback.StopPlayback();
                playback.AudioOutput = previousOutput;
                Preferences.Default.PreRender = preRender;
                DocManager.Inst.ExecuteCmd(new LoadProjectNotification(MutableProjectBridge.FromMutable(Format.Ustx.Create())));
            }
        }

        [Fact]
        public void WholeProjectLoopKeepsWrapping() => WithLoopedProject(output => {
            var (wraps, maxTick) = Run(output, 5000);
            Assert.True(wraps >= 3, $"wrapped {wraps} times");
            Assert.True(maxTick <= DocManager.Inst.ProjectDoc.EndTick, $"reached tick {maxTick}");
        });

        [Fact]
        public void TurningTheLoopOffStopsAtTheProjectEnd() => WithLoopedProject(output => {
            Run(output, 10000, wraps => {
                if (wraps >= 1) {
                    PlaybackManager.Inst.LoopPlayback = false;
                }
            });
            Assert.False(PlaybackManager.Inst.PlayingMaster);
        });
    }
}
