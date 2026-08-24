using AcgnuX.Source.ViewModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace AcgnuX.Controls
{
    /// <summary>
    /// BubbleTip.xaml 的交互逻辑
    /// </summary>
    public partial class BubbleTip : UserControl
    {
        public bool IsShow
        {
            get { return (bool)GetValue(IsShowProperty); }
            set { SetValue(IsShowProperty, value); }
        }

        public static readonly DependencyProperty IsShowProperty =
             DependencyProperty.Register(
                 nameof(IsShow),
                 typeof(bool),
                 typeof(BubbleTip),
                 new PropertyMetadata(false, OnIsShowPropertyChange));

        public BubbleTip()
        {
            InitializeComponent();
        }

        private static void OnIsShowPropertyChange(DependencyObject obj, DependencyPropertyChangedEventArgs args)
        {
            var bubbleTip = obj as BubbleTip;
            var isShow = (bool)args.NewValue;
            if (isShow)
            {
                bubbleTip.Visibility = Visibility.Visible;
                //独立动画实例, 避免共享资源导致 Completed 事件累积
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(100));
                bubbleTip.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            }
            else
            {
                var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
                fadeOut.Completed += (sender, e) =>
                {
                    bubbleTip.Visibility = Visibility.Collapsed;
                    if (bubbleTip.DataContext is BubbleTipViewModel vm)
                    {
                        vm.AnimationEndAction?.Invoke();
                    }
                };
                bubbleTip.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            }
        }
    }
}
