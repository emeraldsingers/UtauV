#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Serilog;

namespace OpenUtau.Core {
    public class YamlWatcher : IDisposable {
        const int DebounceMs = 300;

        static readonly ConcurrentDictionary<string, YamlWatcher> phonemizerFiles =
            new ConcurrentDictionary<string, YamlWatcher>(StringComparer.OrdinalIgnoreCase);

        private readonly string target;
        private readonly FileSystemWatcher watcher;
        private readonly Timer timer;
        private readonly Action onChanged;
        private readonly Action? onFailed;

        public YamlWatcher(string root, string relativePath, Action onChanged, Action? onFailed = null) {
            this.onChanged = onChanged;
            this.onFailed = onFailed;
            target = GetTarget(root, relativePath);
            timer = new Timer(_ => OnQuiet());
            watcher = new FileSystemWatcher(Path.GetFullPath(root), "*.yaml") {
                IncludeSubdirectories = !Path.HasExtension(relativePath),
            };
            watcher.Changed += OnFileChanged;
            watcher.Created += OnFileChanged;
            watcher.Deleted += OnFileChanged;
            watcher.Renamed += OnFileRenamed;
            watcher.Error += OnError;
            watcher.EnableRaisingEvents = true;
        }

        public static void RefreshPhonemizersOnChange(string? root, string relativePath) {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) {
                return;
            }
            string key = GetTarget(root, relativePath);
            if (phonemizerFiles.ContainsKey(key)) {
                return;
            }
            try {
                var created = new YamlWatcher(root, relativePath,
                    () => DocManager.Inst.Post(new SingersRefreshedNotification()),
                    () => {
                        if (phonemizerFiles.TryRemove(key, out var failed)) {
                            failed.Dispose();
                        }
                    });
                if (!phonemizerFiles.TryAdd(key, created)) {
                    created.Dispose();
                }
            } catch (Exception e) {
                Log.Error(e, $"Failed to watch \"{key}\"");
            }
        }

        private static string GetTarget(string root, string relativePath) {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, relativePath)));
        }

        private bool IsTarget(string path) {
            return path.StartsWith(target, StringComparison.OrdinalIgnoreCase)
                && (path.Length == target.Length || path[target.Length] == Path.DirectorySeparatorChar);
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e) {
            if (IsTarget(e.FullPath)) {
                Restart();
            }
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e) {
            if (IsTarget(e.FullPath) || IsTarget(e.OldFullPath)) {
                Restart();
            }
        }

        private void Restart() {
            try {
                timer.Change(DebounceMs, Timeout.Infinite);
            } catch (ObjectDisposedException) {
            }
        }

        private void OnQuiet() {
            Log.Information($"YAML \"{target}\" changed");
            try {
                onChanged();
            } catch (Exception e) {
                Log.Error(e, $"Failed to handle a change of \"{target}\"");
            }
        }

        private void OnError(object sender, ErrorEventArgs e) {
            Log.Warning(e.GetException(), $"YAML watcher error for \"{target}\"");
            if (e.GetException() is not InternalBufferOverflowException) {
                onFailed?.Invoke();
            }
        }

        public void Dispose() {
            watcher.Dispose();
            timer.Dispose();
        }
    }
}
