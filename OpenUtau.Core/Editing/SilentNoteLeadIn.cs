using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Pipeline;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.WorkGraph;

namespace OpenUtau.Core.Editing {
    internal static class SilentNoteLeadIn {
        const float MarginMs = 10;

        internal static List<(int noteIndex, float startMs)> Find(
            RenderPhrase phrase, RenderPitchResult result, float minPitD, float maxPitD) {
            var found = new List<(int noteIndex, float startMs)>();
            var voiced = phrase.phones
                .Where(phone => phone.phoneme != "SP" && phone.phoneme != "AP")
                .Select(phone => phone.noteIndex)
                .ToHashSet();
            bool IsSilent(RenderNote note) => !voiced.Contains(note.noteIndex)
                && !(note.extends >= 0 && voiced.Contains(note.extends));
            for (int i = 1; i < phrase.notes.Length; i++) {
                var note = phrase.notes[i];
                var previous = phrase.notes[i - 1];
                if (IsSilent(note) || !IsSilent(previous) || previous.end != note.position) {
                    continue;
                }
                var phones = phrase.phones.Where(phone => phone.noteIndex == note.noteIndex).ToArray();
                if (phones.Length == 0) {
                    continue;
                }
                int start = phones.Min(phone => phone.position - phone.leading);
                if (start >= note.position || !IsOutOfReach(phrase, result, start, note.position, minPitD, maxPitD)) {
                    continue;
                }
                double startMs = phrase.timeAxis.TickPosToMsPos(phrase.position + start) - note.positionMs;
                found.Add((note.noteIndex, (float)startMs - MarginMs));
            }
            return found;
        }

        static bool IsOutOfReach(
            RenderPhrase phrase, RenderPitchResult result, int start, int end, float minPitD, float maxPitD) {
            foreach (var (from, to) in DiffSingerRetake.GetRetakeFrameRanges(result.retakeMask, result.tones.Length)) {
                for (int i = from; i < to; i++) {
                    if (result.tones[i] < 0 || result.ticks[i] < start || result.ticks[i] >= end) {
                        continue;
                    }
                    int pitchIndex = Math.Clamp((int)(result.ticks[i] + phrase.leading) / 5, 0, phrase.pitches.Length - 1);
                    float y = result.tones[i] * 100 - phrase.pitchesBeforeDeviation[pitchIndex];
                    if (y < minPitD || y > maxPitD) {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static PitchDoc StartFlat(PitchDoc pitch, float startMs) {
            if (pitch.Data.Length == 0) {
                return new PitchDoc(ImmutableArray.Create(
                    new PitchPointDoc(startMs, 0, PitchPointShape.io),
                    new PitchPointDoc(0, 0, PitchPointShape.io)), SnapFirst: false);
            }
            var first = pitch.Data[0];
            return new PitchDoc(
                pitch.Data.SetItem(0, first with { X = Math.Min(first.X, startMs), Y = 0 }),
                SnapFirst: false);
        }

        internal static ProjectDoc Apply(
            ProjectDoc doc, Guid partId, IReadOnlyDictionary<Guid, float> startMsByNote) {
            foreach (var (noteId, startMs) in startMsByNote) {
                doc = ProjectDocReducers.UpdateNote(doc, partId, noteId,
                    note => note with { Pitch = StartFlat(note.Pitch, startMs) });
            }
            return doc;
        }

        internal static float[]? RebuildBasePitch(ProjectDoc doc, Guid partId, RenderPhrase phrase) {
            var workGraph = Execution.AppSession.Current.WorkGraph;
            if (!doc.TryGetVoicePart(partId, out var part) || doc.GetTrackByNo(part.TrackNo) is not { } track
                || !workGraph.TryGetLivePhonemes(partId, out var live)
                || workGraph.GetOrBuildNoteLayout(doc, partId) is not { } layout) {
                return null;
            }
            var rebuilt = PhraseSource.FromDoc(doc, track, part, layout, live, 0)?.BuildPhrases()
                .FirstOrDefault(p => p.position == phrase.position && p.pitches.Length == phrase.pitches.Length);
            return rebuilt?.pitchesBeforeDeviation;
        }
    }
}
