using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reactive.Linq;
using static ReactiveUI.Primitives.SubscribeExtensions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DynamicData;
using DynamicData.Binding;
using OpenUtau.App.Util;
using OpenUtau.App.Views;
using OpenUtau.App.Roflofic;
using OpenUtau.Core;
using OpenUtau.Core.Render;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.ViewModels;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using ReactiveUI.Primitives;
using Serilog;
using SharpCompress;

namespace OpenUtau.App.ViewModels {
    public class NotesRefreshEvent { }
    public class PitchEditModePrefChangedEvent { }
    public class RealCurveRefreshEvent { }
    public class NotesSelectionEvent {
        public readonly UNote[] selectedNotes;
        public readonly UNote[] tempSelectedNotes;
        public NotesSelectionEvent(NoteSelectionViewModel selection) {
            selectedNotes = selection.ToArray();
            tempSelectedNotes = selection.TempSelectedNotes.ToArray();
        }
    }

    public partial class NotesViewModel : ViewModelBase, ICmdSubscriber {
        [Reactive] public partial Rect Bounds { get; set; }
        /// <summary>
        /// The ticks the piano roll can scroll over: the whole track of the open part, from the project
        /// start to the end of its last voice part. Ticks in the piano roll stay relative to the open part.
        /// </summary>
        public int TickCount => Part == null ? 480 * 4 : TrackEnd;
        int TrackEnd => OtherPartsOnTrack.Select(part => part.End).Append(Part!.End).Max();
        /// <summary>The voice parts on the open part's track other than the open part.</summary>
        public IEnumerable<UVoicePart> OtherPartsOnTrack => Part == null
            ? Enumerable.Empty<UVoicePart>()
            : Project.parts.OfType<UVoicePart>().Where(part => part != Part && part.trackNo == Part.trackNo);
        public int TrackCount => ViewConstants.MaxTone;
        [Reactive] public partial double TickWidth { get; set; }
        public double TrackHeightMin => ViewConstants.NoteHeightMin;
        public double TrackHeightMax => ViewConstants.NoteHeightMax;
        [Reactive] public partial double TrackHeight { get; set; }
        [Reactive] public partial int TickOrigin { get; set; }
        [Reactive] public partial double TickOffset { get; set; }
        [Reactive] public partial double TrackOffset { get; set; }
        [Reactive] public partial int SnapDiv { get; set; }
        [Reactive] public partial int Key { get; set; }
        [Reactive] public partial int ScaleMask { get; set; }
        public ObservableCollectionExtended<int> SnapTicks { get; } = new ObservableCollectionExtended<int>();
        [Reactive] public partial double PlayPosX { get; set; }
        [Reactive] public partial double PlayPosHighlightX { get; set; }
        [Reactive] public partial double PlayPosHighlightWidth { get; set; }
        [Reactive] public partial bool PlayPosWaitingRendering { get; set; }
        [Reactive] public partial int PlayPosTick { get; set; }
        [Reactive] public partial bool ShowTips { get; set; }
        [Reactive] public partial bool PlayTone { get; set; }
        [Reactive] public partial bool ShowVibrato { get; set; }
        [Reactive] public partial bool ShowPitch { get; set; }
        [Reactive] public partial bool ShowFinalPitch { get; set; }
        [Reactive] public partial bool LivePitchNormal { get; set; }
        [Reactive] public partial bool LivePitchFast { get; set; }
        [Reactive] public partial bool MergeNearbyPhrases { get; set; }
        [Reactive] public partial bool IsDiffSinger { get; set; }
        /// <summary>While on, dragging on the notes canvas paints take-lock ranges.</summary>
        [Reactive] public partial bool IsProtectBrush { get; set; }
        bool livePitchSyncing;
        [Reactive] public partial bool ShowWaveform { get; set; }
        [Reactive] public partial bool ShowRenderPhraseBoundaries { get; set; }
        [Reactive] public partial bool ShowRenderPhraseBoundariesButton { get; set; }
        [Reactive] public partial bool ShowPhoneme { get; set; }
        [Reactive] public partial bool ShowPhonemePanel { get; set; }
        [Reactive] public partial bool ShowPhonemePanelButton { get; set; }
        [Reactive] public partial bool PitchEditMode { get; set; }
        [Reactive] public partial double PitchEditDim { get; set; } = 59;
        [Reactive] public partial bool ShowNoteParams { get; set; }
        [Reactive] public partial bool ShowExpressions { get; set; }
        [Reactive] public partial bool ShowPlaybackVerticalFollow { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteHighlight { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteBounce { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteOrbit { get; set; }
        [Reactive] public partial bool ShowPlaybackPortraitSpin { get; set; }
        [Reactive] public partial bool ShowRainbowEffect { get; set; }
        [Reactive] public partial bool IsSnapOn { get; set; }
        [Reactive] public partial string SnapDivText { get; set; }
        [Reactive] public partial string KeyText { get; set; }
        [Reactive] public partial string ScaleText { get; set; }
        [Reactive] public partial Rect ExpBounds { get; set; }
        [Reactive] public partial string PrimaryKey { get; set; }
        [Reactive] public partial bool PrimaryKeyNotSupported { get; set; }
        [Reactive] public partial bool ShowCurveToolbar { get; set; }
        [Reactive] public partial string SecondaryKey { get; set; }
        [Reactive] public partial double ExpTrackHeight { get; set; }
        [Reactive] public partial double ExpShadowOpacity { get; set; }
        [Reactive] public partial double ExpHeightMin { get; set; }
        [Reactive] public partial double ExpHeightMax { get; set; }
        [Reactive] public partial UVoicePart? Part { get; set; }
        [Reactive] public partial Bitmap? Avatar { get; set; }
        [Reactive] public partial Bitmap? Portrait { get; set; }
        [Reactive] public partial Bitmap? BackgroundImage { get; set; }
        [Reactive] public partial double BackgroundImageOpacity { get; set; }
        [Reactive] public partial IBrush? PortraitMask { get; set; }
        [Reactive] public partial string WindowTitle { get; set; } = "Piano Roll";
        [Reactive] public partial SolidColorBrush TrackAccentColor { get; set; } = ThemeManager.GetTrackColor("Blue").AccentColor;
        public double ViewportTicks => viewportTicks.Value;
        public double ViewportTracks => viewportTracks.Value;
        public double SmallChangeX => smallChangeX.Value;
        public double SmallChangeY => smallChangeY.Value;
        /// <summary>The project start, relative to the open part.</summary>
        public double HScrollBarMin => -(Part?.position ?? 0);
        public double HScrollBarMax => Math.Max(HScrollBarMin, TickCount - (Part?.position ?? 0) - ViewportTicks);
        /// <summary>Limits a tick offset to where the piano roll can scroll.</summary>
        public double ClampTickOffset(double tickOffset) => Math.Clamp(tickOffset, HScrollBarMin, HScrollBarMax);
        public double VScrollBarMax => Math.Max(0, TrackCount - ViewportTracks);
        public UProject Project => DocManager.Inst.Project;
        [Reactive] public partial List<MenuItemViewModel> SnapDivs { get; set; }
        [Reactive] public partial List<MenuItemViewModel> Keys { get; set; }
        [Reactive] public partial List<MenuItemViewModel> Scales { get; set; }

        public ReactiveCommand<int, RxVoid> SetSnapUnitCommand { get; set; }
        public ReactiveCommand<int, RxVoid> SetKeyCommand { get; set; }
        public ReactiveCommand<string, RxVoid> SetScaleCommand { get; set; }

        // See the comments on TracksViewModel.playPosXToTickOffset
        private double playPosXToTickOffset => Bounds.Width != 0 ? ViewportTicks / Bounds.Width : 0;

        private readonly ObservableAsPropertyHelper<double> viewportTicks;
        private readonly ObservableAsPropertyHelper<double> viewportTracks;
        private readonly ObservableAsPropertyHelper<double> smallChangeX;
        private readonly ObservableAsPropertyHelper<double> smallChangeY;

        public readonly NoteSelectionViewModel Selection = new NoteSelectionViewModel();
        public UNote? SelectableNote;

        internal NotesViewModelHitTest HitTest;
        private int _lastNoteLength = 480;
        private string? portraitSource;
        private readonly object portraitLock = new object();
        private Bitmap? basePortrait;
        private readonly Dictionary<string, Bitmap> lipSyncBitmaps = new Dictionary<string, Bitmap>();
        private Bitmap? baseAvatar;
        private readonly Dictionary<string, Bitmap> lipSyncAvatarBitmaps = new Dictionary<string, Bitmap>();
        private string? currentVowel;
        private readonly LipSyncBlender portraitBlender;
        private readonly LipSyncBlender avatarBlender;
        private int userSnapDiv = -2;
        private int userKey => Project.key;
        private int playPosTick;
        private UNote[] playbackNotes = Array.Empty<UNote>();
        private PlaybackNote[] playbackTrackNotes = Array.Empty<PlaybackNote>();
        private DateTime playbackVerticalFollowLastFrame = DateTime.UtcNow;
        private double? playbackVerticalFollowTargetOffset;
        private const int PlaybackVerticalFollowOutlierThreshold = 12;

        public NotesViewModel() {
            portraitBlender = new LipSyncBlender(portraitLock, bmp => Portrait = bmp);
            LoadBackgroundImage();
            avatarBlender = new LipSyncBlender(portraitLock, bmp => Avatar = bmp);
            SnapDivs = new List<MenuItemViewModel>();
            SetSnapUnitCommand = ReactiveCommand.Create<int>(div => {
                userSnapDiv = div;
                UpdateSnapDiv();
            });

            Keys = new List<MenuItemViewModel>();
            SetKeyCommand = ReactiveCommand.Create<int>(key => {
                DocManager.Inst.StartUndoGroup("command.project.key");
                DocManager.Inst.ExecuteCmd(new KeyCommand(Project, key));
                DocManager.Inst.EndUndoGroup();
                UpdateKey();
            });

            SetScaleCommand = ReactiveCommand.Create<string>(scale => {
                if ((Project.scale ?? string.Empty) == (scale ?? string.Empty)) {
                    return;
                }
                DocManager.Inst.StartUndoGroup("command.project.scale");
                DocManager.Inst.ExecuteCmd(new ScaleCommand(Project, scale ?? string.Empty));
                DocManager.Inst.EndUndoGroup();
                UpdateKey();
            });
            Scales = MusicScales.All
                .Select(scale => new MenuItemViewModel {
                    Header = GetScaleName(scale),
                    Command = SetScaleCommand,
                    CommandParameter = scale.Id,
                }).ToList();

            viewportTicks = this.WhenAnyValue(x => x.Bounds, x => x.TickWidth)
                .Select(v => v.Item1.Width / Math.Max(v.Item2, ViewConstants.TickWidthMin))
                .ToProperty(this, x => x.ViewportTicks);
            viewportTracks = this.WhenAnyValue(x => x.Bounds, x => x.TrackHeight)
                .Select(v => v.Item1.Height / v.Item2)
                .ToProperty(this, x => x.ViewportTracks);
            smallChangeX = this.WhenAnyValue(x => x.ViewportTicks)
                .Select(w => w / 8)
                .ToProperty(this, x => x.SmallChangeX);
            smallChangeY = this.WhenAnyValue(x => x.ViewportTracks)
                .Select(h => h / 8)
                .ToProperty(this, x => x.SmallChangeY);
            this.WhenAnyValue(x => x.Bounds)
                .Subscribe(_ => {
                    OnXZoomed(new Point(), 0);
                    OnYZoomed(new Point(), 0);
                });

            this.WhenAnyValue(x => x.TickWidth)
                .Subscribe(tickWidth => {
                    UpdateSnapDiv();
                    SetPlayPos(DocManager.Inst.playPosTick, false);
                });
            this.WhenAnyValue(x => x.TickOffset)
                .Subscribe(tickOffset => {
                    SetPlayPos(DocManager.Inst.playPosTick, false);
                });
            this.WhenAnyValue(x => x.ExpBounds, x => x.PrimaryKey)
                .Subscribe(t => {
                    UExpressionDescriptor? descriptor = null;
                    if (t.Item2 != null) {
                        UExpressionDescriptor trackDesc = default!;
                        bool hasTrackDesc = Part != null && Project.tracks[Part.trackNo]
                            .TryGetExpDescriptor(Project, t.Item2, out trackDesc);
                        if (hasTrackDesc) {
                            descriptor = trackDesc;
                        } else if (Project.expressions.TryGetValue(t.Item2, out var projDesc)) {
                            descriptor = projDesc;
                        }
                    }
                    if (descriptor != null) {
                        if (descriptor.type == UExpressionType.Options) {
                            int numOptions = Math.Max(descriptor.options.Length, 1);
                            ExpTrackHeight = t.Item1.Height / numOptions;
                            ExpShadowOpacity = 0;
                        } else {
                            ExpTrackHeight = 0;
                        }
                        ShowCurveToolbar = descriptor.type == UExpressionType.Curve;
                    } else {
                        ExpTrackHeight = 0;
                        ExpShadowOpacity = 0.3;
                        ShowCurveToolbar = false;
                    }
                });
            this.WhenAnyValue(x => x.Project)
                .Subscribe(project => {
                    if (project == null) {
                        return;
                    }
                    SnapDivs.Clear();
                    SnapDivs.Add(new MenuItemViewModel {
                        Header = ThemeManager.GetString("pianoroll.toggle.snap.auto"),
                        Command = SetSnapUnitCommand,
                        CommandParameter = -2,
                    });
                    SnapDivs.Add(new MenuItemViewModel {
                        Header = ThemeManager.GetString("pianoroll.toggle.snap.autotriplet"),
                        Command = SetSnapUnitCommand,
                        CommandParameter = -3,
                    });
                    SnapDivs.AddRange(MusicMath.GetSnapDivs(project.resolution)
                        .Select(div => new MenuItemViewModel {
                            Header = $"1/{div}",
                            Command = SetSnapUnitCommand,
                            CommandParameter = div,
                        }));
                    Keys.Clear();
                    Keys.AddRange(MusicMath.KeysInOctave
                        .Select((key, index) => new MenuItemViewModel {
                            Header = $"1={key.Item1}",
                            Command = SetKeyCommand,
                            CommandParameter = index,
                        }));
                });

            ShowTips = Preferences.Default.ShowTips;
            IsSnapOn = true;
            SnapDivText = string.Empty;
            KeyText = string.Empty;
            ScaleText = string.Empty;

            PlayTone = Preferences.Default.PlayTone;
            this.WhenAnyValue(x => x.PlayTone)
             .Subscribe(playTone => {
                 Preferences.Default.PlayTone = playTone;
                 Preferences.Save();
             });
            ApplyLivePitchModeFromPreferences();
            this.WhenAnyValue(x => x.LivePitchNormal)
                .Subscribe(checkedNormal => {
                    if (livePitchSyncing) {
                        return;
                    }
                    if (checkedNormal) {
                        SetLivePitchMode(LivePitchMode.Normal);
                    } else if (Preferences.Default.RealTimePitchMode == (int)LivePitchMode.Normal) {
                        SetLivePitchMode(LivePitchMode.Off);
                    }
                });
            this.WhenAnyValue(x => x.LivePitchFast)
                .Subscribe(checkedFast => {
                    if (livePitchSyncing) {
                        return;
                    }
                    if (checkedFast) {
                        SetLivePitchMode(LivePitchMode.Fast);
                    } else if (Preferences.Default.RealTimePitchMode == (int)LivePitchMode.Fast) {
                        SetLivePitchMode(LivePitchMode.Off);
                    }
                });
            MergeNearbyPhrases = Preferences.Default.DiffSingerMergeNearbyPhrases;
            this.WhenAnyValue(x => x.MergeNearbyPhrases)
                .Subscribe(merge => {
                    // The reactive idiom echoes the initial value on subscribe;
                    // skip it so startup does not re-validate the project.
                    if (Preferences.Default.DiffSingerMergeNearbyPhrases == merge) {
                        return;
                    }
                    Preferences.Default.DiffSingerMergeNearbyPhrases = merge;
                    Preferences.Save();
                    // Phrase grouping is baked in at validate time, so re-validate
                    // to re-group every DiffSinger part, then let the background
                    // (pre-)render pick up the new phrase hashes.
                    DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
                    DocManager.Inst.ExecuteCmd(new PreRenderNotification());
                });
            ShowVibrato = Preferences.Default.ShowVibrato;
            this.WhenAnyValue(x => x.ShowVibrato)
            .Subscribe(showVibrato => {
                Preferences.Default.ShowVibrato = showVibrato;
                Preferences.Save();
            });
            ShowPitch = Preferences.Default.ShowPitch;
            this.WhenAnyValue(x => x.ShowPitch)
            .Subscribe(showPitch => {
                Preferences.Default.ShowPitch = showPitch;
                Preferences.Save();
            });
            ShowFinalPitch = Preferences.Default.ShowFinalPitch;
            this.WhenAnyValue(x => x.ShowFinalPitch)
            .Subscribe(showFinalPitch => {
                Preferences.Default.ShowFinalPitch = showFinalPitch;
                Preferences.Save();
            });
            ShowWaveform = Preferences.Default.ShowWaveform;
            this.WhenAnyValue(x => x.ShowWaveform)
            .Subscribe(showWaveform => {
                Preferences.Default.ShowWaveform = showWaveform;
                Preferences.Save();
            });
            ShowRenderPhraseBoundaries = Preferences.Default.DiffSingerShowRenderPhraseBoundaries;
            this.WhenAnyValue(x => x.ShowRenderPhraseBoundaries)
                .Subscribe(show => {
                Preferences.Default.DiffSingerShowRenderPhraseBoundaries = show;
                Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            ShowPhoneme = Preferences.Default.ShowPhoneme;
            this.WhenAnyValue(x => x.ShowPhoneme)
            .Subscribe(showPhoneme => {
                Preferences.Default.ShowPhoneme = showPhoneme;
                Preferences.Save();
            });
            ShowPhonemePanel = Preferences.Default.ShowPhonemePanel;
            this.WhenAnyValue(x => x.ShowPhonemePanel)
            .Subscribe(showPhonemePanel => {
                Preferences.Default.ShowPhonemePanel = showPhonemePanel;
                Preferences.Save();
                MessageBus.Current.SendMessage(new NotesRefreshEvent());
            });
            ShowPlaybackNoteHighlight = Preferences.Default.ShowPlaybackNoteHighlight;
            this.WhenAnyValue(x => x.ShowPlaybackNoteHighlight)
                .Skip(1)
                .Subscribe(showPlaybackNoteHighlight => {
                    Preferences.Default.ShowPlaybackNoteHighlight = showPlaybackNoteHighlight;
                    Preferences.Save();
                });
            ShowPlaybackNoteBounce = Preferences.Default.ShowPlaybackNoteBounce;
            this.WhenAnyValue(x => x.ShowPlaybackNoteBounce)
                .Skip(1)
                .Subscribe(showPlaybackNoteBounce => {
                    Preferences.Default.ShowPlaybackNoteBounce = showPlaybackNoteBounce;
                    Preferences.Save();
                });
            ShowPlaybackNoteOrbit = Preferences.Default.ShowPlaybackNoteOrbit;
            this.WhenAnyValue(x => x.ShowPlaybackNoteOrbit)
                .Skip(1)
                .Subscribe(showPlaybackNoteOrbit => {
                    Preferences.Default.ShowPlaybackNoteOrbit = showPlaybackNoteOrbit;
                    Preferences.Save();
                });
            ShowPlaybackPortraitSpin = Preferences.Default.ShowPlaybackPortraitSpin;
            this.WhenAnyValue(x => x.ShowPlaybackPortraitSpin)
                .Skip(1)
                .Subscribe(value => {
                    Preferences.Default.ShowPlaybackPortraitSpin = value;
                    Preferences.Save();
                });
            ShowRainbowEffect = Preferences.Default.ShowRainbowEffect;
            RofloficEffects.SetRainbowEnabled(ShowRainbowEffect);
            this.WhenAnyValue(x => x.ShowRainbowEffect)
                .Skip(1)
                .Subscribe(showRainbowEffect => {
                    Preferences.Default.ShowRainbowEffect = showRainbowEffect;
                    Preferences.Save();
                    RofloficEffects.SetRainbowEnabled(showRainbowEffect);
                });
            ShowExpressions = Preferences.Default.ShowExpressions;
            this.WhenAnyValue(x => x.ShowExpressions)
            .Subscribe(showExpressions => {
                ExpHeightMin = showExpressions
                    ? ViewConstants.ExpHeightMin : 0;
                ExpHeightMax = showExpressions
                    ? ViewConstants.ExpHeightMax : 0;
                Preferences.Default.ShowExpressions = showExpressions;
                Preferences.Save();
            });
            ShowNoteParams = Preferences.Default.ShowNoteParams;
            this.WhenAnyValue(x => x.ShowNoteParams)
            .Subscribe(showNoteParams => {
                Preferences.Default.ShowNoteParams = showNoteParams;
                Preferences.Save();
            });
            ShowPlaybackVerticalFollow = Preferences.Default.ShowPlaybackVerticalFollow;
            this.WhenAnyValue(x => x.ShowPlaybackVerticalFollow)
                .Skip(1)
                .Subscribe(showPlaybackVerticalFollow => {
                    Preferences.Default.ShowPlaybackVerticalFollow = showPlaybackVerticalFollow;
                    Preferences.Save();
                    ResetPlaybackVerticalFollow();
                });

            TickWidth = ViewConstants.PianoRollTickWidthDefault;
            TrackHeight = ViewConstants.NoteHeightDefault;
            TrackOffset = 4 * 12 + 6;
            if (Preferences.Default.ShowTips) {
                Preferences.Default.ShowTips = false;
                Preferences.Save();
            }
            PrimaryKey = Core.Format.Ustx.VEL;
            SecondaryKey = Core.Format.Ustx.VOL;

            HitTest = new NotesViewModelHitTest(this);
            DocManager.Inst.AddSubscriber(this);

            this.WhenAnyValue(x => x.Part)
                .Subscribe(p => {
                    MessageBus.Current.SendMessage(new PianoRollOpenPartChangedEvent(p));
                    PublishPianoRollViewport();
                });

            this.WhenAnyValue(x => x.TickOffset, x => x.ViewportTicks, x => x.Bounds)
                .Subscribe(_ => PublishPianoRollViewport());

            MessageBus.Current.Listen<PianorollRefreshEvent>()
                .Subscribe(e => {
                    switch (e.refreshItem) {
                        case "Part":
                            if (Part == null || Project == null) {
                                UnloadPart();
                            } else {
                                LoadPart(Part, Project);
                            }
                            break;
                        case "Portrait":
                            LoadPortrait(Part, Project);
                            break;
                        case "Background":
                            LoadBackgroundImage();
                            break;
                        case "TrackColor":
                            LoadTrackColor(Part, Project);
                            break;
                    }
                });
            MessageBus.Current.Listen<CurveSelectionEvent>()
                .Subscribe(e => {
                    Selection.SelectNone();
                    MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
                });
            MessageBus.Current.Listen<CurveCopyEvent>()
                .Subscribe(e => {
                    DocManager.Inst.NotesClipboard?.Clear();
                });
        }

        private void UpdateSnapDiv() {
            if (userSnapDiv > 0) {
                SnapDiv = userSnapDiv;
                SnapDivText = $"1/{userSnapDiv}";
                return;
            }
            MusicMath.GetSnapUnit(
                Project.resolution,
                ViewConstants.PianoRollMinTicklineWidth / TickWidth,
                userSnapDiv % 3 == 0,
                out int ticks,
                out int div);
            SnapDiv = div;
            SnapDivText = $"(1/{div})";
        }

        private void UpdateKey() {
            Key = userKey;
            KeyText = "1=" + MusicMath.KeysInOctave[userKey].Item1;
            var scale = MusicScales.Get(Project.scale);
            ScaleMask = scale.Mask;
            ScaleText = scale.Mask == 0
                ? GetScaleName(scale)
                : $"{MusicMath.KeysInOctave[userKey].Item1} {GetScaleName(scale)}";
        }

        private static string GetScaleName(MusicScales.Scale scale) {
            string id = string.IsNullOrEmpty(scale.Id) ? "off" : scale.Id;
            return ThemeManager.TryGetString($"pianoroll.scale.{id}", out var name) ? name : scale.Name;
        }

        public void OnXZoomed(Point position, double delta) {
            bool recenter = true;
            if (TickOffset == HScrollBarMin && position.X < 0.1) {
                recenter = false;
            }
            double center = TickOffset + position.X * ViewportTicks;
            double tickWidth = TickWidth * (1.0 + delta * 2);
            tickWidth = Math.Clamp(tickWidth, ViewConstants.PianoRollTickWidthMin, ViewConstants.PianoRollTickWidthMax);
            tickWidth = Math.Max(tickWidth, Bounds.Width / TickCount);
            TickWidth = tickWidth;
            double tickOffset = recenter
                    ? center - position.X * ViewportTicks
                    : TickOffset;
            TickOffset = ClampTickOffset(tickOffset);
            Notify();
        }

        public void OnYZoomed(Point position, double delta) {
            double center = TrackOffset + position.Y * ViewportTracks;
            double trackHeight = TrackHeight * (1.0 + delta * 2);
            trackHeight = Math.Clamp(trackHeight, ViewConstants.NoteHeightMin, ViewConstants.NoteHeightMax);
            trackHeight = Math.Max(trackHeight, Bounds.Height / TrackCount);
            TrackHeight = trackHeight;
            double trackOffset = center - position.Y * ViewportTracks;
            TrackOffset = Math.Clamp(trackOffset, 0, VScrollBarMax);
            Notify();
        }

        private void Notify() {
            this.RaisePropertyChanged(nameof(TickCount));
            this.RaisePropertyChanged(nameof(HScrollBarMin));
            this.RaisePropertyChanged(nameof(HScrollBarMax));
            this.RaisePropertyChanged(nameof(ViewportTicks));
            this.RaisePropertyChanged(nameof(TrackCount));
            this.RaisePropertyChanged(nameof(VScrollBarMax));
            this.RaisePropertyChanged(nameof(ViewportTracks));
            PublishPianoRollViewport();
        }

        void PublishPianoRollViewport() {
            if (Part == null || ViewportTicks <= 0) {
                MessageBus.Current.SendMessage(new PianoRollViewportChangedEvent(0, 0));
                return;
            }
            MessageBus.Current.SendMessage(new PianoRollViewportChangedEvent(TickOffset, ViewportTicks));
        }

        /// <summary>
        /// Convert mouse position in piano roll window to tick in part
        /// </summary>
        /// <param name="point">Mouse position</param>
        /// <returns>Tick position related to the beginning of the part</returns>
        public int PointToTick(Point point) {
            return (int)(point.X / TickWidth + TickOffset);
        }

        public void TickToLineTick(int tick, out int left, out int right) {
            if (SnapTicks.Count == 0) {
                left = 0;
                right = Project.resolution;
                return;
            }
            if (tick + TickOrigin < SnapTicks[0] && tick + TickOrigin >= 0 && SnapDiv > 0 && TickWidth > 0) {
                LineTickFromGrid(tick + TickOrigin, out left, out right);
                left -= TickOrigin;
                right -= TickOrigin;
                return;
            }
            int index = SnapTicks.BinarySearch(tick + TickOrigin);
            if (index < 0) {
                index = ~index - 1;
            }
            if (0 >= SnapTicks.Count - 2) {
                left = right = tick;
                return;
            }
            index = Math.Clamp(index, 0, SnapTicks.Count - 2);
            left = SnapTicks[index] - TickOrigin;
            right = SnapTicks[index + 1] - TickOrigin;
        }

        private void LineTickFromGrid(int absTick, out int left, out int right) {
            var axis = Project.timeAxis;
            int snapUnit = Project.resolution * 4 / SnapDiv;
            while (snapUnit > 0 && snapUnit * TickWidth < ViewConstants.MinTicklineWidth) {
                snapUnit *= 2;
            }
            double minLineTick = ViewConstants.MinTicklineWidth / TickWidth;
            var timeSig = axis.TimeSignatureAtTick(absTick);
            axis.TickPosToBarBeat(absTick, out int bar, out int beat, out int remainingTicks);
            int barTick = axis.BarBeatToTickPos(bar, 0);
            int nextBarTick = axis.BarBeatToTickPos(bar + 1, 0);
            int ticksPerBeat = Project.resolution * 4 * timeSig.beatPerBar / timeSig.beatUnit;
            int ticksPerLine = snapUnit;
            if (ticksPerBeat < snapUnit) {
                ticksPerLine = ticksPerBeat;
            } else if (ticksPerBeat % snapUnit != 0) {
                ticksPerLine = ticksPerBeat > minLineTick ? ticksPerBeat : nextBarTick - barTick;
            }
            if (ticksPerLine <= 0) {
                left = barTick;
                right = nextBarTick;
                return;
            }
            left = barTick + (absTick - barTick) / ticksPerLine * ticksPerLine;
            right = Math.Min(left + ticksPerLine, nextBarTick);
        }

        public void PointToLineTick(Point point, out int left, out int right) {
            int tick = PointToTick(point);
            TickToLineTick(tick, out left, out right);
        }

        public int PointToTone(Point point) {
            return ViewConstants.MaxTone - 1 - (int)(point.Y / TrackHeight + TrackOffset);
        }
        public double PointToToneDouble(Point point) {
            return ViewConstants.MaxTone - 1 - (point.Y / TrackHeight + TrackOffset) + 0.5;
        }
        public Point TickToneToPoint(double tick, double tone) {
            return new Point(
                (tick - TickOffset) * TickWidth,
                (ViewConstants.MaxTone - 1 - tone - TrackOffset) * TrackHeight);
        }
        public Point TickToneToPoint(Vector2 tickTone) {
            return TickToneToPoint(tickTone.X, tickTone.Y);
        }
        public Size TickToneToSize(double ticks, double tone) {
            return new Size(ticks * TickWidth, tone * TrackHeight);
        }

        public UNote? MaybeAddNote(Point point, bool useLastLength) {
            if (Part == null) {
                return null;
            }
            var project = DocManager.Inst.Project;
            int tone = PointToTone(point);
            if (tone >= ViewConstants.MaxTone || tone < 0) {
                return null;
            }
            int snapUnit = project.resolution * 4 / SnapDiv;
            int tick = PointToTick(point);
            // The piano roll also shows the track before the open part, where its notes can't go.
            if (tick < 0) {
                return null;
            }
            int snappedTick = (int)Math.Floor((double)tick / snapUnit) * snapUnit;
            UNote note = project.CreateNote(tone, snappedTick,
                useLastLength ? _lastNoteLength : IsSnapOn ? snapUnit : 15);
            DocManager.Inst.ExecuteCmd(new AddNoteCommand(Part, note));
            return note;
        }

        private void LoadPart(UPart part, UProject project) {
            if (!(part is UVoicePart)) {
                return;
            }
            UnloadPart();
            Part = part as UVoicePart;
            RebuildPlaybackNoteIndex();
            ResetPlaybackVerticalFollow();
            OnPartModified();
            LoadPortrait(part, project);
            LoadWindowTitle(part, project);
            LoadTrackColor(part, project);
            UpdateKey();
        }

        //If PortraitHeight is 0, the default behaviour is resizing any image taller than 800px to 800px,
        //and keeping the sizes of images shorter than 800px unchanged.
        //If PortraitHeight isn't 0, then the image will be resized to the specified height.
        private Bitmap ResizePortrait(Bitmap Portrait, int PortraitHeight) {
            int targetHeight;
            if (PortraitHeight == 0) {
                if (Portrait.Size.Height > 800) {
                    targetHeight = 800;
                } else {
                    return Portrait;
                }
            } else {
                targetHeight = PortraitHeight;
            }
            int targetWidth = (int)Math.Round(targetHeight * Portrait.Size.Width / Portrait.Size.Height);
            if (targetWidth == 0) {
                targetWidth = 1;
            }
            return Portrait.CreateScaledBitmap(new PixelSize(targetWidth, targetHeight));
        }

        private void LoadBackgroundImage() {
            var path = Preferences.Default.PianoRollBackgroundImage;
            var old = BackgroundImage;
            Bitmap? next = null;
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) {
                try {
                    using var stream = File.OpenRead(path);
                    next = Bitmap.DecodeToWidth(stream, 2560);
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load background image {path}");
                }
            }
            BackgroundImageOpacity = Preferences.Default.PianoRollBackgroundOpacity;
            BackgroundImage = next;
            old?.Dispose();
        }

        private void LoadPortrait(UPart? part, UProject? project) {
            if (part == null || project == null) {
                lock (portraitLock) {
                    DisposeAvatars();
                    DisposePortraits();
                    portraitSource = null;
                }
                return;
            }
            var singer = project.tracks[part.trackNo].Singer;
            lock (portraitLock) {
                DisposeAvatars();
                if (singer != null && singer.AvatarData != null && Preferences.Default.ShowIcon) {
                    try {
                        using (var stream = new MemoryStream(singer.AvatarData)) {
                            baseAvatar = new Bitmap(stream);
                        }
                        LoadLipSyncAvatars(singer);
                        currentVowel = null;
                        Avatar = baseAvatar;
                    } catch (Exception e) {
                        DisposeAvatars();
                        Log.Error(e, $"Failed to load Avatar {singer.Avatar}");
                    }
                }
            }
            if (singer == null || string.IsNullOrEmpty(singer.Portrait) || !Preferences.Default.ShowPortrait || Preferences.Default.LowPerformanceMode) {
                lock (portraitLock) {
                    DisposePortraits();
                    portraitSource = null;
                }
                return;
            }
            if (portraitSource != singer.Portrait) {
                lock (portraitLock) {
                    DisposePortraits();
                    portraitSource = null;
                }
                PortraitMask = new SolidColorBrush(Avalonia.Media.Colors.White, singer.PortraitOpacity);
                Task.Run(() => {
                    lock (portraitLock) {
                        try {
                            var data = singer.LoadPortrait();
                            if (data == null) {
                                DisposePortraits();
                                portraitSource = null;
                            } else {
                                using (var stream = new MemoryStream(data)) {
                                    basePortrait = ResizePortrait(new Bitmap(stream), singer.PortraitHeight);
                                }
                                LoadLipSyncPortraits(singer);
                                currentVowel = null;
                                Portrait = basePortrait;
                                portraitSource = singer.Portrait;
                            }
                        } catch (Exception e) {
                            DisposePortraits();
                            portraitSource = null;
                            Log.Error(e, $"Failed to load Portrait {singer.Portrait}");
                        }
                    }
                });
            }
        }

        private void LoadLipSyncPortraits(USinger singer) {
            var map = singer.LipSyncPortraits;
            if (map == null || map.Count == 0) {
                return;
            }
            foreach (var key in LipSync.Visemes) {
                try {
                    var data = singer.LoadLipSyncPortrait(key);
                    if (data != null) {
                        using var stream = new MemoryStream(data);
                        lipSyncBitmaps[key] = ResizePortrait(new Bitmap(stream), singer.PortraitHeight);
                    }
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load lipsync portrait '{key}' for {singer.Name}");
                }
            }
        }

        private void LoadLipSyncAvatars(USinger singer) {
            var map = singer.LipSyncAvatars;
            if (map == null || map.Count == 0) {
                return;
            }
            foreach (var key in LipSync.Visemes) {
                try {
                    var data = singer.LoadLipSyncAvatar(key);
                    if (data != null) {
                        using var stream = new MemoryStream(data);
                        lipSyncAvatarBitmaps[key] = new Bitmap(stream);
                    }
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load lipsync avatar '{key}' for {singer.Name}");
                }
            }
        }

        private void DisposePortraits() {
            portraitBlender.Reset();
            Portrait = null;
            basePortrait?.Dispose();
            basePortrait = null;
            foreach (var bmp in lipSyncBitmaps.Values) {
                bmp.Dispose();
            }
            lipSyncBitmaps.Clear();
            currentVowel = null;
        }

        private void DisposeAvatars() {
            avatarBlender.Reset();
            Avatar = null;
            baseAvatar?.Dispose();
            baseAvatar = null;
            foreach (var bmp in lipSyncAvatarBitmaps.Values) {
                bmp.Dispose();
            }
            lipSyncAvatarBitmaps.Clear();
        }

        private void UpdateLipSync(int relTick) {
            if (lipSyncBitmaps.Count == 0 && lipSyncAvatarBitmaps.Count == 0) {
                return;
            }
            if (!Monitor.TryEnter(portraitLock)) {
                return;
            }
            try {
                string? viseme = Preferences.Default.LipSyncEnabled ? ComputeViseme(relTick) : null;
                if (viseme == currentVowel) {
                    return;
                }
                currentVowel = viseme;
                bool smooth = Preferences.Default.LipSyncInterpolation;
                if (basePortrait != null && lipSyncBitmaps.Count > 0) {
                    Bitmap? next = null;
                    if (viseme != null) {
                        lipSyncBitmaps.TryGetValue(viseme, out next);
                    }
                    portraitBlender.Show(next ?? basePortrait, smooth);
                }
                if (baseAvatar != null && lipSyncAvatarBitmaps.Count > 0) {
                    Bitmap? next = null;
                    if (viseme != null) {
                        lipSyncAvatarBitmaps.TryGetValue(viseme, out next);
                    }
                    avatarBlender.Show(next ?? baseAvatar, smooth);
                }
            } finally {
                Monitor.Exit(portraitLock);
            }
        }

        private string? ComputeViseme(int relTick) {
            if (!PlaybackClock.IsActive) {
                return null;
            }
            var part = Part;
            if (part == null) {
                return "n";
            }
            try {
                int lead = LipSync.LeadTick(Project, part.position + relTick) - part.position;
                return LipSync.VisemeAt(part.phonemes, lead) ?? "n";
            } catch {
                return currentVowel;
            }
        }

        private void LoadWindowTitle(UPart? part, UProject? project) {
            if (part == null || project == null) {
                WindowTitle = "Piano Roll";
                return;
            }
            WindowTitle = project.tracks[part.trackNo].TrackName + " - " + part.DisplayName;
        }

        private void LoadTrackColor(UPart? part, UProject? project) {
            if (part == null || project == null) {
                TrackAccentColor = ThemeManager.GetTrackColor("Blue").AccentColor;
                ThemeManager.ChangePianorollColor("Blue");
                return;
            }
            TrackAccentColor = ThemeManager.GetTrackColor(project.tracks[part.trackNo].TrackColor).AccentColor;
            string name = Preferences.Default.UseTrackColor
                ? project.tracks[part.trackNo].TrackColor
                : "Blue";
            ThemeManager.ChangePianorollColor(name);
        }

        private void UnloadPart() {
            DeselectNotes();
            Part = null;
            playbackNotes = Array.Empty<UNote>();
            playbackTrackNotes = Array.Empty<PlaybackNote>();
            playbackIndexDirty = true;
            ResetPlaybackVerticalFollow();
            LoadPortrait(null, null);
            LoadWindowTitle(null, null);
        }

        private void OnPartModified() {
            if (Part == null) {
                return;
            }
            TickOrigin = Part.position;
            UpdateRenderPhraseBoundariesButton();
            UpdatePhonemePanelButton();
            UpdateIsDiffSinger();
            Notify();
            // The other parts' notes are indexed relative to the open part.
            RebuildPlaybackNoteIndex();
        }

        private void UpdateRenderPhraseBoundariesButton() {
            if (Part == null || Project == null || Part.trackNo < 0 || Part.trackNo >= Project.tracks.Count) {
                ShowRenderPhraseBoundariesButton = false;
                return;
            }
            var settings = Project.tracks[Part.trackNo].RendererSettings;
            var renderer = settings?.renderer ?? settings?.Renderer?.ToString();
            ShowRenderPhraseBoundariesButton = string.Equals(renderer, Renderers.DIFFSINGER, StringComparison.OrdinalIgnoreCase)
                || string.Equals(renderer, Renderers.ENUNU, StringComparison.OrdinalIgnoreCase);
        }

        private void UpdatePhonemePanelButton() {
            if (Part == null || Project == null || Part.trackNo < 0 || Part.trackNo >= Project.tracks.Count) {
                ShowPhonemePanelButton = false;
                return;
            }
            var settings = Project.tracks[Part.trackNo].RendererSettings;
            var renderer = settings?.renderer ?? settings?.Renderer?.ToString();
            bool isClassic = string.Equals(renderer, Renderers.CLASSIC, StringComparison.OrdinalIgnoreCase)
                || (renderer?.StartsWith("WORLDLINE", StringComparison.OrdinalIgnoreCase) ?? false);
            ShowPhonemePanelButton = !isClassic;
        }

        void UpdateIsDiffSinger() {
            if (Project == null || Part == null || Part.trackNo < 0 || Part.trackNo >= Project.tracks.Count) {
                IsDiffSinger = false;
                return;
            }
            var track = Project.tracks[Part.trackNo];
            var renderer = track.RendererSettings.Renderer;
            IsDiffSinger = renderer?.SingerType == USingerType.DiffSinger
                || track.Singer?.SingerType == USingerType.DiffSinger;
            if (!IsDiffSinger) {
                IsProtectBrush = false;
            }
        }

        private void DeselectNote(UNote note) {
            if (Selection.Remove(note)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
            }
        }

        public void DeselectNotes() {
            Selection.SelectNone();
            MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
        }

        public void ToggleSelectNote(UNote note) {
            /// <summary>
            /// Change the selection state of a note without affecting the selection state of the other notes.
            /// Add it to selection if it isn't selected, or deselect it if it is already selected.
            /// </summary>
            if (Part == null) {
                return;
            }
            if (Selection.Contains(note)) {
                DeselectNote(note);
            } else {
                SelectNote(note, false);
            }
        }

        public void SelectNote(UNote note) {
            /// <summary>
            /// Select a note and deselect all the other notes.
            /// </summary>
            SelectNote(note, true);
        }
        public void SelectNote(UNote note, bool deselectExisting) {
            if (Part == null) {
                return;
            }
            if (deselectExisting ? Selection.Select(note) : Selection.Add(note)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
            }
        }
        public void MoveSelection(int delta) {
            if (Selection.Move(delta)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
                ScrollIntoView(Selection.Head!);
            }
        }
        public void ExtendSelection(int delta) {
            if (Selection.Resize(delta)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
                ScrollIntoView(Selection.Head!);
            }
        }
        public void ExtendSelection(UNote note) {
            if (Selection.SelectTo(note)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
            }
        }

        public void MoveCursor(int delta) {
            if (!Selection.IsEmpty) {
                MoveSelection(delta);
                return;
            }
            var target = Part!.notes.FirstOrDefault();
            if (target == null) {
                return;
            }
            var centerTick = TickOffset + ViewportTicks * 0.5;
            // get closest note to center, without going over
            while (target.Next != null && (target!.position < TickOffset || target!.Next.position < centerTick)) {
                target = target.Next;
            }
            SelectNote(target);
            ScrollIntoView(target);
        }

        public void SelectAllNotes() {
            if (Part == null) {
                return;
            }
            Selection.Select(Part);
            MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
        }

        public void SelectNotesUntil(UNote note) {
            if (Part == null) {
                return;
            }
            if (Part.notes.Intersect(Selection).ToList().Count == 0) {
                SelectNote(note);
                return;
            }
            var thisIndex = Part.notes.IndexOf(note);
            if (thisIndex < 0) {
                return;
            }
            var firstSelectedNote = Part.notes.FirstOrDefault(x => Selection.Contains(x));
            if (firstSelectedNote == null) {
                return;
            }
            var rangeStart = Part.notes.IndexOf(firstSelectedNote);
            var lastSelectedNote = Part.notes.LastOrDefault(x => Selection.Contains(x));
            if (lastSelectedNote == null) {
                return;
            }
            var rangeEndInclusive = Part.notes.IndexOf(lastSelectedNote);
            int rangeToAddStart;
            int rangeToAddEndInclusive;
            if (thisIndex < rangeStart) {
                rangeToAddStart = thisIndex;
                rangeToAddEndInclusive = rangeEndInclusive;
            } else if (thisIndex > rangeEndInclusive) {
                rangeToAddStart = rangeStart;
                rangeToAddEndInclusive = thisIndex;
            } else {
                rangeToAddStart = rangeStart;
                rangeToAddEndInclusive = rangeEndInclusive;
            }
            var notesToAdd = Part.notes.ToList().GetRange(rangeToAddStart, rangeToAddEndInclusive - rangeToAddStart + 1);
            var changed = Selection.Add(notesToAdd);
            if (changed) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
            }
        }

        public void TempSelectNotes(int x0, int x1, int y0, int y1) {
            if (Part == null) {
                return;
            }
            var tempNotes = Part.notes
                .Where(note => note.End > x0 && note.position < x1 && note.tone > y0 && note.tone <= y1)
                .ToList();

            if (Selection.SetTemporarySelection(tempNotes)) {
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
            }
        }

        public void CommitTempSelectNotes() {
            Selection.CommitTemporarySelection();
            MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
        }

        public void CleanupSelectedNotes() {
            if (Part == null || Selection.Count == 0) {
                return;
            }
            var toCleanup = Selection.Except(Part.notes).ToList();
            Selection.Remove(toCleanup);
        }

        public void InsertNote() {
            if (Part == null) {
                return;
            }

            var project = DocManager.Inst.Project;
            int snapUnit = project.resolution * 4 / SnapDiv;

            var fromNote = Selection.LastOrDefault();
            int DEFAULT_TONE = 12 * 5; // C4
            int tone = fromNote?.tone ?? DEFAULT_TONE;
            int tick = fromNote?.RightBound ?? (int)TickOffset;
            int dur = fromNote?.duration ?? snapUnit;
            DocManager.Inst.StartUndoGroup("command.note.add");
            UNote note = DocManager.Inst.Project.CreateNote(tone, tick, dur);
            DocManager.Inst.ExecuteCmd(new AddNoteCommand(Part, note));
            SelectNote(note);
            DocManager.Inst.EndUndoGroup();
        }

        public void TransposeSelection(int deltaNoteNum) {
            if (Part == null || Selection.IsEmpty) {
                return;
            }
            var selectedNotes = Selection.ToList();
            if (selectedNotes.Any(note => note.tone + deltaNoteNum <= 0 || note.tone + deltaNoteNum >= ViewConstants.MaxTone)) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.note.move");
            DocManager.Inst.ExecuteCmd(new MoveNoteCommand(Part, selectedNotes, 0, deltaNoteNum));
            DocManager.Inst.EndUndoGroup();
        }
        public void MoveSelectedNotes(int deltaTicks) {
            if (Part == null || Selection.IsEmpty) {
                return;
            }
            var selectedNotes = Selection.ToList();
            // TODO REVIEW should the end be clamped to end of part? or allow to go over?
            //var delta = Math.Clamp(deltaTicks, -1 * selectedNotes.First().position, Part.End - selectedNotes.Last().position);
            var delta = Math.Max(deltaTicks, -1 * selectedNotes.First().position);

            DocManager.Inst.StartUndoGroup("command.note.move");
            DocManager.Inst.ExecuteCmd(new MoveNoteCommand(Part, selectedNotes, delta, 0));
            DocManager.Inst.EndUndoGroup();
        }

        public void ResizeSelectedNotes(int deltaTicks) {
            if (Part == null || Selection.IsEmpty) {
                return;
            }

            var selectedNotes = Selection.ToList();

            // ignore if change would make a note smaller than minimal size
            if (deltaTicks < 0) {
                int smallestDuration = selectedNotes.Select(n => n.duration).Min();

                var project = DocManager.Inst.Project;
                int snapUnit = project.resolution * 4 / SnapDiv;
                int minNoteTicks = IsSnapOn ? snapUnit : 15;

                if (smallestDuration + deltaTicks < minNoteTicks) {
                    return;
                }
            }
            DocManager.Inst.StartUndoGroup("command.note.edit");
            DocManager.Inst.ExecuteCmd(new ResizeNoteCommand(Part, selectedNotes, deltaTicks));
            DocManager.Inst.EndUndoGroup();
        }

        public void MergeSelectedNotes() {
            if (Part == null || Selection.IsEmpty || Selection.Count <= 1) {
                return;
            }
            var notes = Selection.ToList();
            notes.Sort((a, b) => a.position.CompareTo(b.position));
            //Ignore slur lyrics
            var mergedLyrics = String.Join("", notes.Select(x => x.lyric).Where(l => !l.StartsWith("+")));
            if (mergedLyrics == "") { //If all notes are slur, the merged note is single slur note
                mergedLyrics = notes[0].lyric;
            }
            DocManager.Inst.StartUndoGroup("command.note.edit");
            DocManager.Inst.ExecuteCmd(new ChangeNoteLyricCommand(Part, notes[0], mergedLyrics));
            DocManager.Inst.ExecuteCmd(new ResizeNoteCommand(Part, notes[0], notes.Last().End - notes[0].End));
            notes.RemoveAt(0);
            DocManager.Inst.ExecuteCmd(new RemoveNoteCommand(Part, notes));
            DocManager.Inst.EndUndoGroup();
        }

        internal void DeleteSelectedNotes() {
            if (Part == null || Selection.IsEmpty) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.note.delete");
            DocManager.Inst.ExecuteCmd(new RemoveNoteCommand(Part, Selection.ToList()));
            DocManager.Inst.EndUndoGroup();
        }

        public void CopyNotes() {
            if (Part != null && !Selection.IsEmpty) {
                var selectedNotes = Selection.ToList();
                DocManager.Inst.NotesClipboard = selectedNotes.Select(note => note.Clone()).ToList();
            }
        }

        public void CutNotes() {
            if (Part != null && !Selection.IsEmpty) {
                var selectedNotes = Selection.ToList();
                DocManager.Inst.NotesClipboard = selectedNotes.Select(note => note.Clone()).ToList();
                DocManager.Inst.StartUndoGroup("command.note.delete");
                DocManager.Inst.ExecuteCmd(new RemoveNoteCommand(Part, selectedNotes));
                DocManager.Inst.EndUndoGroup();
            }
        }

        public void PasteNotes() {
            if (Part != null && DocManager.Inst.NotesClipboard != null && DocManager.Inst.NotesClipboard.Count > 0) {
                int snapUnit = DocManager.Inst.Project.resolution * 4 / SnapDiv;
                int left = (DocManager.Inst.playPosTick / snapUnit) * snapUnit;
                int minPosition = DocManager.Inst.NotesClipboard.Select(note => note.position).Min();
                //If PlayPos is before the beginning of the part, don't paste.
                if (left < Part.position) {
                    return;
                }
                int offset = left - minPosition - Part.position;
                var notes = DocManager.Inst.NotesClipboard.Select(note => note.Clone()).ToList();
                notes.ForEach(note => note.position += offset);
                DocManager.Inst.StartUndoGroup("command.note.paste");
                DocManager.Inst.ExecuteCmd(new AddNoteCommand(Part, notes));
                int minDurTick = Part.GetMinDurTick(Project);
                if (Part.Duration < minDurTick) {
                    DocManager.Inst.ExecuteCmd(new ResizeVoicePartCommand(Project, Part, minDurTick - Part.Duration, false));
                }
                DocManager.Inst.EndUndoGroup();
                Selection.Select(notes);
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));

                var note = notes.First();
                if (left < TickOffset || TickOffset + ViewportTicks < note.position + note.duration + Part.position) {
                    TickOffset = ClampTickOffset(note.position + note.duration * 0.5 - ViewportTicks * 0.5);
                }
            }
        }

        /// <summary>
        /// Paste notes but only keep tone, relative position, duration and lyric.
        /// </summary>
        public void PastePlainNotes() {
            UNote toPlainNote(UNote note) {
                var plainNote = DocManager.Inst.Project.CreateNote(
                    note.tone,
                    note.position,
                    note.duration);
                plainNote.lyric = note.lyric;
                return plainNote;
            }

            if (Part != null && DocManager.Inst.NotesClipboard != null && DocManager.Inst.NotesClipboard.Count > 0) {
                int snapUnit = DocManager.Inst.Project.resolution * 4 / SnapDiv;
                int left = (DocManager.Inst.playPosTick / snapUnit) * snapUnit;
                int minPosition = DocManager.Inst.NotesClipboard.Select(note => note.position).Min();
                //If PlayPos is before the beginning of the part, don't paste.
                if (left < Part.position) {
                    return;
                }
                int offset = left - minPosition - Part.position;
                var notes = DocManager.Inst.NotesClipboard.Select(note => toPlainNote(note)).ToList();
                notes.ForEach(note => note.position += offset);
                DocManager.Inst.StartUndoGroup("command.note.paste");
                DocManager.Inst.ExecuteCmd(new AddNoteCommand(Part, notes));
                int minDurTick = Part.GetMinDurTick(Project);
                if (Part.Duration < minDurTick) {
                    DocManager.Inst.ExecuteCmd(new ResizeVoicePartCommand(Project, Part, minDurTick - Part.Duration, false));
                }
                DocManager.Inst.EndUndoGroup();
                Selection.Select(notes);
                MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));

                var note = notes.First();
                if (left < TickOffset || TickOffset + ViewportTicks < note.position + note.duration + Part.position) {
                    TickOffset = ClampTickOffset(note.position + note.duration * 0.5 - ViewportTicks * 0.5);
                }
            }
        }

        public async void PasteSelectedParams(Window window) {
            if (Part != null && DocManager.Inst.NotesClipboard != null && DocManager.Inst.NotesClipboard.Count > 0) {
                var selectedNotes = Selection.ToList();
                if (selectedNotes.Count == 0) {
                    return;
                }

                var dialog = new PasteParamDialog();
                var vm = new PasteParamViewModel();
                dialog.DataContext = vm;
                await dialog.ShowDialog(window);

                if (dialog.Apply) {
                    DocManager.Inst.StartUndoGroup("command.parameter.paste");

                    int c = 0;
                    var track = Project.tracks[Part.trackNo];
                    foreach (var note in selectedNotes) {
                        var copyNote = DocManager.Inst.NotesClipboard[c];

                        for (int i = 0; i < vm.Params.Count; i++) {
                            switch (i) {
                                case 0:
                                    if (vm.Params[i].IsSelected) {
                                        DocManager.Inst.ExecuteCmd(new SetPitchPointsCommand(Part, note, copyNote.pitch));
                                    }
                                    break;
                                case 1:
                                    if (vm.Params[i].IsSelected) {
                                        DocManager.Inst.ExecuteCmd(new SetVibratoCommand(Part, note, copyNote.vibrato));
                                    }
                                    break;
                                default:
                                    if (vm.Params[i].IsSelected) {
                                        float?[] values = copyNote.GetExpressionNoteHas(Project, track, vm.Params[i].Abbr);
                                        DocManager.Inst.ExecuteCmd(new SetNoteExpressionCommand(Project, track, Part, note, vm.Params[i].Abbr, values));
                                    }
                                    break;
                            }
                        }

                        c++;
                        if (c >= DocManager.Inst.NotesClipboard.Count) {
                            c = 0;
                        }
                    }
                    DocManager.Inst.EndUndoGroup();
                }
            }
        }

        public void ToggleVibrato(UNote note) {
            if (Part == null) {
                return;
            }
            var vibrato = note.vibrato;
            DocManager.Inst.StartUndoGroup("command.vibrato.edit");
            DocManager.Inst.ExecuteCmd(new VibratoLengthCommand(Part, note, vibrato.length == 0 ? NotePresets.Default.DefaultVibrato.VibratoLength : 0));
            DocManager.Inst.EndUndoGroup();
        }

        /// <summary>
        /// Re-samples the selected notes (or the whole part) while the take lock
        /// keeps every other frame. This is the "roll again, but not here" action.
        /// </summary>
        public void RerollPreservingLocks() {
            if (Part == null) {
                return;
            }
            var ranges = new List<(int start, int end)>();
            foreach (var note in Selection) {
                ranges.Add((Part.position + note.position, Part.position + note.End));
            }
            if (ranges.Count == 0) {
                ranges.Add((Part.position, Part.End));
            }
            DiffSingerTakeReroll.Request(Part.trackNo, ranges);
            DocManager.Inst.ExecuteCmd(new PreRenderNotification(Part));
        }

        public void ClearPhraseCache() {
            if (Part != null && !Selection.IsEmpty) {
                DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, ThemeManager.GetString("progress.clearingcache")));
                var selectedNotes = Selection.ToList();
                var phrases = Part.renderPhrases
                    .Where(phrase => selectedNotes.Any(note =>
                        phrase.notes.Any(rnote => rnote.position == Part.position + note.position - phrase.position
                                            && rnote.duration == note.duration)))
                    .ToList();
                // The slot registry's per-part cache and session slots go back to pending.
                PlaybackManager.Inst.MixPlanner.EvictPart(Part);
                DocManager.Inst.ExecuteCmd(new WaveformReadyNotification());
                Task.Run(() => {
                    foreach (var phrase in phrases) {
                        phrase.DeleteCacheFiles();
                        DocManager.Inst.ExecuteCmd(new PhraseRenderStateNotification(Part, phrase, false));
                    }
                    Task.Factory.StartNew(() => {
                        DocManager.Inst.ExecuteCmd(new ProgressBarNotification(0, ThemeManager.GetString("progress.cachecleared")));
                    }, CancellationToken.None, TaskCreationOptions.None, DocManager.Inst.MainScheduler);
                });
            }
        }

        private void SetPlayPos(int tick, bool waitingRendering) {
            playPosTick = tick - (Part?.position ?? 0);
            PlayPosWaitingRendering = waitingRendering;
            if (waitingRendering) {
                return;
            }
            tick = playPosTick;
            PlayPosTick = tick;
            PlayPosX = TickToneToPoint(tick, 0).X;
            UpdateHighlight();
            UpdateLipSync(tick);
        }

        private void UpdateHighlight() {
            if (DocManager.Inst.rangeEndTick > DocManager.Inst.rangeStartTick) {
                int partPos = Part?.position ?? 0;
                int left = DocManager.Inst.rangeStartTick - partPos;
                int right = DocManager.Inst.rangeEndTick - partPos;
                PlayPosHighlightX = TickToneToPoint(left, 0).X;
                PlayPosHighlightWidth = (right - left) * TickWidth;
            } else {
                TickToLineTick((int)(PlayPosX / TickWidth + TickOffset), out int left, out int right);
                PlayPosHighlightX = TickToneToPoint(left, 0).X;
                PlayPosHighlightWidth = (right - left) * TickWidth;
            }
        }

        private void FocusNote(UNote note) {
            TickOffset = ClampTickOffset(note.position + note.duration * 0.5 - ViewportTicks * 0.5);
            TrackOffset = Math.Clamp(ViewConstants.MaxTone - note.tone + 2 - ViewportTracks * 0.5, 0, VScrollBarMax);
        }

        private void ScrollIntoView(UNote note) {
            if (note.position < TickOffset || note.RightBound > TickOffset + ViewportTicks) {
                AutoScroll(TickToneToPoint(note.position, 0).X);
            }
            var toneMargin = 4;
            var noteOffset = ViewConstants.MaxTone - note.tone - 1;
            if (noteOffset < TrackOffset + toneMargin) {
                TrackOffset = Math.Max(noteOffset - toneMargin, 0);
            } else if (noteOffset > TrackOffset + ViewportTracks - toneMargin) {
                TrackOffset = Math.Min(noteOffset + toneMargin - ViewportTracks, VScrollBarMax);
            }
        }

        internal (UNote[], UNote[]) PrepareInsertLyrics() {
            var first = Selection.FirstOrDefault();
            if (Part == null) {
                return (Array.Empty<UNote>(), Array.Empty<UNote>());
            }
            //If no note is selected, InsertLyrics will apply to all notes in the part.
            if (first == null) {
                return (Part.notes.ToArray(), Array.Empty<UNote>());
            }
            List<UNote> notes = new List<UNote>();
            var note = first;
            while (note.Next != null) {
                notes.Add(note);
                note = note.Next;
            }
            notes.Add(note);
            return (notes.ToArray(), Selection.ToArray());
        }

        bool IsExpSupported(string expKey) {
            if (Project == null || Part == null || Project.tracks.Count <= Part.trackNo) {
                return true;
            }
            var track = Project.tracks[Part.trackNo];
            if (track.RendererSettings.Renderer == null) {
                return true;
            }
            if (track.TryGetExpDescriptor(Project, expKey, out var descriptor)) {
                // Masked curves are for expression graphs, which read them whatever the renderer.
                return descriptor.type == UExpressionType.MaskedCurve
                    || track.RendererSettings.Renderer.SupportsExpression(descriptor);
            }
            if (expKey == track.VoiceColorExp.abbr) {
                return track.RendererSettings.Renderer.SupportsExpression(track.VoiceColorExp);
            }
            return true;
        }

        public void OnNext(UCommand cmd, bool isUndo) {
            if (cmd is SetPreservedRangesCommand) {
                MessageBus.Current.SendMessage(new NotesRefreshEvent());
            }
            if (cmd is KeyCommand || cmd is ScaleCommand || cmd is LoadProjectNotification) {
                UpdateKey();
            }
            if (cmd is UNotification notif) {
                if (cmd is LoadPartNotification loadPart) {
                    LoadPart(loadPart.part, loadPart.project);
                    double tickOffset = loadPart.tick - loadPart.part.position - Bounds.Width / TickWidth / 2;
                    // Centred on the tick, but within the part where it can be, so that opening a part
                    // near its start or end puts that edge at the side of the view, as before the view
                    // could scroll past the part.
                    tickOffset = Math.Clamp(tickOffset, 0, Math.Max(0, loadPart.part.Duration - ViewportTicks));
                    TickOffset = ClampTickOffset(tickOffset);
                    PrimaryKeyNotSupported = !IsExpSupported(PrimaryKey);
                } else if (cmd is LoadProjectNotification) {
                    UnloadPart();
                    LoadPortrait(null, null);
                    PrimaryKeyNotSupported = !IsExpSupported(PrimaryKey);
                } else if (cmd is SelectExpressionNotification selectExp) {
                    SecondaryKey = PrimaryKey;
                    PrimaryKey = selectExp.ExpKey;
                    PrimaryKeyNotSupported = !IsExpSupported(PrimaryKey);
                } else if (cmd is SetPlayPosTickNotification setPlayPosTick) {
                    SetPlayPos(setPlayPosTick.playPosTick, setPlayPosTick.waitingRendering);
                    if (!setPlayPosTick.pause || Preferences.Default.LockStartTime == 1) {
                        MaybeAutoScroll(PlayPosX);
                    }
                    if (!setPlayPosTick.pause && !setPlayPosTick.waitingRendering) {
                        MaybeAutoScrollVertical();
                    }
                } else if (cmd is SetRangeSelectionNotification) {
                    UpdateHighlight();
                } else if (cmd is FocusNoteNotification focusNote) {
                    if (focusNote.part == Part) {
                        FocusNote(focusNote.note);
                        if (Selection.Count <= 1) {
                            SelectNote(focusNote.note);
                        }
                    }
                } else if (cmd is ValidateProjectNotification || cmd is SingersRefreshedNotification) {
                    if (Part != null) {
                        LoadPortrait(Part, Project);
                    }
                    OnPartModified();
                    RebuildPlaybackNoteIndex();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                } else if (cmd is PhonemizedNotification) {
                    OnPartModified();
                    RebuildPlaybackNoteIndex();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                } else if (notif is RealCurvesUpdatedNotification && notif.part == Part) {
                    MessageBus.Current.SendMessage(new RealCurveRefreshEvent());
                } else if (notif is RealCurveCoverageNotification && notif.part == Part) {
                    MessageBus.Current.SendMessage(new RealCurveRefreshEvent());
                }
            } else if (cmd is PartCommand partCommand) {
                if (cmd is ReplacePartCommand replacePart) {
                    if (!isUndo) {
                        LoadPart(replacePart.newPart, replacePart.project);
                    } else {
                        LoadPart(replacePart.part, replacePart.project);
                    }
                }
                if (partCommand.part != Part) {
                    // Other parts on the track show in the piano roll, and set how far it scrolls.
                    if (Part != null) {
                        Notify();
                        RebuildPlaybackNoteIndex();
                        MessageBus.Current.SendMessage(new NotesRefreshEvent());
                    }
                    return;
                }
                if (cmd is RemovePartCommand) {
                    if (!isUndo) {
                        UnloadPart();
                    }
                } else if (cmd is AddPartCommand addPart) {
                    if (isUndo && addPart.part == Part) {
                        UnloadPart();
                    }
                } else if (cmd is ResizeVoicePartCommand) {
                    OnPartModified();
                } else if (cmd is MovePartCommand) {
                    OnPartModified();
                } else if (cmd is RenamePartCommand) {
                    LoadWindowTitle(Part, Project);
                }
            } else if (cmd is NoteCommand noteCommand) {
                CleanupSelectedNotes();
                if (noteCommand.Part == Part) {
                    RebuildPlaybackNoteIndex();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());

                    if (noteCommand is RemoveNoteCommand && isUndo) {
                        if (Selection.Select(noteCommand.Notes)) {
                            MessageBus.Current.SendMessage(new NotesSelectionEvent(Selection));
                        }
                    }
                } else if (Part != null && noteCommand.Part.trackNo == Part.trackNo) {
                    // Notes of other parts on the track show in the piano roll too, as after undoing an
                    // edit made while that part was open.
                    RebuildPlaybackNoteIndex();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                }
            } else if (cmd is ExpCommand) {
                MessageBus.Current.SendMessage(new NotesRefreshEvent());
            } else if (cmd is TrackCommand) {
                if (cmd is RenameTrackCommand) {
                    LoadWindowTitle(Part, Project);
                    return;
                } else if (cmd is ChangeTrackColorCommand) {
                    LoadTrackColor(Part, Project);
                    return;
                } else if (cmd is RemoveTrackCommand removeTrack) {
                    if (Part != null && removeTrack.removedParts.Contains(Part)) {
                        UnloadPart();
                    }
                }
                MessageBus.Current.SendMessage(new NotesRefreshEvent());
                UpdatePhonemePanelButton();
                if (cmd is TrackChangeSingerCommand trackChangeSinger) {
                    if (Part != null && trackChangeSinger.track.TrackNo == Part.trackNo) {
                        LoadPortrait(Part, Project);
                    }
                }
                UpdateIsDiffSinger();
                PrimaryKeyNotSupported = !IsExpSupported(PrimaryKey);
            }
        }

        private void MaybeAutoScroll(double positionX) {
            var autoScrollPreference = Convert.ToBoolean(Preferences.Default.PlaybackAutoScroll);
            if (autoScrollPreference) {
                AutoScroll(positionX);
            }
        }

        private void AutoScroll(double positionX) {
            double scrollDelta = GetScrollValueDelta(positionX);
            if (scrollDelta == 0) {
                return;
            }
            double next = ClampTickOffset(TickOffset + scrollDelta);
            double tickWidth = TickWidth;
            if (tickWidth > 0 && next > HScrollBarMin && next < HScrollBarMax) {
                next = Math.Round(next * tickWidth) / tickWidth;
            }
            if (next != TickOffset) {
                TickOffset = next;
            }
        }

        private void MaybeAutoScrollVertical() {
            if (!ShowPlaybackVerticalFollow || Part == null || ViewportTracks <= 0) {
                return;
            }
            var note = FindPlaybackVerticalFollowNote(playPosTick);
            if (note == null) {
                return;
            }
            double noteTrackPos = ViewConstants.MaxTone - 1 - (note.AdjustedTone - 0.5);
            double center = TrackOffset + ViewportTracks * 0.5;
            if (Math.Abs(noteTrackPos - center) > Preferences.Default.PlaybackVerticalFollowMargin) {
                playbackVerticalFollowTargetOffset = Math.Clamp(
                    noteTrackPos - ViewportTracks * 0.5, 0, VScrollBarMax);
            }
            if (!playbackVerticalFollowTargetOffset.HasValue) {
                return;
            }
            double nowOffset = TrackOffset;
            if (double.IsNaN(playbackVerticalFollowVirtual) || nowOffset != playbackVerticalFollowApplied) {
                playbackVerticalFollowVirtual = nowOffset;
                playbackVerticalFollowApplied = nowOffset;
            }
            double delta = GetVerticalFollowDelta(playbackVerticalFollowTargetOffset.Value, playbackVerticalFollowVirtual);
            if (Math.Abs(delta) < 0.002) {
                return;
            }
            double nextOffset = Math.Clamp(playbackVerticalFollowVirtual + delta, 0, VScrollBarMax);
            playbackVerticalFollowVirtual = nextOffset;
            double applied = nextOffset;
            double rowHeight = TrackHeight;
            if (rowHeight > 0 && applied > 0 && applied < VScrollBarMax) {
                applied = Math.Round(applied * rowHeight) / rowHeight;
            }
            if (applied != nowOffset) {
                TrackOffset = applied;
                playbackVerticalFollowApplied = TrackOffset;
            }
            if (Math.Abs(playbackVerticalFollowTargetOffset.Value - nextOffset) < 0.05) {
                playbackVerticalFollowTargetOffset = null;
            }
        }

        private UNote? FindPlaybackVerticalFollowNote(int tick) {
            EnsurePlaybackNoteIndex();
            int low = 0;
            int high = playbackNotes.Length - 1;
            UNote? next = null;
            while (low <= high) {
                int mid = low + (high - low) / 2;
                var note = playbackNotes[mid];
                if (tick < note.LeftBound) {
                    next = note;
                    high = mid - 1;
                } else if (tick >= note.RightBound) {
                    low = mid + 1;
                } else {
                    return IsVerticalFollowOutlier(note) ? null : note;
                }
            }
            if (next == null || tick < GetVerticalFollowPreparationTick(next) || IsVerticalFollowOutlier(next)) {
                return null;
            }
            return next;
        }

        private bool IsVerticalFollowOutlier(UNote note) {
            Span<int> surrounding = stackalloc int[6];
            int count = 0;
            for (var previous = note.Prev; previous != null && count < 3; previous = previous.Prev) {
                surrounding[count++] = previous.tone;
            }
            for (var next = note.Next; next != null && count < 6; next = next.Next) {
                surrounding[count++] = next.tone;
            }
            if (count == 0) {
                return false;
            }
            surrounding.Slice(0, count).Sort();
            return Math.Abs(note.tone - surrounding[count / 2]) > PlaybackVerticalFollowOutlierThreshold;
        }

        private int GetVerticalFollowPreparationTick(UNote note) {
            int minLead = Math.Max(1, Project.resolution / 4);
            int maxLead = Math.Max(minLead, Project.resolution * 2);
            int prepTick = note.position - Math.Clamp(note.duration, minLead, maxLead);
            return note.Prev == null ? prepTick : Math.Max(prepTick, note.Prev.RightBound);
        }

        private double playbackVerticalFollowVirtual = double.NaN;
        private double playbackVerticalFollowApplied;

        private double GetVerticalFollowDelta(double targetOffset, double currentOffset) {
            var now = PlaybackClock.Now;
            double dt = Math.Clamp((now - playbackVerticalFollowLastFrame).TotalSeconds, 0, 0.05);
            playbackVerticalFollowLastFrame = now;
            double alpha = 1 - Math.Exp(-Preferences.Default.PlaybackVerticalFollowDamping * dt);
            return Math.Clamp((targetOffset - currentOffset) * alpha,
                -Preferences.Default.PlaybackVerticalFollowMaxStep,
                Preferences.Default.PlaybackVerticalFollowMaxStep);
        }

        private bool playbackIndexDirty = true;

        private void RebuildPlaybackNoteIndex() {
            playbackIndexDirty = true;
        }

        private void EnsurePlaybackNoteIndex() {
            if (!playbackIndexDirty) {
                return;
            }
            playbackIndexDirty = false;
            playbackNotes = Part?.notes.ToArray() ?? Array.Empty<UNote>();
            var part = Part;
            if (part == null) {
                playbackTrackNotes = Array.Empty<PlaybackNote>();
                return;
            }
            playbackTrackNotes = part.notes.Select(note => new PlaybackNote(note.LeftBound, note.RightBound, note, true))
                .Concat(OtherPartsOnTrack.SelectMany(other => other.notes.Select(note => new PlaybackNote(
                    note.LeftBound + other.position - part.position,
                    note.RightBound + other.position - part.position,
                    note, false))))
                .OrderBy(note => note.Left)
                .ToArray();
        }

        record struct PlaybackNote(int Left, int Right, UNote Note, bool InOpenPart);

        /// <summary>
        /// The note at a tick of the open part, in it or in another part on its track, preferring the
        /// open part's where parts overlap.
        /// </summary>
        public UNote? FindVoiceNoteAtTick(int tick) {
            EnsurePlaybackNoteIndex();
            int low = 0;
            int high = playbackTrackNotes.Length - 1;
            while (low <= high) {
                int mid = low + (high - low) / 2;
                if (playbackTrackNotes[mid].Left <= tick) {
                    low = mid + 1;
                } else {
                    high = mid - 1;
                }
            }
            UNote? found = null;
            for (int i = high; i >= 0 && i > high - 8; i--) {
                var candidate = playbackTrackNotes[i];
                if (candidate.Left <= tick && tick < candidate.Right) {
                    if (candidate.InOpenPart) {
                        return candidate.Note;
                    }
                    found ??= candidate.Note;
                }
            }
            return found;
        }

        private void ResetPlaybackVerticalFollow() {
            playbackVerticalFollowLastFrame = PlaybackClock.Now;
            playbackVerticalFollowTargetOffset = null;
            playbackVerticalFollowVirtual = double.NaN;
        }

        private double GetScrollValueDelta(double positionX) {
            var pageScroll = Preferences.Default.PlaybackAutoScroll == 2;
            if (pageScroll) {
                return GetPageScrollScrollValueDelta(positionX);
            }
            return GetStationaryCursorScrollValueDelta(positionX);
        }

        private double GetStationaryCursorScrollValueDelta(double positionX) {
            double rightMargin = Preferences.Default.PlayPosMarkerMargin * Bounds.Width;
            if (positionX > rightMargin) {
                return (positionX - rightMargin) * playPosXToTickOffset;
            } else if (positionX < 0) {
                return positionX * playPosXToTickOffset;
            }
            return 0;
        }

        private double GetPageScrollScrollValueDelta(double positionX) {
            double leftMargin = (1 - Preferences.Default.PlayPosMarkerMargin) * Bounds.Width;
            if (positionX > Bounds.Width) {
                return (Bounds.Width - leftMargin) * playPosXToTickOffset;
            } else if (positionX < 0) {
                return (positionX - leftMargin) * playPosXToTickOffset;
            }
            return 0;
        }

        void ApplyLivePitchModeFromPreferences() {
            livePitchSyncing = true;
            var mode = (LivePitchMode)Preferences.Default.RealTimePitchMode;
            LivePitchNormal = mode == LivePitchMode.Normal;
            LivePitchFast = mode == LivePitchMode.Fast;
            livePitchSyncing = false;
        }

        void SetLivePitchMode(LivePitchMode mode) {
            livePitchSyncing = true;
            LivePitchNormal = mode == LivePitchMode.Normal;
            LivePitchFast = mode == LivePitchMode.Fast;
            Preferences.Default.RealTimePitchMode = (int)mode;
            Preferences.Save();
            livePitchSyncing = false;
        }
    }
}
