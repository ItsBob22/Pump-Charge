using System.IO;

namespace PumpCharge.Core;

public static class Disk
{
    private static readonly EnumerationOptions EverythingExceptLinks = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static void DeletePermanently(string path)
    {
        if (!Directory.Exists(path))
        {
            ClearReadOnly(new FileInfo(path));
            File.Delete(path);
            return;
        }

        var folder = new DirectoryInfo(path);
        var isLink = folder.Attributes.HasFlag(FileAttributes.ReparsePoint);
        if (!isLink)
        {
            foreach (var item in folder.EnumerateFileSystemInfos("*", EverythingExceptLinks)) ClearReadOnly(item);
        }
        ClearReadOnly(folder);
        folder.Delete(recursive: !isLink);
    }

    private static void ClearReadOnly(FileSystemInfo item)
    {
        if (item.Exists && item.Attributes.HasFlag(FileAttributes.ReadOnly))
            item.Attributes &= ~FileAttributes.ReadOnly;
    }
}
