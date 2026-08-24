using AcgnuX.SheetDownloader;
using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Source.Model;
using AcgnuX.Source.Utils;
using AcgnuX.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SharedLib.Utils;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 曲谱下载记录
    /// </summary>
    public class PianoScoreDownloadRecordViewModel : ObservableObject
    {
        //正在下载任务列表
        public ObservableCollection<SheetItemDownloadViewModel> DownloadingData { get; set; } = new ObservableCollection<SheetItemDownloadViewModel>();
        //历史纪录列表数据对象
        public ObservableCollection<SheetDownloadRecordItem> DownloadRecordList { get; set; } = new ObservableCollection<SheetDownloadRecordItem>();
        //筛选框对象
        public ObservableCollection<PianoScoreDownloadRecordFilterBox> FilterBoxList { get; set; } = new ObservableCollection<PianoScoreDownloadRecordFilterBox>()
        {
            new PianoScoreDownloadRecordFilterBox(EnumLoader.GetDesc(SheetDownloadResult.SUCCESS), Convert.ToByte(SheetDownloadResult.SUCCESS)),
            new PianoScoreDownloadRecordFilterBox(EnumLoader.GetDesc(SheetDownloadResult.PLAYER_NO_RESPONSE), Convert.ToByte(SheetDownloadResult.PLAYER_NO_RESPONSE)),
            new PianoScoreDownloadRecordFilterBox(EnumLoader.GetDesc(SheetDownloadResult.PIANO_SCORE_NOT_EXSITS), Convert.ToByte(SheetDownloadResult.PIANO_SCORE_NOT_EXSITS)),
            new PianoScoreDownloadRecordFilterBox(EnumLoader.GetDesc(SheetDownloadResult.PIANO_SCORE_DOWNLOAD_FAIL), Convert.ToByte(SheetDownloadResult.PIANO_SCORE_DOWNLOAD_FAIL)),
            new PianoScoreDownloadRecordFilterBox(EnumLoader.GetDesc(SheetDownloadResult.PLAY_FILE_DOWNLOAD_FAIL), Convert.ToByte(SheetDownloadResult.PLAY_FILE_DOWNLOAD_FAIL))
        };

        //删除条目
        public IAsyncRelayCommand<IList> OnDeleteKeyCommand { get; }
        //复制增长id
        public IAsyncRelayCommand<SheetDownloadRecordItem> OnCopyIncrIdCommand { get; }
        //开始/停止自动下载命令
        public IAsyncRelayCommand OnStartStopAutoDownloadCommand { get; }
        //加载下载历史记录命令
        public IAsyncRelayCommand LoadCommand { get; }
        //加载系统配置命令
        public IAsyncRelayCommand LoadConfigCommand { get; }
        //添加批量下载任务命令
        public IAsyncRelayCommand<SheetDownloadTaskArg> AddDownloadCommand { get; }
        //取消当前操作命令 (由遮罩停止按钮触发)
        public ICommand CancelCommand { get; }

        //是否有操作进行中 (仅查询下载记录驱动遮罩, SSE/配置/删除等不触发)
        public bool IsBusy => LoadCommand.IsRunning;

        private readonly SheetClient _SheetClient;
        private readonly SheetDownloadRecordClient _SheetDownloadRecordClient;
        private readonly SheetDownloadEventClient _SheetEventClient;
        private readonly SheetDownloadClient _SheetDownloadClient;
        //当前操作的取消令牌
        private CancellationTokenSource _Cts;

        //自动下载开关状态 (来自后端配置)
        private bool _AutoDownload;
        public bool AutoDownload { get => _AutoDownload; set => SetProperty(ref _AutoDownload, value); }

        public PianoScoreDownloadRecordViewModel(
            SheetClient sheetClient,
            SheetDownloadRecordClient sheetDownloadRecordClient,
            SheetDownloadEventClient sheetDownloadEventClient,
            SheetDownloadClient sheetDownloadClient)
        {
            this._SheetClient = sheetClient;
            this._SheetDownloadRecordClient = sheetDownloadRecordClient;
            this._SheetEventClient = sheetDownloadEventClient;
            this._SheetDownloadClient = sheetDownloadClient;

            OnDeleteKeyCommand = new AsyncRelayCommand<IList>(OnDeleteAsync);
            OnStartStopAutoDownloadCommand = new AsyncRelayCommand(OnStartStopAutoDownloadAsync);
            OnCopyIncrIdCommand = new AsyncRelayCommand<SheetDownloadRecordItem>(OnCopyIncrYpidAsync);
            LoadCommand = new AsyncRelayCommand(LoadAsync);
            LoadConfigCommand = new AsyncRelayCommand(LoadConfigAsync);
            AddDownloadCommand = new AsyncRelayCommand<SheetDownloadTaskArg>(AddDownloadAsync);
            CancelCommand = new RelayCommand(() => _Cts?.Cancel());

            //命令执行状态变化时同步遮罩显示 (仅查询下载记录)
            LoadCommand.PropertyChanged += OnCommandRunningChanged;
            //IsCheckBoxInited = true;
        }

        /// <summary>
        /// 命令 IsRunning 变化时通知遮罩
        /// </summary>
        private void OnCommandRunningChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IAsyncRelayCommand.IsRunning))
            {
                OnPropertyChanged(nameof(IsBusy));
            }
        }

        /// <summary>
        /// 新建取消令牌 (取消上一次未完成操作, 返回当前操作的 token)
        /// </summary>
        private CancellationToken CreateCancellationToken()
        {
            _Cts?.Cancel();
            _Cts = new CancellationTokenSource();
            return _Cts.Token;
        }

        /// <summary>
        /// 开始监听下载任务事件 (SSE)
        /// </summary>
        public void StartEventListening()
        {
            _SheetEventClient.EventReceived -= OnSheetEventReceived;
            _SheetEventClient.EventReceived += OnSheetEventReceived;
            _SheetEventClient.Start();
        }

        /// <summary>
        /// 停止监听下载任务事件并解除订阅
        /// </summary>
        public void StopEventListening()
        {
            _SheetEventClient.Stop();
            _SheetEventClient.EventReceived -= OnSheetEventReceived;
        }

        /// <summary>
        /// 加载系统配置, 同步自动下载开关状态
        /// </summary>
        public async Task LoadConfigAsync()
        {
            try
            {
                var config = await _SheetDownloadClient.GetConfigAsync();
                AutoDownload = config?.AutoDownload ?? false;
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("获取下载服务配置失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// 开始/停止自动下载
        /// </summary>
        private async Task OnStartStopAutoDownloadAsync()
        {
            try
            {
                var newState = !AutoDownload;
                var result = await _SheetDownloadClient.SetAutoDownloadAsync(newState);
                AutoDownload = result?.AutoDownload ?? newState;
                WindowUtil.ShowBubbleInfo(AutoDownload ? "已开启自动下载" : "已停止自动下载");
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("切换自动下载失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// 从当前乐谱ID开始自动下载 (修改自动下载起点)
        /// </summary>
        /// <param name="record">右键选中的下载记录</param>
        private async Task OnCopyIncrYpidAsync(SheetDownloadRecordItem record)
        {
            if (record == null) return;
            try
            {
                //从当前记录的下一个 ID 开始
                var nextYpid = (long)record.Ypid + 1;
                var result = await _SheetDownloadClient.SetNextYpidAsync(nextYpid);
                WindowUtil.ShowBubbleInfo(string.Format("自动下载起点已设置为: {0}", result?.NextYpid ?? nextYpid));
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("设置自动下载起点失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// SSE 事件回调 (后台线程触发, marshal 到 UI 线程处理)
        /// </summary>
        private void OnSheetEventReceived(SheetSseEventArgs e)
        {
            Application.Current.Dispatcher.BeginInvoke((Action)(() => HandleSheetEvent(e)));
        }

        /// <summary>
        /// 处理 SSE 事件 (UI 线程)
        /// </summary>
        private void HandleSheetEvent(SheetSseEventArgs e)
        {
            switch (e.Type)
            {
                case SheetSseEventType.Snapshot:
                    //全量快照: 替换正在下载列表
                    DownloadingData.Clear();
                    e.Tasks?.ForEach(t => DownloadingData.Add(SheetItemDownloadViewModel.CreateFromTask(t)));
                    break;
                case SheetSseEventType.Update:
                    //增量更新: 按 ypid 合并
                    var needRefreshRecord = false;
                    e.Tasks?.ForEach(t =>
                    {
                        var exist = DownloadingData.FirstOrDefault(x => x.Id == (int)t.Ypid);
                        if (exist != null)
                        {
                            exist.UpdateFromTask(t);
                        }
                        else
                        {
                            DownloadingData.Add(SheetItemDownloadViewModel.CreateFromTask(t));
                        }
                        //任务进入终态, 历史记录可能已写入
                        if (t.Status == "completed" || t.Status == "error" || t.Status == "cancelled")
                        {
                            needRefreshRecord = true;
                        }
                    });
                    if (needRefreshRecord) _ = LoadAsync();
                    break;
                case SheetSseEventType.Remove:
                    //任务被移除
                    e.RemovedYpids?.ForEach(ypid =>
                    {
                        var item = DownloadingData.FirstOrDefault(x => x.Id == (int)ypid);
                        if (item != null) DownloadingData.Remove(item);
                    });
                    //活动任务清理后静默刷新历史记录 (不触发遮罩)
                    _ = LoadAsync();
                    break;
            }
        }

        /// <summary>
        /// 查询下载历史记录
        /// </summary>
        public async Task LoadAsync()
        {
            var cancellationToken = CreateCancellationToken();
            var codes = new List<int>();
            foreach (var item in FilterBoxList)
            {
                if (item.IsChecked)
                    codes.Add(item.Value);
            }
            try
            {
                var data = new List<SheetDownloadRecordItem>();
                //旧逻辑: 无筛选条件时不查询
                if (!DataUtil.IsEmptyCollection(codes))
                {
                    var result = await _SheetDownloadRecordClient.FindAsync(codes, cancellationToken);
                    if (!DataUtil.IsEmptyCollection(result?.Records))
                    {
                        data = result.Records.Select(e => new SheetDownloadRecordItem
                        {
                            Id = e.Id,
                            Ypid = e.Ypid,
                            Name = e.Name,
                            Create_time = e.CreateTime,
                            Result = e.Result
                        }).ToList();
                    }
                }
                DownloadRecordList.Clear();
                data.ForEach(e => DownloadRecordList.Add(e));
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                DownloadRecordList.Clear();
                WindowUtil.ShowBubbleError(string.Format("查询下载记录失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// 删除乐谱下载记录
        /// </summary>
        private async Task OnDeleteAsync(IList selectedList)
        {
            if (DataUtil.IsEmptyCollection(selectedList)) return;
            //先拷贝选中的记录id, 避免遍历中集合变化
            var selectedIds = new List<long>();
            foreach (var item in selectedList)
            {
                if (item is SheetDownloadRecordItem vm)
                {
                    selectedIds.Add(vm.Id);
                }
            }
            try
            {
                //批量删除记录 (后端 DELETE /api/records 支持一次传入多个 id)
                await _SheetDownloadRecordClient.DeleteByIdsAsync(selectedIds);
                //删除成功后从列表移除
                foreach (var id in selectedIds)
                {
                    var vm = DownloadRecordList.FirstOrDefault(e => e.Id == id);
                    if (vm != null) DownloadRecordList.Remove(vm);
                }
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("删除下载记录失败: {0}", ex.Message));
                //失败后重新加载恢复列表
                LoadCommand.Execute(null);
            }
        }

        /// <summary>
        /// 添加批量下载任务
        /// </summary>
        /// <param name="arg">下载任务参数</param>
        private async Task AddDownloadAsync(SheetDownloadTaskArg arg)
        {
            if (arg == null || DataUtil.IsEmptyCollection(arg.Ypids)) return;
            try
            {
                //单下载与批量统一返回 {added, count, skipped}, count 即成功数量
                var result = await _SheetDownloadClient.AddDownloadsAsync(arg.Ypids, arg.YpName);
                var addedCount = result?.Count ?? 0;
                //提示已添加数量, 正在下载列表由 SSE 自动更新
                WindowUtil.ShowBubbleInfo(string.Format("已添加 {0} 个下载任务", addedCount));
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("添加下载任务失败: {0}", ex.Message));
            }
        }
    }

    /// <summary>
    /// 批量下载任务参数
    /// </summary>
    public class SheetDownloadTaskArg
    {
        public List<int> Ypids { get; set; }
        public string YpName { get; set; }

        public SheetDownloadTaskArg(List<int> ypids, string ypName)
        {
            Ypids = ypids;
            YpName = ypName;
        }
    }


    /// <summary>
    /// 筛选框View Model
    /// </summary>
    public class PianoScoreDownloadRecordFilterBox : ObservableObject
    {
        //筛选标题
        public string Title { get; set; }
        //筛选值
        public byte Value { get; set; }
        //选中状态
        private bool _IsChecked = true;
        public bool IsChecked { get => _IsChecked; set => SetProperty(ref _IsChecked, value); }

        public PianoScoreDownloadRecordFilterBox(string title, byte value)
        {
            Title = title;
            Value = value;
        }

        /// <summary>
        /// 过滤框点击
        /// </summary>
        //private void OnFilter(PianoScoreDownloadRecordViewModel listViewModel)
        //{
        //IsChecked = !IsChecked;
        //由于页面创建的时候就会触发选中事件, 此处手动限制, 只有在所有数据加载之后才会触发此事件
        //comment-on 2022-11-29, mvvm模式不会在初始化下触发
        //if (!IsCheckBoxInited) return;
        //listViewModel.Load();
        //}
    }
}
