using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core {
    public class SingerManager : SingletonBase<SingerManager> {
        public Dictionary<string, USinger> Singers { get; private set; } = new Dictionary<string, USinger>();
        public Dictionary<USingerType, List<USinger>> SingerGroups { get; private set; } = new Dictionary<USingerType, List<USinger>>();

        private readonly ConcurrentQueue<USinger> reloadQueue = new ConcurrentQueue<USinger>();
        private CancellationTokenSource reloadCancellation;

        private HashSet<USinger> singersUsed = new HashSet<USinger>(ReferenceEqualityComparer.Instance);
        private readonly object singersUsedLock = new object();
        private readonly object scanLock = new object();
        private readonly ConditionalWeakTable<USinger, USinger> replacements = new ConditionalWeakTable<USinger, USinger>();

        public void Initialize() {
            SearchAllSingers();
        }

        public Task SearchAllSingersAsync() => Task.Run(SearchAllSingers);

        public void SearchAllSingers() {
            lock (scanLock) {
                SearchAllSingersLocked();
            }
        }

        void SearchAllSingersLocked() {
            Log.Information("Searching singers.");
            Directory.CreateDirectory(PathManager.Inst.SingersPath);
            var stopWatch = Stopwatch.StartNew();
            int reused = 0, loaded = 0;
            var byLocation = new Dictionary<string, USinger>(StringComparer.OrdinalIgnoreCase);
            foreach (var singer in Singers.Values) {
                if (!string.IsNullOrEmpty(singer.Location) && !byLocation.ContainsKey(singer.Location)) {
                    byLocation[singer.Location] = singer;
                }
            }

            var merged = new Dictionary<string, USinger>();

            void Consider(USinger? singer) {
                if (singer == null) {
                    return;
                }
                if (merged.ContainsKey(singer.Id)) {
                    return;
                }
                if (Singers.TryGetValue(singer.Id, out var previous) && !ReferenceEquals(previous, singer)) {
                    MarkReplaced(previous, singer);
                }
                merged[singer.Id] = singer;
            }

            bool TryReuse(string location, out USinger singer) {
                singer = null!;
                if (string.IsNullOrEmpty(location) || !byLocation.TryGetValue(location, out var existing)) {
                    return false;
                }
                if (!existing.Found || string.IsNullOrEmpty(existing.Fingerprint)) {
                    return false;
                }
                var fingerprint = VoicebankFingerprint.Compute(location);
                if (string.IsNullOrEmpty(fingerprint) ||
                    !string.Equals(fingerprint, existing.Fingerprint, StringComparison.Ordinal)) {
                    return false;
                }
                singer = existing;
                return true;
            }

            foreach (var (basePath, characterFile) in ClassicSingerLoader.FindAllSingerFiles()) {
                try {
                    var location = Path.GetDirectoryName(characterFile);
                    if (TryReuse(location!, out var existing)) {
                        Consider(existing);
                        reused++;
                        continue;
                    }
                    var singer = ClassicSingerLoader.LoadSinger(basePath, characterFile);
                    singer.Fingerprint = VoicebankFingerprint.Compute(location) ?? string.Empty;
                    Consider(singer);
                    loaded++;
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load {characterFile} info.");
                }
            }
            foreach (var vogenFile in Vogen.VogenSingerLoader.FindAllSingerFiles()) {
                try {
                    if (TryReuse(vogenFile, out var existing)) {
                        Consider(existing);
                        reused++;
                        continue;
                    }
                    var singer = Vogen.VogenSingerLoader.LoadSingerAt(vogenFile);
                    singer.Fingerprint = VoicebankFingerprint.Compute(vogenFile) ?? string.Empty;
                    Consider(singer);
                    loaded++;
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load Vogen singer {vogenFile}.");
                }
            }

Singers = merged;
            // The id is the folder path relative to its singers root, so same-named
            // folders under different roots collide and only the first one is used.
            foreach (var duplicates in merged.Values.GroupBy(s => s.Id).Where(g => g.Count() > 1)) {
                DocManager.Inst.ExecuteCmd(new WarningNotification(
                    $"singers.duplicate:{duplicates.Key}",
                    "warnings.singers.duplicate",
                    "warnings.singers.duplicate.detail",
                    duplicates.Key,
                    duplicates.First().Location,
                    string.Join("\n", duplicates.Skip(1).Select(s => s.Location))));
            }
            SingerGroups = merged.Values
                .GroupBy(s => s.SingerType)
                .ToDictionary(s => s.Key, s => s.LocalizedOrderBy(singer => singer.LocalizedName).ToList());
            stopWatch.Stop();
            Log.Information($"Search all singers: {stopWatch.Elapsed} ({reused} unchanged, {loaded} loaded)");
        }
        void MarkReplaced(USinger existing, USinger candidate) {
            if (!existing.Found || !candidate.Found ||
                string.IsNullOrEmpty(existing.Fingerprint) || string.IsNullOrEmpty(candidate.Fingerprint)) {
                return;
            }
            replacements.AddOrUpdate(existing, candidate);
        }

        public bool IsOutdated(USinger singer) {
            return singer != null && singer.Found &&
                replacements.TryGetValue(singer, out var latest) && latest != null && latest.Found;
        }

        public USinger GetReplacement(USinger singer) {
            return singer != null && replacements.TryGetValue(singer, out var latest) ? latest : null;
        }

        public USinger GetSinger(string name) {
            Log.Debug("Attach singer to track: {Name}", name);
            name = name.Replace("%VOICE%", "");
            return Singers.TryGetValue(name, out var singer) ? singer : null;
        }

        public void ScheduleReload(USinger singer) {
            reloadQueue.Enqueue(singer);
            ScheduleReload();
        }

        private void ScheduleReload() {
            var cts = Execution.WorkLanes.SwapCancellation(ref reloadCancellation);
            _ = ScheduleReloadAsync(cts.Token);
        }

        private async Task ScheduleReloadAsync(CancellationToken ct) {
            try {
                await Task.Delay(200, ct).ConfigureAwait(false);
                await Execution.AppSession.Current.Lanes.Io.RunAsync(Refresh, ct).ConfigureAwait(false);
            } catch (OperationCanceledException) {
            }
        }

        private void Refresh() {
            var singers = new HashSet<USinger>(ReferenceEqualityComparer.Instance);
            while (reloadQueue.TryDequeue(out USinger singer)) {
                singers.Add(singer);
            }
            foreach (var singer in singers) {
                Log.Information($"Reloading {singer.Id}");
                DocManager.Inst.Post(new ProgressBarNotification(0, $"Reloading {singer.Id}"));
                int retries = 5;
                while (retries > 0) {
                    retries--;
                    try {
                        singer.Reload();
                        break;
                    } catch (Exception e) {
                        if (retries == 0) {
                            Log.Error(e, $"Failed to reload {singer.Id}");
                        } else {
                            Log.Error(e, $"Retrying reload {singer.Id}");
                            Thread.Sleep(200);
                        }
                    }
                }
                Log.Information($"Reloaded {singer.Id}");
                DocManager.Inst.Post(new ProgressBarNotification(0, $"Reloaded {singer.Id}"));
                DocManager.Inst.Post(new OtoChangedNotification(external: true));
            }
        }

        //Check which singers are in use and free memory for those that are not.
        //UI thread only: it mutates the singer map the UI reads.
        public void ReleaseSingersNotInUse(Doc.ProjectDoc doc) {
            Execution.ThreadGuard.AssertUi();
            var singersInUse = new HashSet<USinger>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < doc.Tracks.Length; i++) {
                var singerId = doc.Tracks[i].SingerId;
                if (!string.IsNullOrEmpty(singerId)) {
                    var singer = GetSinger(singerId);
                    if (singer != null && singer.Found) {
                        singersInUse.Add(singer);
                    }
                }
            }
            ReleaseSingersNotInSet(singersInUse);
        }

        private void ReleaseSingersNotInSet(HashSet<USinger> singersInUse) {
            List<USinger> unused;
            lock (singersUsedLock) {
                unused = singersUsed
                    .Where(singer => !singersInUse.Contains(singer) && singer.HoldsMemory)
                    .ToList();
                singersUsed = singersInUse;
            }
            foreach (var singer in unused) {
                Log.Information($"Releasing memory for singer not in use: {singer.Id} ({RuntimeHelpers.GetHashCode(singer)})");
                singer.FreeMemory();
            }
        }

        public void MarkSingerUsed(USinger? singer) {
            if (singer == null) {
                return;
            }
            lock (singersUsedLock) {
                singersUsed.Add(singer);
            }
        }
    }
}
