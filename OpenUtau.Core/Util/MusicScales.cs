using System;
using System.Linq;

namespace OpenUtau.Core.Util {
    /// <summary>
    /// Musical scales (modes) used for piano roll highlighting.
    /// Each scale is a set of semitone offsets from the tonic (project key).
    /// </summary>
    public static class MusicScales {
        public sealed class Scale {
            /// <summary>Stable id persisted in ustx files. Empty id means "no scale".</summary>
            public string Id { get; }
            /// <summary>Fallback display name, used when no localized string exists.</summary>
            public string Name { get; }
            public int[] Intervals { get; }
            /// <summary>Bit i is set when the degree i semitones above the tonic is in the scale.</summary>
            public int Mask { get; }

            public Scale(string id, string name, params int[] intervals) {
                Id = id;
                Name = name;
                Intervals = intervals;
                Mask = intervals.Aggregate(0, (mask, i) => mask | (1 << (i % 12)));
            }
        }

        public const string None = "";

        public static readonly Scale[] All = {
            new Scale(None, "Off"),
            new Scale("major", "Major (Ionian)", 0, 2, 4, 5, 7, 9, 11),
            new Scale("minor", "Natural Minor (Aeolian)", 0, 2, 3, 5, 7, 8, 10),
            new Scale("harmonic_minor", "Harmonic Minor", 0, 2, 3, 5, 7, 8, 11),
            new Scale("melodic_minor", "Melodic Minor", 0, 2, 3, 5, 7, 9, 11),
            new Scale("dorian", "Dorian", 0, 2, 3, 5, 7, 9, 10),
            new Scale("phrygian", "Phrygian", 0, 1, 3, 5, 7, 8, 10),
            new Scale("lydian", "Lydian", 0, 2, 4, 6, 7, 9, 11),
            new Scale("mixolydian", "Mixolydian", 0, 2, 4, 5, 7, 9, 10),
            new Scale("locrian", "Locrian", 0, 1, 3, 5, 6, 8, 10),
            new Scale("major_pentatonic", "Major Pentatonic", 0, 2, 4, 7, 9),
            new Scale("minor_pentatonic", "Minor Pentatonic", 0, 3, 5, 7, 10),
            new Scale("blues", "Blues", 0, 3, 5, 6, 7, 10),
        };

        /// <summary>Returns the scale with the given id, or the "Off" scale if unknown.</summary>
        public static Scale Get(string? id) {
            if (string.IsNullOrEmpty(id)) {
                return All[0];
            }
            return All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
        }

        public static bool IsOff(string? id) => Get(id).Mask == 0;

        /// <summary>Whether a MIDI tone belongs to the scale built on <paramref name="key"/> (0 = C ... 11 = B).</summary>
        public static bool Contains(int mask, int key, int tone) {
            if (mask == 0) {
                return false;
            }
            int degree = ((tone - key) % 12 + 12) % 12;
            return (mask & (1 << degree)) != 0;
        }

        public static bool IsTonic(int key, int tone) => ((tone - key) % 12 + 12) % 12 == 0;
    }
}
