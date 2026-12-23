using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using OpenUtau.App.ViewModels;
using OpenUtau.Colors;
using OpenUtau.Core;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Util;

namespace OpenUtau.App.Controls {
    static class PhonemeUIRender {
        public static bool SupportsPhonemeEnvelope(int trackNo) {
            var trackDoc = DocManager.Inst.ProjectDoc.GetTrackByNo(trackNo);
            if (trackDoc == null) {
                return true;
            }
            if (Preferences.Default.DiffSingerBarStyle &&
                    Core.Execution.AppSession.Current.WorkGraph.TryGetTrackPhonemizer(
                        trackDoc.Id, trackDoc.PhonemizerName, out var phonemizer) &&
                    phonemizer is DiffSingerBasePhonemizer) {
                return false;
            }
            var rendererName = Core.Render.Renderers.GetRendererName(trackDoc);
            return (string.IsNullOrEmpty(rendererName) ? null : Core.Render.Renderers.GetOrCreate(rendererName))?.SupportsPhonemeEnvelope ?? true;
        }

        public static CustomSingerTheme.SingerThemeYaml? GetSingerTheme(TrackDoc? track) {
            if (!Preferences.Default.UseCustomSingerTheme || string.IsNullOrEmpty(track?.SingerId)) {
                return null;
            }
            return CustomSingerTheme.GetThemeForSinger(SingerManager.Inst.GetSinger(track.SingerId)?.Name ?? string.Empty);
        }

        public static TrackColor? GetPianoRollTrackColor(TrackDoc? track) =>
            Preferences.Default.UseTrackColorInPianoRoll && track != null
                ? ThemeManager.GetTrackColor(track.TrackColor)
                : null;

        public static string getLangCode(int trackNo) {
            var trackDoc = DocManager.Inst.ProjectDoc.GetTrackByNo(trackNo);
            if (trackDoc == null) {
                return "";
            }
            if (!Core.Execution.AppSession.Current.WorkGraph.TryGetTrackPhonemizer(
                    trackDoc.Id, trackDoc.PhonemizerName, out var phonemizer) || phonemizer == null) {
                return "";
            }
            if (phonemizer is DiffSingerG2pPhonemizer g2pPhonemizer) {
                return g2pPhonemizer.GetLangCode();
            }
            if (phonemizer is DiffSingerBasePhonemizer basePhonemizer) {
                return basePhonemizer.GetLangCode();
            }
            return "";
        }
        //Calculates the position of a phoneme alias on a piano roll view, 
        //considering factors like tick width, phoneme text, and text layout. 
        //It returns the x-coordinate and text y-coordinate of the alias
        public static (double textX, double textY, Size size, TextLayout textLayout)
            AliasPosition(NotesViewModel viewModel, Core.WorkGraph.PhonemeDoc phoneme, string? langCode, ref double lastTextEndX, ref bool raiseText, IBrush? textBrush = null) {
            return AliasPosition(
                viewModel,
                phoneme.Position,
                phoneme.Phoneme,
                phoneme.PhonemeMapped,
                phoneme.IsOverridden,
                langCode,
                ref lastTextEndX,
                ref raiseText,
                textBrush);
        }

        private static (double textX, double textY, Size size, TextLayout textLayout)
            AliasPosition(
                NotesViewModel viewModel,
                int position,
                string phoneme,
                string phonemeMapped,
                bool bold,
                string? langCode,
                ref double lastTextEndX,
                ref bool raiseText,
                IBrush? textBrush) {
            string phonemeText = !string.IsNullOrEmpty(phonemeMapped) ? phonemeMapped : phoneme;
            if (Preferences.Default.DiffSingerLangCodeHide && !string.IsNullOrEmpty(langCode) && phonemeText.StartsWith(langCode + "/")) {
                phonemeText = phonemeText.Substring(langCode.Length + 1);
            }
            var x = viewModel.TickToneToPoint(position, 0).X;
            var textLayout = TextLayoutCache.Get(phonemeText, textBrush ?? ThemeManager.ForegroundBrush!, 12, bold,
                useUiFont: Preferences.Default.UseUiFontForNotes);
            if (x < lastTextEndX) {
                raiseText = !raiseText;
            } else {
                raiseText = false;
            }
            double textY = raiseText ? 2 : 18;
            var size = new Size(textLayout.Width + 4, textLayout.Height - 2);
            lastTextEndX = x + size.Width;
            return (x, textY, size, textLayout);
        }
    }
}
