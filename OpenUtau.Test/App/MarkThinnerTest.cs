using OpenUtau.App.Controls;
using Xunit;

namespace OpenUtau.App {
    public class MarkThinnerTest {
        static int Count(MarkThinner thinner, int marks, double step, double spacing = 3) {
            int drawn = 0;
            for (int i = 0; i < marks; i++) {
                if (thinner.ShouldDraw(0, i * step, 0, null, null, spacing)) {
                    drawn++;
                }
            }
            return drawn;
        }

        [Fact]
        public void DrawsEverythingWhenDisabled() {
            var thinner = new MarkThinner();
            thinner.Begin(false);
            Assert.Equal(1000, Count(thinner, 1000, 0));
        }

        [Theory]
        [InlineData(3000, 0.5)]
        [InlineData(30000, 0.05)]
        public void DrawnMarksDependOnWidthNotOnCount(int marks, double step) {
            var thinner = new MarkThinner();
            thinner.Begin(true);
            Assert.InRange(Count(thinner, marks, step), 450, 501);
        }

        [Fact]
        public void KeepsMarksThatAreApart() {
            var thinner = new MarkThinner();
            thinner.Begin(true);
            Assert.Equal(100, Count(thinner, 100, 3));
        }

        [Fact]
        public void KeepsMarksThatLookDifferent() {
            var thinner = new MarkThinner();
            object changed = new object();
            object selected = new object();
            thinner.Begin(true);
            Assert.True(thinner.ShouldDraw(0, 10, 0, null, null));
            Assert.False(thinner.ShouldDraw(0, 11, 0, null, null));
            Assert.True(thinner.ShouldDraw(0, 11, 0, changed, null));
            Assert.True(thinner.ShouldDraw(0, 11, 0, null, selected));
            Assert.True(thinner.ShouldDraw(0, 11, 20, null, null));
            Assert.True(thinner.ShouldDraw(1, 11, 0, null, null));
        }

        [Fact]
        public void BeginForgetsThePreviousFrame() {
            var thinner = new MarkThinner();
            thinner.Begin(true);
            Assert.True(thinner.ShouldDraw(0, 10, 0, null, null));
            thinner.Begin(true);
            Assert.True(thinner.ShouldDraw(0, 10, 0, null, null));
        }
    }
}
