using AcgnuX.Source.Bussiness;
using AcgnuX.Source.DeviceSync;
using AcgnuX.Source.ViewModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

internal static class Program
{
    private static int _checks;

    [STAThread]
    private static int Main()
    {
        // Never construct App: discovery and all file operations use an in-memory fake.
        try
        {
            RunAsync().GetAwaiter().GetResult();
            Console.WriteLine($"PASS: {_checks} offline workflow assertions. No App startup or real device.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static async Task RunAsync()
    {
        await CheckFileNamesAsync();
        var fake = new FakeFiles();
        var vm = new DeviceSyncViewModel(null, fake, new DevicePreviewService(fake));
        Assert(fake.DiscoveryCalls == 0, "Constructing a view model must not discover devices.");
        vm.SelectedDevice = new AdbDevice("one", "Test phone", "device");
        var group = AddGroup(vm, "one");
        vm.AddItemToQueueAndStartTask(group);
        await UntilAsync(() => !vm.IsFileSyncing);
        Assert(fake.Uploads == 1 && fake.Downloads == 1, "Both directions must be preserved.");
        Assert(!group.IsBusy && vm.ListData.Count == 0, "Successful items and groups are removed.");
        Assert(fake.LastLocation?.Serial == "one", "Device serial is captured by the task.");

        fake.Upload = (_, _) => throw new IOException("Fake disconnected device");
        group = AddGroup(vm, "one");
        vm.AddItemToQueueAndStartTask(group);
        await UntilAsync(() => !vm.IsFileSyncing);
        Assert(!group.IsBusy && group.PcFileItems.FileItems.Count == 1 &&
            group.MobileFileItems.FileItems.Count == 1, "Failure retains unsent files and clears busy state.");

        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Upload = async (_, _) => { pending.TrySetResult(); await releaseStop.Task; };
        vm.AddItemToQueueAndStartTask(group);
        await pending.Task;
        Assert(vm.IsFileSyncing && !vm.CanEditFiles && !vm.CanChangeSelection, "Active transfer guards editing and selection.");
        var phoneItem = group.MobileFileItems.FileItems[0];
        await vm.DeleteFileAsync(phoneItem);
        Assert(fake.Deletes == 0, "Delete cannot interrupt a transfer.");
        vm.SelectedDevice = new AdbDevice("two", "Another phone", "device");
        Assert(vm.SelectedDevice?.DeviceId == "one", "Selection is locked during a transfer.");
        var queued = AddGroup(vm, "one");
        vm.AddItemToQueueAndStartTask(queued);
        Assert(queued.IsBusy, "Additional groups are queued.");
        vm.OnSyncStopComand.Execute(null);
        releaseStop.SetResult();
        await UntilAsync(() => !vm.IsFileSyncing);
        Assert(!group.IsBusy && !queued.IsBusy && vm.CanEditFiles, "Stop waits for the current file, then clears busy flags.");
        Assert(group.MobileFileItems.FileItems.Count == 1, "The file after the current transfer is retained.");

        vm.SelectedDevice = new AdbDevice("two", "Another phone", "device");
        await vm.DeleteFileAsync(phoneItem);
        Assert(fake.Deletes == 0, "Stale items cannot delete on another selected device.");
        group = AddGroup(vm, "two");
        phoneItem = group.MobileFileItems.FileItems[0];
        fake.Delete = (_, _) => throw new IOException("Fake delete failure");
        await vm.DeleteFileAsync(phoneItem);
        Assert(group.MobileFileItems.FileItems.Contains(phoneItem) && vm.CanEditFiles,
            "Failed delete retains its row and unlocks the UI.");
        fake.Delete = (_, _) => Task.CompletedTask;
        await vm.DeleteFileAsync(phoneItem);
        Assert(!group.MobileFileItems.FileItems.Contains(phoneItem), "Only successful deletion removes its row.");

        fake.AllowDiscovery = true;
        await vm.StartAsync();
        var discoveryCalls = fake.DiscoveryCalls;
        var releaseUpload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Upload = (_, token) => releaseUpload.Task.WaitAsync(token);
        vm.AddItemToQueueAndStartTask(group);
        queued = AddGroup(vm, "two");
        vm.AddItemToQueueAndStartTask(queued);
        Assert(vm.IsFileSyncing, "A new transfer started.");
        var selectedDevice = vm.SelectedDevice;
        var selectedDriver = vm.SelectedDriver;
        var progressText = vm.ProgressText;
        var progressValue = vm.ProgressValue;
        foreach (var resource in new[] { "SyncPageCode", "SyncPageXaml" })
        {
            using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!);
            var source = reader.ReadToEnd();
            Assert(!source.Contains("Unloaded") && !source.Contains("Deactivate"),
                "Navigation must not attach an unload cancellation or clear the session.");
        }
        await vm.StartAsync();
        Assert(fake.DiscoveryCalls == discoveryCalls, "Returning to the page does not restart discovery.");
        Assert(ReferenceEquals(selectedDevice, vm.SelectedDevice) && ReferenceEquals(selectedDriver, vm.SelectedDriver),
            "Returning preserves device and storage selection.");
        Assert(vm.IsFileSyncing && group.IsBusy && queued.IsBusy && vm.ListData.Contains(group) &&
            vm.ListData.Contains(queued), "Active and queued batches survive page reentry.");
        Assert(vm.ProgressText == progressText && vm.ProgressValue == progressValue, "Progress survives page reentry.");
        var uploads = fake.Uploads;
        releaseUpload.SetResult();
        await UntilAsync(() => !vm.IsFileSyncing);
        Assert(fake.Uploads == uploads + 1 && !group.IsBusy && !queued.IsBusy && vm.ListData.Count == 0,
            "Active transfer completes and its pending batch still runs.");
        vm.Deactivate();
    }

    private static async Task CheckFileNamesAsync()
    {
        var fake = new FakeFiles();
        var location = new DeviceLocation("one", "/sdcard", "Music");
        // Exercise the legacy extraction mismatch with a synthetic service entry.
        // Real ADB directory listings cannot contain '/' within a file's name.
        var original = new DeviceFile("album/song.mp3");
        var normal = new DeviceFile("normal.mp3");
        var notifications = new List<(string Title, string Detail, string Message)>();
        void Notify(string title, string detail, string message) => notifications.Add((title, detail, message));
        var files = await DeviceFileNames.NormalizeAsync(fake, location,
            [normal, original, new DeviceFile(@"unsupported\song.mp3")], Notify, CancellationToken.None);
        Assert(files.Count == 2 && files[0] == normal, "Valid names stay unchanged; separator-containing names remain skipped.");
        Assert(fake.Renames.Count == 1 && fake.Renames[0].File == original, "Legacy extraction mismatches invoke device rename.");
        Assert(Regex.IsMatch(files[1].Name, @"^\d{14}_auto_rename_.{6}\.mp3$") &&
            DevicePath.IsWindowsName(files[1].Name), "Original automatic-name format and extension are preserved.");
        Assert(files[1].Name == fake.Renames[0].NewName, "Comparison receives the committed name.");
        Assert(original.Name == "album/song.mp3", "Scanned immutable metadata is not mutated.");
        Assert(notifications.Count == 2 && notifications[0].Title == "文件重命名提醒" &&
            notifications[0].Message == original.Name + " -> " + files[1].Name &&
            notifications[1].Title == "文件收集失败", "Original rename and skipped-name notifications are preserved.");
        await DeviceFileNames.NormalizeAsync(fake, location, files, Notify, CancellationToken.None);
        Assert(fake.Renames.Count == 1 && notifications.Count == 2, "Compatible renamed files are not renamed again.");
        var unchanged = new[]
        {
            new DeviceFile("song?.mp3"), new DeviceFile("CON.mp3"),
            new DeviceFile("trailing."), new DeviceFile("a:song.mp3")
        };
        var preserved = await DeviceFileNames.NormalizeAsync(fake, location, unchanged, Notify, CancellationToken.None);
        Assert(preserved.SequenceEqual(unchanged) && fake.Renames.Count == 1,
            "Do not broaden the legacy rename predicate to all Windows-incompatible names.");

        var vm = new DeviceSyncViewModel(null, fake, new DevicePreviewService(fake));
        vm.SelectedDevice = new AdbDevice("one", "Test phone", "device");
        var group = AddGroup(vm, "one");
        group.PcFileItems.FileItems.Clear();
        group.MobileFileItems.FileItems.Clear();
        group.MobileFileItems.FileItems.Add(new FileItemViewModel
        {
            Name = files[1].Name, Metadata = files[1], Location = location, PcFolder = group.PcFolderPath,
            DeviceSyncViewModel = vm, FileItemsListViewModel = group.MobileFileItems
        });
        vm.AddItemToQueueAndStartTask(group);
        await UntilAsync(() => !vm.IsFileSyncing);
        Assert(fake.LastDownload == files[1] && vm.ListData.Count == 0, "Sync downloads the renamed file, not the original name.");

        var cacheLocation = new DeviceLocation("cache-device", "/sdcard", "Music");
        var cacheFile = new DeviceFile("cached.mp3");
        var cachePath = DevicePath.CachePath(cacheLocation, cacheFile);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        await File.WriteAllTextAsync(cachePath, "cache");
        var cacheVm = new DeviceSyncViewModel(null, fake, new DevicePreviewService(fake));
        cacheVm.SelectedDevice = new AdbDevice("cache-device", "Cache phone", "device");
        var cacheGroup = AddGroup(cacheVm, "cache-device");
        cacheGroup.PcFileItems.FileItems.Clear();
        cacheGroup.MobileFileItems.FileItems.Clear();
        cacheGroup.MobileFileItems.FileItems.Add(new FileItemViewModel
        {
            Name = cacheFile.Name, Metadata = cacheFile, Location = cacheLocation,
            PcFolder = cacheGroup.PcFolderPath, DeviceSyncViewModel = cacheVm,
            FileItemsListViewModel = cacheGroup.MobileFileItems
        });
        var downloadsBeforeCacheSync = fake.Downloads;
        cacheVm.AddItemToQueueAndStartTask(cacheGroup);
        await UntilAsync(() => !cacheVm.IsFileSyncing);
        Assert(fake.Downloads == downloadsBeforeCacheSync &&
            File.Exists(Path.Combine(cacheGroup.PcFolderPath, cacheFile.Name)),
            "A preview cache is reused during phone-to-PC synchronization.");
        File.Delete(Path.Combine(cacheGroup.PcFolderPath, cacheFile.Name));
        File.Delete(cachePath);

        notifications.Clear();
        fake.Rename = (_, _) => throw new IOException("Fake rename failure");
        try
        {
            await DeviceFileNames.NormalizeAsync(fake, location, [original], Notify, CancellationToken.None);
            throw new InvalidOperationException("Rename failure must propagate.");
        }
        catch (IOException) { Assert(notifications.Count == 0, "Failed rename never produces a success notification."); }
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var renameCount = fake.Renames.Count;
        try
        {
            await DeviceFileNames.NormalizeAsync(fake, location, [original], Notify, cancellation.Token);
            throw new InvalidOperationException("Canceled scan must stop.");
        }
        catch (OperationCanceledException)
        {
            Assert(fake.Renames.Count == renameCount, "Canceled scan does not rename another file.");
        }
    }

    private static FileItemsCompareViewModel AddGroup(DeviceSyncViewModel vm, string serial)
    {
        var location = new DeviceLocation(serial, "/sdcard", "Music");
        var group = new FileItemsCompareViewModel
        {
            Location = location, DeviceSyncViewModel = vm,
            PcFolderPath = Path.GetTempPath(), MobileFolderPath = "Music",
            PcFileItems = new FileItemsListViewModel { SyncDeviceType = SyncDeviceType.PC, FolderPath = Path.GetTempPath() },
            MobileFileItems = new FileItemsListViewModel { SyncDeviceType = SyncDeviceType.PHONE, FolderPath = "Music" }
        };
        foreach (var side in new[] { group.PcFileItems, group.MobileFileItems })
        {
            side.FileItems.Add(new FileItemViewModel
            {
                Name = side.SyncDeviceType == SyncDeviceType.PC ? "local.mp3" : "remote.mp3",
                Location = location, Metadata = new DeviceFile("remote.mp3"), PcFolder = Path.GetTempPath(),
                DeviceSyncViewModel = vm, FileItemsListViewModel = side
            });
        }
        vm.ListData.Add(group);
        return group;
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("Workflow did not settle.");
            await Task.Delay(10);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }

    private sealed class FakeFiles : IDeviceFileService
    {
        public int DiscoveryCalls, Uploads, Downloads, Deletes;
        public bool AllowDiscovery;
        public DeviceLocation? LastLocation;
        public DeviceFile? LastDownload;
        public List<(DeviceFile File, string NewName)> Renames = [];
        public Func<DeviceLocation, CancellationToken, Task> Upload = (_, _) => Task.CompletedTask;
        public Func<DeviceLocation, CancellationToken, Task> Delete = (_, _) => Task.CompletedTask;
        public Func<DeviceLocation, CancellationToken, Task> Rename = (_, _) => Task.CompletedTask;
        public Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken token)
        {
            DiscoveryCalls++;
            if (AllowDiscovery)
                return Task.FromResult<IReadOnlyList<AdbDevice>>([new AdbDevice("two", "Another phone", "device")]);
            throw new InvalidOperationException("Discovery is forbidden in this test.");
        }
        public Task<IReadOnlyList<AdbStorage>> GetStoragesAsync(string serial, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<AdbStorage>>([new AdbStorage("Test storage", "/sdcard")]);
        public Task<IReadOnlyList<DeviceFile>> GetFilesAsync(DeviceLocation location, CancellationToken token) =>
            throw new InvalidOperationException("Scanning is forbidden in this test.");
        public Task UploadAsync(DeviceLocation location, string remoteName, string localPath, CancellationToken token)
        {
            Uploads++;
            LastLocation = location;
            return Upload(location, token);
        }
        public Task DownloadAsync(DeviceLocation location, DeviceFile file, string localPath, CancellationToken token)
        {
            Downloads++;
            LastLocation = location;
            LastDownload = file;
            return Task.CompletedTask;
        }
        public Task RenameAsync(DeviceLocation location, DeviceFile file, string newName, CancellationToken token)
        {
            Renames.Add((file, newName));
            return Rename(location, token);
        }
        public Task DeleteAsync(DeviceLocation location, DeviceFile file, CancellationToken token)
        {
            Deletes++;
            return Delete(location, token);
        }
    }
}
