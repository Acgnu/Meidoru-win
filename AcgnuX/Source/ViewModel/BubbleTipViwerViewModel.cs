using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace AcgnuX.Source.ViewModel
{
    /// <summary>
    /// 气泡提示展示器ViewModel
    /// </summary>
    public class BubbleTipViwerViewModel : ObservableObject
    {
        public ObservableCollection<BubbleTipViewModel> Items { get; set; } = new ObservableCollection<BubbleTipViewModel>();

        //定时检查气泡是否到期 (统一调度, 避免每条消息一个异步任务)
        private readonly DispatcherTimer _timer;

        public BubbleTipViwerViewModel()
        {
            WeakReferenceMessenger.Default.Register<BubbleTipMessage>(this, OnTipMessage);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        /// <summary>
        /// 接收气泡消息, 自建显示项并淡入展示
        /// </summary>
        private void OnTipMessage(object receiver, BubbleTipMessage message)
        {
            var item = new BubbleTipViewModel
            {
                AlertLevel = message.AlertLevel,
                Text = message.Text,
                ExpireTime = DateTime.Now + message.Duration
            };
            Items.Add(item);
            item.IsShow = true; //触发淡入
        }

        /// <summary>
        /// 定时检查到期气泡, 触发淡出并在动画结束后移除
        /// </summary>
        private void OnTimerTick(object sender, EventArgs e)
        {
            foreach (var item in Items.Where(x => x.IsShow && x.ExpireTime <= DateTime.Now).ToList())
            {
                item.IsShow = false; //触发淡出动画
                item.AnimationEndAction = () => Items.Remove(item);
            }
        }
    }
}
