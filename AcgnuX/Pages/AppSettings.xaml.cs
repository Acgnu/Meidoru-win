using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Source.Utils;
using AcgnuX.Source.ViewModel;
using Microsoft.Extensions.DependencyInjection;
using SharedLib.Utils;
using System.Windows;

namespace AcgnuX.Pages
{
    /// <summary>
    /// Settings.xaml 的交互逻辑
    /// </summary>
    public partial class AppSettings
    {
        public SettingsViewModel ViewModel { get; }

        public AppSettings()
        {
            InitializeComponent();
            ViewModel = App.Current.Services.GetService<SettingsViewModel>();
            DataContext = ViewModel;
        }

        private void OnChoosePlayerFolder(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var path = WindowUtil.OpenFolderDialogForPath(null);
            if (!string.IsNullOrEmpty(path))
            {
                ViewModel.SheetPlayerDirectory = path;
            }
        }

        /// <summary>
        /// 选择数据库文件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnChooseDbFile(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var path = WindowUtil.OpenFileDialogForPath("C:\\", "SQLite数据库文件|*.db");
            if (!string.IsNullOrEmpty(path))
            {
                ViewModel.DbFilePath = path;
                var initSQL = XamlUtil.GetApplicationResourceAsString(@"Assets\data\" + ApplicationConstant.DB_INIT_FILE);
                SQLite.SetDbFilePath(path, initSQL);
            }
        }

        /// <summary>
        /// 选择文件夹
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnChooseFolder(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var path = WindowUtil.OpenFolderDialogForPath(null);
            if (!string.IsNullOrEmpty(path))
            {
                ViewModel.PianoScorePath = path;
            }
        }

        /// <summary>
        /// 选择文件夹
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OnChooseSkinFolder(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var path = WindowUtil.OpenFolderDialogForPath(null);
            if (!string.IsNullOrEmpty(path))
            {
                ViewModel.SkinFolderPath = path;
            }
        }
    }
}
