using OpenUtau.App.ViewModels;
using Xunit;

namespace OpenUtau.App {
    public class WelcomePageBindingTest {
        [Theory]
        [InlineData("RecentFiles")]
        [InlineData("TemplateFiles")]
        public void ListsShownOnTheWelcomePageArePublic(string property) {
            Assert.NotNull(typeof(MainWindowViewModel).GetProperty(property));
        }
    }
}
