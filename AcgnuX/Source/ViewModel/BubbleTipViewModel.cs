using AcgnuX.Source.Bussiness.Constants;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 气泡提示显示项 (由展示器接收消息后自建)
    /// </summary>
    public class BubbleTipViewModel : ObservableObject
    {
        //警示级别
        public AlertLevel AlertLevel { get; set; }
        //文本
        public string Text { get; set; }
        //是否展示
        private bool isShow;
        public bool IsShow { get => isShow; set => SetProperty(ref isShow, value); }
        //到期时间 (展示器定时检查, 到期后淡出移除)
        public DateTime ExpireTime { get; set; }
        //淡出动画结束
        public Action AnimationEndAction { get; set; }
    }

    /// <summary>
    /// 气泡提示消息 (轻量数据, 发送方只传数据, 展示器自建显示项)
    /// </summary>
    public record BubbleTipMessage(string Text, AlertLevel AlertLevel)
    {
        //展示时长
        public TimeSpan Duration { get; init; } = TimeSpan.FromSeconds(2);
    }
}
