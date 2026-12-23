using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OpenUtau.Core;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Classic {
    [Collection(RenderSingletonCollection.Name)]
    public class SharpWavtoolLockTest {
        static RenderPhrase Phrase() {
            var project = Core.Format.Ustx.Create();
            var part = new UVoicePart { trackNo = 0, duration = 480 };
            part.notes.Add(project.CreateNote(60, 0, 480));
            project.parts.Add(part);
            return TestPhrases.Build(project, project.tracks[0], part).Single();
        }

        [Fact]
        public async Task WaitsForTheResamplerToFinishWriting() {
            var phrase = Phrase();
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
            var item = (ResamplerItem)RuntimeHelpers.GetUninitializedObject(typeof(ResamplerItem));
            item.phrase = phrase;
            item.phone = phrase.phones[0];
            item.outputFile = path;
            typeof(RenderPhone).GetField(nameof(RenderPhone.envelope))!.SetValue(item.phone, new[] {
                new Vector2(0, 0), new Vector2(5, 100), new Vector2(5, 100), new Vector2(400, 100), new Vector2(435, 0),
            });
            using var written = new ManualResetEventSlim();
            using var holding = new ManualResetEventSlim();
            var writer = Task.Factory.StartNew(() => {
                lock (Renderers.GetCacheLock(path)) {
                    using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) {
                        holding.Set();
                        written.Wait();
                        using var wav = new WaveFileWriter(stream, new WaveFormat(44100, 16, 1));
                        wav.WriteSamples(Enumerable.Repeat(0.5f, 44100).ToArray(), 0, 44100);
                    }
                }
            }, TaskCreationOptions.LongRunning);
            try {
                holding.Wait();
                var reader = Task.Factory.StartNew(() => new SharpWavtool(false)
                    .Concatenate(new List<ResamplerItem> { item }, string.Empty, new CancellationTokenSource()),
                    TaskCreationOptions.LongRunning);
                await Task.WhenAny(reader, Task.Delay(300));
                bool waited = !reader.IsCompleted;
                written.Set();
                await writer;
                var samples = await reader;
                Assert.True(waited);
                Assert.Contains(samples, s => s != 0);
            } finally {
                written.Set();
                await writer;
                File.Delete(path);
            }
        }
    }
}
