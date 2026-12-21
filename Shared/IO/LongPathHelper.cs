using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CadDevLoader.Shared.IO
{
    public static class LongPathHelper
    {
        private const string ExtendedPrefix = @"\\?\";
        private const string ExtendedUncPrefix = @"\\?\UNC\";

        private const uint InvalidFileAttributes = 0xFFFFFFFFu;
        private const uint FileAttributeReadOnly = 0x00000001u;
        private const uint FileAttributeDirectory = 0x00000010u;
        private const uint FileAttributeNormal = 0x00000080u;
        private const uint FileAttributeReparsePoint = 0x00000400u;

        private const uint GenericRead = 0x80000000u;
        private const uint FileShareRead = 0x00000001u;
        private const uint FileShareWrite = 0x00000002u;
        private const uint FileShareDelete = 0x00000004u;
        private const uint OpenExisting = 3u;

        private const int ErrorFileNotFound = 2;
        private const int ErrorPathNotFound = 3;
        private const int ErrorAccessDenied = 5;
        private const int ErrorNoMoreFiles = 18;
        private const int ErrorAlreadyExists = 183;

        private const int GetFileExInfoStandard = 0;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public uint ftCreationTimeLow;
            public uint ftCreationTimeHigh;
            public uint ftLastAccessTimeLow;
            public uint ftLastAccessTimeHigh;
            public uint ftLastWriteTimeLow;
            public uint ftLastWriteTimeHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WIN32_FILE_ATTRIBUTE_DATA
        {
            public uint dwFileAttributes;
            public uint ftCreationTimeLow;
            public uint ftCreationTimeHigh;
            public uint ftLastAccessTimeLow;
            public uint ftLastAccessTimeHigh;
            public uint ftLastWriteTimeLow;
            public uint ftLastWriteTimeHigh;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFullPathNameW(
            string lpFileName,
            uint nBufferLength,
            StringBuilder lpBuffer,
            IntPtr lpFilePart);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetFileAttributesExW(
            string lpFileName,
            int fInfoLevelId,
            out WIN32_FILE_ATTRIBUTE_DATA lpFileInformation);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetFileAttributesW(string lpFileName, uint dwFileAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CopyFileW(string lpExistingFileName, string lpNewFileName, bool bFailIfExists);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool RemoveDirectoryW(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        public static string StripExtendedPrefix(string path)
        {
            if (String.IsNullOrEmpty(path))
                return path;

            if (path.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
                return @"\\" + path.Substring(ExtendedUncPrefix.Length);

            if (path.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
                return path.Substring(ExtendedPrefix.Length);

            return path;
        }

        public static string GetFullPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path cannot be null or whitespace.", "path");

            string clean = StripExtendedPrefix(path).Replace('/', '\\');
            uint required = GetFullPathNameW(clean, 0, null, IntPtr.Zero);
            if (required == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            StringBuilder buffer = new StringBuilder((int)required + 1);
            uint written = GetFullPathNameW(clean, (uint)buffer.Capacity, buffer, IntPtr.Zero);
            if (written == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            if (written >= (uint)buffer.Capacity)
            {
                buffer = new StringBuilder((int)written + 1);
                written = GetFullPathNameW(clean, (uint)buffer.Capacity, buffer, IntPtr.Zero);
                if (written == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            string result = StripExtendedPrefix(buffer.ToString());
            return TrimTrailingSeparators(result);
        }

        public static string ToExtendedPath(string path)
        {
            string full = GetFullPath(path);
            if (full.StartsWith(ExtendedPrefix, StringComparison.Ordinal))
                return full;

            if (full.StartsWith(@"\\", StringComparison.Ordinal))
                return ExtendedUncPrefix + full.Substring(2);

            return ExtendedPrefix + full;
        }

        public static string GetDirectoryName(string path)
        {
            if (String.IsNullOrEmpty(path))
                return null;

            string normalized = StripExtendedPrefix(path).Replace('/', '\\');
            if (String.IsNullOrWhiteSpace(normalized))
                return null;

            if (IsDriveRoot(normalized) || IsUncRoot(normalized))
                return null;

            normalized = TrimTrailingSeparators(normalized);
            if (IsDriveRoot(normalized) || IsUncRoot(normalized))
                return null;

            int lastSeparator = normalized.LastIndexOf('\\');
            if (lastSeparator < 0)
                return "";

            if (IsDrivePathStart(normalized) && lastSeparator == 2)
                return normalized.Substring(0, 3);

            string parent = normalized.Substring(0, lastSeparator);
            if (String.IsNullOrEmpty(parent))
                return "";

            if (normalized.StartsWith(@"\\", StringComparison.Ordinal))
            {
                if (parent.Length <= 2 || parent.IndexOf('\\', 2) < 0)
                    return null;
            }

            return parent;
        }

        public static string GetFileName(string path)
        {
            if (String.IsNullOrEmpty(path))
                return path;

            int lastSeparator = path.LastIndexOfAny(new[] { '\\', '/' });
            return lastSeparator < 0 ? path : path.Substring(lastSeparator + 1);
        }

        public static string GetFileNameWithoutExtension(string path)
        {
            if (path == null)
                return null;

            string fileName = GetFileName(path);
            int lastDot = fileName.LastIndexOf('.');
            return lastDot < 0 ? fileName : fileName.Substring(0, lastDot);
        }

        public static string ChangeExtension(string path, string extension)
        {
            if (path == null)
                return null;

            if (path.Length == 0)
                return "";

            int lastSeparator = path.LastIndexOfAny(new[] { '\\', '/' });
            int lastDot = path.LastIndexOf('.');
            string basePath = (lastDot > lastSeparator) ? path.Substring(0, lastDot) : path;

            if (String.IsNullOrEmpty(extension))
                return basePath;

            if (!extension.StartsWith(".", StringComparison.Ordinal))
                return basePath + "." + extension;

            return basePath + extension;
        }

        public static string Combine(string path1, string path2)
        {
            return Combine(new[] { path1, path2 });
        }

        public static string Combine(string path1, string path2, string path3)
        {
            return Combine(new[] { path1, path2, path3 });
        }

        public static string Combine(string path1, string path2, string path3, string path4)
        {
            return Combine(new[] { path1, path2, path3, path4 });
        }

        public static string Combine(params string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return "";

            string result = "";
            for (int i = 0; i < paths.Length; i++)
            {
                string part = paths[i];
                if (String.IsNullOrEmpty(part))
                    continue;

                string normalized = part.Replace('/', '\\');
                if (String.IsNullOrEmpty(result) || IsPathRooted(normalized))
                {
                    result = normalized;
                }
                else
                {
                    if (result.EndsWith(@"\", StringComparison.Ordinal))
                        result += normalized;
                    else
                        result += @"\" + normalized;
                }
            }

            return result;
        }

        public static string GetTempPath()
        {
            return Path.GetTempPath().TrimEnd('\\', '/');
        }

        public static bool FileExists(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
                return false;

            try
            {
                uint attributes = GetFileAttributesW(ToExtendedPath(path));
                return attributes != InvalidFileAttributes && (attributes & FileAttributeDirectory) == 0;
            }
            catch
            {
                return false;
            }
        }

        public static bool DirectoryExists(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
                return false;

            try
            {
                uint attributes = GetFileAttributesW(ToExtendedPath(path));
                return attributes != InvalidFileAttributes && (attributes & FileAttributeDirectory) != 0;
            }
            catch
            {
                return false;
            }
        }

        public static DateTime GetLastWriteTimeUtc(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
                return DateTime.MinValue;

            try
            {
                WIN32_FILE_ATTRIBUTE_DATA data;
                if (!GetFileAttributesExW(ToExtendedPath(path), GetFileExInfoStandard, out data))
                    return DateTime.MinValue;

                long fileTime = ((long)data.ftLastWriteTimeHigh << 32) | data.ftLastWriteTimeLow;
                return DateTime.FromFileTimeUtc(fileTime);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        public static DateTime GetLastWriteTime(string path)
        {
            DateTime utc = GetLastWriteTimeUtc(path);
            return utc == DateTime.MinValue ? DateTime.MinValue : utc.ToLocalTime();
        }

        public static void CreateDirectory(string path)
        {
            string full = GetFullPath(path);
            if (DirectoryExists(full))
                return;

            Stack<string> toCreate = new Stack<string>();
            string current = full;
            while (!String.IsNullOrEmpty(current) && !DirectoryExists(current))
            {
                toCreate.Push(current);
                string parent = GetDirectoryName(current);
                if (String.IsNullOrEmpty(parent) || String.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                    break;
                current = parent;
            }

            while (toCreate.Count > 0)
            {
                string dir = toCreate.Pop();
                if (!CreateDirectoryW(ToExtendedPath(dir), IntPtr.Zero))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == ErrorAlreadyExists && DirectoryExists(dir))
                        continue;

                    Win32Exception inner = new Win32Exception(error);
                    throw new IOException("Failed to create directory '" + dir + "': " + inner.Message, inner);
                }
            }
        }

        public static void CopyFile(string sourcePath, string destinationPath, bool overwrite)
        {
            string extSource = ToExtendedPath(sourcePath);
            string extDestination = ToExtendedPath(destinationPath);

            if (CopyFileW(extSource, extDestination, !overwrite))
                return;

            int error = Marshal.GetLastWin32Error();
            if (error == ErrorAccessDenied && overwrite && FileExists(destinationPath))
            {
                SetFileAttributesW(extDestination, FileAttributeNormal);
                if (CopyFileW(extSource, extDestination, false))
                    return;
                error = Marshal.GetLastWin32Error();
            }

            Win32Exception inner = new Win32Exception(error);
            throw new IOException("Failed to copy file '" + sourcePath + "' to '" + destinationPath + "': " + inner.Message, inner);
        }

        public static byte[] ReadAllBytes(string path)
        {
            string full = GetFullPath(path);
            string extended = ToExtendedPath(full);

            using (SafeFileHandle handle = CreateFileW(
                extended,
                GenericRead,
                FileShareRead | FileShareWrite | FileShareDelete,
                IntPtr.Zero,
                OpenExisting,
                FileAttributeNormal,
                IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    Win32Exception inner = new Win32Exception(error);
                    if (error == ErrorFileNotFound || error == ErrorPathNotFound)
                        throw new FileNotFoundException("File not found: '" + full + "'.", full, inner);

                    throw new IOException("Failed to open file '" + full + "': " + inner.Message, inner);
                }

                using (FileStream stream = new FileStream(handle, FileAccess.Read))
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        public static string[] GetFiles(string directory, string searchPattern)
        {
            string fullDir = GetFullPath(directory);
            string pattern = String.IsNullOrEmpty(searchPattern) ? "*" : searchPattern;
            string searchPath = ToExtendedPath(Combine(fullDir, pattern));

            List<string> results = new List<string>();
            WIN32_FIND_DATAW data;
            IntPtr findHandle = FindFirstFileW(searchPath, out data);
            if (findHandle == InvalidHandleValue)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorFileNotFound || error == ErrorNoMoreFiles)
                    return new string[0];

                Win32Exception inner = new Win32Exception(error);
                throw new IOException("Failed to enumerate files in '" + fullDir + "': " + inner.Message, inner);
            }

            try
            {
                do
                {
                    string name = data.cFileName;
                    if (IsDotEntry(name))
                        continue;

                    if ((data.dwFileAttributes & FileAttributeDirectory) == 0)
                        results.Add(Combine(fullDir, name));
                }
                while (FindNextFileW(findHandle, out data));
            }
            finally
            {
                FindClose(findHandle);
            }

            return results.ToArray();
        }

        public static string[] GetDirectories(string directory, bool recursive)
        {
            string fullDir = GetFullPath(directory);
            List<string> results = new List<string>();
            CollectDirectories(fullDir, recursive, results);
            return results.ToArray();
        }

        private static void CollectDirectories(string fullDir, bool recursive, List<string> results)
        {
            string searchPath = ToExtendedPath(Combine(fullDir, "*"));
            WIN32_FIND_DATAW data;
            IntPtr findHandle = FindFirstFileW(searchPath, out data);
            if (findHandle == InvalidHandleValue)
                return;

            try
            {
                do
                {
                    string name = data.cFileName;
                    if (IsDotEntry(name))
                        continue;

                    if ((data.dwFileAttributes & FileAttributeDirectory) != 0)
                    {
                        string child = Combine(fullDir, name);
                        results.Add(child);
                        if (recursive && (data.dwFileAttributes & FileAttributeReparsePoint) == 0)
                            CollectDirectories(child, true, results);
                    }
                }
                while (FindNextFileW(findHandle, out data));
            }
            finally
            {
                FindClose(findHandle);
            }
        }

        public static bool HasAnyFileSystemEntries(string directory)
        {
            string fullDir = GetFullPath(directory);
            string searchPath = ToExtendedPath(Combine(fullDir, "*"));
            WIN32_FIND_DATAW data;
            IntPtr findHandle = FindFirstFileW(searchPath, out data);
            if (findHandle == InvalidHandleValue)
                return false;

            try
            {
                do
                {
                    if (!IsDotEntry(data.cFileName))
                        return true;
                }
                while (FindNextFileW(findHandle, out data));
            }
            finally
            {
                FindClose(findHandle);
            }

            return false;
        }

        public static void DeleteDirectory(string path, bool recursive)
        {
            string fullPath = GetFullPath(path);
            if (!DirectoryExists(fullPath))
                return;

            if (recursive)
            {
                string searchPath = ToExtendedPath(Combine(fullPath, "*"));
                WIN32_FIND_DATAW data;
                IntPtr findHandle = FindFirstFileW(searchPath, out data);
                if (findHandle != InvalidHandleValue)
                {
                    try
                    {
                        do
                        {
                            string name = data.cFileName;
                            if (IsDotEntry(name))
                                continue;

                            string child = Combine(fullPath, name);
                            string extChild = ToExtendedPath(child);

                            if ((data.dwFileAttributes & FileAttributeDirectory) != 0)
                            {
                                if ((data.dwFileAttributes & FileAttributeReparsePoint) != 0)
                                {
                                    if (!RemoveDirectoryW(extChild))
                                    {
                                        int error = Marshal.GetLastWin32Error();
                                        Win32Exception inner = new Win32Exception(error);
                                        throw new IOException("Failed to remove directory '" + child + "': " + inner.Message, inner);
                                    }
                                }
                                else
                                {
                                    DeleteDirectory(child, true);
                                }
                            }
                            else
                            {
                                if ((data.dwFileAttributes & FileAttributeReadOnly) != 0)
                                    SetFileAttributesW(extChild, FileAttributeNormal);

                                if (!DeleteFileW(extChild))
                                {
                                    int error = Marshal.GetLastWin32Error();
                                    Win32Exception inner = new Win32Exception(error);
                                    throw new IOException("Failed to delete file '" + child + "': " + inner.Message, inner);
                                }
                            }
                        }
                        while (FindNextFileW(findHandle, out data));
                    }
                    finally
                    {
                        FindClose(findHandle);
                    }
                }
            }

            if (!RemoveDirectoryW(ToExtendedPath(fullPath)))
            {
                int error = Marshal.GetLastWin32Error();
                Win32Exception inner = new Win32Exception(error);
                throw new IOException("Failed to remove directory '" + fullPath + "': " + inner.Message, inner);
            }
        }

        private static bool IsDotEntry(string name)
        {
            return String.Equals(name, ".", StringComparison.Ordinal) ||
                   String.Equals(name, "..", StringComparison.Ordinal);
        }

        private static bool IsPathRooted(string path)
        {
            if (String.IsNullOrEmpty(path))
                return false;

            if (path.StartsWith(@"\\", StringComparison.Ordinal))
                return true;

            if (path.Length >= 2 && IsAsciiLetter(path[0]) && path[1] == ':')
                return true;

            return path[0] == '\\';
        }

        private static bool IsDrivePathStart(string path)
        {
            return path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        }

        private static bool IsDriveRoot(string path)
        {
            return path.Length == 3 && IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        }

        private static bool IsUncRoot(string path)
        {
            if (!path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length <= 2)
                return false;

            string trimmed = path.TrimEnd('\\');
            int shareSeparator = trimmed.IndexOf('\\', 2);
            if (shareSeparator <= 2 || shareSeparator == trimmed.Length - 1)
                return false;

            return trimmed.IndexOf('\\', shareSeparator + 1) < 0;
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        private static string TrimTrailingSeparators(string path)
        {
            if (String.IsNullOrEmpty(path))
                return path;

            string result = path;
            while (result.Length > 0 && result[result.Length - 1] == '\\')
            {
                if (IsDriveRoot(result))
                    break;

                if (result.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    string candidate = result.Substring(0, result.Length - 1);
                    if (IsUncRoot(candidate))
                    {
                        result = candidate;
                        break;
                    }
                }

                result = result.Substring(0, result.Length - 1);
            }

            return result;
        }
    }
}
