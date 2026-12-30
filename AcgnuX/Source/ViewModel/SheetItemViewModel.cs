using AcgnuX.Properties;
using AcgnuX.SheetDownloader;
using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Source.Bussiness.Data;
using AcgnuX.Source.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using SharedLib.Utils;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Input;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 乐谱库项目view model
    /// </summary>
    public class SheetItemViewModel : ObservableObject
    {
        #region 属性 
        //乐谱ID
        public int Id { get; set; }
        //乐谱名称
        private string name;
        public string Name { get => name; set => SetProperty(ref name, value); }
        //乐谱页数
        private int _YpCount;
        public int YpCount { get => _YpCount; set => SetProperty(ref _YpCount, value); }
        //乐谱版本
        public int Ver { get; set; }
        //是否收藏
        private byte _Star;
        public byte Star { get => _Star; set => SetProperty(ref _Star, value); }
        //封面图
        private string _Cover;
        public string Cover { get => _Cover; set => SetProperty(ref _Cover, value); }
        //进度
        private int _Progress;
        public int Progress { get => _Progress; set => SetProperty(ref _Progress, value); }
        //是否执行任务中
        private bool _IsWorking;
        public bool IsWorking { get { return _IsWorking; } set => SetProperty(ref _IsWorking, value); }
        //下载进度信息
        private string _ProgressText;
        public string ProgressText { get => _ProgressText; set => SetProperty(ref _ProgressText, value); }
        //进度级别 (仅存在此字段避免警告)
        public AlertLevel ProgressAlertLevel { get; set; } = AlertLevel.RUN;
        #endregion

        #region 命令
        //播放按钮点击命令
        public ICommand OnItemPlayCommand { get; }
        //点击收藏命令
        public ICommand OnStarCommand { get; }
        //打开所在文件夹命令
        public ICommand OnOpenSheetFolderCommand { get; }
        //导出分享包命令
        public ICommand OnExportForShareCommand { get; }
        //重命名命令
        public ICommand OnEditSheetNameCommand { get; }
        #endregion

        //导出的Worker
        private readonly BackgroundWorker mExportBgWorker = new BackgroundWorker
        {
            WorkerReportsProgress = true,
            WorkerSupportsCancellation = true
        };

        private readonly SheetClient _SheetClient;

        public SheetItemViewModel()
        {
            this._SheetClient = App.Current.Services.GetService<SheetClient>();

            OnItemPlayCommand = new RelayCommand<SheetReponsitoryViewModel>(OnCallItemPlay);
            OnStarCommand = new RelayCommand(OnStar);
            OnOpenSheetFolderCommand = new RelayCommand(OnOpenSheetFolder);
            OnExportForShareCommand = new RelayCommand(OnExportForShare);
            OnEditSheetNameCommand = new RelayCommand(OnUpdateSheetName);

            //工作任务
            mExportBgWorker.DoWork += new DoWorkEventHandler(DoExportForShareTask);
            //进度通知
            mExportBgWorker.ProgressChanged += new ProgressChangedEventHandler(ReportExportForShareProgress);
            //下载完成事件
            mExportBgWorker.RunWorkerCompleted += new RunWorkerCompletedEventHandler(ExportForShareComplate);
        }

        /// <summary>
        /// 调用播放 (通过后端 replay 接口查询播放文件类型后再播放)
        /// </summary>
        private async void OnCallItemPlay(SheetReponsitoryViewModel? sheetRepoViewModel)
        {
            if (sheetRepoViewModel == null || sheetRepoViewModel.IsBusy) return;
            using var playback = new CancellationTokenSource();
            var token = playback.Token;
            sheetRepoViewModel.PlaybackCancellation = playback;
            try
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                token.ThrowIfCancellationRequested();
                var replayData = await _SheetClient.GetReplayForPlaybackAsync(Id, token);
                token.ThrowIfCancellationRequested();
                //手动选中行
                sheetRepoViewModel.SelectedListData = this;
                if (replayData.Replay == "sheetPlayer")
                {
                    // sheetPlayer 的 version 不影响播放器选择。
                    using var player = SheetPlayUtil.StartPlayer(Id, 1, false,
                        Settings.Default.SheetPlayerDirectory, Settings.Default.SheetDownloaderServer);
                    await WaitForPlayerAsync(player, token, "SheetPlayer");
                }
                else if (replayData.Replay == "77player")
                {
                    if (replayData.Version == 1)
                    {
                        WindowUtil.ShowBubbleError("Flash 播放器已移除，无法使用旧版 Flash 播放入口");
                        return;
                    }
                    if (replayData.Version != 2)
                    {
                        WindowUtil.ShowBubbleError("该乐谱没有可用的旧版播放器");
                        return;
                    }
                    SheetPlayUtil.Exit(Id);
                    await WaitForPlayerAsync(SheetPlayUtil.StartPlayer(Id, 2, false), token);
                }
                else if (replayData.Replay == "musicPlayer")
                {
                    //使用接口返回的 playfile 相对地址, 下载到临时文件夹后再调用默认播放器播放
                    if (string.IsNullOrWhiteSpace(replayData.PlayFile))
                    {
                        WindowUtil.ShowBubbleInfo("该乐谱缺少播放文件, 无法播放");
                        return;
                    }
                    WindowUtil.ShowBubbleMessage("正在下载播放文件并调用默认播放器...", AlertLevel.RUN);
                    var bytes = await _SheetClient.DownloadPlayFileAsync(replayData.PlayFile, token);
                    if (bytes == null || bytes.Length == 0)
                    {
                        WindowUtil.ShowBubbleError("下载播放文件失败, 请稍后重试");
                        return;
                    }
                    //写入临时文件夹
                    var folder = Path.Combine(Path.GetTempPath(), "Meidoru", "PlayCache");
                    Directory.CreateDirectory(folder);
                    var fileName = Path.GetFileName(replayData.PlayFile) ?? ApplicationConstant.DEFAULT_SHEET_AUDIO_FILE;
                    var mp3Path = Path.Combine(folder, fileName);
                    await File.WriteAllBytesAsync(mp3Path, bytes, token);
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var player = Process.Start(new ProcessStartInfo
                        {
                            FileName = mp3Path,
                            UseShellExecute = true
                        });
                        await WaitForPlayerAsync(player, token, systemPlayer: true);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                    catch (Exception ex)
                    {
                        //系统未关联默认播放器等导致启动失败, 提示而不是崩溃
                        WindowUtil.ShowBubbleError(string.Format("无法打开播放文件, 请先为 {0} 设置默认播放器: {1}", Path.GetExtension(mp3Path), ex.Message));
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("播放失败: {0}", ex.Message));
            }
            finally
            {
                sheetRepoViewModel.PlaybackCancellation = null;
            }
        }

        private static async Task WaitForPlayerAsync(Process? player, CancellationToken token, string? singleInstanceName = null,
            bool systemPlayer = false)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    player?.Refresh();
                    if (systemPlayer && System.Windows.Application.Current.MainWindow?.IsActive == false) return;
                    if (player == null || player.HasExited)
                    {
                        // Shell associations may hand playback to an existing application.
                        if (singleInstanceName == null)
                        {
                            if (!systemPlayer) return;
                        }
                        else
                        {
                            var instances = Process.GetProcessesByName(singleInstanceName);
                            try
                            {
                                if (instances.Length == 0 || instances.Any(p => p.MainWindowHandle != IntPtr.Zero)) return;
                            }
                            finally
                            {
                                foreach (var instance in instances) instance.Dispose();
                            }
                        }
                    }
                    else if (player.MainWindowHandle != IntPtr.Zero) return;
                }
                catch (InvalidOperationException) { return; }
                catch (System.ComponentModel.Win32Exception) { return; }
                await Task.Delay(100, token);
            }
        }

        /// <summary>
        /// 收藏 (点击切换收藏状态, 直接提交目标状态给服务端)
        /// </summary>
        private async void OnStar()
        {
            try
            {
                var newStar = Star == 0;
                await _SheetClient.UpdateStarAsync(Id, newStar);
                Star = Convert.ToByte(newStar);
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("收藏操作失败: {0}", ex.Message));
            }
        }

        /// <summary>
        /// 打开乐谱所在文件夹
        /// </summary>
        private void OnOpenSheetFolder()
        {
            var fullPath = FileUtil.GetTan8YuepuFolder(Settings.Default.Tan8HomeDir, Id.ToString());
            if (!Directory.Exists(fullPath))
            {
                WindowUtil.ShowBubbleError("目录不存在");
                return;
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true
            });
        }

        #region 导出分享后台任务/进度/完成事件
        /// <summary>
        /// 导出为分享包
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnExportForShare()
        {
            //如果已经存在分享包, 直接打开目标文件夹
            var fullPath = FileUtil.GetTan8YuepuFolder(Settings.Default.Tan8HomeDir, Id.ToString());
            if (!Directory.Exists(fullPath))
            {
                WindowUtil.ShowBubbleError("乐谱目录不存在, 无法导出");
                return;
            }
            if (File.Exists(Path.Combine(fullPath, ApplicationConstant.SHARE_ZIP_NAME)))
            {
                FileUtil.OpenAndChooseFile(Path.Combine(fullPath, ApplicationConstant.SHARE_ZIP_NAME));
            }
            else
            {
                //不存在则开始执行转换任务
                if (mExportBgWorker.IsBusy)
                {
                    WindowUtil.ShowBubbleError("有正在进行中的任务");
                    return;
                }
                mExportBgWorker.RunWorkerAsync(this);
                IsWorking = true;
            }
        }

        /// <summary>
        /// 执行导出分享任务
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DoExportForShareTask(object sender, DoWorkEventArgs e)
        {
            BackgroundWorker worker = sender as BackgroundWorker;
            worker.ReportProgress(5, "读取乐谱信息");
            //获取原始名称
            Tan8Sheet sheetInfo;
            try
            {
                sheetInfo = _SheetClient.FindByIdAsync(Id).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                worker.ReportProgress(5, "获取乐谱信息失败: " + ex.Message);
                return;
            }
            if (sheetInfo == null || string.IsNullOrEmpty(sheetInfo.Name))
            {
                worker.ReportProgress(5, "乐谱信息有误");
                return;
            }

            var fullPath = FileUtil.GetTan8YuepuFolder(Settings.Default.Tan8HomeDir, Id.ToString());
            if (!Directory.Exists(fullPath))
            {
                worker.ReportProgress(5, "乐谱文件不存在");
                return;
            }
            worker.ReportProgress(10, "统计乐谱文件");

            //遍历所有乐谱图片
            var sheetFiles = Directory.GetFiles(fullPath);
            //乐谱总数
            var totalPage = 0;
            foreach (var sheetFile in sheetFiles)
            {
                var subFileName = Path.GetFileName(sheetFile);
                if (subFileName.StartsWith("page") && subFileName.EndsWith(ApplicationConstant.DEFAULT_SHEET_PAGE_FORMAT))
                {
                    totalPage++;
                }
            }

            //在当前目录下建立临时文件夹, 存储用于压缩的乐谱
            Directory.CreateDirectory(Path.Combine(fullPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME));
            int nowProgress = 10;
            for (int i = 0; i < totalPage; i++)
            {
                if (mExportBgWorker.CancellationPending)
                {
                    ClearExportFiles(worker, fullPath);
                    return;
                }
                nowProgress += 75 / totalPage;
                worker.ReportProgress(nowProgress, string.Format("正在转换第{0}张乐谱, 共{1}张", i + 1, totalPage));
                var pageFileName = string.Format("page.{0}.png", i);
                Bitmap rawImg = (Bitmap)Bitmap.FromFile(Path.Combine(fullPath, pageFileName));
                Bitmap bmp = SheetMaskUtil.CreateIegalSheet(rawImg, sheetInfo.Name, i + 1, totalPage, false);
                bmp.Save(Path.Combine(fullPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME, i + ApplicationConstant.DEFAULT_SHEET_PAGE_FORMAT), ImageFormat.Png);
                bmp.Dispose();
            }

            //调用压缩工具进行打包
            //可使用 -email 直接邮寄, bandzip帮助文档 https://www.bandisoft.com/bandizip/help/parameter/
            worker.ReportProgress(85, "正在压缩..");
            var zipProcess = Process.Start("Bandizip.exe", string.Format("c -y \"{0}\" \"{1}\"",
                Path.Combine(fullPath, ApplicationConstant.SHARE_ZIP_NAME),
                Path.Combine(fullPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME)));

            //等待压缩完成
            zipProcess.WaitForExit();

            if (mExportBgWorker.CancellationPending)
            {
                ClearExportFiles(worker, fullPath);
                return;
            }

            //压缩后删除临时文件夹
            worker.ReportProgress(95, "正在清理临时文件...");
            FileUtil.DeleteDirWithName(fullPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME);

            e.Result = Path.Combine(fullPath, ApplicationConstant.SHARE_ZIP_NAME);
            worker.ReportProgress(100, "导出成功");
        }

        /// <summary>
        /// 清理中止任务产生的临时文件
        /// </summary>
        /// <param name="sheetDirPath"></param>
        private void ClearExportFiles(BackgroundWorker worker, string sheetDirPath)
        {
            worker.ReportProgress(90, "正在清理文件...");
            if (Directory.Exists(Path.Combine(sheetDirPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME)))
            {
                FileUtil.DeleteDirWithName(sheetDirPath, ApplicationConstant.SHARE_TEMP_FOLDER_NAME);
            }
            FileUtil.DeleteFile(Path.Combine(sheetDirPath, ApplicationConstant.SHARE_ZIP_NAME));
            worker.ReportProgress(100, "任务中止");
        }

        /// <summary>
        /// 报告导出分享进度
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ReportExportForShareProgress(object sender, ProgressChangedEventArgs e)
        {
            SetProgress(e.ProgressPercentage, e.UserState as string);
        }

        /// <summary>
        /// 导出分享完成事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ExportForShareComplate(object sender, RunWorkerCompletedEventArgs e)
        {
            if (!string.IsNullOrEmpty((string)e.Result))
            {
                //完成后打开目标文件
                FileUtil.OpenAndChooseFile(e.Result.ToString());
                IsWorking = false;
            }
        }
        #endregion

        /// <summary>
        /// 设置进度和文本
        /// </summary>
        /// <param name="progress"></param>
        /// <param name="message"></param>
        private void SetProgress(int? progress, string message)
        {
            if (null != progress)
            {
                Progress = progress.GetValueOrDefault();
            }
            ProgressText = message;
        }

        /// <summary>
        /// 重命名乐谱命令
        /// </summary>
        private async void OnUpdateSheetName()
        {
            try
            {
                await _SheetClient.UpdateNameAsync(Id, Name);
                WindowUtil.ShowBubbleInfo("名称已更改");
            }
            catch (Exception ex)
            {
                WindowUtil.ShowBubbleError(string.Format("重命名失败: {0}", ex.Message));
            }
        }
    }
}
