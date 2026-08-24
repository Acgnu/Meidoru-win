using System.Windows;

namespace AcgnuX.WindowX.Dialog
{
    /// <summary>
    /// 添加乐谱平台曲谱窗口
    /// </summary>
    public partial class AddSinglePianoScoreDialog : BaseDialog
    {
        #region binding
        //乐谱ID (支持逗号分隔多个)
        public string Ypid { get; set; }
        //乐谱名称
        public string SheetName { get; set; }
        #endregion

        public AddSinglePianoScoreDialog()
        {
            InitializeComponent();
            DataContext = this;
        }

        /// <summary>
        /// 点击确定事件
        /// </summary>
        private void OnConfirmClick(object sender, RoutedEventArgs e)
        {
            AnimateClose((s, a) => DialogResult = true);
        }
    }
}
