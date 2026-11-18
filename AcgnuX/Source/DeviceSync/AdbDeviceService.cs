using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;

namespace AcgnuX.Source.DeviceSync;

public sealed class AdbDeviceService(IAdbProcessRunner runner) : IDeviceFileService
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _deviceLocks = new(StringComparer.Ordinal);
    private static readonly TimeSpan TransferTimeout = TimeSpan.FromHours(2);

    public async Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken token)
    {
        var result = await runner.RunAsync(["devices", "-l"], token).ConfigureAwait(false);
        EnsureSuccess(result);
        return ParseDevices(result.Output);
    }

    public static IReadOnlyList<AdbDevice> ParseDevices(string output)
    {
        var devices = new List<AdbDevice>();
        foreach (var line in output.Split('\n'))
        {
            var fields = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || line.StartsWith("List of devices", StringComparison.Ordinal) ||
                line.StartsWith('*')) continue;
            if (fields[1] is not ("device" or "offline" or "unauthorized" or "recovery" or "sideload" or "no")) continue;
            var model = fields.FirstOrDefault(f => f.StartsWith("model:", StringComparison.Ordinal))?[6..]
                .Replace('_', ' ') ?? "Android";
            devices.Add(new AdbDevice(fields[0], model, fields[1]));
        }
        return devices;
    }

    public Task<IReadOnlyList<AdbStorage>> GetStoragesAsync(string serial, CancellationToken token) =>
        OnDeviceAsync<IReadOnlyList<AdbStorage>>(serial, token, async () =>
        {
            var result = await ShellAsync(serial, """
                main=$(readlink -f /sdcard)
                if [ -d /sdcard ] && [ -r /sdcard ] && [ -x /sdcard ]; then printf '/sdcard\000'; fi
                for p in /storage/*; do
                    [ -d "$p" ] && [ -r "$p" ] && [ -x "$p" ] || continue
                    case "$p" in /storage/emulated|/storage/self) continue;; esac
                    real=$(readlink -f "$p") || continue
                    [ "$real" = "$main" ] && continue
                    printf '%s\000' "$p"
                done
                """.Replace("\r\n", "\n"), token).ConfigureAwait(false);
            var stores = new List<AdbStorage>();
            foreach (var path in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                try { DevicePath.ValidateRoot(path); }
                catch (ArgumentException) { continue; }
                stores.Add(new AdbStorage(path == "/sdcard" ? "内部存储" : "SD 卡 " + path[9..], path));
            }
            return stores;
        });

    public Task<IReadOnlyList<DeviceFile>> GetFilesAsync(DeviceLocation location, CancellationToken token) =>
        OnDeviceAsync<IReadOnlyList<DeviceFile>>(location.Serial, token, async () =>
        {
            var script = DirectoryGuard(location, create: false, allowMissing: true) + """

                [ -r "$dir" ] && [ -x "$dir" ] || { echo 'Directory is not readable' >&2; exit 1; }
                cd "$dir" || exit 1
                for f in ./* ./.[!.]* ./..?*; do
                    [ -L "$f" ] && continue
                    [ -f "$f" ] || continue
                    case "$f" in ./.meidoru-*.part) continue;; esac
                    printf '%s\000' "${f#./}"
                done
                """;
            var result = await ShellAsync(location.Serial, script.Replace("\r\n", "\n"), token, TimeSpan.FromMinutes(5)).ConfigureAwait(false);
            return ParseFiles(result.Output);
        });

    public static IReadOnlyList<DeviceFile> ParseFiles(string output)
    {
        if (output.Length == 0) return [];
        var fields = output.Split('\0');
        if (fields[^1] != "")
            throw new InvalidDataException("ADB 文件列表不完整，请重新读取。");
        var files = new List<DeviceFile>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < fields.Length - 1; i++)
        {
            if (string.IsNullOrEmpty(fields[i]) || fields[i] is "." or ".." || fields[i].Contains('/'))
                throw new InvalidDataException("ADB 文件列表包含无效文件名。");
            if (!names.Add(fields[i])) throw new InvalidDataException("ADB 文件列表包含重名项。");
            files.Add(new DeviceFile(fields[i]));
        }
        return files;
    }

    public Task UploadAsync(DeviceLocation location, string remoteName, string localPath, CancellationToken token) =>
        OnDeviceAsync(location.Serial, token, async () =>
        {
            var destination = DevicePath.File(location, remoteName);
            var temporary = DevicePath.File(location, ".meidoru-" + Guid.NewGuid().ToString("N") + ".part");
            await ShellAsync(location.Serial, DirectoryGuard(location, true), token).ConfigureAwait(false);
            try
            {
                EnsureSuccess(await runner.RunAsync(["-s", location.Serial, "push", Path.GetFullPath(localPath), temporary],
                    token, TransferTimeout).ConfigureAwait(false));
                await ShellAsync(location.Serial, DirectoryGuard(location, false) + Script($$"""

                    [ ! -L {{Q(temporary)}} ] && [ -f {{Q(temporary)}} ] || exit 1
                    [ ! -L {{Q(destination)}} ] || { echo 'Target is a symlink' >&2; exit 1; }
                    mv -f {{Q(temporary)}} {{Q(destination)}} || exit 1
                    [ ! -e {{Q(temporary)}} ] || { echo 'Target was not committed' >&2; exit 1; }
                    """), token).ConfigureAwait(false);
            }
            catch
            {
                await TryRemoveTemporaryAsync(location, temporary, token).ConfigureAwait(false);
                throw;
            }
            await NotifyMediaAsync(location.Serial, destination, token).ConfigureAwait(false);
        });

    public Task DownloadAsync(DeviceLocation location, DeviceFile file, string localPath, CancellationToken token) =>
        OnDeviceAsync(location.Serial, token, async () =>
        {
            var remote = DevicePath.File(location, file.Name);
            var fullLocalPath = Path.GetFullPath(localPath);
            var directory = Path.GetDirectoryName(fullLocalPath)!;
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, ".meidoru-" + Guid.NewGuid().ToString("N") + ".part");
            try
            {
                EnsureSuccess(await runner.RunAsync(["-s", location.Serial, "pull", remote, temporary],
                    token, TransferTimeout).ConfigureAwait(false));
                await ShellAsync(location.Serial, DirectoryGuard(location, false), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                System.IO.File.Move(temporary, fullLocalPath, overwrite: true);
            }
            finally
            {
                if (System.IO.File.Exists(temporary)) System.IO.File.Delete(temporary);
            }
        });

    public Task RenameAsync(DeviceLocation location, DeviceFile file, string newName, CancellationToken token) =>
        OnDeviceAsync(location.Serial, token, async () =>
        {
            var source = DevicePath.File(location, file.Name);
            var destination = DevicePath.File(location, newName);
            await ShellAsync(location.Serial, DirectoryGuard(location, false) + Script($$"""

                [ ! -e {{Q(destination)}} ] && [ ! -L {{Q(destination)}} ] || { echo 'Target already exists' >&2; exit 1; }
                mv -n {{Q(source)}} {{Q(destination)}} || exit 1
                [ ! -e {{Q(source)}} ] && [ ! -L {{Q(source)}} ] && [ -f {{Q(destination)}} ] || { echo 'File was not renamed' >&2; exit 1; }
                """), token).ConfigureAwait(false);
            await NotifyMediaAsync(location.Serial, source, token).ConfigureAwait(false);
            await NotifyMediaAsync(location.Serial, destination, token).ConfigureAwait(false);
        });

    public Task DeleteAsync(DeviceLocation location, DeviceFile file, CancellationToken token) =>
        OnDeviceAsync(location.Serial, token, async () =>
        {
            var path = DevicePath.File(location, file.Name);
            await ShellAsync(location.Serial, DirectoryGuard(location, false) + Script($$"""

                rm -f {{Q(path)}} || exit 1
                """), token).ConfigureAwait(false);
            await NotifyMediaAsync(location.Serial, path, token).ConfigureAwait(false);
        });

    // Resolve each directory separately so an existing symlink cannot escape the selected storage.
    internal static string DirectoryGuard(DeviceLocation location, bool create, bool allowMissing = false)
    {
        DevicePath.Folder(location);
        var script = new StringBuilder($"""
            root=$(readlink -f {Q(location.StorageRoot)}) || exit 1
            [ -n "$root" ] && [ "$root" != / ] && [ -d "$root" ] && [ -r "$root" ] && [ -x "$root" ] || exit 1
            dir="$root"

            """);
        foreach (var component in DevicePath.NormalizeFolder(location.RelativeFolder).Split('/'))
        {
            script.AppendLine($"next=\"$dir\"/{Q(component)}");
            script.AppendLine("if [ ! -e \"$next\" ] && [ ! -L \"$next\" ]; then");
            script.AppendLine(create ? "mkdir \"$next\" || exit 1" :
                allowMissing ? "exit 0" : "echo 'Directory no longer exists' >&2; exit 1");
            script.AppendLine("fi");
            script.AppendLine("dir=$(readlink -f \"$next\") || exit 1");
            script.AppendLine("case \"$dir\" in \"$root\"/*) ;; *) echo 'Path escapes selected storage' >&2; exit 1;; esac");
            script.AppendLine("[ -d \"$dir\" ] || { echo 'Path is not a directory' >&2; exit 1; }");
            script.AppendLine("[ -x \"$dir\" ] || { echo 'Directory is not accessible' >&2; exit 1; }");
        }
        return script.ToString().Replace("\r\n", "\n");
    }

    private async Task TryRemoveTemporaryAsync(DeviceLocation location, string path, CancellationToken token)
    {
        // Cancellation/disconnection may leave this uniquely named partial file; scans exclude it.
        if (token.IsCancellationRequested) return;
        try
        {
            await ShellAsync(location.Serial, DirectoryGuard(location, false) +
                $"\n[ ! -L {Q(path)} ] && rm -f {Q(path)}", token, TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception) { }
    }

    private async Task NotifyMediaAsync(string serial, string path, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;
        try
        {
            var uri = "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
            await ShellAsync(serial, "am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d " + Q(uri),
                token, TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        // The file operation has committed. Media index refresh is device-dependent and best effort.
        catch (Exception) { }
    }

    private async Task<AdbResult> ShellAsync(string serial, string script, CancellationToken token, TimeSpan? timeout = null)
    {
        var result = await runner.RunAsync(["-s", serial, "shell", "-T", script], token, timeout).ConfigureAwait(false);
        EnsureSuccess(result);
        return result;
    }

    private async Task<T> OnDeviceAsync<T>(string serial, CancellationToken token, Func<Task<T>> action)
    {
        if (string.IsNullOrWhiteSpace(serial) || serial.Any(char.IsControl))
            throw new ArgumentException("无效的 ADB 设备序列号。");
        var gate = _deviceLocks.GetOrAdd(serial, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { return await action().ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private Task OnDeviceAsync(string serial, CancellationToken token, Func<Task> action) =>
        OnDeviceAsync(serial, token, async () => { await action().ConfigureAwait(false); return true; });

    private static void EnsureSuccess(AdbResult result)
    {
        if (result.ExitCode != 0)
            throw new IOException($"ADB 操作失败 ({result.ExitCode}): {result.Error.Trim()} {result.Output.Trim()}");
    }

    private static string Q(string value) => DevicePath.Quote(value);

    // Normalize the template only; quoted filenames may legitimately contain CR/LF.
    private static string Script(FormattableString script) =>
        string.Format(CultureInfo.InvariantCulture, script.Format.Replace("\r\n", "\n"), script.GetArguments());
}
