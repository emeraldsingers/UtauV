using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media.TextFormatting;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Util;
using OpenUtau.Core.WorkGraph;

namespace OpenUtau.App.Controls {
    class PhonemePanelIndex {
        public sealed class NotePhonemes {
            public required Guid LeadingId;
            public required List<PhonemeDoc> Group;
            public readonly List<PhonemeDoc> Phonemes = new List<PhonemeDoc>();
            public readonly List<int> Indices = new List<int>();
        }

        private PartNoteLayout? layout;
        private LivePhonemeSnapshot? snapshot;
        private readonly Dictionary<Guid, NotePhonemes> byNote = new Dictionary<Guid, NotePhonemes>();

        public void Update(VoicePartDoc part, PartNoteLayout? newLayout, LivePhonemeSnapshot? newSnapshot) {
            if (ReferenceEquals(layout, newLayout) && ReferenceEquals(snapshot, newSnapshot)) {
                return;
            }
            layout = newLayout;
            snapshot = newSnapshot;
            byNote.Clear();
            if (newLayout == null || newSnapshot == null) {
                return;
            }
            var groups = new Dictionary<int, List<PhonemeDoc>>();
            foreach (var phoneme in newSnapshot.Phonemes) {
                if (!newLayout.TryGetEntry(phoneme.NoteId, out var entry)) {
                    continue;
                }
                int leading = entry.IsExtender ? entry.ExtendsIndex : entry.Index;
                if (!groups.TryGetValue(leading, out var group)) {
                    groups[leading] = group = new List<PhonemeDoc>();
                }
                group.Add(phoneme);
            }
            foreach (var (leading, group) in groups) {
                int last = leading;
                while (last + 1 < newLayout.Entries.Length && newLayout.Entries[last + 1].ExtendsIndex == leading) {
                    last++;
                }
                for (int i = 0; i < group.Count; i++) {
                    int index = leading;
                    while (index < last && group[i].Position >= part.Notes[index].End) {
                        index++;
                    }
                    var noteId = newLayout.Entries[index].NoteId;
                    if (!byNote.TryGetValue(noteId, out var notePhonemes)) {
                        byNote[noteId] = notePhonemes = new NotePhonemes {
                            LeadingId = newLayout.Entries[leading].NoteId,
                            Group = group,
                        };
                    }
                    notePhonemes.Phonemes.Add(group[i]);
                    notePhonemes.Indices.Add(i);
                }
            }
        }

        public bool TryGet(Guid noteId, out NotePhonemes notePhonemes) => byNote.TryGetValue(noteId, out notePhonemes!);
    }

    class PhonemePanelLayout {
        public struct Token {
            public TextLayout layout;
            public double x;
        }

        public List<Token> tokens = new List<Token>();
        public List<int> indices = new List<int>();
        public Guid leadingId;
        public List<string> groupTexts = new List<string>();
        public string text = string.Empty;
        public double width;
        public double height;

        const double FontSize = 12;
        const double Padding = 2;
        const double Gap = 2;

        public static string GetPhonemeText(PhonemeDoc phoneme, string langCode) {
            string text = !string.IsNullOrEmpty(phoneme.PhonemeMapped) ? phoneme.PhonemeMapped : phoneme.Phoneme;
            if (!string.IsNullOrEmpty(langCode) && text.StartsWith(langCode + "/")) {
                text = text.Substring(langCode.Length + 1);
            }
            return text;
        }

        public static Rect GetPanelBounds(NotesViewModel viewModel, NoteDoc note, PhonemePanelLayout layout) {
            var leftTop = viewModel.TickToneToPoint(note.Position, note.AdjustedTone);
            return new Rect(leftTop.X + Padding, leftTop.Y - layout.height - Gap, layout.width, layout.height);
        }

        public static PhonemePanelLayout? Build(NoteDoc note, string langCode, double maxWidth, PhonemePanelIndex index) {
            double avail = maxWidth - Padding * 2;
            if (avail <= 0 || !index.TryGet(note.Id, out var notePhonemes)) {
                return null;
            }
            bool useUiFont = Preferences.Default.UseUiFontForNotes;
            var foreground = ThemeManager.ForegroundBrush;
            var spaceLayout = TextLayoutCache.Get("n n", foreground, FontSize, false, useUiFont);
            var noSpaceLayout = TextLayoutCache.Get("nn", foreground, FontSize, false, useUiFont);
            double spaceWidth = Math.Max(1, spaceLayout.Width - noSpaceLayout.Width);
            var ellipsisLayout = TextLayoutCache.Get("...", foreground, FontSize, false, useUiFont);
            var tokenLayouts = new List<TextLayout>();
            var indices = new List<int>();
            var fullText = new List<string>();
            for (int i = 0; i < notePhonemes.Phonemes.Count; i++) {
                var phoneme = notePhonemes.Phonemes[i];
                string text = GetPhonemeText(phoneme, langCode);
                if (string.IsNullOrEmpty(text)) {
                    continue;
                }
                bool modified = phoneme.IsOverridden;
                var brush = modified ? ThemeManager.AccentBrush3 : foreground;
                tokenLayouts.Add(TextLayoutCache.Get(text, brush, FontSize, modified, useUiFont));
                indices.Add(notePhonemes.Indices[i]);
                fullText.Add(text);
            }
            if (tokenLayouts.Count == 0) {
                return null;
            }
            double fullWidth = tokenLayouts.Sum(t => t.Width) + spaceWidth * (tokenLayouts.Count - 1);
            int count = tokenLayouts.Count;
            bool ellipsis = false;
            if (fullWidth > avail) {
                count = CountFitting(tokenLayouts, spaceWidth, avail - ellipsisLayout.Width);
                ellipsis = count > 0;
                if (!ellipsis) {
                    count = CountFitting(tokenLayouts, spaceWidth, avail);
                }
                if (count == 0) {
                    return null;
                }
            }
            var layout = new PhonemePanelLayout {
                indices = indices,
                leadingId = notePhonemes.LeadingId,
                groupTexts = notePhonemes.Group.Select(p => GetPhonemeText(p, langCode)).ToList(),
                text = string.Join(" ", fullText),
                height = tokenLayouts[0].Height,
            };
            double x = 0;
            for (int i = 0; i < count; i++) {
                layout.tokens.Add(new Token {
                    layout = tokenLayouts[i],
                    x = x,
                });
                x += tokenLayouts[i].Width + spaceWidth;
            }
            x -= spaceWidth;
            if (ellipsis) {
                layout.tokens.Add(new Token {
                    layout = ellipsisLayout,
                    x = x,
                });
                x += ellipsisLayout.Width;
            }
            layout.width = x;
            return layout;
        }

        private static int CountFitting(List<TextLayout> layouts, double spaceWidth, double avail) {
            double width = 0;
            int count = 0;
            while (count < layouts.Count) {
                width += (count > 0 ? spaceWidth : 0) + layouts[count].Width;
                if (width > avail) {
                    break;
                }
                count++;
            }
            return count;
        }
    }
}
