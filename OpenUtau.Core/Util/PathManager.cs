using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Serilog;

namespace OpenUtau.Core {

    public class PathManager : SingletonBase<PathManager> {
        public PathManager() {
            string exePath = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
            BinaryPath = exePath;
            string rootPath = exePath;
            var chain = new List<string>();
            while (string.Equals(Path.GetFileName(rootPath), "bin", StringComparison.OrdinalIgnoreCase)
                && Directory.GetParent(rootPath) != null) {
                chain.Add(rootPath);
                rootPath = Directory.GetParent(rootPath)!.FullName;
            }
            RootPath = rootPath;
            if (OS.IsMacOS()) {
                string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                DataPath = Path.Combine(userHome, "Library", "UtauV");
                CachePath = Path.Combine(userHome, "Library", "Caches", "UtauV");
                HomePathIsAscii = true;
                try {
                    // Deletes old cache.
                    string oldCache = Path.Combine(DataPath, "Cache");
                    if (Directory.Exists(oldCache)) {
                        Directory.Delete(oldCache, true);
                    }
                } catch { }
            } else if (OS.IsLinux()) {
                string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                if (string.IsNullOrEmpty(dataHome)) {
                    dataHome = Path.Combine(userHome, ".local", "share");
                }
                DataPath = Path.Combine(dataHome, "UtauV");
                string cacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
                if (string.IsNullOrEmpty(cacheHome)) {
                    cacheHome = Path.Combine(userHome, ".cache");
                }
                CachePath = Path.Combine(cacheHome, "UtauV");
                HomePathIsAscii = true;
                AppImagePath = Environment.GetEnvironmentVariable("APPIMAGE");
                if (!string.IsNullOrEmpty(AppImagePath)) {
                    IsAppImage = string.Equals(Environment.GetEnvironmentVariable("IS_UTAUV_APPIMAGE"), "true", StringComparison.OrdinalIgnoreCase);
                } else {
                    DataPath = Path.Combine(RootPath, "Data");
                    CachePath = Path.Combine(DataPath, "Cache");
                }
            } else {
                // AppContext.BaseDirectory correctly resolves to the application's output
                // directory in both normal execution (portable/installed mode) and during
                // dotnet test, unlike Process.MainModule which points to testhost.exe
                // during tests.
                string appDir = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
                // Installed builds use the portable launcher in the bin folder,
                // while the installer marker is placed in the package root.
                IsInstalled = File.Exists(Path.Combine(appDir, "installed.txt"))
                    || File.Exists(Path.Combine(RootPath, "installed.txt"));
                if (!IsInstalled) {
                    bool packaged = !string.Equals(
                        Path.TrimEndingDirectorySeparator(RootPath), appDir, StringComparison.OrdinalIgnoreCase);
                    DataPath = packaged ? Path.Combine(RootPath, "Data") : appDir;
                    if (packaged) {
                        LegacyDataSources = chain.Append(RootPath).ToArray();
                    }
                } else {
                    string dataHome = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                    DataPath = Path.Combine(dataHome, "UtauV", "Data");
                }
                CachePath = Path.Combine(DataPath, "Cache");
                HomePathIsAscii = true;
                var etor = StringInfo.GetTextElementEnumerator(DataPath);
                while (etor.MoveNext()) {
                    string s = etor.GetTextElement();
                    if (s.Length != 1 || s[0] >= 128) {
                        HomePathIsAscii = false;
                        break;
                    }
                }
            }
        }

        public string[] LegacyDataSources { get; private set; } = Array.Empty<string>();
        public string RootPath { get; private set; }
        public string BinaryPath { get; private set; }
        public string DataPath { get; private set; }
        public string CachePath { get; private set; }
        public bool HomePathIsAscii { get; private set; }
        public bool IsInstalled { get; private set; }
        public bool IsAppImage { get; private set; }
        public string AppImagePath { get; private set; }
        public string SingersPathOld => Path.Combine(DataPath, "Content", "Singers");
        public string SingersPath => Path.Combine(DataPath, "Singers");
        public string AdditionalSingersPath => Preferences.Default.AdditionalSingerPath;
        public string AdditionalResamplersPath => Preferences.Default.AdditionalResamplerPath;
        public string SingersInstallPath => Preferences.Default.InstallToAdditionalSingersPath
            && !string.IsNullOrEmpty(Preferences.Default.AdditionalSingerPath)
                ? AdditionalSingersPath
                : SingersPath;
        public string ResamplersPath => Path.Combine(DataPath, "Resamplers");
        public string WavtoolsPath => Path.Combine(DataPath, "Wavtools");
        public string DependencyPath => Path.Combine(DataPath, "Dependencies");
        public string PluginsPath => Path.Combine(DataPath, "Plugins");
        public string DictionariesPath => Path.Combine(DataPath, "Dictionaries");
        public string TemplatesPath => Path.Combine(DataPath, "Templates");
        public string LogsPath => Path.Combine(DataPath, "Logs");
        public string LogFilePath => Path.Combine(DataPath, "Logs", "log.txt");
        // Keep small user-editable files at Documents\UtauV while all content,
        // cache and logs for an installed build live under Documents\UtauV\Data.
        // Portable builds retain their existing layout.
        public string PrefsFilePath => IsInstalled
            ? Path.Combine(Directory.GetParent(DataPath)!.FullName, "prefs.json")
            : Path.Combine(RootPath, "prefs.json");
        public string ThemesPath => Path.Combine(DataPath, "Themes");
        public string SingerThemesPath => Path.Combine(DataPath, "SingerThemes");
        public string NotePresetsFilePath => IsInstalled
            ? Path.Combine(Directory.GetParent(DataPath)!.FullName, "note-defaults.json")
            : Path.Combine(RootPath, "note-defaults.json");
        public string LegacyNotePresetsFilePath => Path.Combine(DataPath, "notepresets.json");
        public string BackupsPath => Path.Combine(DataPath, "Backups");

        public List<string> SingersPaths {
            get {
                var list = new List<string> { SingersPath };
                if (Directory.Exists(SingersPathOld)) {
                    list.Add(SingersPathOld);
                }
                if (Directory.Exists(AdditionalSingersPath)) {
                    list.Add(AdditionalSingersPath);
                }
                return list.Distinct().ToList();
            }
        }

        public List<string> ResamplersPaths {
            get {
                var list = new List<string> { ResamplersPath };
                if (Directory.Exists(AdditionalResamplersPath)) {
                    list.Add(AdditionalResamplersPath);
                }
                return list.Distinct().ToList();
            }
        }

        Regex invalid = new Regex("[\\x00-\\x1f<>:\"/\\\\|?*]|^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9]|CLOCK\\$)(\\.|$)|[\\.]$", RegexOptions.IgnoreCase);

        public string GetPartSavePath(string exportPath, string partName, int partNo) {
            var dir = Path.GetDirectoryName(exportPath);
            Directory.CreateDirectory(dir);
            var filename = Path.GetFileNameWithoutExtension(exportPath);
            var name = invalid.Replace(partName, "_");
            if (DocManager.Inst.ProjectDoc.Parts.Count(p => p is Doc.VoicePartDoc vp && vp.Name == partName) > 1) {
                name += $"_{partNo:D2}";
            }
            return Path.Combine(dir, $"{filename}_{name}.ust");
        }

        public string GetExportPath(string exportPath, Doc.TrackDoc track, Doc.ProjectDoc doc) {
            var dir = Path.GetDirectoryName(exportPath);
            Directory.CreateDirectory(dir);
            var filename = Path.GetFileNameWithoutExtension(exportPath);
            var trackName = invalid.Replace(track.TrackName, "_");
            if (doc.Tracks.Count(t => t.TrackName == track.TrackName) > 1) {
                trackName += $"_{track.TrackNo:D2}";
            }
            return Path.Combine(dir, $"{filename}_{trackName}.wav");
        }

        public IEnumerable<string> CachePaths {
            get {
                var legacy = LegacyDataSources
                    .Select(source => Path.Combine(source, "Cache"))
                    .Where(path => !string.Equals(
                        Path.TrimEndingDirectorySeparator(path),
                        Path.TrimEndingDirectorySeparator(CachePath),
                        StringComparison.OrdinalIgnoreCase)
                        && Directory.Exists(path));
                return new[] { CachePath }.Concat(legacy);
            }
        }

        public void ClearCache() {
            foreach (var cachePath in CachePaths) {
                if (!Directory.Exists(cachePath)) {
                    continue;
                }
                foreach (var file in Directory.GetFiles(cachePath)) {
                    try {
                        File.Delete(file);
                    } catch (Exception e) {
                        Log.Error(e, $"Failed to delete file {file}");
                    }
                }
                foreach (var dir in Directory.GetDirectories(cachePath)) {
                    try {
                        Directory.Delete(dir, true);
                    } catch (Exception e) {
                        Log.Error(e, $"Failed to delete dir {dir}");
                    }
                }
            }
            OpenUtau.Core.PlaybackManager.Inst.StopPlayback();
            // Drop the slot registry's cache and session: everything below is re-rendered.
            OpenUtau.Core.PlaybackManager.Inst.MixPlanner.Clear();
            OpenUtau.Core.Render.RenderEngine.ClearBlendCache();
            OpenUtau.Core.DocManager.Inst.ExecuteCmd(new OpenUtau.Core.WaveformReadyNotification());
        }

        readonly static string[] sizes = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };
        public string GetCacheSize() {
            double size = CachePaths
                .Where(Directory.Exists)
                .Sum(path => new DirectoryInfo(path).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length));
            int order = 0;
            while (size >= 1024 && order < sizes.Length - 1) {
                order++;
                size = size / 1024;
            }
            return $"{size:0.##}{sizes[order]}";
        }
    }
}
