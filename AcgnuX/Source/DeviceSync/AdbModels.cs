namespace AcgnuX.Source.DeviceSync;

public sealed record AdbDevice(string DeviceId, string Model, string State)
{
    public bool IsReady => State == "device";
    public string FriendlyName => $"{Model} ({DeviceId})" + (State switch
    {
        "device" => "",
        "unauthorized" => " - 请在手机上允许 USB 调试",
        "offline" => " - 离线",
        _ => $" - {State}"
    });
}

public sealed record AdbStorage(string Name, string Path);
public sealed record DeviceFile(string Name);
public sealed record DeviceLocation(string Serial, string StorageRoot, string RelativeFolder);
public sealed record AdbResult(int ExitCode, string Output, string Error);

public interface IAdbProcessRunner
{
    Task<AdbResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken,
        TimeSpan? timeout = null);
}

public interface IDeviceFileService
{
    Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken token);
    Task<IReadOnlyList<AdbStorage>> GetStoragesAsync(string serial, CancellationToken token);
    Task<IReadOnlyList<DeviceFile>> GetFilesAsync(DeviceLocation location, CancellationToken token);
    Task UploadAsync(DeviceLocation location, string remoteName, string localPath, CancellationToken token);
    Task DownloadAsync(DeviceLocation location, DeviceFile file, string localPath, CancellationToken token);
    Task RenameAsync(DeviceLocation location, DeviceFile file, string newName, CancellationToken token);
    Task DeleteAsync(DeviceLocation location, DeviceFile file, CancellationToken token);
}
