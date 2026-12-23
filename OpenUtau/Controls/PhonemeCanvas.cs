using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using OpenUtau.App.Roflofic;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Doc;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    class PhonemeCanvas : Control {
        private static readonly IPen ErrorPen = new Pen(Brushes.Red, 1);

        public static readonly DirectProperty<PhonemeCanvas, IBrush> BackgroundProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, IBrush>(
                nameof(Background),
                o => o.Background,
                (o, v) => o.Background = v);
        public static readonly DirectProperty<PhonemeCanvas, double> TickWidthProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, double>(
                nameof(TickWidth),
                o => o.TickWidth,
                (o, v) => o.TickWidth = v);
        public static readonly DirectProperty<PhonemeCanvas, double> TickOffsetProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, double>(
                nameof(TickOffset),
                o => o.TickOffset,
                (o, v) => o.TickOffset = v);
        public static readonly DirectProperty<PhonemeCanvas, Guid?> PartIdProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, Guid?>(
                nameof(PartId),
                o => o.PartId,
                (o, v) => o.PartId = v);
        public static readonly DirectProperty<PhonemeCanvas, bool> ShowPhonemeProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, bool>(
                nameof(ShowPhoneme),
                o => o.ShowPhoneme,
                (o, v) => o.ShowPhoneme = v);

        public IBrush Background {
            get => background;
            private set => SetAndRaise(BackgroundProperty, ref background, value);
        }
        public static readonly DirectProperty<PhonemeCanvas, bool> PitchEditModeProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, bool>(nameof(PitchEditMode),
                o => o.PitchEditMode, (o, v) => o.PitchEditMode = v);
        public static readonly DirectProperty<PhonemeCanvas, double> PitchEditDimProperty =
            AvaloniaProperty.RegisterDirect<PhonemeCanvas, double>(nameof(PitchEditDim),
                o => o.PitchEditDim, (o, v) => o.PitchEditDim = v);

        public double TickWidth {
            get => tickWidth;
            private set => SetAndRaise(TickWidthProperty, ref tickWidth, value);
        }
        public double TickOffset {
            get => tickOffset;
            private set => SetAndRaise(TickOffsetProperty, ref tickOffset, value);
        }
        public Guid? PartId {
            get => partId;
            set => SetAndRaise(PartIdProperty, ref partId, value);
        }
        public bool ShowPhoneme {
            get => showPhoneme;
            private set => SetAndRaise(ShowPhonemeProperty, ref showPhoneme, value);
        }

        private IBrush background = Brushes.White;
        public bool PitchEditMode {
            get => pitchEditMode;
            private set => SetAndRaise(PitchEditModeProperty, ref pitchEditMode, value);
        }
        public double PitchEditDim {
            get => pitchEditDim;
            private set {
                if (SetAndRaise(PitchEditDimProperty, ref pitchEditDim, value)) {
                    pitchEditDimBrush = NotesCanvas.CreateDimBrush(value);
                }
            }
        }

        private double tickWidth;
        private double tickOffset;
        private Guid? partId;
        private bool pitchEditMode;
        private double pitchEditDim = 59;
        private IBrush pitchEditDimBrush = NotesCanvas.CreateDimBrush(59);
        private bool showPhoneme = true;

        private HashSet<Guid> selectedNoteIds = new HashSet<Guid>();
        private Geometry pointGeometry;
        private Geometry pointHighlightGeometry;
        private Guid? mouseoverNoteId;
        private int mouseoverPhonemeIndex = -1;
        private readonly MarkThinner thinner = new MarkThinner();

        public PhonemeCanvas() {
            ClipToBounds = true;
            pointGeometry = new EllipseGeometry(new Rect(-3.5, -3.5, 7, 7));
            pointHighlightGeometry = new EllipseGeometry(new Rect(-1.75, -1.75, 3.5, 3.5));
            RofloficEffects.Changed += InvalidateVisual;
            MessageBus.Current.Listen<NotesRefreshEvent>()
                .Subscribe(_ => InvalidateVisual());
            MessageBus.Current.Listen<NotesSelectionEvent>()
                .Subscribe(e => {
                    selectedNoteIds.Clear();
                    selectedNoteIds.UnionWith(e.selectedNoteIds);
                    selectedNoteIds.UnionWith(e.tempSelectedNoteIds);
                    InvalidateVisual();
                });
            MessageBus.Current.Listen<PhonemeMouseoverEvent>()
                .Subscribe(e => {
                    if (mouseoverNoteId != e.NoteId || mouseoverPhonemeIndex != e.PhonemeIndex) {
                        mouseoverNoteId = e.NoteId;
                        mouseoverPhonemeIndex = e.PhonemeIndex;
                        InvalidateVisual();
                    }
                });
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            InvalidateVisual();
        }

        public override void Render(DrawingContext context) {
            base.Render(context);
            if (!PartId.HasValue || !ShowPhoneme) {
                return;
            }
            var viewModel = ((PianoRollViewModel?)DataContext)?.NotesViewModel;
            if (viewModel == null) {
                return;
            }
            var doc = Core.Execution.AppSession.Current.DocStore.Doc;
            if (!doc.TryGetPart(PartId.Value, out var pd) || pd is not VoicePartDoc partDoc) {
                return;
            }
            context.DrawRectangle(Background, null, Bounds.WithX(0).WithY(0));
            double leftTick = TickOffset - 480;
            double rightTick = TickOffset + Bounds.Width / TickWidth + 480;
            // The phonemes of the other parts on the track, see-through as their notes are.
            using (context.PushOpacity(NotesCanvas.OtherPartOpacity)) {
                for (int i = 0; i < doc.Parts.Length; i++) {
                    if (doc.Parts[i] is not VoicePartDoc other || other.Id == partDoc.Id || other.TrackNo != partDoc.TrackNo) {
                        continue;
                    }
                    // Ticks of the other part, relative to the open part as the view's ticks are.
                    int offset = other.Position - partDoc.Position;
                    if (other.Duration + offset <= leftTick || rightTick <= offset) {
                        continue;
                    }
                    using var moved = context.PushTransform(Matrix.CreateTranslation(offset * TickWidth, 0));
                    RenderPhonemes(context, viewModel, doc, other, leftTick - offset, rightTick - offset);
                }
            }
            RenderPhonemes(context, viewModel, doc, partDoc, leftTick, rightTick);
            if (PitchEditMode) {
                context.FillRectangle(pitchEditDimBrush, Bounds.WithX(0).WithY(0));
            }
        }

        private void DrawEnvelopePoint(DrawingContext context, Point point, bool isActive, IPen pen) {
            using var state = context.PushTransform(Matrix.CreateTranslation(point));
            context.DrawGeometry(ThemeManager.AccentBrush3Semi, pen, pointGeometry);
            if (isActive) {
                context.DrawGeometry(ThemeManager.AccentBrush3, null, pointHighlightGeometry);
            }
        }

        /// <summary>Draws a part's phonemes between two ticks of that part, in that part's ticks.</summary>
        private void RenderPhonemes(DrawingContext context, NotesViewModel viewModel, ProjectDoc doc, VoicePartDoc partDoc, double leftTick, double rightTick) {
            string langCode = PhonemeUIRender.getLangCode(partDoc.TrackNo);
            // Renderers that do not use envelopes ignore the envelope handles (Preutter/Attack/Release/Overlap),
            // so they draw each phoneme as a simple rectangle (bar) rather than drawing the shape of the envelope.
            bool supportsEnvelope = PhonemeUIRender.SupportsPhonemeEnvelope(partDoc.TrackNo);
            var track = doc.GetTrackByNo(partDoc.TrackNo);
            var singerTheme = PhonemeUIRender.GetSingerTheme(track);
            var trackColor = PhonemeUIRender.GetPianoRollTrackColor(track);
            IPen phonemePen = ThemeManager.AccentPen1;
            IPen selectedPen = ThemeManager.AccentPen2;
            IBrush phonemeBrush = ThemeManager.AccentBrush1Semi;
            IBrush selectedBrush = ThemeManager.AccentBrush2Semi;
            IPen positionPen = ThemeManager.AccentPen2;
            IPen movedPositionPen = ThemeManager.AccentPen2Thickness3;
            IBrush? textBrush = null;
            if (singerTheme != null) {
                if (singerTheme.HasPhonemeColor) {
                    phonemePen = selectedPen = singerTheme.GetPen(singerTheme.PhonemeColor);
                    textBrush = singerTheme.GetBrush(singerTheme.PhonemeColor);
                }
                if (singerTheme.HasPhonemeColor2) {
                    selectedPen = singerTheme.GetPen(singerTheme.PhonemeColor2);
                }
                if (singerTheme.HasTrackAccentColorLight && Color.TryParse(singerTheme.TrackAccentColorLight, out var light)) {
                    phonemeBrush = selectedBrush = new SolidColorBrush(light, 0.5);
                    if (singerTheme.HasAccentColorSemi) {
                        selectedBrush = singerTheme.GetBrush(singerTheme.AccentColorSemi);
                    }
                }
                if (singerTheme.HasAccentPen2Color) {
                    positionPen = singerTheme.GetPen(singerTheme.AccentPen2Color, 1);
                    movedPositionPen = singerTheme.GetPen(singerTheme.AccentPen2Color, 3);
                }
            }
            if (trackColor != null) {
                phonemePen = new Pen(trackColor.AccentColor, 1);
                selectedPen = positionPen = new Pen(trackColor.AccentColorDark, 1);
                movedPositionPen = new Pen(trackColor.AccentColorDark, 3);
                phonemeBrush = selectedBrush = trackColor.AccentColorLightSemi;
            }
            bool raiseText = false;
            double lastTextEndX = double.NegativeInfinity;

            const double y = 35.5;
            const double height = 24;
            var session = Core.Execution.AppSession.Current;
            var timeAxis = doc.TimeAxis;
            var partLayout = session.WorkGraph.GetOrBuildNoteLayout(doc, partDoc.Id);
            if (!session.WorkGraph.TryGetLivePhonemes(partDoc.Id, out var liveSnap)) {
                return;
            }
            var phonemes = liveSnap.Phonemes;
            Guid? hoverNoteId = mouseoverNoteId;
            int hoverPhonemeIndex = mouseoverPhonemeIndex;
            bool dense = viewModel.TickWidth <= ViewConstants.PianoRollTickWidthShowDetails;
            thinner.Begin(dense);
            IPen? narrowPen = null;
            double narrowLeft = 0;
            double narrowRight = 0;
            double narrowTop = 0;
            void FlushNarrow() {
                if (narrowPen != null) {
                    context.DrawRectangle(narrowPen.Brush, null,
                        new Rect(narrowLeft - 0.5, narrowTop - 0.5, narrowRight - narrowLeft + 1, y + height - narrowTop + 1));
                    narrowPen = null;
                }
            }

            for (int i = 0; i < phonemes.Length; i++) {
                var phoneme = phonemes[i];
                double leftBound = timeAxis.MsPosToTickPos(phoneme.PositionMs - phoneme.Preutter) - partDoc.Position;
                double rightBound = phoneme.End;
                bool overlapError = partLayout != null && partLayout.TryGetEntry(phoneme.NoteId, out var noteLayout)
                    ? noteLayout.OverlapError
                    : phoneme.ParentOverlapError;
                if (leftBound > rightTick || rightBound < leftTick || overlapError) {
                    continue;
                }
                double x = Math.Round(viewModel.TickToneToPoint(phoneme.Position, 0).X) + 0.5;
                double posMs = phoneme.PositionMs;
                if (!phoneme.Error) {
                    if (!supportsEnvelope) {
                        double xRight = Math.Round(viewModel.TickToneToPoint(phoneme.End, 0).X) + 0.5;
                        var penBar = selectedNoteIds.Contains(phoneme.NoteId) ? selectedPen : phonemePen;
                        var brushBar = selectedNoteIds.Contains(phoneme.NoteId) ? selectedBrush : phonemeBrush;
                        context.DrawRectangle(brushBar, penBar, new Rect(x, y, xRight - x, height + 1));
                    } else if (phoneme.Envelope.Length >= 5) {
                        double x0 = viewModel.TickToneToPoint(timeAxis.MsPosToTickPos(posMs + phoneme.Envelope[0].X) - partDoc.Position, 0).X;
                        double y0 = (1 - phoneme.Envelope[0].Y / 100) * height;
                        double x1 = viewModel.TickToneToPoint(timeAxis.MsPosToTickPos(posMs + phoneme.Envelope[1].X) - partDoc.Position, 0).X;
                        double y1 = (1 - phoneme.Envelope[1].Y / 100) * height;
                        double x2 = viewModel.TickToneToPoint(timeAxis.MsPosToTickPos(posMs + phoneme.Envelope[2].X) - partDoc.Position, 0).X;
                        double y2 = (1 - phoneme.Envelope[2].Y / 100) * height;
                        double x3 = viewModel.TickToneToPoint(timeAxis.MsPosToTickPos(posMs + phoneme.Envelope[3].X) - partDoc.Position, 0).X;
                        double y3 = (1 - phoneme.Envelope[3].Y / 100) * height;
                        double x4 = viewModel.TickToneToPoint(timeAxis.MsPosToTickPos(posMs + phoneme.Envelope[4].X) - partDoc.Position, 0).X;
                        double y4 = (1 - phoneme.Envelope[4].Y / 100) * height;

                        var pen = selectedNoteIds.Contains(phoneme.NoteId) ? selectedPen : phonemePen;
                        var brush = selectedNoteIds.Contains(phoneme.NoteId) ? selectedBrush : phonemeBrush;
                        if (RofloficEffects.RainbowEnabled) {
                            pen = RofloficEffects.Pen(phoneme.Position * 0.002, 1.5);
                            brush = RofloficEffects.Brush(phoneme.Position * 0.002, 110);
                        }

                        var point0 = new Point(x0, y + y0);
                        var point1 = new Point(x1, y + y1);
                        var point2 = new Point(x2, y + y2);
                        var point3 = new Point(x3, y + y3);
                        var point4 = new Point(x4, y + y4);
                        if (dense && x4 - x0 < 4) {
                            double top = y + Math.Min(y1, Math.Min(y2, y3));
                            if (narrowPen != null && (!ReferenceEquals(narrowPen, pen) ||
                                    x0 > narrowRight + 1 || x4 < narrowLeft - 1 || Math.Abs(top - narrowTop) > 1)) {
                                FlushNarrow();
                            }
                            if (narrowPen == null) {
                                narrowPen = pen;
                                narrowLeft = x0;
                                narrowRight = x4;
                                narrowTop = top;
                            } else {
                                narrowLeft = Math.Min(narrowLeft, x0);
                                narrowRight = Math.Max(narrowRight, x4);
                                narrowTop = Math.Min(narrowTop, top);
                            }
                        } else {
                            FlushNarrow();
                            var polyline = new PolylineGeometry(new Point[] { point0, point1, point2, point3, point4 }, true);
                            context.DrawGeometry(brush, pen, polyline);
                        }

                        brush = phoneme.HasPreutterDelta ? ThemeManager.AccentBrush3 : ThemeManager.AccentBrush3Semi;
                        if (thinner.ShouldDraw(0, x0, y0, brush, pen)) {
                            FlushNarrow();
                            DrawEnvelopePoint(context, new Point(x0, y + y0 - 1), phoneme.HasPreutterDelta, pen);
                        }
                        brush = phoneme.HasAttackTimeDelta ? ThemeManager.AccentBrush3 : ThemeManager.AccentBrush3Semi;
                        if (thinner.ShouldDraw(1, x1, y1, brush, pen)) {
                            FlushNarrow();
                            DrawEnvelopePoint(context, point1, phoneme.HasAttackTimeDelta, pen);
                        }
                        brush = phoneme.HasReleaseTimeDelta ? ThemeManager.AccentBrush3 : ThemeManager.AccentBrush3Semi;
                        if (thinner.ShouldDraw(2, x3, y3, brush, pen)) {
                            FlushNarrow();
                            DrawEnvelopePoint(context, point3, phoneme.HasReleaseTimeDelta, pen);
                        }
                        if (i + 1 < phonemes.Length && phonemes[i + 1].Adjacent) {
                            brush = phonemes[i + 1].HasOverlapDelta ? ThemeManager.AccentBrush3 : ThemeManager.AccentBrush3Semi;
                            if (thinner.ShouldDraw(3, x4, y4, brush, pen)) {
                                FlushNarrow();
                                DrawEnvelopePoint(context, new Point(x4, y + y4 - 1), phonemes[i + 1].HasOverlapDelta, pen);
                            }
                        }
                    }
                }

                var penPos = phoneme.RawPosition != phoneme.Position ? movedPositionPen : positionPen;
                if (RofloficEffects.RainbowEnabled) {
                    penPos = RofloficEffects.Pen(phoneme.Position * 0.002, 2);
                }
                if (thinner.ShouldDraw(4, x, 0, null, penPos)) {
                    FlushNarrow();
                    context.DrawLine(penPos, new Point(x, y), new Point(x, y + height));
                }

                // FIXME: Changing code below may break `HitTestAlias`.
                if (viewModel.TickWidth > ViewConstants.PianoRollTickWidthShowDetails) {
                    string phonemeText = !string.IsNullOrEmpty(phoneme.PhonemeMapped) ? phoneme.PhonemeMapped : phoneme.Phoneme;
                    if (!string.IsNullOrEmpty(phonemeText)) {
                        (double textX, double textY, Size size, TextLayout textLayout)
                        = PhonemeUIRender.AliasPosition(viewModel, phoneme, langCode, ref lastTextEndX, ref raiseText, textBrush);
                        bool isHovered = hoverNoteId == phoneme.NoteId && hoverPhonemeIndex == phoneme.PhonemeIndex;
                        using (var state = context.PushTransform(Matrix.CreateTranslation(textX + 2, textY))) {
                            bool isSelected = selectedNoteIds.Contains(phoneme.NoteId);
                            bool isRainbow = RofloficEffects.RainbowEnabled && !phoneme.Error;
                            var pen = isRainbow ? RofloficEffects.Pen(phoneme.Position * 0.002, 1.5)
                                : isHovered ? ThemeManager.AccentPen1Thickness2
                                : phoneme.Error ? ErrorPen
                                : isSelected ? ThemeManager.AccentPen2
                                : ThemeManager.NeutralAccentPenSemi;
                            var background = isRainbow ? RofloficEffects.Brush(phoneme.Position * 0.002, 100)
                                : isHovered ? ThemeManager.AccentBrush1Semi
                                : isSelected && !phoneme.Error ? ThemeManager.AccentBrush2Semi
                                : ThemeManager.BackgroundBrush;
                            context.DrawRectangle(background, pen, new Rect(new Point(-2, 1.5), size), 4, 4);
                            textLayout.Draw(context, new Point());
                        }
                    }
                }
            }
            FlushNarrow();
        }
    }
}
