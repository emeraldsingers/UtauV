using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using OpenUtau.Core.Doc;
using OpenUtau.Core.Ustx;

namespace OpenUtau.Core {
    public class SetPreservedRangesCommand : DocEditCommand {
        readonly Guid partId;
        readonly List<UTickRange>? after;

        public SetPreservedRangesCommand(UVoicePart part, IEnumerable<UTickRange>? ranges)
            : this(part.Id, ranges) {
        }

        public SetPreservedRangesCommand(Guid partId, IEnumerable<UTickRange>? ranges) {
            this.partId = partId;
            after = Normalize(ranges);
        }

        public static List<UTickRange>? Normalize(IEnumerable<UTickRange>? ranges) {
            if (ranges == null) {
                return null;
            }
            var merged = new List<UTickRange>();
            foreach (var range in ranges
                    .Where(r => r != null && r.end > r.start)
                    .OrderBy(r => r.start)) {
                if (merged.Count > 0 && range.start <= merged[^1].end) {
                    merged[^1].end = Math.Max(merged[^1].end, range.end);
                } else {
                    merged.Add(range.Clone());
                }
            }
            return merged.Count == 0 ? null : merged;
        }

        public static bool SameRanges(IReadOnlyList<UTickRange>? a, IReadOnlyList<UTickRange>? b) {
            if (a == null || a.Count == 0) {
                return b == null || b.Count == 0;
            }
            if (b == null || b.Count != a.Count) {
                return false;
            }
            for (int i = 0; i < a.Count; i++) {
                if (a[i].start != b[i].start || a[i].end != b[i].end) {
                    return false;
                }
            }
            return true;
        }

        public override ProjectDoc Reduce(ProjectDoc doc) {
            var ranges = after == null
                ? ImmutableArray<TickRangeDoc>.Empty
                : after.Select(r => new TickRangeDoc(r.start, r.end)).ToImmutableArray();
            return ProjectDocReducers.UpdateVoicePart(doc, partId, vp =>
                (vp.PreservedRanges.IsDefault ? ImmutableArray<TickRangeDoc>.Empty : vp.PreservedRanges).SequenceEqual(ranges)
                    ? vp
                    : vp with { PreservedRanges = ranges });
        }

        public override string ToString() => "Set preserved ranges";

        public override ValidateOptions ValidateOptions => new ValidateOptions {
            SkipTiming = true,
            SkipPhonemizer = true,
            PartId = partId,
        };
    }
}
