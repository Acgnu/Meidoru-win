using SharedLib.Utils;
using System.IO;

namespace AcgnuX.Source.DeviceSync;

public static class DeviceFileNames
{
    public static async Task<IReadOnlyList<DeviceFile>> NormalizeAsync(IDeviceFileService service,
        DeviceLocation location, IReadOnlyList<DeviceFile> files,
        Action<string, string, string> notify, CancellationToken token)
    {
        var result = new List<DeviceFile>(files.Count);
        var names = files.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            // ADB already supplies the bare name; compare it with Windows extraction as MTP did.
            var fullName = DevicePath.Folder(location) + Path.DirectorySeparatorChar + file.Name;
            if (Path.GetFileName(fullName).Equals(file.Name, StringComparison.Ordinal))
            {
                result.Add(file);
                continue;
            }

            // Preserve the original skip-and-notify rule for Windows path separators.
            if (file.Name.Contains(Path.DirectorySeparatorChar))
            {
                notify("文件收集失败", "不支持的文件名", fullName);
                continue;
            }

            var extension = Path.GetExtension(file.Name);
            string newName;
            do
            {
                newName = DateTime.Now.ToString("yyyyMMddHHmmss") + "_auto_rename_" +
                    RandomUtil.MakeSring(false, 6) + extension;
            } while (names.Contains(newName));
            await service.RenameAsync(location, file, newName, token);
            names.Add(newName);
            result.Add(file with { Name = newName });
            notify("文件重命名提醒", DevicePath.Folder(location), file.Name + " -> " + newName);
        }
        return result;
    }
}
