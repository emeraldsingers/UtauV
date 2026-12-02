using System;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using OpenUtau.Core;
using OpenUtau.App.Roflofic;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    class TrackBackground : TemplatedControl {
        public static readonly DirectProperty<TrackBackground, double> TrackHeightProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, double>(
                nameof(TrackHeight),
                o => o.TrackHeight,
                (o, v) => o.TrackHeight = v);
        public static readonly DirectProperty<TrackBackground, double> TrackOffsetProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, double>(
                nameof(TrackOffset),
                o => o.TrackOffset,
                (o, v) => o.TrackOffset = v);
        public static readonly DirectProperty<TrackBackground, bool> IsPianoRollProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(IsPianoRoll),
                o => o.IsPianoRoll,
                (o, v) => o.IsPianoRoll = v);
        public static readonly DirectProperty<TrackBackground, bool> IsKeyboardProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(IsKeyboard),
                o => o.IsKeyboard,
                (o, v) => o.IsKeyboard = v);
        public static readonly DirectProperty<TrackBackground, int> KeyProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int>(
                nameof(Key),
                o => o.Key,
                (o, v) => o.Key = v);
        public static readonly DirectProperty<TrackBackground, int> ScaleMaskProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int>(
                nameof(ScaleMask),
                o => o.ScaleMask,
                (o, v) => o.ScaleMask = v);

        public double TrackHeight {
            get => _trackHeight;
            private set => SetAndRaise(TrackHeightProperty, ref _trackHeight, value);
        }
        public double TrackOffset {
            get => _trackOffset;
            private set => SetAndRaise(TrackOffsetProperty, ref _trackOffset, value);
        }
        public bool IsPianoRoll {
            get => _isPianoRoll;
            set => SetAndRaise(IsPianoRollProperty, ref _isPianoRoll, value);
        }
        public bool IsKeyboard {
            get => _isKeyboard;
            set => SetAndRaise(IsKeyboardProperty, ref _isKeyboard, value);
        }
        public int Key {
            get => _key;
            set => SetAndRaise(KeyProperty, ref _key, value);
        }
        /// <summary>Bit mask of scale degrees (see MusicScales). 0 disables scale highlighting.</summary>
        public int ScaleMask {
            get => _scaleMask;
            set => SetAndRaise(ScaleMaskProperty, ref _scaleMask, value);
        }

        private double _trackHeight;
        private double _trackOffset;
        private bool _isPianoRoll;
        private bool _isKeyboard;
        private int _key;
        private int _scaleMask;
        private const double ScaleMarkerWidth = 3;

        public TrackBackground() {
            MessageBus.Current.Listen<ThemeChangedEvent>()
                .Subscribe(e => InvalidateVisual());
            RofloficEffects.Changed += InvalidateVisual;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == TrackHeightProperty ||
                change.Property == TrackOffsetProperty ||
                change.Property == ForegroundProperty ||
                change.Property == KeyProperty ||
                change.Property == ScaleMaskProperty) {
                InvalidateVisual();
            }
        }

        int mod(int a, int b){
            return (a % b + b) % b;
        }

        public override void Render(DrawingContext context) {
            if (TrackHeight == 0) {
                return;
            }
            int track = (int)TrackOffset;
            double top = TrackHeight * (track - TrackOffset);
            // Snap row edges to device pixels so adjacent rows share exactly one edge.
            // Otherwise semi-transparent scale overlays overlap by a fraction of a pixel
            // and show up as darker seam lines at fractional zoom levels / DPI scales.
            double renderScaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
            if (renderScaling <= 0) {
                renderScaling = 1.0;
            }
            double Snap(double y) => Math.Round(y * renderScaling) / renderScaling;
            bool showScale = ScaleMask != 0 && IsPianoRoll;
            string[] degreeNames;
            switch(Preferences.Default.DegreeStyle){
                case 1:
                    degreeNames = MusicMath.Solfeges;
                    break;
                case 2:
                    degreeNames = MusicMath.NumberedNotations;
                    break;
                default:
                    degreeNames = Enumerable.Repeat("", 12).ToArray();
                    break;
            }
            while (top < Bounds.Height) {
                bool isAltTrack = IsAltTrack(track) ^ (ThemeManager.IsDarkMode && !IsKeyboard);
                bool isCenterKey = IsKeyboard && IsCenterKey(track);
                var brush = isCenterKey ? ThemeManager.CenterKeyBrush
                    : IsKeyboard ? (isAltTrack ? ThemeManager.BlackKeyBrush : ThemeManager.WhiteKeyBrush)
                        : isAltTrack ? Foreground : Background;
                if (RofloficEffects.RainbowEnabled && IsKeyboard) {
                    brush = RofloficEffects.Brush((ViewConstants.MaxTone - 1 - track) * 0.035, 210);
                }
                double rowTop = Snap(top);
                double rowBottom = Snap(top + TrackHeight);
                var rowRect = new Rect(0, rowTop, Bounds.Width, Math.Max(0, rowBottom - rowTop));
                context.DrawRectangle(brush, null, rowRect);
                if (showScale) {
                    int scaleTone = ViewConstants.MaxTone - 1 - track;
                    if (scaleTone >= 0 && MusicScales.Contains(ScaleMask, Key, scaleTone)) {
                        bool isTonic = MusicScales.IsTonic(Key, scaleTone);
                        if (IsKeyboard) {
                            // Thin marker strip on the keyboard so key colours stay intact.
                            context.DrawRectangle(
                                isTonic ? ThemeManager.ScaleTonicMarkerBrush : ThemeManager.ScaleMarkerBrush,
                                null,
                                new Rect(0, rowTop, ScaleMarkerWidth, rowRect.Height));
                        } else {
                            context.DrawRectangle(
                                isTonic ? ThemeManager.ScaleTonicBrush : ThemeManager.ScaleHighlightBrush,
                                null,
                                rowRect);
                        }
                    }
                }
                if (IsKeyboard && TrackHeight >= 12) {
                    brush = isCenterKey ? ThemeManager.CenterKeyNameBrush
                        : isAltTrack ? ThemeManager.BlackKeyNameBrush
                            : ThemeManager.WhiteKeyNameBrush;
                    int tone = ViewConstants.MaxTone - 1 - track;
                    string toneName = MusicMath.GetToneName(tone);
                    var toneTextLayout = TextLayoutCache.Get(toneName, brush, 12);
                    var toneTextPosition = new Point(Bounds.Width - 4 - (int)toneTextLayout.Width, (int)(top + (TrackHeight - toneTextLayout.Height) / 2));
                    using (var state = context.PushTransform(Matrix.CreateTranslation(toneTextPosition))) {
                        toneTextLayout.Draw(context, new Point());
                    }
                    //scale degree display
                    int degree = mod(tone - Key, 12);
                    string degreeName = degreeNames[degree];
                    var degreeTextLayout = TextLayoutCache.Get(degreeName, brush, 12);
                    var degreeTextPosition = new Point(showScale ? 4 + ScaleMarkerWidth : 4, (int)(top + (TrackHeight - degreeTextLayout.Height) / 2));
                    using (var state = context.PushTransform(Matrix.CreateTranslation(degreeTextPosition))) {
                        degreeTextLayout.Draw(context, new Point());
                    }
                }
                track++;
                top += TrackHeight;
            }
        }

        private bool IsAltTrack(int track) {
            if (!IsPianoRoll) {
                return track % 2 == 1;
            }
            int tone = ViewConstants.MaxTone - 1 - track;
            if (tone < 0) {
                return false;
            }
            return MusicMath.IsBlackKey(tone);
        }

        private bool IsCenterKey(int track) {
            int tone = ViewConstants.MaxTone - 1 - track;
            return MusicMath.IsCenterKey(tone);
        }
    }
}
