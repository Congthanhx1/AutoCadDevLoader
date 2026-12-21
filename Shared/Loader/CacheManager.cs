using System;
using System.IO;
using System.Linq;
using CadDevLoader.Shared.IO;
using CadDevLoader.Shared.Localization;
using CadDevLoader.Shared.Logging;
using Autodesk.AutoCAD.ApplicationServices;
using AcadApplication = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadDevLoader.Shared.Loader
{
    public static class CacheManager
    {
        public static string CreateCacheDirectory(string sourcePath)
        {
            string folderKey = BuildShortFolderKey(sourcePath);
            string stamp = DateTime.Now.ToString("yyMMdd_HHmmss_fff");
            string root = LongPathHelper.Combine(
                LongPathHelper.GetTempPath(),
                "CadDevLoader",
                GetAutoCadVersion(),
                folderKey);
            string directory = LongPathHelper.Combine(root, stamp);
            LongPathHelper.CreateDirectory(directory);
            return directory;
        }

        private static string BuildShortFolderKey(string sourcePath)
        {
            string rawName = LongPathHelper.GetFileNameWithoutExtension(sourcePath) ?? "";
            char[] sanitized = new char[Math.Min(rawName.Length, 16)];
            int count = 0;
            for (int i = 0; i < rawName.Length && count < 16; i++)
            {
                char c = rawName[i];
                if ((c >= 'A' && c <= 'Z') ||
                    (c >= 'a' && c <= 'z') ||
                    (c >= '0' && c <= '9') ||
                    c == '-' ||
                    c == '_')
                {
                    sanitized[count++] = c;
                }
            }

            string prefix = count > 0 ? new string(sanitized, 0, count) : "plugin";
            string normalized = LongPathHelper.GetFullPath(sourcePath).ToUpperInvariant();
            uint hash = 2166136261u;
            for (int i = 0; i < normalized.Length; i++)
            {
                hash ^= normalized[i];
                hash *= 16777619u;
            }

            return prefix + "_" + hash.ToString("X8");
        }

        private static string GetAutoCadVersion()
        {
            try
            {
                return AcadApplication.Version.Major + "." + AcadApplication.Version.Minor;
            }
            catch
            {
                return "unknown";
            }
        }

        public static void CopyRuntimeFiles(string sourceDirectory, string targetDirectory)
        {
            string[] patterns = { "*.dll", "*.pdb", "*.json", "*.config" };
            string[] hostAssemblies = { "AcCoreMgd", "AcMgd", "AcDbMgd", "AcCui", "AcWindows", "AdWindows" };
            foreach (string pattern in patterns)
            {
                foreach (string file in LongPathHelper.GetFiles(sourceDirectory, pattern))
                {
                    string runtimeName = LongPathHelper.GetFileNameWithoutExtension(file);
                    if (hostAssemblies.Any(name => String.Equals(name, runtimeName, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    string destination = LongPathHelper.Combine(targetDirectory, LongPathHelper.GetFileName(file));
                    LongPathHelper.CopyFile(file, destination, true);
                }
            }
        }

        public static void CleanOldCaches(string currentActiveDirectory, Action<string> writeLine)
        {
            try
            {
                string root = LongPathHelper.Combine(LongPathHelper.GetTempPath(), "CadDevLoader");
                int removed = 0;
                
                if (LongPathHelper.DirectoryExists(root))
                {
                    string[] directories = LongPathHelper.GetDirectories(root, true)
                        .OrderByDescending(path => path.Length)
                        .ToArray();
                    foreach (string directory in directories)
                    {
                        if (!String.IsNullOrWhiteSpace(currentActiveDirectory) &&
                            (String.Equals(directory, currentActiveDirectory, StringComparison.OrdinalIgnoreCase) ||
                             currentActiveDirectory.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        try
                        {
                            if (LongPathHelper.GetFiles(directory, "*.dll").Length > 0)
                            {
                                LongPathHelper.DeleteDirectory(directory, true);
                                removed++;
                            }
                            else if (!LongPathHelper.HasAnyFileSystemEntries(directory))
                            {
                                LongPathHelper.DeleteDirectory(directory, false);
                            }
                        }
                        catch { }
                    }
                }
                DevLogger.LastError = "";
                writeLine?.Invoke(L10n.T("\nĐã dọn ", "\nCleaned ") + removed + L10n.T(" thư mục cache cũ.", " old cache folders."));
            }
            catch (Exception exception) { DevLogger.LastError = L10n.T("Dọn cache thất bại: ", "Cache cleanup failed: ") + exception.Message; }
        }
    }
}
