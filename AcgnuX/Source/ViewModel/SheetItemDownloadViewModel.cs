using AcgnuX.SheetDownloader;
using AcgnuX.Source.Bussiness.Constants;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 乐谱库下载项 view model
    /// </summary>
    public class SheetItemDownloadViewModel : ObservableObject
    {
        #region 属性 
        //乐谱ID
        public int Id { get; set; }
        //乐谱名称
        private string name;
        public string Name { get => name; set => SetProperty(ref name, value); }
        //进度
        private int _Progress;
        public int Progress { get => _Progress; set => SetProperty(ref _Progress, value); }
        //下载进度信息
        private string _ProgressText;
        public string ProgressText { get => _ProgressText; set => SetProperty(ref _ProgressText, value); }
        //进度条级别
        public AlertLevel ProgressAlertLevel { get; set; } = AlertLevel.RUN;
        //是否执行任务中
        private bool _IsWorking;
        public bool IsWorking { get { return _IsWorking; } set => SetProperty(ref _IsWorking, value); }
        //任务状态 (pending/downloading/completed/error/cancelled/deleted)
        private string _Status;
        public string Status { get => _Status; set => SetProperty(ref _Status, value); }
        #endregion

        /// <summary>
        /// 根据服务端任务创建下载项
        /// </summary>
        /// <param name="task">SSE 推送的任务快照</param>
        /// <returns></returns>
        public static SheetItemDownloadViewModel CreateFromTask(SheetDownloadTask task)
        {
            var vm = new SheetItemDownloadViewModel();
            vm.UpdateFromTask(task);
            return vm;
        }

        /// <summary>
        /// 用服务端任务数据更新下载项
        /// </summary>
        /// <param name="task">SSE 推送的任务快照</param>
        public void UpdateFromTask(SheetDownloadTask task)
        {
            Id = (int)task.Ypid;
            Name = task.Name;
            Status = task.Status;
            Progress = task.Progress;
            ProgressText = task.Message;
            IsWorking = task.Status == "pending" || task.Status == "downloading";
            //进度级别
            switch (task.Status)
            {
                case "pending":
                case "downloading":
                    ProgressAlertLevel = AlertLevel.RUN;
                    break;
                case "error":
                case "cancelled":
                    ProgressAlertLevel = AlertLevel.ERROR;
                    break;
                default:
                    ProgressAlertLevel = AlertLevel.INFO;
                    break;
            }
        }
    }
}
