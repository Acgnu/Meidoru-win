using AcgnuX.Source.Bussiness;
using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Source.Bussiness.Data;
using AcgnuX.Source.DeviceSync;
using AcgnuX.Source.Model;
using AcgnuX.Source.Utils;
using AcgnuX.ViewModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Toolkit.Uwp.Notifications;
using SharedLib.Utils;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace AcgnuX.Source.ViewModel;

public class DeviceSyncViewModel : ObservableObject
{
    public ObservableCollection<FileItemsCompareViewModel> ListData { get; set; } = [];
    public ObservableCollection<AdbDevice> DeviceListData { get; } = [];
    public ObservableCollection<DeviceDriverViewModel> DriverListData { get; } = [];
    public IAsyncRelayCommand OnReloadCommand { get; }
    public IRelayCommand OnSyncStopComand { get; }

    private double _progressValue;
    public double ProgressValue { get => _progressValue; set => SetProperty(ref _progressValue, value); }
    private string _progressText = "未连接 ADB 设备";
    public string ProgressText { get => _progressText; set => SetProperty(ref _progressText, value); }
    private AlertLevel _progressAlertLevel;
    public AlertLevel ProgressAlertLevel { get => _progressAlertLevel; set => SetProperty(ref _progressAlertLevel, value); }
    private bool _isDeviceConnected;
    public bool IsDeviceConnected { get => _isDeviceConnected; private set => SetProperty(ref _isDeviceConnected, value); }

    private AdbDevice? _selectedDevice;
    public AdbDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (HasActiveOperation || !SetProperty(ref _selectedDevice, value)) return;
            _ = SelectDeviceAsync();
        }
    }

    private DeviceDriverViewModel? _selectedDriver;
    public DeviceDriverViewModel? SelectedDriver
    {
        get => _selectedDriver;
        set
        {
            if (HasActiveOperation || !SetProperty(ref _selectedDriver, value)) return;
            OnPropertyChanged(nameof(Step));
            _ = ScanAsync();
        }
    }

    public int Step => IsDeviceConnected
        ? SelectedDevice?.IsReady == true && SelectedDriver != null ? 2 : 1
        : 0;
    private bool _isScanning;
    public bool IsScanning { get => _isScanning; private set { SetProperty(ref _isScanning, value); NotifyActivity(); } }
    private bool _isFileSyncing;
    public bool IsFileSyncing { get => _isFileSyncing; private set { SetProperty(ref _isFileSyncing, value); NotifyActivity(); } }
    private bool _isFileOperation;
    private bool _isSelecting;
    public bool HasActiveOperation => IsScanning || IsFileSyncing || _isFileOperation || _isSelecting;
    public bool CanChangeSelection => !HasActiveOperation;
    public bool CanEditFiles => !HasActiveOperation && !_session.IsCancellationRequested &&
        SelectedDevice?.IsReady == true && SelectedDriver != null;

    private readonly MediaSyncConfigRepo? _configs;
    private readonly IDeviceFileService _files;
    private readonly DevicePreviewService _previews;
    private readonly DispatcherTimer _timer;
    private readonly Queue<SyncBatch> _queue = new();
    private readonly SemaphoreSlim _previewGate = new(1, 1);
    private CancellationTokenSource _session = new();
    private CancellationTokenSource _previewCancellation = new();
    private CancellationTokenSource? _monitor;
    private bool _checkingDevices;
    private bool _stopRequested;
    private int _generation;
    private sealed record SyncBatch(DeviceLocation Location, FileItemsCompareViewModel Group, FileItemViewModel[] Items);

    public DeviceSyncViewModel(MediaSyncConfigRepo? configs, IDeviceFileService files, DevicePreviewService previews)
    {
        _configs = configs;
        _files = files;
        _previews = previews;
        OnReloadCommand = new AsyncRelayCommand(ReloadAsync, () => !HasActiveOperation);
        OnSyncStopComand = new RelayCommand(Stop, () => HasActiveOperation);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += async (_, _) => await CheckDevicesAsync();
        // Discovery starts with the page, never from a constructor or design-time instance.
    }

    public async Task StartAsync()
    {
        if (_monitor != null) return;
        _monitor = new CancellationTokenSource();
        _timer.Start();
        await CheckDevicesAsync();
    }

    public void Deactivate()
    {
        _timer.Stop();
        _monitor?.Cancel();
        _monitor?.Dispose();
        _monitor = null;
        ResetSession();
        _selectedDevice = null;
        _selectedDriver = null;
        DeviceListData.Clear();
        DriverListData.Clear();
        ListData.Clear();
        IsDeviceConnected = false;
        NotifySelection();
    }

    private void NotifyActivity()
    {
        OnPropertyChanged(nameof(HasActiveOperation));
        OnPropertyChanged(nameof(CanChangeSelection));
        OnPropertyChanged(nameof(CanEditFiles));
        OnReloadCommand?.NotifyCanExecuteChanged();
        OnSyncStopComand?.NotifyCanExecuteChanged();
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedDevice));
        OnPropertyChanged(nameof(SelectedDriver));
        OnPropertyChanged(nameof(Step));
        NotifyActivity();
    }

    private void ResetSession()
    {
        _session.Cancel();
        _session.Dispose();
        _session = new CancellationTokenSource();
        _stopRequested = false;
        _generation++;
        CancelPreviews();
        foreach (var group in ListData) group.IsBusy = false;
        _queue.Clear();
        _isScanning = _isFileSyncing = _isFileOperation = _isSelecting = false;
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(IsFileSyncing));
        NotifyActivity();
    }

    private void CancelPreviews()
    {
        _previewCancellation.Cancel();
        _previewCancellation.Dispose();
        _previewCancellation = CancellationTokenSource.CreateLinkedTokenSource(_session.Token);
    }

    private void Stop()
    {
        _stopRequested = true;
        _previewCancellation.Cancel();
        foreach (var batch in _queue) batch.Group.IsBusy = false;
        _queue.Clear();
        SetProgress("正在停止...", AlertLevel.RUN);
    }

    private void ThrowIfStopRequested()
    {
        if (_stopRequested) throw new OperationCanceledException();
    }

    private async Task CheckDevicesAsync()
    {
        if (_checkingDevices || _monitor == null) return;
        _checkingDevices = true;
        var monitor = _monitor;
        try
        {
            var devices = await _files.GetDevicesAsync(monitor.Token);
            if (!ReferenceEquals(monitor, _monitor) || monitor.IsCancellationRequested) return;
            var selected = devices.FirstOrDefault(d => d.DeviceId == _selectedDevice?.DeviceId);
            if (_selectedDevice != null && (selected == null || selected.State != _selectedDevice.State))
            {
                ResetSession();
                _selectedDevice = null;
                _selectedDriver = null;
                DriverListData.Clear();
                ListData.Clear();
                SetProgress("设备连接已变化，未完成操作已停止。", AlertLevel.WARN);
            }
            // Polling must preserve selected object identities while work is running.
            foreach (var old in DeviceListData.ToArray())
                if (!devices.Contains(old)) DeviceListData.Remove(old);
            foreach (var device in devices)
                if (!DeviceListData.Contains(device)) DeviceListData.Add(device);
            IsDeviceConnected = DeviceListData.Count > 0;
            NotifySelection();
            if (_selectedDevice == null && DeviceListData.Count == 1 && !HasActiveOperation)
            {
                _selectedDevice = DeviceListData[0];
                NotifySelection();
                await SelectDeviceAsync();
            }
            else if (!HasActiveOperation && _selectedDevice == null)
                SetProgress(IsDeviceConnected ? "请选择 ADB 设备" : "未连接 ADB 设备，请检查 USB 调试授权。", AlertLevel.INFO);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (ReferenceEquals(monitor, _monitor))
            {
                ResetSession();
                _selectedDevice = null;
                _selectedDriver = null;
                DriverListData.Clear();
                ListData.Clear();
                NotifySelection();
                SetProgress(ex.Message, AlertLevel.ERROR);
            }
        }
        finally { _checkingDevices = false; }
    }

    private async Task SelectDeviceAsync()
    {
        ResetSession();
        _selectedDriver = null;
        DriverListData.Clear();
        ListData.Clear();
        NotifySelection();
        var device = _selectedDevice;
        if (device == null) return;
        if (!device.IsReady)
        {
            SetProgress(device.FriendlyName, AlertLevel.WARN);
            return;
        }
        var generation = _generation;
        var token = _session.Token;
        _isSelecting = true;
        NotifyActivity();
        try
        {
            SetProgress("正在读取设备存储...", AlertLevel.RUN);
            var storages = await _files.GetStoragesAsync(device.DeviceId, token);
            token.ThrowIfCancellationRequested();
            foreach (var storage in storages)
                DriverListData.Add(new DeviceDriverViewModel { NameView = storage.Name, ValueView = storage.Path });
            SetProgress(storages.Count == 0 ? "没有可访问的共享存储，请解锁手机并检查权限。" : "请选择同步存储。",
                storages.Count == 0 ? AlertLevel.WARN : AlertLevel.INFO);
        }
        catch (OperationCanceledException) { if (generation == _generation) SetProgress("已停止", AlertLevel.INFO); }
        catch (Exception ex) { if (generation == _generation) SetProgress(ex.Message, AlertLevel.ERROR); }
        finally
        {
            if (generation == _generation) { _isSelecting = false; NotifyActivity(); }
        }
        if (generation == _generation && !token.IsCancellationRequested && DriverListData.Count == 1)
            SelectedDriver = DriverListData[0];
    }

    private async Task ReloadAsync()
    {
        await CheckDevicesAsync();
        if (HasActiveOperation) return;
        if (_selectedDevice?.IsReady != true) return;
        if (_selectedDriver == null) await SelectDeviceAsync();
        else await ScanAsync();
    }

    private async Task ScanAsync()
    {
        ResetSession();
        ListData.Clear();
        if (_selectedDevice?.IsReady != true || _selectedDriver == null || _configs == null) return;
        var location = new DeviceLocation(_selectedDevice.DeviceId, _selectedDriver.ValueView, "");
        var token = _session.Token;
        var generation = _generation;
        IsScanning = true;
        try
        {
            SetProgress("正在读取路径配置...", AlertLevel.RUN, 0);
            await _previews.ClearCacheAsync(token);
            var configs = await Task.Run(() => _configs.FindConfig(true), token);
            foreach (var config in configs)
            {
                token.ThrowIfCancellationRequested();
                ThrowIfStopRequested();
                var folder = location with { RelativeFolder = DevicePath.NormalizeFolder(config.MobilePath) };
                var pcFolder = Path.GetFullPath(config.PcPath);
                SetProgress($"正在读取文件列表 [{config.MobilePath}]...", AlertLevel.RUN);
                var mobileFiles = await _files.GetFilesAsync(folder, token);
                mobileFiles = await DeviceFileNames.NormalizeAsync(_files, folder, mobileFiles,
                    (title, detail, message) => new ToastContentBuilder()
                        .AddText(title).AddText(detail).AddText(message).Show(), token);
                var pcFiles = await Task.Run(() => Directory.Exists(pcFolder)
                    ? new DirectoryInfo(pcFolder).GetFiles().Where(f => !DevicePath.IsPartialFile(f.Name)).ToArray()
                    : [], token);
                token.ThrowIfCancellationRequested();
                ThrowIfStopRequested();
                    var pcNames = pcFiles.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
                    var remoteNames = mobileFiles.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
                    var pcCaseNames = pcFiles.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var remoteCaseNames = mobileFiles.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var remoteDuplicates = mobileFiles.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                        .Where(g => g.Count() > 1).SelectMany(g => g.Select(f => f.Name)).ToHashSet(StringComparer.Ordinal);
                    var group = new FileItemsCompareViewModel
                    {
                        PcFolderPath = pcFolder,
                        MobileFolderPath = config.MobilePath,
                        Location = folder,
                        DeviceSyncViewModel = this,
                        PcFileItems = new FileItemsListViewModel { SyncDeviceType = SyncDeviceType.PC, FolderPath = pcFolder },
                        MobileFileItems = new FileItemsListViewModel { SyncDeviceType = SyncDeviceType.PHONE, FolderPath = config.MobilePath }
                    };
                    var count = 0;
                    foreach (var file in pcFiles.Where(f => !remoteNames.Contains(f.Name)))
                    {
                        var conflict = remoteCaseNames.Contains(file.Name) ? "设备端存在仅大小写不同的同名文件。" : null;
                        group.PcFileItems.FileItems.Add(CreateItem(file.Name, folder, pcFolder, group.PcFileItems,
                            new DeviceFile(file.Name), conflict));
                        if (++count % 100 == 0) { await Dispatcher.Yield(DispatcherPriority.Background); token.ThrowIfCancellationRequested(); }
                    }
                    foreach (var file in mobileFiles.Where(f => !pcNames.Contains(f.Name)))
                    {
                        var conflict = remoteDuplicates.Contains(file.Name) || pcCaseNames.Contains(file.Name)
                            ? "存在仅大小写不同的文件名，请先处理冲突。" : null;
                        group.MobileFileItems.FileItems.Add(CreateItem(file.Name, folder, pcFolder, group.MobileFileItems, file, conflict));
                        if (++count % 100 == 0) { await Dispatcher.Yield(DispatcherPriority.Background); token.ThrowIfCancellationRequested(); }
                    }
                if (count > 0) ListData.Add(group);
            }
            var conflicts = ListData.Sum(g => g.PcFileItems.FileItems.Concat(g.MobileFileItems.FileItems).Count(f => f.Conflict != null));
            SetProgress(conflicts > 0 ? $"文件读取完成，{conflicts} 个文件名冲突已阻止复制。" :
                ListData.Count == 0 ? "没有需要同步的文件" : "文件读取完成",
                conflicts > 0 ? AlertLevel.WARN : AlertLevel.INFO, 100);
        }
        catch (OperationCanceledException) { if (generation == _generation) SetProgress("已停止读取", AlertLevel.INFO); }
        catch (Exception ex) { if (generation == _generation) SetProgress(ex.Message, AlertLevel.ERROR); }
        finally { if (generation == _generation) IsScanning = false; }
    }

    private FileItemViewModel CreateItem(string name, DeviceLocation location, string pcFolder,
        FileItemsListViewModel parent, DeviceFile metadata, string? conflict)
    {
        var type = MediaUtil.GetMediaTypeByName(name);
        var item = new FileItemViewModel
        {
            Name = name, Location = location, Metadata = metadata, PcFolder = pcFolder,
            ContentType = type, Conflict = conflict,
            DeviceSyncViewModel = this, FileItemsListViewModel = parent
        };
        if (parent.SyncDeviceType == SyncDeviceType.PC)
            item.PreviewImg = CreateLocalPreview(Path.Combine(pcFolder, name), type);
        return item;
    }

    private static ByteArray? CreateLocalPreview(string path, SyncContentType type)
    {
        try
        {
            if (type is SyncContentType.IMAGE or SyncContentType.VIDEO)
            {
                using var image = ImageUtil.CreateThumbnail(path, 100, 100);
                return image == null ? null : new ByteArray(ImageUtil.ImageToByteArray(image));
            }
            if (type == SyncContentType.AUDIO)
            {
                var bytes = MediaUtil.GetAudioFileAlbum(path);
                return bytes == null ? null : new ByteArray(bytes);
            }
        }
        catch (Exception) { }
        return null;
    }

    public void AddItemToQueueAndStartTask(FileItemsCompareViewModel group)
    {
        if (IsScanning || _isSelecting || _isFileOperation || group.Location == null ||
            group.Location.Serial != _selectedDevice?.DeviceId || _session.IsCancellationRequested)
        {
            group.IsBusy = false;
            return;
        }
        if (_queue.Any(b => ReferenceEquals(b.Group, group))) return;
        if (!IsFileSyncing) _stopRequested = false;
        CancelPreviews();
        group.IsBusy = true;
        _queue.Enqueue(new SyncBatch(group.Location, group,
            group.PcFileItems.FileItems.Concat(group.MobileFileItems.FileItems).ToArray()));
        if (!IsFileSyncing) _ = RunQueueAsync();
    }

    private async Task RunQueueAsync()
    {
        IsFileSyncing = true;
        var token = _session.Token;
        var generation = _generation;
        var currentTask = 1;
        var maxQueueCount = _queue.Count;
        var failures = new List<string>();
        SyncBatch? active = null;
        try
        {
            while (_queue.TryDequeue(out active))
            {
                var fileCounter = 1;
                var fileCount = active.Items.Length;
                foreach (var item in active.Items)
                {
                    token.ThrowIfCancellationRequested();
                    ThrowIfStopRequested();
                    if (_queue.Count + 1 > maxQueueCount) maxQueueCount = _queue.Count + 1;
                    var queueCount = maxQueueCount;
                    var eachBaseProgress = 100.0 / queueCount;
                    var baseProgress = 100 - (_queue.Count + 1) * eachBaseProgress;
                    var eachFileProgress = fileCount == 0 ? 0 : eachBaseProgress / fileCount;
                    var fileProgress = eachFileProgress * fileCounter - eachFileProgress;
                    if (item.Conflict != null)
                    {
                        failures.Add($"{item.Name}: {item.Conflict}");
                        fileCounter++;
                        continue;
                    }
                    SetProgress($"主任务 [{currentTask}/{queueCount}], 子任务 [{fileCounter}/{fileCount}], 正在复制 [ {item.Name} ]",
                        AlertLevel.RUN, baseProgress + fileProgress);
                    var local = DevicePath.LocalFile(active.Group.PcFolderPath, item.Name);
                    if (item.FileItemsListViewModel.SyncDeviceType == SyncDeviceType.PC)
                        await _files.UploadAsync(active.Location, item.Name, local, token);
                    else if (_previews.TryGetCachedCopy(active.Location, item.Metadata!) != null)
                        await _previews.CopyCachedToAsync(active.Location, item.Metadata!, local, token);
                    else
                        await _files.DownloadAsync(active.Location, item.Metadata!, local, token);
                    if (generation != _generation) return;
                    item.FileItemsListViewModel.FileItems.Remove(item);
                    SetProgress($"主任务 [{currentTask}/{queueCount}], 子任务 [{fileCounter}/{fileCount}], 正在复制 [ {item.Name} ]",
                        AlertLevel.RUN, baseProgress + eachFileProgress * fileCounter);
                    fileCounter++;
                }
                active.Group.IsBusy = false;
                if (active.Group.PcFileItems.FileItems.Count + active.Group.MobileFileItems.FileItems.Count == 0)
                    ListData.Remove(active.Group);
                active = null;
                currentTask++;
            }
            SetProgress(failures.Count == 0 ? "同步完成" : $"同步完成，{failures.Count} 个文件因名称冲突未复制。",
                failures.Count == 0 ? AlertLevel.INFO : AlertLevel.WARN, 100);
        }
        catch (OperationCanceledException) { if (generation == _generation) SetProgress("同步已停止，未完成文件保留在列表中。", AlertLevel.INFO); }
        catch (Exception ex)
        {
            if (generation == _generation)
                SetProgress($"同步中断: {ex.Message}；请重新读取后重试。", AlertLevel.ERROR);
        }
        finally
        {
            if (active != null) active.Group.IsBusy = false;
            if (generation == _generation)
            {
                foreach (var pending in _queue) pending.Group.IsBusy = false;
                _queue.Clear();
                IsFileSyncing = false;
            }
        }
    }

    public async Task OpenFileAsync(FileItemViewModel item)
    {
        if (!CanEditFiles || !IsCurrentItem(item) || item.Location == null || item.Metadata == null) return;
        CancelPreviews();
        _isFileOperation = true;
        NotifyActivity();
        var token = _session.Token;
        var generation = _generation;
        try
        {
            string path;
            if (item.FileItemsListViewModel.SyncDeviceType == SyncDeviceType.PC)
                path = DevicePath.LocalFile(item.PcFolder, item.Name);
            else
            {
                SetProgress($"正在下载预览 [{item.Name}]...", AlertLevel.RUN);
                path = await _previews.GetLocalCopyAsync(item.Location, item.Metadata, token);
            }
            token.ThrowIfCancellationRequested();
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            SetProgress($"已打开 [{item.Name}]", AlertLevel.INFO);
        }
        catch (OperationCanceledException) { if (generation == _generation) SetProgress("已停止", AlertLevel.INFO); }
        catch (Exception ex) { if (generation == _generation) SetProgress(ex.Message, AlertLevel.ERROR); }
        finally { if (generation == _generation) { _isFileOperation = false; NotifyActivity(); } }
    }

    public async Task DeleteFileAsync(FileItemViewModel item)
    {
        if (!CanEditFiles || !IsCurrentItem(item) || item.Location == null || item.Metadata == null) return;
        CancelPreviews();
        _isFileOperation = true;
        NotifyActivity();
        var token = _session.Token;
        var generation = _generation;
        try
        {
            SetProgress($"正在删除 [{item.Name}]...", AlertLevel.RUN);
            if (item.FileItemsListViewModel.SyncDeviceType == SyncDeviceType.PC)
            {
                var path = DevicePath.LocalFile(item.PcFolder, item.Name);
                await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    FileUtil.DeleteFile(path);
                }, token);
            }
            else await _files.DeleteAsync(item.Location, item.Metadata, token);
            if (generation != _generation) return;
            item.FileItemsListViewModel.FileItems.Remove(item);
            SetProgress(item.FileItemsListViewModel.SyncDeviceType == SyncDeviceType.PC
                ? $"[{item.Name}] 已移到回收站" : $"[{item.Name}] 已从设备删除", AlertLevel.INFO);
        }
        catch (OperationCanceledException) { if (generation == _generation) SetProgress("删除已中止，请重新读取确认设备状态。", AlertLevel.WARN); }
        catch (Exception ex) { if (generation == _generation) SetProgress($"删除失败: {ex.Message}", AlertLevel.ERROR); }
        finally { if (generation == _generation) { _isFileOperation = false; NotifyActivity(); } }
    }

    public async Task LoadPreviewAsync(FileItemViewModel item, CancellationToken visibleToken)
    {
        if (HasActiveOperation || item.PreviewImg != null || item.Metadata == null || item.Location == null ||
            item.ContentType == SyncContentType.OTHER || _session.IsCancellationRequested) return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_previewCancellation.Token, visibleToken);
        var token = cancellation.Token;
        var generation = _generation;
        await _previewGate.WaitAsync(token);
        try
        {
            if (HasActiveOperation) return;
            var path = item.FileItemsListViewModel.SyncDeviceType == SyncDeviceType.PC
                ? DevicePath.LocalFile(item.PcFolder, item.Name)
                : await _previews.GetLocalCopyAsync(item.Location, item.Metadata, token);
            var bytes = await _previews.GetThumbnailAsync(path, item.ContentType, token);
            if (generation == _generation && !token.IsCancellationRequested && bytes?.Length > 0)
                item.PreviewImg = new ByteArray(bytes);
        }
        finally { _previewGate.Release(); }
    }

    private bool IsCurrentItem(FileItemViewModel item) =>
        item.Location?.Serial == _selectedDevice?.DeviceId && item.Location?.StorageRoot == _selectedDriver?.ValueView &&
        ListData.Any(g => g.PcFileItems.FileItems.Contains(item) || g.MobileFileItems.FileItems.Contains(item));

    private void SetProgress(string message, AlertLevel level, double? value = null)
    {
        ProgressText = message;
        ProgressAlertLevel = level;
        if (value.HasValue) ProgressValue = value.Value;
    }
}
