using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using Xunit;

namespace OpenUtau.UiTest {
    public class NumberSliderTest {
        [Theory]
        [InlineData(null, Key.None, 0)]
        [InlineData("0.7", Key.None, 1)]
        [InlineData("0.7", Key.Enter, 1)]
        [InlineData(null, Key.Enter, 1)]
        [InlineData("0.7", Key.Escape, 0)]
        public void CommitsOnlyWhatWasEntered(string? typed, Key key, int commits) => HeadlessUi.Run(() => {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var slider = new NumberSlider { Minimum = 0, Maximum = 1, TickFrequency = 0.1, Value = 0.3 };
            var other = new Button { Content = "other" };
            var host = new UserControl { Focusable = true, Content = new StackPanel { Children = { slider, other } } };
            var window = new Window { Width = 400, Height = 200, Content = host };
            var committed = new List<double>();
            slider.ValueCommitted += (_, value) => committed.Add(value);
            try {
                window.Show();
                HeadlessUi.Flush();
                var box = slider.GetVisualDescendants().OfType<TextBox>().Single();
                string shown = box.Text!;
                Assert.True(box.Focus());
                if (typed != null) {
                    box.Text = typed;
                }
                if (key == Key.None) {
                    other.Focus();
                } else {
                    window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                    HeadlessUi.Flush();
                    Assert.Same(host, window.FocusManager!.GetFocusedElement());
                }
                HeadlessUi.Flush();
                Assert.Equal(commits, committed.Count);
                if (commits == 0) {
                    Assert.Equal(shown, box.Text);
                }
                Assert.Equal(commits > 0 && typed != null ? 0.7 : 0.3, slider.Value, 6);
            } finally {
                window.Close();
            }
        });
    }
}
