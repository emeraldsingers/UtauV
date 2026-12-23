using System;
using System.Collections.Generic;

namespace OpenUtau.App.Controls {
    public sealed class MarkThinner {
        private readonly Dictionary<(int kind, int row, object? fill, object? stroke), double> lastX = new();
        private bool enabled;

        public void Begin(bool enabled) {
            lastX.Clear();
            this.enabled = enabled;
        }

        public bool ShouldDraw(int kind, double x, double y, object? fill, object? stroke, double spacing = 3) {
            if (!enabled) {
                return true;
            }
            var key = (kind, (int)Math.Round(y), fill, stroke);
            if (lastX.TryGetValue(key, out double last) && Math.Abs(x - last) < spacing) {
                return false;
            }
            lastX[key] = x;
            return true;
        }
    }
}
