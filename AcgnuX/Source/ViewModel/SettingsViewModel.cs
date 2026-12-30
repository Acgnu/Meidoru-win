using AcgnuX.Properties;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 设置的视图模型
    /// </summary>
    public class SettingsViewModel : ObservableObject
    {
        public string SheetPlayerDirectory
        {
            get => Settings.Default.SheetPlayerDirectory;
            set => SetProperty(Settings.Default.SheetPlayerDirectory, value, Settings.Default, (s, v) => { s.SheetPlayerDirectory = v; s.Save(); });
        }

        /// <summary>
        /// 乐谱目录
        /// </summary>
        public string PianoScorePath
        {
            get => Settings.Default.Tan8HomeDir;
            set => SetProperty(Settings.Default.Tan8HomeDir, value, Settings.Default, (s, v) => { s.Tan8HomeDir = v; s.Save(); });
        }

        /// <summary>
        /// 数据库文件目录
        /// </summary>
        public string DbFilePath
        {
            get => Settings.Default.DBFilePath;
            set => SetProperty(Settings.Default.DBFilePath, value, Settings.Default, (s, v) => { s.DBFilePath = v; s.Save(); });
        }
        /// <summary>
        /// 皮肤目录
        /// </summary>
        public string SkinFolderPath
        {
            get => Settings.Default.SkinFolderPath;
            set => SetProperty(Settings.Default.SkinFolderPath, value, Settings.Default, (s, v) => { s.SkinFolderPath = v; s.Save(); });
        }
        /// <summary>
        /// 乐谱下载服务地址
        /// </summary>
        public string SheetDownloaderServer
        {
            get => Settings.Default.SheetDownloaderServer;
            set => SetProperty(Settings.Default.SheetDownloaderServer, value, Settings.Default, (s, v) => { s.SheetDownloaderServer = v; s.Save(); });
        }
    }
}
