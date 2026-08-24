using AcgnuX.Properties;
using AcgnuX.Source.Utils;
using AcgnuX.Source.ViewModel;
using AcgnuX.WindowX.Dialog;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.DependencyInjection;
using SharedLib.Utils;
using System.Windows;
using System.Windows.Input;

namespace AcgnuX.WindowX
{
    /// <summary>
    /// SheetDownloadRecordWindow.xaml 的交互逻辑
    /// </summary>
    public partial class SheetDownloadManageWindow : BaseDialog
    {
        /// <summary>
        /// 控件数据源
        /// </summary>
        public PianoScoreDownloadRecordViewModel ContentDataContext { get; }

        public SheetDownloadManageWindow()
        {
            InitializeComponent();
            DataContext = this;
            ContentDataContext = App.Current.Services.GetService<PianoScoreDownloadRecordViewModel>();
            //监听单个乐谱下载完成事件
            WeakReferenceMessenger.Default.Register<ValueChangedMessage<int>>(this, (r, m) =>
            {
                Dispatcher.BeginInvoke((Action)delegate ()
                {
                    //ContentDataContext.OnSheetItemDownloadComplete(m.Value, DownloadRecordDataGrid);
                });
            });
        }

        /// <summary>
        /// 窗口加载
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            //加载曲谱下载记录
            ContentDataContext.LoadCommand.Execute(null);
            //加载系统配置 (自动下载开关状态)
            ContentDataContext.LoadConfigCommand.Execute(null);
            //开始监听下载任务事件 (SSE)
            ContentDataContext.StartEventListening();
        }

        /// <summary>
        /// 窗口关闭, 停止监听并解除事件订阅
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnWindowClosed(object sender, EventArgs e)
        {
            ContentDataContext.StopEventListening();
        }

        /// <summary>
        /// 下载记录键盘按下事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnDownloadRecordGridKeyDown(object sender, KeyEventArgs e)
        {
            if (Key.Delete == e.Key)
            {
                //BatchDeleteDownloadRecord();
            }
        }

        /// <summary>
        /// 过滤框选中变更事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnFilterBoxCheckedChange(object sender, RoutedEventArgs e)
        {
            ContentDataContext.LoadCommand.Execute(null);
        }

        /// <summary>
        /// 新增下载任务点击按钮
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnAddNewClick(object sender, RoutedEventArgs e)
        {
            var dialog = new AddSinglePianoScoreDialog()
            {
                Owner = this
            };
            if (dialog.ShowDialog().GetValueOrDefault())
            {
                //解析逗号分隔的多个乐谱ID
                var ypids = ParseYpids(dialog.Ypid);
                if (DataUtil.IsEmptyCollection(ypids))
                {
                    WindowUtil.ShowBubbleError("请输入有效的乐谱ID");
                    return;
                }
                ContentDataContext.AddDownloadCommand.Execute(new SheetDownloadTaskArg(ypids, dialog.SheetName));
            }
        }

        /// <summary>
        /// 解析用户输入的乐谱ID (支持逗号分隔, 忽略非法项)
        /// </summary>
        /// <param name="ypidInput"></param>
        /// <returns></returns>
        private List<int> ParseYpids(string ypidInput)
        {
            var result = new List<int>();
            if (string.IsNullOrWhiteSpace(ypidInput)) return result;
            foreach (var part in ypidInput.Split(','))
            {
                var trimmed = part.Trim();
                if (DataUtil.IsNum(trimmed) && int.TryParse(trimmed, out var ypid))
                {
                    result.Add(ypid);
                }
            }
            return result;
        }

        /// <summary>
        /// 重写窗口关闭事件
        /// </summary>
        /// <param name="e"></param>
        /**
        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;  //标识取消close
            Hide();      // 隐藏, 方便再次调用show()
        }
        **/
    }
}
