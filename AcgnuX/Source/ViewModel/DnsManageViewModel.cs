using AcgnuX.Source.Bussiness.Data;
using AcgnuX.Source.Utils;
using AlidnsLib;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// DNS管理界面VM
    /// </summary>
    public class DnsManageViewModel : ObservableObject
    {
        //DNS表格数据内容
        public ObservableCollection<DnsItemViewModel> GridData { get; set; } = new ObservableCollection<DnsItemViewModel>();
        //添加命令
        public ICommand OnAddCommand { get; set; }
        //腾讯dns调用对象
        public AlidnsClient _AlidnsClient { get; set; }
        //秘钥repo
        private readonly AppSecretKeyRepo _appSecretKeyRepo;
        //过滤文本
        private string filterText;
        public string FilterText { get => filterText; set { filterText = value; OnFilterTextChanged(); } }
        public ICollectionView _CollectionView;
        //是否有操作进行中 (加载/删除, 由命令状态驱动)
        public bool IsBusy => LoadCommand.IsRunning || DeleteCommand.IsRunning;
        //取消当前加载命令 (由遮罩停止按钮触发)
        public ICommand CancelCommand { get; }
        //加载命令
        public IAsyncRelayCommand<bool> LoadCommand { get; }
        //删除命令
        public IAsyncRelayCommand<DnsItemViewModel> DeleteCommand { get; }
        //当前加载的取消令牌
        private CancellationTokenSource _LoadCts;

        public DnsManageViewModel(AppSecretKeyRepo appSecretKeyRepo)
        {
            this._appSecretKeyRepo = appSecretKeyRepo;
            LoadCommand = new AsyncRelayCommand<bool>(LoadAsync);
            DeleteCommand = new AsyncRelayCommand<DnsItemViewModel>(DeleteItemAsync);
            CancelCommand = new RelayCommand(() => _LoadCts?.Cancel());
            //命令执行状态变化时同步遮罩显示
            LoadCommand.PropertyChanged += OnCommandRunningChanged;
            DeleteCommand.PropertyChanged += OnCommandRunningChanged;
            var appSecretKey = _appSecretKeyRepo.FindByPlatform("ali");
            if (null != appSecretKey)
            {
                _AlidnsClient = new AlidnsClient(appSecretKey.SecretId, appSecretKey.SecretKey, appSecretKey.PrivDomain, true);
            }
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
        /// 重新读取数据
        /// </summary>
        public async Task LoadAsync(bool reload)
        {
            if (null != _CollectionView)
            {
                if (!reload) return;

                GridData.Clear();
                _CollectionView.Refresh();
            }

            if (null == _AlidnsClient) return;
            //取消上一次未完成的加载
            _LoadCts?.Cancel();
            _LoadCts = new CancellationTokenSource();
            var cancellationToken = _LoadCts.Token;

            try
            {
                var response = await _AlidnsClient.QueryRecordsAsync(cancellationToken);
                if (null != response)
                {
                    foreach (var item in response.DomainRecords.Record)
                    {
                        GridData.Add(new DnsItemViewModel()
                        {
                            Id = item.RecordId,
                            Ttl = item.TTL,
                            Value = item.Value,
                            Enabled = item.Status.Equals("ENABLE") ? 1 : 0,
                            Updated_on = DateTimeOffset.FromUnixTimeMilliseconds(item.UpdateTimestamp).ToString("F"),
                            Name = item.RR,
                            Line = item.Line,
                            Type = item.Type,
                            _AlidnsClient = _AlidnsClient
                        });
                    }
                    _CollectionView = CollectionViewSource.GetDefaultView(GridData);
                }
            }
            catch (OperationCanceledException)
            {
                //用户点击停止, 静默处理
            }
        }

        /// <summary>
        /// 搜索
        /// </summary>
        private void OnFilterTextChanged()
        {
            if (null == _CollectionView)
            {
                return;
            }
            if (string.IsNullOrEmpty(FilterText) && _CollectionView.Filter != null)
            {
                _CollectionView.Filter = null;
            }
            _CollectionView.Filter = new Predicate<object>((item) =>
            {
                var itemVm = item as DnsItemViewModel;
                return itemVm.Name.Contains(FilterText) || itemVm.Value.Contains(FilterText);
            });
        }

        /// <summary>
        /// 删除记录
        /// </summary>
        /// <param name="selected"></param>
        internal async Task DeleteItemAsync(DnsItemViewModel selected)
        {
            var delResult = await _AlidnsClient.DeleteRecordAsync(selected.Id);
            if (delResult.Code != null)
            {
                WindowUtil.ShowBubbleError(delResult.Message);
                return;
            }
            GridData.Remove(selected);
        }
    }
}
