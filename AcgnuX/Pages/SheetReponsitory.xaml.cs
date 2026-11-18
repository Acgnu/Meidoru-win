using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Controls.AnimatedScrollViewer;
using AcgnuX.Source.ViewModel;
using AcgnuX.WindowX;
using AcgnuX.WindowX.Dialog;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AcgnuX.Pages
{
    /// <summary>
    /// SheetReponsitory.xaml 的交互逻辑
    /// </summary>
    public partial class SheetReponsitory
    {
        //播放器
        //private SheetPlayerWindow mPlayer;
        //private object mCollectLock = new object();
        //view model
        public SheetReponsitoryViewModel ViewModel { get; }

        private bool _IsResettingScroll;

        public SheetReponsitory()
        {
            InitializeComponent();
            ViewModel = App.Current.Services.GetRequiredService<SheetReponsitoryViewModel>();
            DataContext = ViewModel;
            ViewModel.ListData.CollectionChanged += OnSheetListDataChanged;
            //BindingOperations.EnableCollectionSynchronization(mPianoScoreList, mCollectLock);
        }

        private void OnSheetListDataChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Reset || _IsResettingScroll) return;

            _IsResettingScroll = true;
            // Wait for replacement items and bindings to be applied, without resetting on page appends.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                try
                {
                    SheetListBox.ApplyTemplate();
                    var scrollViewer = SheetListBox.Template.FindName("PART_AnimatedScrollViewer", SheetListBox) as AnimatedScrollViewer;
                    scrollViewer?.ScrollToTopImmediately();
                }
                finally
                {
                    // ScrollToTop is queued; keep pagination blocked until its layout pass completes.
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _IsResettingScroll = false));
                }
            }));
        }

        private void OnPageLoaded(object sender, RoutedEventArgs e)
        {
            if (ViewModel.IsEmpty)
            {
                ViewModel.OnRefreshCommand.Execute(null);
            }
        }

        /// <summary>
        /// 打开下载管理器
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnBtnOpenDownloadManageClick(object sender, RoutedEventArgs e)
        {
            var mngWin = Application.Current.Windows.OfType<SheetDownloadManageWindow>().FirstOrDefault();
            if (mngWin != null)
            {
                mngWin.Activate();
                return;
            }
            var _DownloadMangeWindow = new SheetDownloadManageWindow()
            {
                ShowInTaskbar = true,
                Owner = null
            };

            var mainWin = App.Current.MainWindow;
            _DownloadMangeWindow.Top = mainWin.Top + (mainWin.Height - _DownloadMangeWindow.Height) / 2;
            _DownloadMangeWindow.Left = mainWin.Left + (mainWin.Width - _DownloadMangeWindow.Width) / 2;
            _DownloadMangeWindow.Show();
        }


        /// <summary>
        /// 鼠标点击删除事件
        /// </summary>
        private async void OnDeleteClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var selected = ViewModel.SelectedListData;
            if (null == selected) return;
            var confirmDialog = new ConfirmDialog(AlertLevel.WARN, string.Format(Properties.Resources.S_DeleteConfirm, selected.Name));
            if (confirmDialog.ShowDialog().GetValueOrDefault())
            {
                ViewModel.DeleteCommand.Execute(selected);
            }
        }

        /// <summary>
        /// 列表滚动到底部时触发加载下一页
        /// </summary>
        private void OnSheetListScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            //内容自身高度变化(如加载更多导致)忽略, 避免循环触发
            if (_IsResettingScroll || e.ExtentHeightChange != 0 || e.VerticalChange <= 0) return;
            if (e.OriginalSource is ScrollViewer scrollViewer
                && scrollViewer.VerticalOffset + scrollViewer.ViewportHeight >= scrollViewer.ExtentHeight - 30)
            {
                ViewModel.LoadMore();
            }
        }

        /// <summary>
        /// 键盘删除事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void OnSheetListBoxKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Delete)
            {
                var selected = ViewModel.SelectedListData;
                if (null == selected) return;
                ViewModel.DeleteCommand.Execute(selected);
            }
        }
    }
}
