using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class SingerScanTest {
        [Fact]
        public void ParallelScansKeepEveryChangedSinger() {
            const int banks = 60;
            string root = Path.Combine(PathManager.Inst.SingersPath, "scan-" + Guid.NewGuid().ToString("N"));
            try {
                for (int round = 0; round < 6; round++) {
                    for (int i = 0; i < banks; i++) {
                        string dir = Path.Combine(root, $"bank{i}");
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "character.txt"), $"name=bank{i} {new string('x', round)}");
                    }
                    if (round == 0) {
                        SingerManager.Inst.SearchAllSingers();
                    }
                    Parallel.For(0, 4, _ => {
                        SingerManager.Inst.SearchAllSingers();
                    });
                    Assert.Equal(banks, SingerManager.Inst.Singers.Values.Count(s => s.Location != null && s.Location.StartsWith(root)));
                }
            } finally {
                Directory.Delete(root, true);
                SingerManager.Inst.SearchAllSingers();
            }
        }
    }
}
