using AcgnuX.Properties;
using AcgnuX.SheetDownloader;
using AcgnuX.Source.Utils;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SharedLib.Utils;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 乐谱管理ViewModel
    /// </summary>
    public class SheetReponsitoryViewModel : ObservableObject
    {
        //乐谱列表对象
        public ObservableCollection<SheetItemViewModel> ListData { get; set; } = new ObservableCollection<SheetItemViewModel>();
        //选中的列表对象
        private SheetItemViewModel _SelectedListData;
        public SheetItemViewModel SelectedListData { get => _SelectedListData; set => SetProperty(ref _SelectedListData, value); }
        //是否有操作进行中 (加载/删除/自动翻页, 由命令/加载状态驱动, 用于显示系统遮罩Loading)
        public bool IsBusy => OnRefreshCommand.IsRunning || DeleteCommand.IsRunning || IsLoadingMore || _playbackCts != null;
        private CancellationTokenSource? _playbackCts;
        internal CancellationTokenSource? PlaybackCancellation
        {
            get => _playbackCts;
            set
            {
                _playbackCts = value;
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsEmptyShown));
            }
        }
        //是否没有数据
        public bool IsEmpty
        {
            get => ListData.Count == 0;
            set
            {
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsEmptyShown));
            }
        }
        //空数据图标是否显示 (仅在非加载状态下显示, 避免与 Loading 遮罩同时出现)
        public bool IsEmptyShown => IsEmpty && !IsBusy;
        //是否正在加载下一页 (滚动到底部自动翻页时, 用于驱动遮罩Loading显示)
        public bool IsLoadingMore
        {
            get => _IsLoadingMore;
            private set
            {
                if (SetProperty(ref _IsLoadingMore, value))
                {
                    //加载状态变化时同步刷新遮罩状态
                    OnPropertyChanged(nameof(IsBusy));
                    OnPropertyChanged(nameof(IsEmptyShown));
                }
            }
        }
        //过滤文本
        public string FilterText { get; set; }

        //分页大小
        private const int PAGE_SIZE = 20;
        //当前已加载的数据偏移量
        private int _Offset = 0;
        //是否还有更多数据
        private bool _HasMore = true;
        //是否正在加载下一页 (防止重复触发)
        private bool _IsLoadingMore = false;

        //刷新命令
        public IAsyncRelayCommand OnRefreshCommand { get; }
        //删除命令
        public IAsyncRelayCommand<SheetItemViewModel> DeleteCommand { get; }
        //取消当前加载命令 (由遮罩停止按钮触发)
        public ICommand CancelCommand { get; }

        //乐谱库下载服务客户端
        private readonly SheetClient _SheetClient;
        //当前加载的取消令牌
        private CancellationTokenSource _LoadCts;

        public SheetReponsitoryViewModel(SheetClient sheetClient)
        {
            _SheetClient = sheetClient;
            OnRefreshCommand = new AsyncRelayCommand(LoadAsync);
            DeleteCommand = new AsyncRelayCommand<SheetItemViewModel>(DeleteItemAsync);
            CancelCommand = new RelayCommand(() => (_playbackCts ?? _LoadCts)?.Cancel());
            //命令执行状态变化时同步遮罩显示
            OnRefreshCommand.PropertyChanged += OnCommandRunningChanged;
            DeleteCommand.PropertyChanged += OnCommandRunningChanged;
        }

        /// <summary>
        /// 命令 IsRunning 变化时通知遮罩
        /// </summary>
        private void OnCommandRunningChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IAsyncRelayCommand.IsRunning))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsEmptyShown));
            }
        }

        /// <summary>
        /// 加载第一页曲谱 (刷新/切换关键字时调用, 重置分页)
        /// </summary>
        public async Task LoadAsync()
        {
            //取消上一次未完成的加载
            _LoadCts?.Cancel();
            _LoadCts = new CancellationTokenSource();
            var cancellationToken = _LoadCts.Token;
            try
            {
                //重置分页状态
                _Offset = 0;
                _HasMore = true;
                var dataList = await LoadPageAsync(cancellationToken);
                //刷新则清空所有记录后重新添加
                ListData.Clear();
                if (DataUtil.IsEmptyCollection(dataList))
                {
                    IsEmpty = true;
                    return;
                }
                dataList.ForEach(e => ListData.Add(CreateViewInstance(e)));
                IsEmpty = false;
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                //下载服务不可用或查询失败
                ListData.Clear();
                IsEmpty = true;
                WindowUtil.ShowBubbleError(string.Format("查询乐谱失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// 加载下一页并追加到列表 (滚动到底部时触发)
        /// </summary>
        public async void LoadMore()
        {
            //首屏加载中 / 正在加载 / 没有更多数据时忽略
            if (IsBusy || IsLoadingMore || !_HasMore) return;
            IsLoadingMore = true;
            try
            {
                var dataList = await LoadPageAsync(_LoadCts?.Token ?? CancellationToken.None);
                if (DataUtil.IsEmptyCollection(dataList))
                {
                    //没有更多数据了
                    _HasMore = false;
                    return;
                }
                dataList.ForEach(e => ListData.Add(CreateViewInstance(e)));
                IsEmpty = false;
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("加载更多失败: {0}", ex.Message));
            }
            finally
            {
                IsLoadingMore = false;
            }
        }

        /// <summary>
        /// 按当前偏移量加载一页数据
        /// </summary>
        /// <returns></returns>
        private async Task<List<Tan8Sheet>> LoadPageAsync(CancellationToken cancellationToken)
        {
            var query = SheetSearchQuery.Parse(FilterText, PAGE_SIZE, _Offset);
            var result = await _SheetClient.FindAsync(query, cancellationToken);
            var dataList = result?.Music ?? new List<Tan8Sheet>();
            //推进偏移量
            if (!DataUtil.IsEmptyCollection(dataList))
            {
                _Offset += dataList.Count;
            }
            //加载不足一页说明没有更多
            if (dataList.Count < PAGE_SIZE)
            {
                _HasMore = false;
            }
            return dataList;
        }


        /// <summary>
        /// 根据乐谱创建view实例
        /// </summary>
        /// <param name="sheet"></param>
        /// <returns></returns>
        private SheetItemViewModel CreateViewInstance(Tan8Sheet sheet)
        {
            //封面改为使用后端返回的相对URL, 拼接乐谱服务地址得到完整URL; 无封面时置空以触发默认图
            string coverUrl = null;
            if (!string.IsNullOrWhiteSpace(sheet.CoverImgUrl))
            {
                coverUrl = Settings.Default.SheetDownloaderServer.TrimEnd('/') + sheet.CoverImgUrl;
            }
            return new SheetItemViewModel()
            {
                //无封面(CoverImgUrl为空)时Cover为null, 使用默认图片
                Cover = coverUrl,
                Name = sheet.Name,
                Id = sheet.Ypid,
                Ver = sheet.Ver,
                Star = Convert.ToByte(sheet.Star),
                YpCount = sheet.YpCount
            };
        }

        /// <summary>
        /// 删除条目
        /// </summary>
        /// <param name="itemVm"></param>
        public async Task DeleteItemAsync(SheetItemViewModel itemVm)
        {
            try
            {
                //释放文件资源
                ListData.Remove(itemVm);

                //请求下载服务删除, 数据库记录与磁盘乐谱文件由服务端负责删除
                await _SheetClient.DeleteByIdAsync(itemVm.Id);

                //列表少了一项, 偏移量回退, 保证后续加载不跳项
                if (_Offset > 0) _Offset--;

                WindowUtil.ShowBubbleInfo(string.Format("[{0}] 已删除", itemVm.Name));

                //如果没有曲谱了, 则展示默认按钮
                if (DataUtil.IsEmptyCollection(ListData)) IsEmpty = true;
            }
            catch (Exception ex)
            {
                //后端删除失败, 列表项加回并提示
                if (!ListData.Contains(itemVm)) ListData.Add(itemVm);
                WindowUtil.ShowBubbleError(string.Format("删除失败: {0}", ex.Message));
            }
        }
    }
}
