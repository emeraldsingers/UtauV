using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OpenUtau.App.Util;
using Avalonia.Styling;
using OpenUtau.Api;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.SourceGenerators;
using Serilog;

namespace OpenUtau.App.ViewModels {
    public partial class TrackHeaderViewModel : ViewModelBase, IActivatableViewModel, ICmdSubscriber, IDisposable {
        public IReadOnlyList<MenuItemViewModel>? SingerMenuItems { get; set; }
        [Reactive] public partial string SingerSearch { get; set; } = string.Empty;
        bool HasSinger => Singer is { } current && (current.Found || !string.IsNullOrEmpty(current.Name));
        readonly MenuItemViewModel singerSearchMenuItem;
        MenuItemViewModel? singerSearchSeparator;
        MenuItemViewModel? favoritesMenuItem;
        MenuItemViewModel? recentSeparator;
        readonly List<SingerMenuItemViewModel> recentSingerItems = new();
        readonly List<SingerMenuItemViewModel> groupedSingerItems = new();
        readonly List<MenuItemViewModel> teamMenuItems = new();
        readonly Dictionary<USingerType, MenuItemViewModel> groupMenuItems = new();
        private Bitmap? baseAvatar;
        private USinger? avatarSinger;
        private byte[]? avatarData;
        private readonly Dictionary<string, Bitmap> lipSyncAvatars = new Dictionary<string, Bitmap>();
        private readonly object avatarLock = new object();
        private readonly LipSyncBlender avatarBlender;
        private string? currentAvatarVowel;
        private bool lipSyncLoaded;
        private bool subscribed;
        private TrackDoc? CurrentTrack =>
            trackId != Guid.Empty && DocManager.Inst.ProjectDoc.TryGetTrack(trackId, out var td) ? td : null;
        private PhonemizerFactory? CurrentPhonemizerFactory =>
            (CurrentTrack?.PhonemizerName is { } name ? PhonemizerFactory.Get(name) : null)
            ?? PhonemizerFactory.Get(typeof(DefaultPhonemizer));

        public int TrackNo => (CurrentTrack?.TrackNo ?? 0) + 1;
        public USinger? Singer {
            get {
                string? singerId = CurrentTrack?.SingerId;
                if (string.IsNullOrEmpty(singerId)) {
                    return null;
                }
                return SingerManager.Inst.GetSinger(singerId) ?? USinger.CreateMissing(singerId);
            }
        }
        public string Phonemizer => CurrentPhonemizerFactory?.ToString() ?? string.Empty;
        public string PhonemizerTag => CurrentPhonemizerFactory?.tag ?? string.Empty;
        public Core.Render.IRenderer? Renderer => CurrentTrack is { } td ? GetRenderer(td) : null;
        public ReactiveCommand<USinger, RxVoid> SelectSingerCommand { get; }
        public IReadOnlyList<MenuItemViewModel>? PhonemizerMenuItems { get; set; }
        public ReactiveCommand<PhonemizerFactory, RxVoid> SelectPhonemizerCommand { get; }
        public IReadOnlyList<MenuItemViewModel>? RenderersMenuItems { get; set; }
        public ReactiveCommand<string, RxVoid> SelectRendererCommand { get; }
        [Reactive] public partial string TrackName { get; set; } = string.Empty;
        [Reactive] public partial SolidColorBrush TrackAccentColor { get; set; } = ThemeManager.GetTrackColor("Blue").AccentColor;
        [Reactive] public partial TrackColor TrackColor { get; set; } = ThemeManager.GetTrackColor("Blue");
        [Reactive] public partial double Volume { get; set; }
        [Reactive] public partial double Pan { get; set; }
        [Reactive] public partial bool Mute { get; set; }
        [Reactive] public partial bool Muted { get; set; }
        [Reactive] public partial bool Solo { get; set; }
        [Reactive] public partial bool IsSelected { get; set; }
        [Reactive] public partial Bitmap? Avatar { get; set; }
        [Reactive] public partial double AvatarHeight { get; set; }
        [Reactive] public partial bool IsSingerVisible { get; set; }
        [Reactive] public partial bool IsPhonemizerVisible { get; set; }
        [Reactive] public partial bool IsRendererVisible { get; set; }
        [Reactive] public partial bool MixFxEnabled { get; set; }
        [Reactive] public partial IBrush HeaderBorderBrush { get; set; } = ThemeManager.NeutralAccentBrushSemi;

        public ViewModelActivator Activator { get; }

        private readonly Guid trackId;

        // Parameterless constructor for Avalonia preview only.
        public TrackHeaderViewModel() {
            avatarBlender = new LipSyncBlender(avatarLock, bmp => Avatar = bmp);
            singerSearchMenuItem = BuildSingerSearchMenuItem();
            SelectSingerCommand = ReactiveCommand.Create<USinger>(_ => { });
            SelectPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(_ => { });
            SelectRendererCommand = ReactiveCommand.Create<string>(_ => { });
            Activator = new ViewModelActivator();
            trackId = Guid.Empty;
            this.WhenAnyValue(x => x.IsSelected)
                .Subscribe(_ => RefreshSelectionStyle());
            RefreshSelectionStyle();
        }

        public TrackHeaderViewModel(Guid trackId) {
            this.trackId = trackId;
            avatarBlender = new LipSyncBlender(avatarLock, bmp => Avatar = bmp);
            singerSearchMenuItem = BuildSingerSearchMenuItem();
            SelectSingerCommand = ReactiveCommand.Create<USinger>(singer => {
                var targetTracks = GetBatchTargetTracks()
                    .Where(td => GetSinger(td) != singer)
                    .ToList();
                if (targetTracks.Count > 0) {
                    DocManager.Inst.StartUndoGroup("command.track.singer");
                    foreach (var td in targetTracks) {
                        ApplySingerToTrack(td, singer);
                        DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(td.TrackNo, true));
                    }
                    DocManager.Inst.EndUndoGroup();
                    UpdateRecentSingers(singer);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                }
                MessageBus.Current.SendMessage(new TracksRefreshEvent());
                this.RaisePropertyChanged(nameof(Singer));
                this.RaisePropertyChanged(nameof(Renderer));
                RefreshAvatar();
            });
            SelectPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(factory => {
                var targetTracks = GetBatchTargetTracks()
                    .Where(td => GetPhonemizerFactory(td)?.Id != factory.Id)
                    .ToList();
                if (targetTracks.Count > 0) {
                    var name = factory.Id;
                    DocManager.Inst.StartUndoGroup("command.track.setting");
                    Log.Information($"Loading Phonemizer: {factory}");
                    foreach (var td in targetTracks) {
                        DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(td.Id, name));
                        if (GetSinger(td) is { } trackSinger && !string.IsNullOrEmpty(trackSinger.Id)) {
                            Preferences.Default.SingerPhonemizers[trackSinger.Id] = name;
                        }
                    }
                    DocManager.Inst.EndUndoGroup();
                    Preferences.Default.RecentPhonemizers.Remove(name);
                    Preferences.Default.RecentPhonemizers.Insert(0, name);
                    while (Preferences.Default.RecentPhonemizers.Count > 8) {
                        Preferences.Default.RecentPhonemizers.RemoveRange(
                            8, Preferences.Default.RecentPhonemizers.Count - 8);
                    }
                    Preferences.Save();
                }
                this.RaisePropertyChanged(nameof(Phonemizer));
                this.RaisePropertyChanged(nameof(PhonemizerTag));
            });
            SelectRendererCommand = ReactiveCommand.Create<string>(name => {
                var settings = new RenderSettingsDoc(name, null, null);
                DocManager.Inst.StartUndoGroup("command.track.setting");
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(trackId, settings));
                DocManager.Inst.EndUndoGroup();
                this.RaisePropertyChanged(nameof(Renderer));
            });

            Activator = new ViewModelActivator();

            var initial = CurrentTrack;
            if (initial != null) {
                TrackName = initial.TrackName;
                TrackAccentColor = ThemeManager.GetTrackColor(initial.TrackColor).AccentColor;
                TrackColor = Preferences.Default.UseTrackColor
                    ? ThemeManager.GetTrackColor(initial.TrackColor)
                    : ThemeManager.GetTrackColor("Blue");
                Volume = initial.Volume;
                Pan = initial.Pan;
                Mute = initial.Mute;
                Muted = initial.Muted;
                Solo = initial.Solo;
                MixFxEnabled = initial.MixFx?.Enabled ?? false;
            }
            // Volume and pan are bound to the faders: a change made there is an edit, and a change
            // that only follows the document (after undo, for example) finds nothing to record.
            // Mute, Solo and Muted only follow the document; the methods below edit it.
            this.WhenAnyValue(x => x.Volume)
                .Subscribe(volume => {
                    var td = CurrentTrack;
                    if (td == null) {
                        return;
                    }
                    RunMixCommand(new SetTrackVolumeCommand(trackId, volume), "command.track.volume");
                    DocManager.Inst.ExecuteCmd(new VolumeChangeNotification(td.TrackNo, Muted ? -24 : volume));
                });
            this.WhenAnyValue(x => x.Pan)
                .Subscribe(pan => {
                    var td = CurrentTrack;
                    if (td == null) {
                        return;
                    }
                    RunMixCommand(new SetTrackPanCommand(trackId, pan), "command.track.pan");
                    DocManager.Inst.ExecuteCmd(new PanChangeNotification(td.TrackNo, pan));
                });
            this.WhenAnyValue(x => x.Muted)
                .Subscribe(muted => {
                    var td = CurrentTrack;
                    if (td == null) {
                        return;
                    }
                    DocManager.Inst.ExecuteCmd(new VolumeChangeNotification(td.TrackNo, muted ? -24 : Volume));
                });
            this.WhenAnyValue(x => x.MixFxEnabled)
                .Skip(1)
                .Subscribe(enabled => {
                    var mixFx = CurrentTrack?.MixFx;
                    var next = mixFx != null
                        ? (mixFx.Enabled == enabled ? mixFx : mixFx with { Enabled = enabled })
                        : (enabled ? MixFxDoc.CreateDefault(enabled: true) : null);
                    RunMixCommand(new SetTrackMixFxCommand(trackId, next), "command.track.mixfx");
                });
            this.WhenAnyValue(x => x.IsSelected)
                .Subscribe(_ => RefreshSelectionStyle());

            this.WhenAnyValue(x => x.SingerSearch)
                .Subscribe(_ => ApplySingerSearchFilter());
            DocManager.Inst.AddSubscriber(this);
            subscribed = true;

            RefreshAvatar();
            RefreshSelectionStyle();
        }

        public void RefreshSelectionStyle() {
            HeaderBorderBrush = IsSelected
                ? TrackAccentColor
                : ThemeManager.NeutralAccentBrushSemi;
        }

        public void ToggleSolo() {
            var td = CurrentTrack;
            if (td != null) {
                MessageBus.Current.SendMessage(new TracksSoloEvent(td.TrackNo, !td.Solo, false));
            }
        }

        public void SoloAdditionally() {
            var td = CurrentTrack;
            if (td != null) {
                MessageBus.Current.SendMessage(new TracksSoloEvent(td.TrackNo, !td.Solo, true));
            }
        }

        public void UnsoloAll() {
            MessageBus.Current.SendMessage(new TracksSoloEvent(-1, false, false));
        }

        public void ToggleMute() {
            var td = CurrentTrack;
            if (td != null) {
                SetMutes(_ => null, !td.Mute);
            }
        }

        public void MuteOnly() {
            SetMutes(_ => false, true);
        }

        public void MuteAllOthers() {
            SetMutes(_ => true, false);
        }

        public void UnmuteAll() {
            SetMutes(_ => false, null);
        }

        /// <summary>One undo step: <paramref name="others"/> for the other tracks (null keeps theirs), <paramref name="self"/> for this one.</summary>
        private void SetMutes(Func<TrackDoc, bool?> others, bool? self) {
            var mutes = new Dictionary<Guid, bool>();
            foreach (var t in DocManager.Inst.ProjectDoc.Tracks) {
                if ((t.Id == trackId ? self : others(t)) is bool mute) {
                    mutes[t.Id] = mute;
                }
            }
            RunMixCommand(new SetTracksMuteSoloCommand(mutes, null), "command.track.mute");
        }

        /// <summary>
        /// Runs a mixer command as one undo step, or as part of the step of an open gesture such as a
        /// fader drag. Does nothing when the document already holds what it sets, so following the
        /// document never records a step.
        /// </summary>
        public static void RunMixCommand(TrackMixCommand command, string nameKey) {
            var doc = DocManager.Inst.ProjectDoc;
            if (ReferenceEquals(command.Reduce(doc), doc)) {
                return;
            }
            if (DocManager.Inst.HasOpenUndoGroup) {
                DocManager.Inst.ExecuteCmd(command);
                return;
            }
            DocManager.Inst.StartUndoGroup(nameKey);
            DocManager.Inst.ExecuteCmd(command);
            DocManager.Inst.EndUndoGroup();
        }

        private bool faderGestureOpen;

        /// <summary>A fader drag starts: every value it sets until <see cref="EndFaderGesture"/> is one undo step.</summary>
        public void BeginFaderGesture(string nameKey) {
            if (faderGestureOpen || DocManager.Inst.HasOpenUndoGroup) {
                return;
            }
            DocManager.Inst.StartUndoGroup(nameKey);
            faderGestureOpen = true;
        }

        public void EndFaderGesture() {
            if (!faderGestureOpen) {
                return;
            }
            faderGestureOpen = false;
            DocManager.Inst.EndUndoGroup();
        }

        /// <summary>Follows the document's mute state, which is derived from every track's Mute and Solo.</summary>
        public void JudgeMuted() {
            var td = CurrentTrack;
            if (td != null) {
                Mute = td.Mute;
                Solo = td.Solo;
                Muted = td.Muted;
            }
        }

        static USinger? GetSinger(TrackDoc td) =>
            string.IsNullOrEmpty(td.SingerId) ? null : SingerManager.Inst.GetSinger(td.SingerId) ?? USinger.CreateMissing(td.SingerId);

        static PhonemizerFactory? GetPhonemizerFactory(TrackDoc td) =>
            (td.PhonemizerName is { } name ? PhonemizerFactory.Get(name) : null) ?? PhonemizerFactory.Get(typeof(DefaultPhonemizer));

        static Core.Render.IRenderer? GetRenderer(TrackDoc td) {
            var singer = GetSinger(td);
            if (singer == null || !singer.Found || !singer.Loaded) {
                return Preferences.Default.PlaySineWhenNoSinger ? Core.Render.SineRenderer.Instance : null;
            }
            string? name = td.RendererSettings.Renderer;
            if (string.IsNullOrEmpty(name)) {
                name = Core.Render.Renderers.GetDefaultRenderer(singer.SingerType);
            }
            return Core.Render.Renderers.GetOrCreate(name);
        }

        private List<TrackDoc> GetBatchTargetTracks() {
            var selected = ((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                ?.MainWindow?.DataContext as MainWindowViewModel)?.TracksViewModel.SelectedTrackIds;
            if (selected != null && selected.Count > 1 && selected.Contains(trackId)) {
                return DocManager.Inst.ProjectDoc.Tracks.Where(td => selected.Contains(td.Id)).ToList();
            }
            return CurrentTrack is { } current ? new List<TrackDoc> { current } : new List<TrackDoc>();
        }

        private void AddBatchTargetHeader(List<MenuItemViewModel> items) {
            int count = GetBatchTargetTracks().Count;
            if (count <= 1) {
                return;
            }
            items.Add(new MenuItemViewModel() {
                Header = $"Apply to {count} selected tracks",
                HeaderObj = $"Apply to {count} selected tracks",
                IsEnabled = false,
                Height = 20
            });
            items.Add(new MenuItemViewModel { Header = "-", HeaderObj = "-", Height = 1 });
        }

        private void CopySingerToTrack(TrackDoc targetTrack, string? singerId) {
            var singer = string.IsNullOrEmpty(singerId) ? null : SingerManager.Inst.GetSinger(singerId);
            if (singer == null && !string.IsNullOrEmpty(singerId)) {
                DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(targetTrack.Id, singerId));
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(targetTrack.Id, RenderSettingsDoc.Empty));
                return;
            }
            ApplySingerToTrack(targetTrack, singer);
        }

        private void ApplySingerToTrack(TrackDoc targetTrack, USinger? singer) {
            var prevRenderer = GetRenderer(targetTrack);
            if (singer is USinger selectedSinger) {
                Log.Information($"Loading Singer: {selectedSinger.Name}");
                DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(targetTrack.Id, selectedSinger));
                if (!string.IsNullOrEmpty(selectedSinger.Id) &&
                    Preferences.Default.SingerPhonemizers.TryGetValue(selectedSinger.Id, out var phonemizerName) &&
                    TryChangePhonemizer(targetTrack.Id, phonemizerName)) {
                } else if (!string.IsNullOrEmpty(selectedSinger.DefaultPhonemizer)) {
                    TryChangePhonemizer(targetTrack.Id, selectedSinger.DefaultPhonemizer);
                }
                if (!selectedSinger.Found || prevRenderer is Core.Render.SineRenderer || selectedSinger.SingerType != prevRenderer?.SingerType) {
                    var settings = selectedSinger.Found
                        ? new RenderSettingsDoc(Core.Render.Renderers.GetDefaultRenderer(selectedSinger.SingerType), null, null)
                        : RenderSettingsDoc.Empty;
                    DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(targetTrack.Id, settings));
                }
            } else {
                DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(targetTrack.Id, USinger.CreateMissing(string.Empty)));
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(targetTrack.Id, RenderSettingsDoc.Empty));
            }
        }

        private void UpdateRecentSingers(USinger? singer) {
            if (!string.IsNullOrEmpty(singer?.Id) && singer.Found) {
                Preferences.Default.RecentSingers.Remove(singer.Id);
                Preferences.Default.RecentSingers.Insert(0, singer.Id);
                if (Preferences.Default.RecentSingers.Count > 16) {
                    Preferences.Default.RecentSingers.RemoveRange(
                        16, Preferences.Default.RecentSingers.Count - 16);
                }
            }
        }

        private bool TryChangePhonemizer(Guid targetTrackId, string phonemizerName) {
            try {
                var factory = PhonemizerFactory.Get(phonemizerName);
                if (factory != null) {
                    DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(targetTrackId, factory.Id));
                    return true;
                }
            } catch (Exception e) {
                Log.Error(e, $"Failed to load phonemizer {phonemizerName}");
            }
            return false;
        }

        public string GetPhonemizerGroupHeader(string key) {
            if (key is null) {
                return "General";
            }
            if (ThemeManager.TryGetString($"languages.{key.ToLowerInvariant()}", out var value)) {
                return $"{key}: {value}";
            }
            return key;
        }

        PhonemizerFactory? FindPhonemizerByName(string name) {
            return PhonemizerFactory.Get(name);
        }

        public void RefreshPhonemizers() {
            var items = new List<MenuItemViewModel>();
            AddBatchTargetHeader(items);
            //Singer default
            var singer = Singer;
            if (singer != null && singer.Found) {
                var factory = FindPhonemizerByName(singer.DefaultPhonemizer);
                if (factory != null) {
                    items.Add(new MenuItemViewModel() {
                        Header = ThemeManager.GetString("tracks.singerdefault") + factory.ToString(),
                        Command = SelectPhonemizerCommand,
                        CommandParameter = factory,
                    });
                }
            }
            //Recently used phonemizers
            items.AddRange(Preferences.Default.RecentPhonemizers
                .Select(name => FindPhonemizerByName(name))
                .OfType<PhonemizerFactory>()
                .OrderBy(factory => factory.tag)
                .Select(factory => new MenuItemViewModel() {
                    Header = factory.ToString(),
                    Command = SelectPhonemizerCommand,
                    CommandParameter = factory,
                }));
            //more phonemizers grouped by singing language
            items.Add(new MenuItemViewModel() {
                Header = $"{ThemeManager.GetString("tracks.more")} ...",
                Items = PhonemizerFactory.GetAll().GroupBy(factory => factory.language)
                .OrderBy(group => group.Key)
                .Select(group => new MenuItemViewModel() {
                    Header = GetPhonemizerGroupHeader(group.Key),
                    Items = group.Select(factory => new MenuItemViewModel() {
                        Header = factory.ToString(),
                        Command = SelectPhonemizerCommand,
                        CommandParameter = factory,
                    }).ToArray(),
                }).ToArray()
            });
            PhonemizerMenuItems = items.ToArray();
            this.RaisePropertyChanged(nameof(PhonemizerMenuItems));
        }

        public void RefreshRenderers() {
            var items = new List<MenuItemViewModel>();
            var singer = Singer;
            if (singer != null && singer.Found) {
                items.AddRange(Core.Render.Renderers.GetSupportedRenderers(singer.SingerType)
                    .Select(name => new MenuItemViewModel() {
                        Header = name,
                        Command = SelectRendererCommand,
                        CommandParameter = name,
                    }));
            }
            RenderersMenuItems = items.ToArray();
            this.RaisePropertyChanged(nameof(RenderersMenuItems));
        }

        public void RefreshAvatar() {
            var singer = Singer;
            var data = singer?.AvatarData;
            if (Avatar != null && ReferenceEquals(singer, avatarSinger) && ReferenceEquals(data, avatarData)) {
                if (!PlaybackClock.IsActive && currentAvatarVowel != null) {
                    UpdateAvatarLipSync(DocManager.Inst.playPosTick);
                }
                return;
            }
            lock (avatarLock) {
                avatarSinger = singer;
                avatarData = data;
                avatarBlender.Reset();
                Avatar = null;
                baseAvatar?.Dispose();
                baseAvatar = null;
                foreach (var bmp in lipSyncAvatars.Values) {
                    bmp.Dispose();
                }
                lipSyncAvatars.Clear();
                lipSyncLoaded = false;
                currentAvatarVowel = null;
                if (data == null) {
                    Avatar = new RenderTargetBitmap(new PixelSize(1, 1));
                    return;
                }
                try {
                    using var stream = new MemoryStream(data);
                    baseAvatar = new Bitmap(stream).CreateScaledBitmap(new PixelSize(100, 100));
                    Avatar = baseAvatar;
                } catch (Exception e) {
                    Avatar = null;
                    Log.Error(e, "Failed to decode avatar.");
                }
            }
        }

        private void LoadLipSyncAvatars(USinger singer) {
            lipSyncLoaded = true;
            var map = singer.LipSyncAvatars;
            if (map == null || map.Count == 0) {
                return;
            }
            foreach (var key in LipSync.Visemes) {
                try {
                    var data = singer.LoadLipSyncAvatar(key);
                    if (data != null) {
                        using var stream = new MemoryStream(data);
                        lipSyncAvatars[key] = new Bitmap(stream).CreateScaledBitmap(new PixelSize(100, 100));
                    }
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load lipsync avatar '{key}' for {singer.Name}");
                }
            }
        }

        private void UpdateAvatarLipSync(int tick) {
            var singer = Singer;
            if (singer == null || baseAvatar == null) {
                return;
            }
            if (!Preferences.Default.LipSyncEnabled && currentAvatarVowel == null) {
                return;
            }
            if (!Monitor.TryEnter(avatarLock)) {
                return;
            }
            try {
                string? viseme = null;
                if (Preferences.Default.LipSyncEnabled) {
                    if (!lipSyncLoaded) {
                        LoadLipSyncAvatars(singer);
                    }
                    viseme = ComputeAvatarViseme(tick);
                }
                if (viseme == currentAvatarVowel || lipSyncAvatars.Count == 0) {
                    return;
                }
                currentAvatarVowel = viseme;
                Bitmap? next = null;
                if (viseme != null) {
                    lipSyncAvatars.TryGetValue(viseme, out next);
                }
                avatarBlender.Show(next ?? baseAvatar, Preferences.Default.LipSyncInterpolation);
            } finally {
                Monitor.Exit(avatarLock);
            }
        }

        private string? ComputeAvatarViseme(int tick) {
            if (!PlaybackClock.IsActive) {
                return null;
            }
            var doc = DocManager.Inst.ProjectDoc;
            var td = CurrentTrack;
            if (td == null) {
                return "n";
            }
            try {
                tick = LipSync.LeadTick(doc, tick);
                foreach (var part in doc.Parts) {
                    if (part is not VoicePartDoc vp || vp.TrackNo != td.TrackNo) {
                        continue;
                    }
                    if (tick < vp.Position || tick >= vp.End) {
                        continue;
                    }
                    if (!Core.Execution.AppSession.Current.WorkGraph.TryGetLivePhonemes(vp.Id, out var snapshot)) {
                        continue;
                    }
                    var v = LipSync.VisemeAt(snapshot.Phonemes, tick - vp.Position);
                    if (v != null) {
                        return v;
                    }
                }
                return "n";
            } catch {
                return currentAvatarVowel;
            }
        }

        public void OnNext(UCommand cmd, bool isUndo) {
            if (cmd is SetPlayPosTickNotification setPlayPos && !setPlayPos.waitingRendering) {
                UpdateAvatarLipSync(setPlayPos.playPosTick);
            }
        }

        public void Dispose() {
            if (subscribed) {
                DocManager.Inst.RemoveSubscriber(this);
                subscribed = false;
            }
        }

        private SingerMenuItemViewModel CreateSingerMenuItem(USinger singer) {
            return new SingerMenuItemViewModel() {
                Header = GetSingerMenuHeader(singer),
                HeaderObj = GetSingerMenuHeader(singer),
                Command = SelectSingerCommand,
                CommandParameter = singer,
            };
        }

        string GetSingerMenuHeader(USinger singer) {
            var current = Singer;
            if (current != null && current.Found && !ReferenceEquals(singer, current) &&
                string.Equals(singer.Id, current.Id, StringComparison.Ordinal) &&
                SingerManager.Inst.IsOutdated(current)) {
                var label = ThemeManager.TryGetString("tracks.singer.updateavailable", out var text)
                    ? text : "update available";
                return $"{singer.LocalizedName}   [{label}]";
            }
            return singer.LocalizedName;
        }

        MenuItemViewModel BuildSingerSearchMenuItem() {
            var searchBox = new TextBox {
                Width = 220,
                MinWidth = 160,
                Height = 22,
                Margin = new Thickness(6, 2, 6, 2),
                PlaceholderText = ThemeManager.TryGetString("singers.searchname", out var text) ? text : "Search singer...",
            };
            searchBox.PointerPressed += (_, e) => {
                searchBox.Focus();
                e.Handled = true;
            };
            searchBox.PointerReleased += (_, e) => {
                Dispatcher.UIThread.Post(() => searchBox.Focus(), DispatcherPriority.Background);
                e.Handled = true;
            };
            searchBox.GetObservable(TextBox.TextProperty).Subscribe(text => SingerSearch = text ?? string.Empty);
            return new MenuItemViewModel { HeaderObj = searchBox, Height = 30, StaysOpenOnClick = true };
        }

        void ApplySingerSearchFilter() {
            if (SingerMenuItems == null) {
                return;
            }
            HashSet<string>? matchedIds = null;
            if (!string.IsNullOrWhiteSpace(SingerSearch)) {
                matchedIds = TrigramSearch.FilterByQuery(
                    SingerManager.Inst.SingerGroups.Values.SelectMany(group => group),
                    singer => $"{singer.LocalizedName} {singer.Name} {singer.Id} {string.Join(" ", singer.LocalizedNames?.Values ?? Enumerable.Empty<string>())}",
                    SingerSearch).Select(singer => singer.Id).ToHashSet();
            }
            foreach (var item in recentSingerItems.Concat(groupedSingerItems)) {
                item.IsVisible = matchedIds == null || item.CommandParameter is USinger singer && matchedIds.Contains(singer.Id);
            }
            if (favoritesMenuItem?.Items != null) {
                foreach (var item in favoritesMenuItem.Items.OfType<SingerMenuItemViewModel>()) {
                    item.IsVisible = matchedIds == null || item.CommandParameter is USinger singer && matchedIds.Contains(singer.Id);
                }
                favoritesMenuItem.IsVisible = favoritesMenuItem.Items.Any(item => item.IsVisible);
            }
            foreach (var team in teamMenuItems) {
                team.IsVisible = team.Items?.Any(item => item.IsVisible) ?? false;
            }
            foreach (var group in groupMenuItems.Values) {
                group.IsVisible = group.Items?.Any(item => item.IsVisible) ?? false;
            }
            var anySingerVisible = recentSingerItems.Any(item => item.IsVisible)
                || favoritesMenuItem?.IsVisible == true
                || groupMenuItems.Values.Any(item => item.IsVisible);
            if (singerSearchSeparator != null) {
                singerSearchSeparator.IsVisible = anySingerVisible;
            }
            if (recentSeparator != null) {
                recentSeparator.IsVisible = true;
            }
        }

        public void RefreshSingers() {
            var items = new List<MenuItemViewModel>();
            items.Add(singerSearchMenuItem);
            singerSearchSeparator = new MenuItemViewModel { Header = "-", HeaderObj = "-", Height = 1 };
            items.Add(singerSearchSeparator);

            AddBatchTargetHeader(items);

            if (SingerManager.Inst.Singers.Count > 0) {
                var recent = Preferences.Default.RecentSingers
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => SingerManager.Inst.Singers.Values.FirstOrDefault(singer => singer.Id == id))
                .OfType<USinger>()
                .Select(CreateSingerMenuItem).ToArray();
                recentSingerItems.Clear();
                recentSingerItems.AddRange(recent);
                items.AddRange(recent);
                favoritesMenuItem = new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.favorite") + " ...",
                    HeaderObj = ThemeManager.GetString("tracks.favorite") + " ...",
                    Items = Preferences.Default.FavoriteSingers
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Select(id => SingerManager.Inst.Singers.Values.FirstOrDefault(singer => singer.Id == id))
                        .OfType<USinger>()
                        .LocalizedOrderBy(singer => singer.LocalizedName)
                        .Select(CreateSingerMenuItem).ToArray(),
                };
                items.Add(favoritesMenuItem);
                groupedSingerItems.Clear();
                teamMenuItems.Clear();
                groupMenuItems.Clear();
                var singerGroups = SingerManager.Inst.SingerGroups;
                var keys = singerGroups.Keys.OrderBy(k => k);
                foreach (var key in keys) {
                    var singers = singerGroups[key];
                    var directSingerItems = singers
                        .Where(singer => string.IsNullOrWhiteSpace(singer.Team))
                        .Select(CreateSingerMenuItem).ToArray();
                    groupedSingerItems.AddRange(directSingerItems);
                    var teamItems = singers
                        .Where(singer => !string.IsNullOrWhiteSpace(singer.Team))
                        .GroupBy(singer => singer.Team)
                        .OrderBy(group => group.Key)
                        .Select(group => {
                            var teamSingers = group
                                .LocalizedOrderBy(singer => singer.LocalizedName)
                                .Select(CreateSingerMenuItem).ToArray();
                            groupedSingerItems.AddRange(teamSingers);
                            var teamMenu = new SingerMenuItemViewModel {
                                Header = $"{group.Key} ...",
                                HeaderObj = $"{group.Key} ...",
                                Items = teamSingers,
                            };
                            teamMenuItems.Add(teamMenu);
                            return teamMenu;
                        }).ToArray();
                    var group = new MenuItemViewModel() {
                        Header = $"{key} ...",
                        HeaderObj = $"{key} ...",
                        Items = teamItems.Cast<MenuItemViewModel>().Concat(directSingerItems).ToArray(),
                    };
                    groupMenuItems[key] = group;
                    items.Add(group);
                }
            } else {
                items.Add(new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.nosinger"),
                    IsEnabled = false
                });
            }

            recentSeparator = new MenuItemViewModel() { // Separator
                Header = "-",
                HeaderObj = "-",
                Height = 1
            };
            items.Add(recentSeparator);
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.selectsinger") + " ...",
                Command = ReactiveCommand.Create(async () => {
                    var mainWindow = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                        ?.MainWindow as MainWindow;
                    if (mainWindow == null) {
                        return;
                    }
                    var dialog = new SingerSelectorDialog() {
                        DataContext = new SingerSelectorViewModel(Singer),
                    };
                    // Let the menu's opening key event finish before the modal
                    // window starts receiving keyboard input.
                    await Task.Delay(50);
                    await dialog.ShowDialog(mainWindow);
                    if (dialog.SelectedSinger != null) {
                        SelectSingerCommand.Execute(dialog.SelectedSinger).Subscribe();
                    }
                })
            });
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.clearsinger"),
                Command = ReactiveCommand.Create(() => {
                    if (HasSinger) {
                        SelectSingerCommand.Execute(null!).Subscribe();
                    }
                })
            });
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.installsinger"),
                Command = ReactiveCommand.Create(async () => {
                    var mainWindow = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                        ?.MainWindow as MainWindow;
                    if (mainWindow == null) {
                        return;
                    }
                    var file = await FilePicker.OpenFileAboutSinger(
                        mainWindow, "menu.tools.singer.install", FilePicker.ArchiveFiles);
                    if (file == null) {
                        return;
                    }
                    try {
                        if (file.EndsWith(Core.Vogen.VogenSingerInstaller.FileExt)) {
                            Core.Vogen.VogenSingerInstaller.Install(file);
                            return;
                        }
                        if (file.EndsWith(PackageManager.OudepExt)) {
                            await PackageManager.Inst.InstallFromFileAsync(file);
                            return;
                        }

                        var setup = new SingerSetupDialog() {
                            DataContext = new SingerSetupViewModel() {
                                ArchiveFilePath = file,
                            },
                        };
                        _ = setup.ShowDialog(mainWindow);
                        if (setup.Position.Y < 0) {
                            setup.Position = setup.Position.WithY(0);
                        }
                    } catch (Exception e) {
                        Log.Error(e, $"Failed to install singer {file}");
                        _ = await MessageBox.ShowError(mainWindow, new MessageCustomizableException($"Failed to install singer {file}", $"<translate:errors.failed.installsinger>: {file}", e));
                    }
                })
            });
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.opensingers"),
                Command = ReactiveCommand.Create(() => {
                    try {
                        OS.OpenFolder(PathManager.Inst.SingersPath);
                    } catch (Exception e) {
                        DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
                    }
                })
            });
            if (!string.IsNullOrWhiteSpace(PathManager.Inst.AdditionalSingersPath) && Directory.Exists(PathManager.Inst.AdditionalSingersPath)) {
                items.Add(new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.openaddsingers"),
                    Command = ReactiveCommand.Create(() => {
                        try {
                            OS.OpenFolder(PathManager.Inst.AdditionalSingersPath);
                        } catch (Exception e) {
                            DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
                        }
                    })
                });
            }
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("singers.refresh"),
                Command = ReactiveCommand.CreateFromTask(async () => {
                    DocManager.Inst.ExecuteCmd(new LoadingNotification(typeof(MainWindow), true, "singer"));
                    try {
                        await SingerManager.Inst.SearchAllSingersAsync();
                        DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
                    } finally {
                        DocManager.Inst.ExecuteCmd(new LoadingNotification(typeof(MainWindow), false, "singer"));
                    }
                })
            });

            SingerMenuItems = items;
            ApplySingerSearchFilter();
            this.RaisePropertyChanged(nameof(SingerMenuItems));
        }

        public Task RefreshSingersAsync() {
            RefreshSingers();
            return Task.CompletedTask;
        }

        public void ManuallyRaise() {
            var td = CurrentTrack;
            if (td == null) {
                return;
            }
            TrackName = td.TrackName;
            TrackAccentColor = ThemeManager.GetTrackColor(td.TrackColor).AccentColor;
            TrackColor = Preferences.Default.UseTrackColor
                ? ThemeManager.GetTrackColor(td.TrackColor)
                : ThemeManager.GetTrackColor("Blue");
            RefreshSelectionStyle();
            this.RaisePropertyChanged(nameof(Singer));
            this.RaisePropertyChanged(nameof(TrackNo));
            this.RaisePropertyChanged(nameof(TrackName));
            this.RaisePropertyChanged(nameof(TrackAccentColor));
            this.RaisePropertyChanged(nameof(TrackColor));
            this.RaisePropertyChanged(nameof(Phonemizer));
            this.RaisePropertyChanged(nameof(PhonemizerTag));
            this.RaisePropertyChanged(nameof(Renderer));
            Mute = td.Mute;
            Solo = td.Solo;
            Muted = td.Muted;
            MixFxEnabled = td.MixFx?.Enabled ?? false;
            if (!faderGestureOpen) {
                Volume = td.Volume;
                Pan = td.Pan;
            }
            RefreshAvatar();
        }

        public void Remove() {
            if (CurrentTrack == null) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.delete");
            DocManager.Inst.ExecuteCmd(new RemoveTrackCommand(trackId));
            DocManager.Inst.EndUndoGroup();
        }

        public void MoveUp() {
            var td = CurrentTrack;
            var tracks = DocManager.Inst.ProjectDoc.Tracks;
            if (td == null || tracks.Length == 0 || td.Id == tracks[0].Id) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.order");
            DocManager.Inst.ExecuteCmd(new MoveTrackCommand(trackId, td.TrackNo, true));
            DocManager.Inst.EndUndoGroup();
        }

        public void MoveDown() {
            var td = CurrentTrack;
            var tracks = DocManager.Inst.ProjectDoc.Tracks;
            if (td == null || tracks.Length == 0 || td.Id == tracks[^1].Id) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.order");
            DocManager.Inst.ExecuteCmd(new MoveTrackCommand(trackId, td.TrackNo, false));
            DocManager.Inst.EndUndoGroup();
        }

        public void Rename() {
            var td = CurrentTrack;
            if (td == null) {
                return;
            }
            var dialog = new TypeInDialog();
            dialog.Title = ThemeManager.GetString("tracks.rename");
            dialog.SetText(td.TrackName);
            dialog.onFinish = name => {
                var current = CurrentTrack;
                if (current != null && !string.IsNullOrWhiteSpace(name) && name != current.TrackName) {
                    DocManager.Inst.StartUndoGroup("command.track.setting");
                    this.TrackName = name;
                    DocManager.Inst.ExecuteCmd(new RenameTrackCommand(trackId, name));
                    DocManager.Inst.EndUndoGroup();
                }
            };
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null) {
                dialog.ShowDialog(desktop.MainWindow);
            }
        }

        public async void SelectTrackColor() {
            if (CurrentTrack == null) {
                return;
            }
            var dialog = new TrackColorDialog();
            dialog.DataContext = new TrackColorViewModel(trackId);

            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null) {
                await dialog.ShowDialog(desktop.MainWindow);
                var td = CurrentTrack;
                if (td != null) {
                    TrackAccentColor = ThemeManager.GetTrackColor(td.TrackColor).AccentColor;
                    TrackColor = Preferences.Default.UseTrackColor
                        ? ThemeManager.GetTrackColor(td.TrackColor)
                        : ThemeManager.GetTrackColor("Blue");
                    RefreshSelectionStyle();
                }
            }
        }

        public void Duplicate() {
            var doc = DocManager.Inst.ProjectDoc;
            var td = CurrentTrack;
            if (td == null) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.duplicate");
            int targetTrackNo = td.TrackNo + 1;
            var newTrack = CloneTrackDocForDuplicate(td, targetTrackNo);
            DocManager.Inst.ExecuteCmd(new AddTrackCommand(newTrack, targetTrackNo));
            foreach (var part in doc.Parts) {
                if (part.TrackNo != td.TrackNo) {
                    continue;
                }
                if (part is Core.Doc.VoicePartDoc vp) {
                    var clonedNotes = System.Collections.Immutable.ImmutableArray.CreateBuilder<Core.Doc.NoteDoc>(vp.Notes.Length);
                    for (int i = 0; i < vp.Notes.Length; i++) {
                        clonedNotes.Add(vp.Notes[i] with { Id = Guid.NewGuid() });
                    }
                    var clonedPart = vp with {
                        Id = Guid.NewGuid(),
                        TrackNo = targetTrackNo,
                        Notes = clonedNotes.MoveToImmutable(),
                    };
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(clonedPart));
                } else if (part is Core.Doc.WavePartDoc wp) {
                    var clonedPart = wp with {
                        Id = Guid.NewGuid(),
                        TrackNo = targetTrackNo,
                    };
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(clonedPart));
                    // Reuse or trigger wave data loading for the cloned wave part.
                    if (Core.Execution.AppSession.Current.WorkGraph.TryGetWaveData(wp.Id, out var existingWave) && existingWave != null) {
                        Core.Execution.AppSession.Current.WorkGraph.PublishWaveData(new Core.WorkGraph.WavePartData(
                            clonedPart.Id, existingWave.Key, existingWave.SampleRate, existingWave.Channels,
                            existingWave.Samples, existingWave.Peaks, existingWave.Missing));
                    }
                }
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void DuplicateSettings() {
            var td = CurrentTrack;
            if (td == null) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.duplicate");
            int targetTrackNo = td.TrackNo + 1;
            DocManager.Inst.ExecuteCmd(new AddTrackCommand(CloneTrackDocForDuplicate(td, targetTrackNo), targetTrackNo));
            DocManager.Inst.EndUndoGroup();
        }

        private static Core.Doc.TrackDoc CloneTrackDocForDuplicate(Core.Doc.TrackDoc source, int targetTrackNo) {
            return source with {
                Id = Guid.NewGuid(),
                TrackNo = targetTrackNo,
                TrackName = source.TrackName + "_copy",
                Solo = false,
            };
        }

        public void StandardizeSettings() {
            if (CurrentTrack is not { } source) {
                return;
            }
            var targetTracks = GetBatchTargetTracks();
            if (targetTracks.Count <= 1) {
                targetTracks = DocManager.Inst.ProjectDoc.Tracks.ToList();
            }
            DocManager.Inst.StartUndoGroup("command.track.setting");
            foreach (var target in targetTracks) {
                if (target.Id == source.Id) {
                    continue;
                }
                if (target.SingerId != source.SingerId) {
                    CopySingerToTrack(target, source.SingerId);
                }
                DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(target.Id, source.PhonemizerName));
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(target.Id, source.RendererSettings));
                DocManager.Inst.ExecuteCmd(new SetTracksMuteSoloCommand(new Dictionary<Guid, bool> { [target.Id] = source.Mute }, null));
                DocManager.Inst.ExecuteCmd(new SetTrackVolumeCommand(target.Id, source.Volume));
                DocManager.Inst.ExecuteCmd(new SetTrackPanCommand(target.Id, source.Pan));
                DocManager.Inst.ExecuteCmd(new ChangeTrackColorCommand(target.Id, source.TrackColor));
                DocManager.Inst.ExecuteCmd(new ConfigureExpressionsCommand(
                    DocManager.Inst.ProjectDoc.Expressions.Select(e => e.Value).ToArray(), target.Id, source.TrackExpressions.ToArray()));
            }
            DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(-1, true));
            DocManager.Inst.EndUndoGroup();
            MessageBus.Current.SendMessage(new TracksRefreshEvent());
            MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
            MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
        }

        public void RotateSelectedTrackSingers() {
            var targetTracks = GetBatchTargetTracks();
            if (targetTracks.Count <= 1) {
                targetTracks = DocManager.Inst.ProjectDoc.Tracks.ToList();
            }
            if (targetTracks.Count <= 1) {
                return;
            }
            var singers = targetTracks.Select(td => td.SingerId).ToList();
            DocManager.Inst.StartUndoGroup("command.track.singer");
            for (int i = 0; i < targetTracks.Count; i++) {
                CopySingerToTrack(targetTracks[i], singers[(i + 1) % singers.Count]);
            }
            DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(-1, true));
            DocManager.Inst.EndUndoGroup();
            MessageBus.Current.SendMessage(new TracksRefreshEvent());
            MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
        }

        public void VoiceColorRemapping() {
            var td = CurrentTrack;
            var singer = Singer;
            if (td != null && singer != null && singer.Found) {
                DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(td.TrackNo, false));
            }
        }

        public void OpenMixFxDialog() {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null) {
                if (DocManager.Inst.ProjectDoc.TryGetTrack(trackId, out _)) {
                    MixFxDialog.Open(desktop.MainWindow, trackId);
                }
            }
        }
    }
}
