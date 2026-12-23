using System.IO;

namespace OpenUtau.Core.Util {
    public static class PathResolver {
        public static string Resolve(string directory, string relative) {
            string path = Path.Combine(directory, relative);
            if (Path.DirectorySeparatorChar == '\\' || !relative.Contains('\\') || File.Exists(path)) {
                return path;
            }
            string converted = Path.Combine(directory, relative.Replace('\\', '/'));
            return File.Exists(converted) ? converted : path;
        }
    }
}
