using System.Collections.Generic;
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.Util;
using ReactiveUI;

namespace OpenUtau.App {
    class ThemeChangedEvent { }

    class ThemeManager {
        static readonly string[] builtInThemes = [
            "Light", "Dark", "Dark_New", "SynthV", "Light Breeze", "Neapolitan", "Dark Teal", "Graphite", "Ice", "Silver",
        ];
        public static bool IsDarkMode = false;
        public static IBrush ForegroundBrush = Brushes.Black;
        public static IBrush BackgroundBrush = Brushes.White;
        public static IBrush NeutralAccentBrush = Brushes.Gray;
        public static IBrush NeutralAccentBrushSemi = Brushes.Gray;
        public static IPen NeutralAccentPen = new Pen(Brushes.Black);
        public static IPen NeutralAccentPenSemi = new Pen(Brushes.Black);
        public static IBrush AccentBrush1 = Brushes.White;
        public static IPen AccentPen1 = new Pen(Brushes.White);
        public static IPen AccentPen1Thickness2 = new Pen(Brushes.White);
        public static IPen AccentPen1Thickness3 = new Pen(Brushes.White);
        public static IPen AccentPen1Thickness4 = new Pen(Brushes.White);
        public static IBrush AccentBrush1Semi = Brushes.Gray;
        public static IBrush AccentBrush2 = Brushes.Gray;
        public static IPen AccentPen2 = new Pen(Brushes.White);
        public static IPen AccentPen2Thickness2 = new Pen(Brushes.White);
        public static IPen AccentPen2Thickness3 = new Pen(Brushes.White);
        public static IPen AccentPen2Thickness4 = new Pen(Brushes.White);
        public static IBrush AccentBrush2Semi = Brushes.Gray;
        public static IBrush AccentBrush3 = Brushes.Gray;
        public static IPen AccentPen3 = new Pen(Brushes.White);
        public static IPen AccentPen3Thick = new Pen(Brushes.White);
        public static IBrush AccentBrush3Semi = Brushes.Gray;
        public static IBrush ThemeAccentBrush = Brushes.White;
        public static IBrush ThemeAccentLightBrush = Brushes.White;
        public static IBrush ThemeAccentDarkBrush = Brushes.White;
        public static IBrush TickLineBrushLow = Brushes.Black;
        public static IBrush BarNumberBrush = Brushes.Black;
        public static IPen BarNumberPen = new Pen(Brushes.White);
        public static IBrush FinalPitchBrush = Brushes.Gray;
        public static IPen FinalPitchPen = new Pen(Brushes.Gray);
        public static IBrush RealCurveFillBrush = Brushes.Gray;
        public static IBrush RealCurveStrokeBrush = Brushes.Gray;
        public static IPen RealCurvePen = new Pen(Brushes.Gray, 1D, DashStyle.Dash);
        public static IBrush WhiteKeyBrush = Brushes.White;
        public static IBrush WhiteKeyNameBrush = Brushes.Black;
        public static IBrush CenterKeyBrush = Brushes.White;
        public static IBrush CenterKeyNameBrush = Brushes.Black;
        public static IBrush BlackKeyBrush = Brushes.Black;
        public static IBrush BlackKeyNameBrush = Brushes.White;
        public static IBrush ScaleHighlightBrush = Brushes.Transparent;
        public static IBrush ScaleTonicBrush = Brushes.Transparent;
        public static IBrush ScaleMarkerBrush = Brushes.Transparent;
        public static IBrush ScaleTonicMarkerBrush = Brushes.Transparent;
        public static IBrush ExpBrush = Brushes.White;
        public static IBrush ExpNameBrush = Brushes.Black;
        public static IBrush ExpShadowBrush = Brushes.Gray;
        public static IBrush ExpShadowNameBrush = Brushes.White;
        public static IBrush ExpActiveBrush = Brushes.Black;
        public static IBrush ExpActiveNameBrush = Brushes.White;

        public static List<TrackColor> TrackColors = new List<TrackColor>(){
                new TrackColor("Pink", "#F06292", "#EC407A", "#F48FB1", "#FAC7D8"),
                new TrackColor("Red", "#EF5350", "#E53935", "#E57373", "#F2B9B9"),
                new TrackColor("Orange", "#FF8A65", "#FF7043", "#FFAB91", "#FFD5C8"),
                new TrackColor("Yellow", "#FBC02D", "#F9A825", "#FDD835", "#FEF1B6"),
                new TrackColor("Light Green", "#CDDC39", "#C0CA33", "#DCE775", "#F2F7CE"),
                new TrackColor("Green", "#66BB6A", "#43A047", "#A5D6A7", "#D2EBD3"),
                new TrackColor("Light Blue", "#4FC3F7", "#29B6F6", "#81D4FA", "#C0EAFD"),
                new TrackColor("Blue", "#4EA6EA", "#1E88E5", "#90CAF9", "#C8E5FC"),
                new TrackColor("Purple", "#BA68C8", "#AB47BC", "#CE93D8", "#E7C9EC"),
                new TrackColor("Pink2", "#E91E63", "#C2185B", "#F06292", "#F8B1C9"),
                new TrackColor("Red2", "#D32F2F", "#B71C1C", "#EF5350", "#F7A9A8"),
                new TrackColor("Orange2", "#FF5722", "#E64A19", "#FF7043", "#FFB8A1"),
                new TrackColor("Yellow2", "#FF8F00", "#FF7F00", "#FFB300", "#FFE097"),
                new TrackColor("Light Green2", "#AFB42B", "#9E9D24", "#CDDC39", "#E6EE9C"),
                new TrackColor("Green2", "#2E7D32", "#1B5E20", "#43A047", "#A1D0A3"),
                new TrackColor("Light Blue2", "#1976D2", "#0D47A1", "#2196F3", "#90CBF9"),
                new TrackColor("Blue2", "#3949AB", "#283593", "#5C6BC0", "#AEB5E0"),
                new TrackColor("Purple2", "#7B1FA2", "#4A148C", "#AB47BC", "#D5A3DE"),
                new TrackColor("Cyan", "#26C6DA", "#00ACC1", "#80DEEA", "#B2EBF2"),
                new TrackColor("Teal", "#26A69A", "#00897B", "#80CBC4", "#B2DFDB"),
                new TrackColor("Rose", "#F06292", "#C34278", "#F8BBD0", "#FCE4EC"),
                new TrackColor("Amber", "#FFC107", "#E8950B", "#FFD54F", "#FFE082"),
                new TrackColor("Mint", "#80CBC4", "#42A79D", "#B2DFDB", "#E0F2F1"),
                new TrackColor("Indigo", "#5C6BC0", "#3643A6", "#9FA8DA", "#C5CAE9"),
                new TrackColor("Deep Purple", "#7E57C2", "#5E35B1", "#B39DDB", "#D1C4E9"),
                new TrackColor("Brown", "#8D6E63", "#6D4C41", "#BCAAA4", "#D7CCC8"),
                new TrackColor("Blue Grey", "#78909C", "#546E7A", "#B0BEC5", "#CFD8DC"),
                new TrackColor("Lime", "#9CCC65", "#7CB342", "#C5E1A5", "#DCEDC8"),
                new TrackColor("Deep Orange", "#FF7043", "#F4511E", "#FFAB91", "#FFCCBC"),
            };
        private static readonly Dictionary<string, TrackColor> trackColorsByName =
            TrackColors.ToDictionary(c => c.Name, StringComparer.Ordinal);

        public static List<string> GetAvailableThemes() {
            Colors.CustomTheme.ListThemes();
            return [
                ..builtInThemes,
                ..Colors.CustomTheme.Themes.Keys.Where(name => !builtInThemes.Contains(name)),
            ];
        }

        public static bool IsBuiltInTheme(string themeName) => builtInThemes.Contains(themeName);

        public static void LoadTheme() {
            if (Application.Current == null) {
                return;
            }
            IResourceDictionary resDict = Application.Current.Resources;
            object? outVar;
            IsDarkMode = false;
            var themeVariant = ThemeVariant.Default;
            if (resDict.TryGetResource("IsDarkMode", themeVariant, out outVar)) {
                if (outVar is bool b) {
                    IsDarkMode = b;
                }
            }
            if (resDict.TryGetResource("SystemControlForegroundBaseHighBrush", themeVariant, out outVar)) {
                ForegroundBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("SystemControlBackgroundAltHighBrush", themeVariant, out outVar)) {
                BackgroundBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("NeutralAccentBrush", themeVariant, out outVar)) {
                NeutralAccentBrush = (IBrush)outVar!;
                NeutralAccentPen = new Pen(NeutralAccentBrush, 1);
            }
            if (resDict.TryGetResource("NeutralAccentBrushSemi", themeVariant, out outVar)) {
                NeutralAccentBrushSemi = (IBrush)outVar!;
                NeutralAccentPenSemi = new Pen(NeutralAccentBrushSemi, 1);
            }
            if (resDict.TryGetResource("AccentBrush1", themeVariant, out outVar)) {
                AccentBrush1 = (IBrush)outVar!;
                AccentPen1 = new Pen(AccentBrush1);
                AccentPen1Thickness2 = new Pen(AccentBrush1, 2);
                AccentPen1Thickness3 = new Pen(AccentBrush1, 3);
                AccentPen1Thickness4 = new Pen(AccentBrush1, 4);
            }
            if (resDict.TryGetResource("AccentBrush1Semi", themeVariant, out outVar)) {
                AccentBrush1Semi = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("AccentBrush2", themeVariant, out outVar)) {
                AccentBrush2 = (IBrush)outVar!;
                AccentPen2 = new Pen(AccentBrush2, 1);
                AccentPen2Thickness2 = new Pen(AccentBrush2, 2);
                AccentPen2Thickness3 = new Pen(AccentBrush2, 3);
                AccentPen2Thickness4 = new Pen(AccentBrush2, 4);
            }
            if (resDict.TryGetResource("AccentBrush2Semi", themeVariant, out outVar)) {
                AccentBrush2Semi = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("AccentBrush3", themeVariant, out outVar)) {
                AccentBrush3 = (IBrush)outVar!;
                AccentPen3 = new Pen(AccentBrush3, 1);
                AccentPen3Thick = new Pen(AccentBrush3, 3);
            }
            if (resDict.TryGetResource("AccentBrush3Semi", themeVariant, out outVar)) {
                AccentBrush3Semi = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("ThemeAccentBrush", themeVariant, out outVar)) {
                ThemeAccentBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("ThemeAccentLightBrush", themeVariant, out outVar)) {
                ThemeAccentLightBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("ThemeAccentDarkBrush", themeVariant, out outVar)) {
                ThemeAccentDarkBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("TickLineBrushLow", themeVariant, out outVar)) {
                TickLineBrushLow = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("BarNumberBrush", themeVariant, out outVar)) {
                BarNumberBrush = (IBrush)outVar!;
                BarNumberPen = new Pen(BarNumberBrush, 1);
            }
            if (resDict.TryGetResource("FinalPitchBrush", themeVariant, out outVar)) {
                FinalPitchBrush = (IBrush)outVar!;
                FinalPitchPen = new Pen(FinalPitchBrush, 1);
            }
            if (resDict.TryGetResource("RealCurveFillBrush", themeVariant, out outVar)) {
                RealCurveFillBrush = (IBrush)outVar!;
            }
            if (resDict.TryGetResource("RealCurveStrokeBrush", themeVariant, out outVar)) {
                RealCurveStrokeBrush = (IBrush)outVar!;
                RealCurvePen = new Pen(RealCurveStrokeBrush, 2, DashStyle.Dash);
            }
            SetPianorollAccent();
            SetKeyboardBrush();
            TextLayoutCache.Clear();
            MessageBus.Current.SendMessage(new ThemeChangedEvent());
            MessageBus.Current.SendMessage(new NotesRefreshEvent());
        }

        public static void ChangePianorollColor(string color) {
            if (Application.Current == null) {
                return;
            }
            try {
                IResourceDictionary resDict = Application.Current.Resources;
                TrackColor tcolor = GetTrackColor(color);
                
                resDict["SelectedTrackAccentBrush"] = tcolor.AccentColor;
                resDict["SelectedTrackAccentLightBrush"] = tcolor.AccentColorLight;
                resDict["SelectedTrackAccentLightBrushSemi"] = tcolor.AccentColorLightSemi;
                resDict["SelectedTrackAccentDarkBrush"] = tcolor.AccentColorDark;
                resDict["SelectedTrackCenterKeyBrush"] = tcolor.AccentColorCenterKey;

                SetPianorollAccent();
                SetKeyboardBrush();
            } catch { }
            MessageBus.Current.SendMessage(new ThemeChangedEvent());
            MessageBus.Current.SendMessage(new NotesRefreshEvent());
        }
        private static void SetPianorollAccent() {
            if (Application.Current == null) {
                return;
            }
            IResourceDictionary resDict = Application.Current.Resources;
            var themeVariant = ThemeVariant.Default;
            if (Preferences.Default.UseTrackColor &&
                resDict.TryGetResource("SelectedTrackAccentBrush", themeVariant, out var accent) &&
                resDict.TryGetResource("SelectedTrackAccentLightBrush", themeVariant, out var accentLight) &&
                resDict.TryGetResource("SelectedTrackAccentLightBrushSemi", themeVariant, out var accentLightSemi) &&
                resDict.TryGetResource("SelectedTrackAccentDarkBrush", themeVariant, out var accentDark)) {
                resDict["PianorollAccentBrush"] = accent;
                resDict["PianorollAccentLightBrush"] = accentLight;
                resDict["PianorollAccentLightBrushSemi"] = accentLightSemi;
                resDict["PianorollAccentDarkBrush"] = accentDark;
            } else {
                resDict["PianorollAccentBrush"] = ThemeAccentBrush;
                resDict["PianorollAccentLightBrush"] = ThemeAccentLightBrush;
                if (resDict.TryGetResource("ThemeAccentLightBrushSemi", themeVariant, out var themeAccentLightSemi)) {
                    resDict["PianorollAccentLightBrushSemi"] = themeAccentLightSemi;
                }
                resDict["PianorollAccentDarkBrush"] = ThemeAccentDarkBrush;
            }
        }
        private static void SetKeyboardBrush() {
            if (Application.Current == null) {
                return;
            }
            IResourceDictionary resDict = Application.Current.Resources;
            object? outVar;
            var themeVariant = ThemeVariant.Default;

            if (Preferences.Default.UseTrackColor) {
                if (IsDarkMode) {
                    if (resDict.TryGetResource("SelectedTrackAccentBrush", themeVariant, out outVar)) {
                        CenterKeyNameBrush = (IBrush)outVar!;
                        WhiteKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("SelectedTrackCenterKeyBrush", themeVariant, out outVar)) {
                        CenterKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("WhiteKeyNameBrush", themeVariant, out outVar)) {
                        WhiteKeyNameBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("BlackKeyBrush", themeVariant, out outVar)) {
                        BlackKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("BlackKeyNameBrush", themeVariant, out outVar)) {
                        BlackKeyNameBrush = (IBrush)outVar!;
                    }
                    ExpBrush = BlackKeyBrush;
                    ExpNameBrush = BlackKeyNameBrush;
                    ExpActiveBrush = WhiteKeyBrush;
                    ExpActiveNameBrush = WhiteKeyNameBrush;
                    ExpShadowBrush = CenterKeyBrush;
                    ExpShadowNameBrush = CenterKeyNameBrush;
                } else { // LightMode
                    if (resDict.TryGetResource("SelectedTrackAccentBrush", themeVariant, out outVar)) {
                        CenterKeyNameBrush = (IBrush)outVar!;
                        WhiteKeyNameBrush = (IBrush)outVar!;
                        BlackKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("SelectedTrackCenterKeyBrush", themeVariant, out outVar)) {
                        CenterKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("WhiteKeyBrush", themeVariant, out outVar)) {
                        WhiteKeyBrush = (IBrush)outVar!;
                    }
                    if (resDict.TryGetResource("BlackKeyNameBrush", themeVariant, out outVar)) {
                        BlackKeyNameBrush = (IBrush)outVar!;
                    }
                    ExpBrush = WhiteKeyBrush;
                    ExpNameBrush = WhiteKeyNameBrush;
                    ExpActiveBrush = BlackKeyBrush;
                    ExpActiveNameBrush = BlackKeyNameBrush;
                    ExpShadowBrush = CenterKeyBrush;
                    ExpShadowNameBrush = CenterKeyNameBrush;
                }
            } else { // DefColor
                if (resDict.TryGetResource("WhiteKeyBrush", themeVariant, out outVar)) {
                    WhiteKeyBrush = (IBrush)outVar!;
                }
                if (resDict.TryGetResource("WhiteKeyNameBrush", themeVariant, out outVar)) {
                    WhiteKeyNameBrush = (IBrush)outVar!;
                }
                if (resDict.TryGetResource("CenterKeyBrush", themeVariant, out outVar)) {
                    CenterKeyBrush = (IBrush)outVar!;
                }
                if (resDict.TryGetResource("CenterKeyNameBrush", themeVariant, out outVar)) {
                    CenterKeyNameBrush = (IBrush)outVar!;
                }
                if (resDict.TryGetResource("BlackKeyBrush", themeVariant, out outVar)) {
                    BlackKeyBrush = (IBrush)outVar!;
                }
                if (resDict.TryGetResource("BlackKeyNameBrush", themeVariant, out outVar)) {
                    BlackKeyNameBrush = (IBrush)outVar!;
                }
                if (!IsDarkMode) {
                    ExpBrush = WhiteKeyBrush;
                    ExpNameBrush = WhiteKeyNameBrush;
                    ExpActiveBrush = BlackKeyBrush;
                    ExpActiveNameBrush = BlackKeyNameBrush;
                    ExpShadowBrush = CenterKeyBrush;
                    ExpShadowNameBrush = CenterKeyNameBrush;
                } else {
                    ExpBrush = BlackKeyBrush;
                    ExpNameBrush = BlackKeyNameBrush;
                    ExpActiveBrush = WhiteKeyBrush;
                    ExpActiveNameBrush = WhiteKeyNameBrush;
                    ExpShadowBrush = CenterKeyBrush;
                    ExpShadowNameBrush = CenterKeyNameBrush;
                }
            }
            SetScaleBrushes();
        }

        /// <summary>
        /// Default alpha for scale highlight overlays. Dark themes need a bit more
        /// opacity to be visible over dark rows, light themes less to avoid washing out notes.
        /// </summary>
        public static Color DefaultScaleHighlightColor(Color accent, bool isDark)
            => Color.FromArgb(isDark ? (byte)0x24 : (byte)0x1C, accent.R, accent.G, accent.B);
        public static Color DefaultScaleTonicColor(Color accent, bool isDark)
            => Color.FromArgb(isDark ? (byte)0x50 : (byte)0x40, accent.R, accent.G, accent.B);

        private static void SetScaleBrushes() {
            if (Application.Current == null) {
                return;
            }
            IResourceDictionary resDict = Application.Current.Resources;
            var themeVariant = ThemeVariant.Default;
            Color accent = Color.FromRgb(0x4E, 0xA6, 0xEA);
            if (resDict.TryGetResource("SystemAccentColor", themeVariant, out var accentObj) && accentObj is Color accentColor) {
                accent = accentColor;
            }
            Color highlight = resDict.TryGetResource("ScaleHighlightColor", themeVariant, out var h) && h is Color hc
                ? hc : DefaultScaleHighlightColor(accent, IsDarkMode);
            Color tonic = resDict.TryGetResource("ScaleTonicColor", themeVariant, out var t) && t is Color tc
                ? tc : DefaultScaleTonicColor(accent, IsDarkMode);
            if (Preferences.Default.UseTrackColor &&
                resDict.TryGetResource("SelectedTrackAccentBrush", themeVariant, out var trackObj) &&
                trackObj is ISolidColorBrush trackBrush) {
                // Follow the track colour but keep the theme's chosen intensity,
                // so a blue highlight never sits on top of e.g. a pink track.
                var c = trackBrush.Color;
                highlight = Color.FromArgb(highlight.A, c.R, c.G, c.B);
                tonic = Color.FromArgb(tonic.A, c.R, c.G, c.B);
            }
            ScaleHighlightBrush = new ImmutableSolidColorBrush(highlight);
            ScaleTonicBrush = new ImmutableSolidColorBrush(tonic);
            ScaleMarkerBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x99, tonic.R, tonic.G, tonic.B));
            ScaleTonicMarkerBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xFF, tonic.R, tonic.G, tonic.B));
        }

        public static string GetString(string key) {
            TryGetString(key, out string value);
            return value;
        }

        public static bool TryGetString(string key, out string value) {
            if (Application.Current == null) {
                value = key;
                return false;
            }
            IResourceDictionary resDict = Application.Current.Resources;
            if (resDict.TryGetResource(key, ThemeVariant.Default, out var outVar) && outVar is string s) {
                value = s;
                return true;
            }
            value = key;
            return false;
        }

        public static TrackColor GetTrackColor(string name) {
            return trackColorsByName.TryGetValue(name ?? string.Empty, out var color)
                ? color
                : trackColorsByName["Blue"];
        }
    }

    public class TrackColor {
        public string Name { get; set; } = "";
        public SolidColorBrush AccentColor { get; set; }
        public SolidColorBrush AccentColorDark { get; set; } // Pressed
        public SolidColorBrush AccentColorLight { get; set; } // PointerOver
        public SolidColorBrush AccentColorLightSemi { get; set; } // BackGround
        public SolidColorBrush AccentColorCenterKey { get; set; } // Keyboard

        public TrackColor(string name, string accentColor, string darkColor, string lightColor, string centerKey) {
            Name = name;
            AccentColor = SolidColorBrush.Parse(accentColor);
            AccentColorDark = SolidColorBrush.Parse(darkColor);
            AccentColorLight = SolidColorBrush.Parse(lightColor);
            AccentColorLightSemi = SolidColorBrush.Parse(lightColor);
            AccentColorLightSemi.Opacity = 0.5;
            AccentColorCenterKey = SolidColorBrush.Parse(centerKey);
        }
    }
}
