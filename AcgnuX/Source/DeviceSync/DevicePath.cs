using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AcgnuX.Source.DeviceSync;

public static class DevicePath
{
    public static string Quote(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("路径不能包含空字符。");
        return "'" + value.Replace("'", "'\"'\"'") + "'";
    }

    public static string NormalizeFolder(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("需要填写移动端目录。");
        // Older MTP configurations used backslashes and sometimes a leading separator.
        var parts = value.Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p is "." or ".." || p.Any(char.IsControl) || p.Contains(':')))
            throw new ArgumentException("移动端目录必须是存储内的相对路径，不能包含 .、.. 或盘符。");
        return string.Join('/', parts);
    }

    public static string ValidateRoot(string root)
    {
        if (root is "/sdcard" or "/storage/emulated/0" ||
            Regex.IsMatch(root, @"^/storage/[A-Za-z0-9]+(?:-[A-Za-z0-9]+)+$"))
            return root;
        throw new ArgumentException("不支持的设备存储根目录。");
    }

    public static string Folder(DeviceLocation location) =>
        ValidateRoot(location.StorageRoot) + "/" + NormalizeFolder(location.RelativeFolder);

    public static string File(DeviceLocation location, string name)
    {
        if (string.IsNullOrEmpty(name) || name is "." or ".." || name.Contains('/') || name.Contains('\0'))
            throw new ArgumentException("无效的设备文件名。");
        return Folder(location) + "/" + name;
    }

    public static string LocalFile(string folder, string name)
    {
        if (!IsWindowsName(name)) throw new ArgumentException("文件名不能用于 Windows。");
        var root = Path.GetFullPath(folder);
        var path = Path.GetFullPath(Path.Combine(root, name));
        if (!string.Equals(Path.GetDirectoryName(path)?.TrimEnd(Path.DirectorySeparatorChar),
                root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("文件路径超出目标目录。");
        return path;
    }

    public static bool IsWindowsName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' ') ||
            name.Length > 220) return false;
        return !Regex.IsMatch(name.Split('.')[0], @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static string CacheKey(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string CacheDirectory =>
        Path.Combine(Path.GetTempPath(), "Meidoru", "DeviceSync", "PhonePreview");

    public static bool IsPartialFile(string name) =>
        name.StartsWith(".meidoru-", StringComparison.Ordinal) && name.EndsWith(".part", StringComparison.Ordinal);

    public static string CachePath(DeviceLocation location, DeviceFile file)
    {
        var key = CacheKey(string.Join("\0", location.Serial, Folder(location), file.Name));
        var extension = Path.GetExtension(file.Name);
        if (!Regex.IsMatch(extension, @"^\.[a-zA-Z0-9]{1,10}$")) extension = ".bin";
        return Path.Combine(CacheDirectory, key + extension);
    }
}
