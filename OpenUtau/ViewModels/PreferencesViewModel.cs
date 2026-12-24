using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using static ReactiveUI.Primitives.SubscribeExtensions;
using System.Text.RegularExpressions;
using OpenUtau.Audio;
using OpenUtau.Classic;
using OpenUtau.Core;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using ReactiveUI.Primitives;
using OpenUtau.Core.Render;
using OpenUtau.Colors;
using ReactiveUI.Primitives.Concurrency;
using Serilog;

namespace OpenUtau.App.ViewModels {
    public class LyricsHelperOption {
        public readonly Type klass;
        public LyricsHelperOption(Type klass) {
            this.klass = klass;
        }
        public override string ToString() {
            return klass.Name;
        }
    }

    public partial class OnnxWorkloadRowViewModel : ViewModelBase {
        private readonly string? displayNameKey;
        private readonly string fallbackName;
        private readonly bool defaultToCpu;
        private readonly Func<string, IReadOnlyList<GpuInfo>> getDevicesForRunner;
        private readonly OnnxWorkloadRowViewModel? defaultRow;
        private readonly Action? onChanged;

        private string savedRunner;
        private int savedDeviceId;
        private bool isSyncing;

        public bool IsDefault { get; }
        public string? WorkloadId { get; }
        public IReadOnlyList<string> RunnerOptions { get; }

        [Reactive] public partial string DisplayName { get; set; }
        [Reactive] public partial string ToggleTooltip { get; set; }
        [Reactive] public partial bool IsOverrideEnabled { get; set; }
        [Reactive] public partial string SelectedRunner { get; set; }
        [Reactive] public partial IReadOnlyList<GpuInfo> DeviceOptions { get; set; }
        [Reactive] public partial GpuInfo? SelectedDevice { get; set; }

        public bool IsControlsEnabled => IsDefault || IsOverrideEnabled;
        public bool IsDeviceSelectable =>
            IsControlsEnabled
            && Onnx.BackendSupportsDeviceSelection(SelectedRunner)
            && DeviceOptions.Count > 0;
        public string? SelectedDeviceTooltip => SelectedDevice?.ToString();

        private OnnxWorkloadRowViewModel(
            bool isDefault,
            string? workloadId,
            string? displayNameKey,
            string fallbackName,
            bool defaultToCpu,
            IReadOnlyList<string> runnerOptions,
            Func<string, IReadOnlyList<GpuInfo>> getDevicesForRunner,
            OnnxWorkloadRowViewModel? defaultRow,
            Action? onChanged) {
            IsDefault = isDefault;
            WorkloadId = workloadId;
            this.displayNameKey = displayNameKey;
            this.fallbackName = fallbackName;
            this.defaultToCpu = defaultToCpu;
            RunnerOptions = runnerOptions;
            this.getDevicesForRunner = getDevicesForRunner;
            this.defaultRow = defaultRow;
            this.onChanged = onChanged;

            DisplayName = ResolveLocalizedName();
            ToggleTooltip = ResolveToggleTooltip();
            DeviceOptions = Array.Empty<GpuInfo>();
            SelectedRunner = runnerOptions.Count > 0 ? runnerOptions[0] : Onnx.CpuRunner;

            isSyncing = true;
            if (isDefault) {
                string initialRunner = string.IsNullOrEmpty(Preferences.Default.OnnxRunner)
                    ? SelectedRunner
                    : Preferences.Default.OnnxRunner;
                if (!runnerOptions.Contains(initialRunner)) {
                    initialRunner = SelectedRunner;
                }
                savedRunner = initialRunner;
                savedDeviceId = Preferences.Default.OnnxGpu;
                SelectedRunner = savedRunner;
                RefreshDevices(savedRunner, savedDeviceId);
            } else {
                var workloads = Preferences.Default.OnnxWorkloads;
                if (workloadId != null && workloads != null && workloads.TryGetValue(workloadId, out var existing) && existing != null) {
                    savedRunner = !string.IsNullOrEmpty(existing.Runner)
                        ? existing.Runner
                        : (defaultToCpu ? Onnx.CpuRunner : defaultRow!.SelectedRunner);
                    savedDeviceId = existing.DeviceId;
                    IsOverrideEnabled = existing.Enabled;
                    if (existing.Enabled) {
                        ShowSavedTarget();
                    } else {
                        ApplyOffState(defaultRow!);
                    }
                } else {
                    savedRunner = defaultToCpu ? Onnx.CpuRunner : defaultRow!.SelectedRunner;
                    savedDeviceId = defaultToCpu ? 0 : (defaultRow!.SelectedDevice?.deviceId ?? 0);
                    IsOverrideEnabled = false;
                    ApplyOffState(defaultRow!);
                }
            }
            isSyncing = false;

            this.WhenAnyValue(vm => vm.IsOverrideEnabled)
                .Skip(1)
                .Subscribe(enabled => {
                    if (isSyncing || IsDefault || WorkloadId == null || this.defaultRow == null) {
                        return;
                    }
                    if (enabled) {
                        bool hasSaved = Preferences.Default.OnnxWorkloads != null
                            && Preferences.Default.OnnxWorkloads.ContainsKey(WorkloadId);
                        if (!hasSaved && !this.defaultToCpu) {
                            savedRunner = this.defaultRow.SelectedRunner;
                            savedDeviceId = this.defaultRow.SelectedDevice?.deviceId ?? 0;
                        }
                        isSyncing = true;
                        ShowSavedTarget();
                        if (SelectedDevice != null) {
                            savedDeviceId = SelectedDevice.deviceId;
                        }
                        isSyncing = false;
                        Persist();
                    } else {
                        Persist();
                        ApplyOffState(this.defaultRow);
                    }
                    NotifyControlStateChanged();
                    this.onChanged?.Invoke();
                });

            this.WhenAnyValue(vm => vm.SelectedRunner)
                .Skip(1)
                .Subscribe(runner => {
                    if (isSyncing || string.IsNullOrEmpty(runner)) {
                        return;
                    }
                    savedRunner = runner;
                    isSyncing = true;
                    RefreshDevices(runner, savedDeviceId);
                    if (SelectedDevice != null) {
                        savedDeviceId = SelectedDevice.deviceId;
                    }
                    isSyncing = false;
                    NotifyControlStateChanged();
                    Persist();
                    this.onChanged?.Invoke();
                });

            this.WhenAnyValue(vm => vm.SelectedDevice)
                .Skip(1)
                .Subscribe(device => {
                    this.RaisePropertyChanged(nameof(SelectedDeviceTooltip));
                    if (isSyncing || device == null) {
                        return;
                    }
                    savedDeviceId = device.deviceId;
                    Persist();
                    this.onChanged?.Invoke();
                });
        }

        public static OnnxWorkloadRowViewModel CreateDefault(
            IReadOnlyList<string> runnerOptions,
            Func<string, IReadOnlyList<GpuInfo>> getDevicesForRunner,
            Action? onChanged) {
            return new OnnxWorkloadRowViewModel(
                isDefault: true,
                workloadId: null,
                displayNameKey: "prefs.rendering.onnx.default",
                fallbackName: "Default",
                defaultToCpu: false,
                runnerOptions: runnerOptions,
                getDevicesForRunner: getDevicesForRunner,
                defaultRow: null,
                onChanged: onChanged);
        }

        public static OnnxWorkloadRowViewModel CreateWorkload(
            OnnxWorkloadDescriptor descriptor,
            IReadOnlyList<string> runnerOptions,
            Func<string, IReadOnlyList<GpuInfo>> getDevicesForRunner,
            OnnxWorkloadRowViewModel defaultRow,
            Action? onChanged) {
            return new OnnxWorkloadRowViewModel(
                isDefault: false,
                workloadId: descriptor.Id,
                displayNameKey: descriptor.DisplayNameKey,
                fallbackName: descriptor.FallbackName,
                defaultToCpu: descriptor.DefaultToCpu,
                runnerOptions: runnerOptions,
                getDevicesForRunner: getDevicesForRunner,
                defaultRow: defaultRow,
                onChanged: onChanged);
        }

        public void SyncFromDefault(OnnxWorkloadRowViewModel source) {
            if (IsDefault || IsOverrideEnabled || defaultToCpu) {
                return;
            }
            ApplyOffState(source);
        }

        /// <summary>Shows the saved override. A saved runner that isn't available now shows as CPU, which is
        /// what it runs on, and stays saved until the user picks another one.</summary>
        private void ShowSavedTarget() {
            SelectedRunner = RunnerOptions.Contains(savedRunner) ? savedRunner : Onnx.CpuRunner;
            RefreshDevices(SelectedRunner, savedDeviceId);
        }

        private void ApplyOffState(OnnxWorkloadRowViewModel source) {
            bool prevSyncing = isSyncing;
            isSyncing = true;
            if (defaultToCpu) {
                SelectedRunner = Onnx.CpuRunner;
                RefreshDevices(Onnx.CpuRunner, 0);
            } else {
                SelectedRunner = source.SelectedRunner;
                RefreshDevices(source.SelectedRunner, source.SelectedDevice?.deviceId ?? 0);
            }
            isSyncing = prevSyncing;
            NotifyControlStateChanged();
        }

        public void RefreshLocalizedText() {
            DisplayName = ResolveLocalizedName();
            ToggleTooltip = ResolveToggleTooltip();
        }

        private string ResolveLocalizedName() {
            if (!string.IsNullOrEmpty(displayNameKey)
                && ThemeManager.TryGetString(displayNameKey, out var localized)
                && !string.IsNullOrEmpty(localized)) {
                return localized;
            }
            return fallbackName;
        }

        private string ResolveToggleTooltip() {
            string key = defaultToCpu
                ? "prefs.rendering.onnx.defaultcpu.tip"
                : "prefs.rendering.onnx.override.tip";
            if (ThemeManager.TryGetString(key, out var localized) && !string.IsNullOrEmpty(localized)) {
                return localized;
            }
            return defaultToCpu
                ? "Defaults to CPU when off. Turn on to override."
                : "Override Default backend and device";
        }

        private void RefreshDevices(string runner, int preferredDeviceId) {
            if (!Onnx.BackendSupportsDeviceSelection(runner)) {
                DeviceOptions = Array.Empty<GpuInfo>();
                SelectedDevice = null;
                return;
            }
            var devices = getDevicesForRunner(runner);
            DeviceOptions = devices;
            SelectedDevice = devices.Count > 0
                ? devices.FirstOrDefault(d => d.deviceId == preferredDeviceId) ?? devices[0]
                : null;
        }

        private void NotifyControlStateChanged() {
            this.RaisePropertyChanged(nameof(IsControlsEnabled));
            this.RaisePropertyChanged(nameof(IsDeviceSelectable));
            this.RaisePropertyChanged(nameof(SelectedDeviceTooltip));
        }

        private void Persist() {
            if (IsDefault) {
                Preferences.Default.OnnxRunner = savedRunner;
                Preferences.Default.OnnxGpu = savedDeviceId;
            } else if (WorkloadId != null) {
                Preferences.Default.SetOnnxWorkload(WorkloadId, new Preferences.OnnxWorkloadConfig {
                    Enabled = IsOverrideEnabled,
                    Runner = savedRunner,
                    DeviceId = savedDeviceId,
                });
            }
            Preferences.Save();
        }
    }

    public partial class PreferencesViewModel : ViewModelBase, IDisposable {
        // General
        private CultureInfo? language;
        private CultureInfo? sortingOrder;

        public List<CultureInfo>? Languages { get; }
        public CultureInfo? Language {
            get => language;
            set => this.RaiseAndSetIfChanged(ref language, value);
        }
        public List<CultureInfo>? SortingOrders { get; }
        public CultureInfo? SortingOrder {
            get => sortingOrder;
            set => this.RaiseAndSetIfChanged(ref sortingOrder, value);
        }
        // Release channel index: 0 = stable, 1 = beta, 2 = alpha.
        [Reactive] public partial int Channel { get; set; }
        [Reactive] public partial bool PlaySineWhenNoSinger { get; set; }

        // Playback
        private List<AudioOutputDevice>? audioOutputDevices;
        private AudioOutputDevice? audioOutputDevice;

        public List<AudioOutputDevice>? AudioOutputDevices {
            get => audioOutputDevices;
            set => this.RaiseAndSetIfChanged(ref audioOutputDevices, value);
        }
        public AudioOutputDevice? AudioOutputDevice {
            get => audioOutputDevice;
            set => this.RaiseAndSetIfChanged(ref audioOutputDevice, value);
        }
        [Reactive] public partial bool UseSystemDefaultDevice { get; set; }
        [Reactive] public partial uint AudioBackEnd { get; set; }
        [Reactive] public partial int LockStartTime { get; set; }
        [Reactive] public partial int PlaybackAutoScroll { get; set; }
        [Reactive] public partial double PlaybackVerticalFollowMargin { get; set; }
        [Reactive] public partial double PlaybackVerticalFollowDamping { get; set; }
        [Reactive] public partial double PlaybackHighlightFadeInPerSecond { get; set; }
        [Reactive] public partial double PlaybackHighlightFadeOutPerSecond { get; set; }
        [Reactive] public partial double PlaybackNoteBounceHeight { get; set; }
        [Reactive] public partial double PlaybackNoteBounceDuration { get; set; }
        [Reactive] public partial double PlayPosMarkerMargin { get; set; }
        [Reactive] public partial int MetronomeVolume { get; set; }
        [Reactive] public partial int MetronomeHighFrequency { get; set; }
        [Reactive] public partial int MetronomeLowFrequency { get; set; }

        // Paths
        public string SingerPath => PathManager.Inst.SingersPath;
public string AdditionalSingersPath => PathManager.Inst.AdditionalSingersPath;
        public string AdditionalResamplersPath => PathManager.Inst.AdditionalResamplersPath;
        [Reactive] public partial bool InstallToAdditionalSingersPath { get; set; }
        [Reactive] public partial bool LoadDeepFolders { get; set; }

        // Editing
        public List<LyricsHelperOption> LyricsHelpers { get; } =
            ActiveLyricsHelper.Inst.Available
                .Select(klass => new LyricsHelperOption(klass))
                .ToList();
        [Reactive] public partial LyricsHelperOption? LyricsHelper { get; set; }
        [Reactive] public partial bool LyricsHelperBrackets { get; set; }
        [Reactive] public partial bool PenPlusDefault { get; set; }
        [Reactive] public partial bool ExtendEndingPhonemes { get; set; }
        [Reactive] public partial bool RenderStatusInTrackBar { get; set; }

        // Render
        [Reactive] public partial bool PreRender { get; set; }
        [Reactive] public partial int NumRenderThreads { get; set; }
        public int LogicalCoreCount {
            get => Environment.ProcessorCount;
        }
        public bool HighThreads => highThreads.Value;
        public int SafeMaxThreadCount {
            get => Math.Min(8, LogicalCoreCount / 2);
        }
        [Reactive] public partial bool SkipRenderingMutedTracks { get; set; }
        [Reactive] public partial bool ClearCacheOnQuit { get; set; }
        /// <summary>An ONNX setting changed since the app started. Static, so the notice survives reopening the dialog.</summary>
        public static bool OnnxRestartPending { get; set; }
        public List<OnnxWorkloadRowViewModel> OnnxWorkloadRows { get; }
        [Reactive] public partial bool OnnxSettingsChanged { get; set; }

        public List<string> MergePhrasesSecs { get; } = new List<string> { "Auto", "2.5", "5", "7.5", "10" };
        [Reactive] public partial int MergePhrasesSecIndex { get; set; }

        // GAME backend (onnx / ggml)
        public List<string> GameBackendOptions { get; } = new() { "ONNX", "GGML" };
        [Reactive] public partial string GameBackend { get; set; }

        // Appearance
        [Reactive] public partial string ThemeName { get; set; }

        /// <summary>
        /// The dark palette added from upstream was first shipped as "Midnight" and is now
        /// "Dark_New"; map it so a saved preference and the theme combo keep agreeing.
        /// Its light counterpart was dropped as a near-copy of Light, so "Daylight"
        /// resolves there.
        /// </summary>
        static string NormalizeThemeName(string themeName) => themeName switch {
            "Midnight" => "Dark_New",
            "Daylight" => "Light",
            _ => themeName,
        };
        [Reactive] public partial double UiScale { get; set; }
        [Reactive] public partial string UiFontPath { get; set; }
        [Reactive] public partial string BackgroundImagePath { get; set; }
        [Reactive] public partial double BackgroundImageOpacity { get; set; }
        [Reactive] public partial string UiFontFamily { get; set; }
        [Reactive] public partial bool UseUiFontForNotes { get; set; }
        [Reactive] public partial string NoteFontFamily { get; set; }
        public List<string> UiFontFamilies { get; private set; } = new();
        [Reactive] public partial double ButtonCornerRadius { get; set; }
        [Reactive] public partial double NoteCornerRadius { get; set; }
        [Reactive] public partial double NoteOpacity { get; set; }
        [Reactive] public partial double NoteHighlightThickness { get; set; }
        [Reactive] public partial double UiCornerRadius { get; set; }
        [Reactive] public partial int DegreeStyle { get; set; }
        [Reactive] public partial bool UseTrackColor { get; set; }
        [Reactive] public partial bool UseTrackColorInPianoRoll { get; set; }
        [Reactive] public partial double TrackColorOpacity { get; set; }
        [Reactive] public partial bool UseCustomSingerTheme { get; set; }
        [Reactive] public partial bool ShowPortrait { get; set; }
        [Reactive] public partial bool ShowIcon { get; set; }
        [Reactive] public partial bool LipSyncEnabled { get; set; }
        [Reactive] public partial bool LipSyncInterpolation { get; set; }
        [Reactive] public partial bool ShowGhostNotes { get; set; }
        [Reactive] public partial bool NoteHoverGlow { get; set; }
[Reactive] public partial bool UseSingerFlyout { get; set; }
        [Reactive] public partial bool DiffSingerBarStyle { get; set; }
        [Reactive] public partial bool PitchEditMode { get; set; }
        [Reactive] public partial double PitchEditDim { get; set; }
        [Reactive] public partial bool ReduceAnimations { get; set; }
        [Reactive] public partial bool LowPerformanceMode { get; set; }
        [Reactive] public partial int WindowsRenderBackend { get; set; }
        [Reactive] public partial int PlaybackUpdateRate { get; set; }
        public int PlaybackUpdateRateMax => DisplayInfo.MaxRefreshRate();
        public bool IsWindows => OS.IsWindows();
        [Reactive] public partial bool ShowPlaybackNoteHighlight { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteBounce { get; set; }
        [Reactive] public partial bool DetachPianoRoll { get; set; }
        public bool ThemeEditable => themeEditable.Value;
        public List<string> ThemeItems => ThemeManager.GetAvailableThemes();
        public bool IsThemeEditorOpen => Views.ThemeEditorWindow.IsOpen;
        public bool IsSingerThemeEditorOpen => Views.SingerThemeEditorWindow.IsOpen;

        // UTAU
        public List<string> DefaultRendererOptions { get; set; }
        [Reactive] public partial string DefaultRenderer { get; set; }
        [Reactive] public partial int OtoEditor { get; set; }
        public string VLabelerPath => Preferences.Default.VLabelerPath;
        public string SetParamPath => Preferences.Default.SetParamPath;
        [Reactive] public partial bool ExperimentalCrossPitchBlend { get; set; }
        [Reactive] public partial int CrossPitchBlendMode { get; set; }

        // Diffsinger
        public List<int> DiffSingerStepsOptions { get; } = new List<int> { 2, 5, 10, 20, 50, 100, 200, 500, 1000 };
        public List<int> DiffSingerStepsVarianceOptions { get; } = new List<int> { 2, 5, 10, 20, 50, 100, 200, 500, 1000 };
        public List<int> DiffSingerStepsPitchOptions { get; } = new List<int> { 2, 5, 10, 20, 50, 100, 200, 500, 1000 };
        [Reactive] public partial int DiffSingerSteps { get; set; }
        [Reactive] public partial int DiffSingerStepsVariance { get; set; }
        [Reactive] public partial int DiffSingerStepsPitch { get; set; }
        [Reactive] public partial double DiffSingerDepth { get; set; }
        [Reactive] public partial bool DiffSingerTensorCache { get; set; }
        [Reactive] public partial bool DiffSingerVarianceLocalPitchPatch { get; set; }
        [Reactive] public partial bool DiffSingerTakeLock { get; set; }
        [Reactive] public partial bool DiffSingerLangCodeHide { get; set; }
        [Reactive] public partial bool DiffSingerAutoSP { get; set; }
        [Reactive] public partial int DiffSingerAutoSPMs { get; set; }
        [Reactive] public partial bool DiffSingerLocalRetaking { get; set; }
        [Reactive] public partial bool DiffSingerShowRenderPhraseBoundaries { get; set; }
        [Reactive] public partial bool ShowWaveformPhraseBoundaries { get; set; }

        // Advanced
        [Reactive] public partial bool RememberMid { get; set; }
        [Reactive] public partial bool RememberUst { get; set; }
        [Reactive] public partial bool RememberVsqx { get; set; }
        [Reactive] public partial bool Wayland { get; set; }
        public bool CanWayland { get; set; }
        public string WinePath => Preferences.Default.WinePath;
        public string FfmpegPath => Preferences.Default.FfmpegPath;

        private readonly ObservableAsPropertyHelper<bool> highThreads;
        private readonly ObservableAsPropertyHelper<bool> themeEditable;

        // WhenAnyValue emits the current value immediately on subscribe, not just on
        // change. For preferences that just need to persist changes to disk, that
        // means every subscription below would call Preferences.Save() once during
        // construction with the value that was just loaded from disk - Skip(1) drops
        // that redundant initial emission and keeps only real changes.
        void PersistOn<T>(IObservable<T> source, Action<T> assign) where T : notnull {
            source.Skip(1).Subscribe(v => {
                assign(v);
                Preferences.Save();
            });
        }

        private Action? unwatchDevices;
        private IDisposable? themeEditorSubscription;

        public void Dispose() {
            unwatchDevices?.Invoke();
            unwatchDevices = null;
            themeEditorSubscription?.Dispose();
            themeEditorSubscription = null;
        }

        public PreferencesViewModel() {
            var audioOutput = PlaybackManager.Inst.AudioOutput;
            if (audioOutput != null) {
                AudioOutputDevices = audioOutput.GetOutputDevices();
                int deviceNumber = audioOutput.DeviceNumber;
                var device = AudioOutputDevices.FirstOrDefault(d => d.deviceNumber == deviceNumber);
                if (device != null) {
                    AudioOutputDevice = device;
                }
                // Subscribe to device list changes to refresh UI when devices are plugged/unplugged.
                try {
                    EventHandler onDevicesChanged = (s, e) => {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => {
                            try {
                                AudioOutputDevices = PlaybackManager.Inst.AudioOutput.GetOutputDevices();
                                int curDeviceNumber = PlaybackManager.Inst.AudioOutput.DeviceNumber;
                                var cur = AudioOutputDevices.FirstOrDefault(d => d.deviceNumber == curDeviceNumber);
                                if (cur != null) {
                                    AudioOutputDevice = cur;
                                }
                            } catch (Exception ex) {
                                Log.Warning(ex, "Failed to update audio device list on DevicesChanged");
                            }
                        });
                    };
                    audioOutput.DevicesChanged += onDevicesChanged;
                    unwatchDevices = () => audioOutput.DevicesChanged -= onDevicesChanged;
                } catch { }
            }
            UseSystemDefaultDevice = Preferences.Default.UseSystemDefaultAudioDevice;
            AudioBackEnd = Preferences.Default.AudioBackEnd;
            PlaybackAutoScroll = Preferences.Default.PlaybackAutoScroll;
            PlaybackVerticalFollowMargin = Preferences.Default.PlaybackVerticalFollowMargin;
            PlaybackVerticalFollowDamping = Preferences.Default.PlaybackVerticalFollowDamping;
            PlaybackHighlightFadeInPerSecond = Preferences.Default.PlaybackHighlightFadeInPerSecond;
            PlaybackHighlightFadeOutPerSecond = Preferences.Default.PlaybackHighlightFadeOutPerSecond;
            PlaybackNoteBounceHeight = Preferences.Default.PlaybackNoteBounceHeight;
            PlaybackNoteBounceDuration = Preferences.Default.PlaybackNoteBounceDuration;
            PlayPosMarkerMargin = Preferences.Default.PlayPosMarkerMargin;
            MetronomeVolume = Preferences.Default.MetronomeVolume;
            MetronomeHighFrequency = Preferences.Default.MetronomeHighFrequency;
            MetronomeLowFrequency = Preferences.Default.MetronomeLowFrequency;
            LockStartTime = Preferences.Default.LockStartTime;
            InstallToAdditionalSingersPath = Preferences.Default.InstallToAdditionalSingersPath;
            LoadDeepFolders = Preferences.Default.LoadDeepFolderSinger;
            ToolsManager.Inst.Initialize();
            var pattern = new Regex(@"Strings\.([\w-]+)\.axaml");
            Languages = App.GetLanguages().Keys
                .Select(lang => CultureInfo.GetCultureInfo(lang))
                .ToList();
            Language = string.IsNullOrEmpty(Preferences.Default.Language)
                ? null
                : CultureInfo.GetCultureInfo(Preferences.Default.Language);
            SortingOrders = Languages.ToList();
            SortingOrders.Insert(0, CultureInfo.InvariantCulture);
            SortingOrder = Preferences.Default.SortingOrder == null ? Language
                : string.IsNullOrEmpty(Preferences.Default.SortingOrder) ? CultureInfo.InvariantCulture
                : CultureInfo.GetCultureInfo(Preferences.Default.SortingOrder);
            PreRender = Preferences.Default.PreRender;
            DefaultRendererOptions = Renderers.getRendererOptions();
            DefaultRenderer = String.IsNullOrEmpty(Preferences.Default.DefaultRenderer) ?
               DefaultRendererOptions[0] : Preferences.Default.DefaultRenderer;
            NumRenderThreads = Preferences.Default.NumRenderThreads;
            OnnxSettingsChanged = OnnxRestartPending;
            var runnerOptions = Onnx.getRunnerOptions();
            var devicesByRunner = new Dictionary<string, IReadOnlyList<GpuInfo>>(StringComparer.Ordinal);
            IReadOnlyList<GpuInfo> GetCachedDevices(string runner) {
                if (!devicesByRunner.TryGetValue(runner, out var list)) {
                    list = Onnx.GetDevices(runner);
                    devicesByRunner[runner] = list;
                }
                return list;
            }
            var workloadRows = new List<OnnxWorkloadRowViewModel>();
            OnnxWorkloadRowViewModel? defaultOnnxRow = null;
            void MarkOnnxChanged() {
                OnnxRestartPending = true;
                OnnxSettingsChanged = true;
            }
            defaultOnnxRow = OnnxWorkloadRowViewModel.CreateDefault(
                runnerOptions,
                GetCachedDevices,
                () => {
                    MarkOnnxChanged();
                    foreach (var row in workloadRows) {
                        row.SyncFromDefault(defaultOnnxRow!);
                    }
                });
            workloadRows.Add(defaultOnnxRow);
            var registeredRows = OnnxWorkloadRegistry.GetAll()
                .Select(desc => OnnxWorkloadRowViewModel.CreateWorkload(
                    desc,
                    runnerOptions,
                    GetCachedDevices,
                    defaultOnnxRow,
                    MarkOnnxChanged))
                .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.WorkloadId, StringComparer.Ordinal);
            workloadRows.AddRange(registeredRows);
            OnnxWorkloadRows = workloadRows;
            MergePhrasesSecIndex = Math.Max(0, MergePhrasesSecs.IndexOf(
                Preferences.Default.MergePhrasesSec == 0
                    ? "Auto"
                    : Preferences.Default.MergePhrasesSec.ToString()));
            // GAME backend: ONNX is the default, GGML is available when installed.
            // The options list always includes both so the ComboBox UX is stable.
            GameBackend = Preferences.Default.GameBackend switch {
                "ggml" => "GGML",
                _ => "ONNX",  // default / empty / unrecognized all map to ONNX
            };
            DiffSingerDepth = Preferences.Default.DiffSingerDepth * 100;
            DiffSingerSteps = Preferences.Default.DiffSingerSteps;
            DiffSingerStepsVariance = Preferences.Default.DiffSingerStepsVariance;
            DiffSingerStepsPitch = Preferences.Default.DiffSingerStepsPitch;
            DiffSingerTensorCache = Preferences.Default.DiffSingerTensorCache;
            DiffSingerVarianceLocalPitchPatch = Preferences.Default.DiffSingerVarianceLocalPitchPatch;
            DiffSingerTakeLock = Preferences.Default.DiffSingerTakeLock;
            DiffSingerLangCodeHide = Preferences.Default.DiffSingerLangCodeHide;
            DiffSingerAutoSP = Preferences.Default.DiffSingerAutoSP;
            DiffSingerAutoSPMs = Math.Clamp(Preferences.Default.DiffSingerAutoSPMs, 10, 200);
            DiffSingerLocalRetaking = Preferences.Default.DiffSingerLocalRetaking;
            DiffSingerShowRenderPhraseBoundaries = Preferences.Default.DiffSingerShowRenderPhraseBoundaries;
            ShowWaveformPhraseBoundaries = Preferences.Default.ShowWaveformPhraseBoundaries;
            SkipRenderingMutedTracks = Preferences.Default.SkipRenderingMutedTracks;
            ThemeName = NormalizeThemeName(Preferences.Default.ThemeName);
            UiScale = Preferences.Default.UiScale;
            UiFontPath = Preferences.Default.UiFontPath;
            BackgroundImagePath = Preferences.Default.PianoRollBackgroundImage;
            BackgroundImageOpacity = Preferences.Default.PianoRollBackgroundOpacity;
            UiFontFamily = Preferences.Default.UiFontFamily;
            UseUiFontForNotes = Preferences.Default.UseUiFontForNotes;
            NoteFontFamily = Preferences.Default.NoteFontFamily;
            RefreshUiFontFamilies();
            ButtonCornerRadius = Preferences.Default.ButtonCornerRadius;
            NoteCornerRadius = Preferences.Default.NoteCornerRadius;
            NoteOpacity = Preferences.Default.NoteOpacity * 100;
            NoteHighlightThickness = Math.Max(0.5, Preferences.Default.NoteHighlightThickness);
            UiCornerRadius = Preferences.Default.UiCornerRadius;
            DegreeStyle = Preferences.Default.DegreeStyle;
            UseTrackColor = Preferences.Default.UseTrackColor;
            UseTrackColorInPianoRoll = Preferences.Default.UseTrackColorInPianoRoll;
            ExtendEndingPhonemes = Preferences.Default.ExtendEndingPhonemes;
            TrackColorOpacity = Preferences.Default.TrackColorOpacity * 100;
            UseCustomSingerTheme = Preferences.Default.UseCustomSingerTheme;
            ShowPortrait = Preferences.Default.ShowPortrait;
            ShowIcon = Preferences.Default.ShowIcon;
            LipSyncEnabled = Preferences.Default.LipSyncEnabled;
            LipSyncInterpolation = Preferences.Default.LipSyncInterpolation;
            ShowGhostNotes = Preferences.Default.ShowGhostNotes;
            NoteHoverGlow = Preferences.Default.NoteHoverGlow;
            UseSingerFlyout = Preferences.Default.UseSingerFlyout;
            DiffSingerBarStyle = Preferences.Default.DiffSingerBarStyle;
            PitchEditMode = Preferences.Default.PitchEditMode;
            PitchEditDim = Preferences.Default.PitchEditDim;
            ReduceAnimations = Preferences.Default.ReduceAnimations;
            LowPerformanceMode = Preferences.Default.LowPerformanceMode;
            WindowsRenderBackend = Preferences.Default.WindowsRenderBackend;
            PlaybackUpdateRate = Math.Clamp(Preferences.Default.PlaybackUpdateRate, 30, PlaybackUpdateRateMax);
            ShowPlaybackNoteHighlight = Preferences.Default.ShowPlaybackNoteHighlight;
            ShowPlaybackNoteBounce = Preferences.Default.ShowPlaybackNoteBounce;
            DetachPianoRoll = Preferences.Default.DetachPianoRoll;
            Channel = Preferences.Default.Channel switch {
                "beta" => 1,
                "alpha" => 2,
                _ => 0
            };
            PlaySineWhenNoSinger = Preferences.Default.PlaySineWhenNoSinger;
            LyricsHelper = LyricsHelpers.FirstOrDefault(option => option.klass.Equals(ActiveLyricsHelper.Inst.GetPreferred()));
            LyricsHelperBrackets = Preferences.Default.LyricsHelperBrackets;
            RenderStatusInTrackBar = Preferences.Default.RenderStatusInTrackBar;
            OtoEditor = Preferences.Default.OtoEditor;
            ExperimentalCrossPitchBlend = Preferences.Default.ExperimentalCrossPitchBlend;
            CrossPitchBlendMode = Preferences.Default.CrossPitchBlendMode;
            RememberMid = Preferences.Default.RememberMid;
            RememberUst = Preferences.Default.RememberUst;
            RememberVsqx = Preferences.Default.RememberVsqx;
            ClearCacheOnQuit = Preferences.Default.ClearCacheOnQuit;
            Wayland = Preferences.Default.UseWayland;
            CanWayland = Preferences.CheckForWayland();

            themeEditorSubscription = MessageBus.Current.Listen<ThemeEditorStateChangedEvent>()
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsThemeEditorOpen)));

            // Derived UI-only state: these should reflect the loaded value right
            // away, so unlike the persistence subscriptions below they are not
            // Skip(1)'d, and ToProperty raises change notifications for us instead
            // of relying on a manual RaisePropertyChanged call in an unrelated
            // subscription.
            this.WhenAnyValue(vm => vm.NumRenderThreads)
                .Select(n => n > SafeMaxThreadCount)
                .ToProperty(this, vm => vm.HighThreads, out highThreads);
            this.WhenAnyValue(vm => vm.ThemeName)
                .Select(themeName => !ThemeManager.IsBuiltInTheme(themeName) && !Colors.CustomTheme.IsPackageTheme(themeName))
                .ToProperty(this, vm => vm.ThemeEditable, out themeEditable);

            PersistOn(this.WhenAnyValue(vm => vm.UseSystemDefaultDevice),
                useDefault => Preferences.Default.UseSystemDefaultAudioDevice = useDefault);
            this.WhenAnyValue(vm => vm.AudioOutputDevice)
                .Where(x => x != null).Select(x => x!)
                .Subscribe(device => {
                    if (UseSystemDefaultDevice) {
                        return;
                    }
                    if (PlaybackManager.Inst.AudioOutput != null) {
                        try {
                            PlaybackManager.Inst.AudioOutput.SelectDevice(device.guid, device.deviceNumber);
                        } catch (Exception e) {
                            DocManager.Inst.ExecuteCmd(new ErrorMessageNotification($"Failed to select device {device.name}", e));
                        }
                    }
                });
            this.WhenAnyValue(vm => vm.AudioBackEnd)
                .Subscribe(index => {
                    Preferences.Default.AudioBackEnd = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackAutoScroll)
                .Subscribe(autoScroll => {
                    Preferences.Default.PlaybackAutoScroll = autoScroll;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackVerticalFollowMargin)
                .Subscribe(margin => {
                    Preferences.Default.PlaybackVerticalFollowMargin = Math.Clamp(margin, 0.0, 10.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackVerticalFollowDamping)
                .Subscribe(damping => {
                    Preferences.Default.PlaybackVerticalFollowDamping = Math.Clamp(damping, 1.0, 20.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackHighlightFadeInPerSecond)
                .Subscribe(value => {
                    Preferences.Default.PlaybackHighlightFadeInPerSecond = Math.Clamp(value, 0.1, 30.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackHighlightFadeOutPerSecond)
                .Subscribe(value => {
                    Preferences.Default.PlaybackHighlightFadeOutPerSecond = Math.Clamp(value, 0.1, 30.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackNoteBounceHeight)
                .Subscribe(value => {
                    Preferences.Default.PlaybackNoteBounceHeight = Math.Clamp(value, 1.0, 40.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackNoteBounceDuration)
                .Subscribe(value => {
                    Preferences.Default.PlaybackNoteBounceDuration = Math.Clamp(value, 0.05, 2.0);
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlayPosMarkerMargin)
                .Subscribe(playPosMarkerMargin => {
                    Preferences.Default.PlayPosMarkerMargin = playPosMarkerMargin;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.MetronomeVolume)
                .Subscribe(metronomeVolume => {
                    Preferences.Default.MetronomeVolume = metronomeVolume;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.MetronomeHighFrequency)
                .Subscribe(metronomeHighFrequency => {
                    Preferences.Default.MetronomeHighFrequency = metronomeHighFrequency;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.MetronomeLowFrequency)
                .Subscribe(metronomeLowFrequency => {
                    Preferences.Default.MetronomeLowFrequency = metronomeLowFrequency;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LockStartTime)
                .Subscribe(lockStartTime => {
                    Preferences.Default.LockStartTime = lockStartTime;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.InstallToAdditionalSingersPath)
                .Subscribe(additionalSingersPath => {
                    Preferences.Default.InstallToAdditionalSingersPath = additionalSingersPath;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LoadDeepFolders)
                .Subscribe(loadDeepFolders => {
                    Preferences.Default.LoadDeepFolderSinger = loadDeepFolders;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PreRender)
                .Subscribe(preRender => {
                    Preferences.Default.PreRender = preRender;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LowPerformanceMode)
                .Subscribe(value => {
                    Preferences.Default.LowPerformanceMode = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackUpdateRate)
                .Subscribe(value => {
                    Preferences.Default.PlaybackUpdateRate = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.WindowsRenderBackend)
                .Subscribe(value => {
                    Preferences.Default.WindowsRenderBackend = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ReduceAnimations)
                .Subscribe(reduceAnimations => {
                    Preferences.Default.ReduceAnimations = reduceAnimations;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ShowPlaybackNoteHighlight)
                .Subscribe(value => {
                    Preferences.Default.ShowPlaybackNoteHighlight = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ShowPlaybackNoteBounce)
                .Subscribe(value => {
                    Preferences.Default.ShowPlaybackNoteBounce = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DetachPianoRoll)
                .Subscribe(value => {
                    Preferences.Default.DetachPianoRoll = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.Language)
                .Subscribe(lang => {
                    Preferences.Default.Language = lang?.Name ?? string.Empty;
                    Preferences.Save();
                    App.SetLanguage(Preferences.Default.Language);
                    foreach (var row in OnnxWorkloadRows) {
                        row.RefreshLocalizedText();
                    }
                });
            this.WhenAnyValue(vm => vm.SortingOrder)
                .Subscribe(so => {
                    Preferences.Default.SortingOrder = so?.Name ?? null;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ThemeName)
                .Subscribe(themeName => {
                    if (!IsThemeEditorOpen) {
                        Preferences.Default.ThemeName = themeName;
                        Preferences.Save();
                        App.SetTheme();
                    }
                });
            this.WhenAnyValue(vm => vm.BackgroundImagePath)
                .Subscribe(path => {
                    Preferences.Default.PianoRollBackgroundImage = path ?? string.Empty;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Background"));
                });
            this.WhenAnyValue(vm => vm.BackgroundImageOpacity)
                .Subscribe(opacity => {
                    Preferences.Default.PianoRollBackgroundOpacity = opacity;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Background"));
                });
            this.WhenAnyValue(vm => vm.UiScale)
                .Subscribe(scale => {
                    scale = Math.Round(scale, 2);
                    Preferences.Default.UiScale = scale;
                    Preferences.Save();
                    App.SetUiScale(scale);
                });
            this.WhenAnyValue(vm => vm.UiFontPath)
                .Subscribe(path => {
                    Preferences.Default.UiFontPath = UiFontManager.IsSupportedFontPath(path) ? path : string.Empty;
                    Preferences.Save();
                    UiFontManager.Apply();
                    RefreshUiFontFamilies();
                });
            this.WhenAnyValue(vm => vm.UiFontFamily)
                .Subscribe(family => {
                    Preferences.Default.UiFontFamily = family?.Trim() ?? string.Empty;
                    Preferences.Save();
                    UiFontManager.Apply();
                });
            this.WhenAnyValue(vm => vm.UseUiFontForNotes)
                .Subscribe(useUiFont => {
                    Preferences.Default.UseUiFontForNotes = useUiFont;
                    Preferences.Save();
                    OpenUtau.App.Controls.TextLayoutCache.Clear();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteFontFamily)
                .Skip(1)
                .Subscribe(family => {
                    Preferences.Default.NoteFontFamily = family?.Trim() ?? string.Empty;
                    Preferences.Save();
                    OpenUtau.App.Controls.TextLayoutCache.Clear();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.ButtonCornerRadius)
                .Subscribe(radius => {
                    Preferences.Default.ButtonCornerRadius = Math.Clamp(radius, 0, 10);
                    Preferences.Save();
                    App.SetUiCornerRadii();
                });
            this.WhenAnyValue(vm => vm.NoteCornerRadius)
                .Subscribe(radius => {
                    Preferences.Default.NoteCornerRadius = Math.Clamp(radius, 0, 10);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteOpacity)
                .Subscribe(opacity => {
                    Preferences.Default.NoteOpacity = Math.Clamp(opacity / 100, 0, 1);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteHighlightThickness)
                .Subscribe(thickness => {
                    Preferences.Default.NoteHighlightThickness = Math.Clamp(thickness, 0.5, 6);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.UiCornerRadius)
                .Subscribe(radius => {
                    Preferences.Default.UiCornerRadius = Math.Clamp(radius, 0, 10);
                    Preferences.Save();
                    App.SetUiCornerRadii();
                });
            this.WhenAnyValue(vm => vm.DegreeStyle)
                .Subscribe(degreeStyle => {
                    Preferences.Default.DegreeStyle = degreeStyle;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                });
            this.WhenAnyValue(vm => vm.UseTrackColor)
                .Subscribe(trackColor => {
                    Preferences.Default.UseTrackColor = trackColor;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                    MessageBus.Current.SendMessage(new TracksRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.UseTrackColorInPianoRoll)
                .Subscribe(trackColor => {
                    Preferences.Default.UseTrackColorInPianoRoll = trackColor;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.TrackColorOpacity)
                .Subscribe(opacity => {
                    Preferences.Default.TrackColorOpacity = Math.Clamp(opacity / 100, 0, 1);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new TracksRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.UseCustomSingerTheme)
                .Subscribe(value => {
                    Preferences.Default.UseCustomSingerTheme = value;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                });
            this.WhenAnyValue(vm => vm.ShowPortrait)
                .Subscribe(showPortrait => {
                    Preferences.Default.ShowPortrait = showPortrait;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Portrait"));
                });
            this.WhenAnyValue(vm => vm.ShowIcon)
                .Subscribe(showIcon => {
                    Preferences.Default.ShowIcon = showIcon;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Portrait"));
                });
            this.WhenAnyValue(vm => vm.LipSyncEnabled)
                .Subscribe(value => {
                    Preferences.Default.LipSyncEnabled = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LipSyncInterpolation)
                .Subscribe(value => {
                    Preferences.Default.LipSyncInterpolation = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ShowGhostNotes)
                .Subscribe(showGhostNotes => {
                    Preferences.Default.ShowGhostNotes = showGhostNotes;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                });
            this.WhenAnyValue(vm => vm.NoteHoverGlow)
                .Subscribe(noteHoverGlow => {
                    Preferences.Default.NoteHoverGlow = noteHoverGlow;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.UseSingerFlyout)
                .Subscribe(value => {
                    Preferences.Default.UseSingerFlyout = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerBarStyle)
                .Subscribe(value => {
                    Preferences.Default.DiffSingerBarStyle = value;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.PitchEditMode)
                .Subscribe(pitchEditMode => {
                    Preferences.Default.PitchEditMode = pitchEditMode;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PitchEditModePrefChangedEvent());
                });
            this.WhenAnyValue(vm => vm.PitchEditDim)
                .Subscribe(pitchEditDim => {
                    Preferences.Default.PitchEditDim = pitchEditDim;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PitchEditModePrefChangedEvent());
                });
            this.WhenAnyValue(vm => vm.Channel)
                .Subscribe(channel => {
                    Preferences.Default.Channel = channel switch {
                        1 => "beta",
                        2 => "alpha",
                        _ => "stable"
                    };
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaySineWhenNoSinger)
                .Skip(1)
                .Subscribe(playSine => {
                    Preferences.Default.PlaySineWhenNoSinger = playSine;
                    Preferences.Save();
                    // Phrase hashes carry the preference, so the parts that were rendered
                    // with the other setting read as unrendered and get re-rendered.
                    DocManager.Inst.ExecuteCmd(new WaveformReadyNotification());
                });
            this.WhenAnyValue(vm => vm.LyricsHelper)
                .Subscribe(option => {
                    ActiveLyricsHelper.Inst.Set(option?.klass);
                    Preferences.Default.LyricHelper = option?.klass?.Name ?? string.Empty;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LyricsHelperBrackets)
                .Subscribe(brackets => {
                    Preferences.Default.LyricsHelperBrackets = brackets;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ExperimentalCrossPitchBlend)
                .Skip(1)
                .Subscribe(value => {
                    Preferences.Default.ExperimentalCrossPitchBlend = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.CrossPitchBlendMode)
                .Skip(1)
                .Subscribe(value => {
                    Preferences.Default.CrossPitchBlendMode = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RenderStatusInTrackBar)
                .Subscribe(renderStatus => {
                    Preferences.Default.RenderStatusInTrackBar = renderStatus;
                    MessageBus.Current.SendMessage(new TracksRefreshEvent());
                });
            PersistOn(this.WhenAnyValue(vm => vm.OtoEditor),
                index => Preferences.Default.OtoEditor = index);
            PersistOn(this.WhenAnyValue(vm => vm.NumRenderThreads),
                index => {
                    Preferences.Default.NumRenderThreads = index;
                    Core.Execution.AppSession.Current.Lanes.SetCpuRenderConcurrency(index);
                });
            PersistOn(this.WhenAnyValue(vm => vm.DefaultRenderer),
                index => Preferences.Default.DefaultRenderer = index);
            this.WhenAnyValue(vm => vm.MergePhrasesSecIndex)
                .Skip(1)
                .Subscribe(index => {
                    if (index < 0 || index >= MergePhrasesSecs.Count) {
                        return;
                    }
                    string item = MergePhrasesSecs[index];
                    Preferences.Default.MergePhrasesSec = item == "Auto" ? 0 : float.Parse(item);
                    Preferences.Save();
                    DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
                    DocManager.Inst.ExecuteCmd(new PreRenderNotification());
                });
            this.WhenAnyValue(vm => vm.GameBackend)
                .Subscribe(index => {
                    Preferences.Default.GameBackend = index == "GGML" ? "ggml" : "onnx";
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberMid)
                .Subscribe(index => {
                    Preferences.Default.RememberMid = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberUst)
                .Subscribe(index => {
                    Preferences.Default.RememberUst = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberVsqx)
                .Subscribe(index => {
                    Preferences.Default.RememberVsqx = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ClearCacheOnQuit)
                .Subscribe(index => {
                    Preferences.Default.ClearCacheOnQuit = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerSteps)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerSteps = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerStepsVariance)
                 .Subscribe(index => {
                     Preferences.Default.DiffSingerStepsVariance = index;
                     Preferences.Save();
                 });
            this.WhenAnyValue(vm => vm.DiffSingerStepsPitch)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerStepsPitch = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerDepth)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerDepth = index / 100;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerTensorCache)
                .Subscribe(useCache => {
                    Preferences.Default.DiffSingerTensorCache = useCache;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerVarianceLocalPitchPatch)
                .Subscribe(useLocalPatch => {
                    Preferences.Default.DiffSingerVarianceLocalPitchPatch = useLocalPatch;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerLangCodeHide)
                .Subscribe(useCache => {
                    Preferences.Default.DiffSingerLangCodeHide = useCache;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerAutoSP)
                .Skip(1)
                .Subscribe(enabled => {
                    Preferences.Default.DiffSingerAutoSP = enabled;
                    Preferences.Save();
                    RePredictDiffSingerDurations();
                });
            this.WhenAnyValue(vm => vm.DiffSingerAutoSPMs)
                .Skip(1)
                .Throttle(TimeSpan.FromMilliseconds(400))
                .Subscribe(ms => {
                    Preferences.Default.DiffSingerAutoSPMs = Math.Clamp(ms, 10, 200);
                    Preferences.Save();
                    RePredictDiffSingerDurations();
                });
            this.WhenAnyValue(vm => vm.DiffSingerLocalRetaking)
                .Skip(1)
                .Subscribe(value => {
                    Preferences.Default.DiffSingerLocalRetaking = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerShowRenderPhraseBoundaries)
                .Subscribe(showBoundaries => {
                    Preferences.Default.DiffSingerShowRenderPhraseBoundaries = showBoundaries;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.ShowWaveformPhraseBoundaries)
                .Subscribe(showBoundaries => {
                    Preferences.Default.ShowWaveformPhraseBoundaries = showBoundaries;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.SkipRenderingMutedTracks)
                .Subscribe(skipRenderingMutedTracks => {
                    Preferences.Default.SkipRenderingMutedTracks = skipRenderingMutedTracks;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ExtendEndingPhonemes)
                .Skip(1)
                .Subscribe(extend => {
                    Preferences.Default.ExtendEndingPhonemes = extend;
                    Preferences.Save();
                    DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
                });
            this.WhenAnyValue(vm => vm.DiffSingerTakeLock)
                .Subscribe(value => {
                    Preferences.Default.DiffSingerTakeLock = value;
                    Preferences.Save();
                });
        }

        public void TestAudioOutputDevice() {
            try {
                PlaybackManager.Inst.PlayTestSound();
            } catch (Exception e) {
                Log.Error(e, "Failed to play test sound.");
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification("Failed to play test sound.", e));
            }
        }
        public void TestMetronome() {
            try {
                PlaybackManager.Inst.PlayMetronomeClick();
            } catch (Exception e) {
                Log.Error(e, "Failed to play metronome preview.");
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification("Failed to play metronome preview.", e));
            }
        }

        public void ResetMetronomeVolume() {
            MetronomeVolume = new Preferences.SerializablePreferences().MetronomeVolume;
        }

        public void ResetMetronomeHighFrequency() {
            MetronomeHighFrequency = new Preferences.SerializablePreferences().MetronomeHighFrequency;
        }

        public void ResetMetronomeLowFrequency() {
            MetronomeLowFrequency = new Preferences.SerializablePreferences().MetronomeLowFrequency;
        }

        public void OpenResamplerLocation() {
            try {
                string path = PathManager.Inst.ResamplersPath;
                Directory.CreateDirectory(path);
                OS.OpenFolder(path);
            } catch (Exception e) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
            }
        }

        public void SetAddlSingersPath(string path) {
            Preferences.Default.AdditionalSingerPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(AdditionalSingersPath));
        }

        public void SetAddlResamplersPath(string path) {
            Preferences.Default.AdditionalResamplerPath = path;
            Preferences.Save();
            ToolsManager.Inst.SearchResamplers();
            this.RaisePropertyChanged(nameof(AdditionalResamplersPath));
        }

        public void SetVLabelerPath(string path) {
            Preferences.Default.VLabelerPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(VLabelerPath));
        }

        public void SetSetParamPath(string path) {
            Preferences.Default.SetParamPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(SetParamPath));
        }

        public void SetBackgroundImage(string path) {
            BackgroundImagePath = path;
        }

        public void ResetBackgroundImage() {
            BackgroundImagePath = string.Empty;
        }

        public void DecreaseUiScale() {
            UiScale = Math.Max(0.75, Math.Round(UiScale - 0.05, 2));
        }

        public void IncreaseUiScale() {
            UiScale = Math.Min(2.0, Math.Round(UiScale + 0.05, 2));
        }

        public void ResetUiScale() {
            UiScale = 1.0;
        }

        public void SetUiFontPath(string path) {
            UiFontPath = path;
            UiFontFamily = UiFontManager.GetSuggestedFamilyName(path);
        }

        public void ResetUiFont() {
            UiFontPath = string.Empty;
            UiFontFamily = string.Empty;
        }

        public void ResetNoteFont() {
            NoteFontFamily = string.Empty;
        }

        private void RefreshUiFontFamilies() {
            UiFontFamilies = UiFontManager.GetAvailableFontFamilies();
            if (!string.IsNullOrWhiteSpace(UiFontFamily)
                && !UiFontFamilies.Contains(UiFontFamily, StringComparer.OrdinalIgnoreCase)) {
                UiFontFamilies.Insert(0, UiFontFamily);
            }
            this.RaisePropertyChanged(nameof(UiFontFamilies));
        }

        public void SetWinePath(string path) {
            Preferences.Default.WinePath = path;
            Preferences.Save();
            ToolsManager.Inst.Initialize();
            this.RaisePropertyChanged(nameof(WinePath));
        }

        public void SetFfmpegPath(string path) {
            Preferences.Default.FfmpegPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(FfmpegPath));
        }

        private void RePredictDiffSingerDurations() {
            DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
            DocManager.Inst.ExecuteCmd(new PreRenderNotification());
        }

        public void RefreshThemes() {
            Colors.CustomTheme.ListThemes();
            _ = OudepLoaderRegistry.LoadAllAsync();
            this.RaisePropertyChanged(nameof(ThemeItems));
        }

    }
}
