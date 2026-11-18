using AcgnuX;
using AcgnuX.Controls.AnimatedScrollViewer;
using AcgnuX.Pages;
using AcgnuX.Source.ViewModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new App();
        // Exit from Startup before App.OnStartup continues into user data setup and the main window.
        app.Startup += (_, _) => Environment.Exit(RunChecks());
        app.Run();
    }

    private static int RunChecks()
    {
        try
        {
            var page = new SheetReponsitory();
            page.ViewModel.PropertyChanged += (_, e) =>
            {
                // Fail before LoadMore reaches the service if a reset unexpectedly triggers pagination.
                if (e.PropertyName == nameof(SheetReponsitoryViewModel.IsLoadingMore) && page.ViewModel.IsLoadingMore)
                {
                    throw new InvalidOperationException("An unexpected pagination request was triggered.");
                }
            };
            ReplaceItems(page, 60);
            page.Measure(new Size(900, 600));
            page.Arrange(new Rect(0, 0, 900, 600));
            Settle(page);

            var list = (ListBox)page.FindName("SheetListBox");
            var viewer = (AnimatedScrollViewer)list.Template.FindName("PART_AnimatedScrollViewer", list);
            Assert(viewer.ScrollableHeight > 1000, "Test list must have several scrollable pages.");

            viewer.TargetVerticalOffset = 800;
            Settle(page);
            Assert(viewer.VerticalOffset > 500, "Initial list must actually scroll.");
            ReplaceItems(page, 20);
            Settle(page);
            AssertAtTop(viewer);
            Pass("Replacing several loaded pages resets all vertical scroll state.");

            viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
            {
                RoutedEvent = Mouse.PreviewMouseWheelEvent
            });
            Settle(page);
            AssertNear(40, viewer.TargetVerticalOffset, "Wheel target after reset");
            AssertNear(40, viewer.VerticalOffset, "Wheel offset after reset");
            Pass("The next wheel movement starts at the top, not the previous search offset.");

            viewer.TargetVerticalOffset = 400;
            Settle(page);
            var previousOffset = viewer.VerticalOffset;
            AddItems(page, 20);
            Settle(page);
            AssertNear(previousOffset, viewer.VerticalOffset, "Offset after appending a page");
            Pass("Appending the next page preserves the reading position.");

            viewer.TargetVerticalOffset = 900;
            Settle(page, 100);
            Assert(viewer.VerticalOffset > 0, "Animation must have started before replacing results.");
            Assert(viewer.VerticalOffset < viewer.TargetVerticalOffset, "Animation must still be running.");
            ReplaceItems(page, 20);
            Settle(page);
            AssertAtTop(viewer);
            Pass("Replacing results during an active animation cancels the old movement.");

            viewer.TargetVerticalOffset = 400;
            Settle(page);
            ReplaceItems(page, 0);
            Settle(page);
            AssertAtTop(viewer);
            ReplaceItems(page, 20);
            Settle(page);
            AssertAtTop(viewer);
            Pass("Empty results and the following search both leave the list at the top.");

            viewer.TargetVerticalOffset = 400;
            Settle(page);
            ReplaceItems(page, 1);
            Settle(page);
            AssertAtTop(viewer);
            Pass("A result set shorter than the viewport resets without triggering pagination.");

            ReplaceItems(page, 60);
            Settle(page);
            viewer.TargetVerticalOffset = 800;
            Settle(page);
            ReplaceItems(page, 20);
            ReplaceItems(page, 40);
            Settle(page);
            AssertAtTop(viewer);
            Pass("Back-to-back resets before layout settle at the top.");

            viewer.TargetVerticalOffset = 400;
            Settle(page);
            previousOffset = viewer.VerticalOffset;
            page.ViewModel.ListData.RemoveAt(page.ViewModel.ListData.Count - 1);
            Settle(page);
            AssertNear(previousOffset, viewer.VerticalOffset, "Offset after removing a trailing item");
            Pass("Removing an item does not reset the list.");

            Console.WriteLine("All 8 scroll regression checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void ReplaceItems(SheetReponsitory page, int count)
    {
        page.ViewModel.ListData.Clear();
        AddItems(page, count);
        page.ViewModel.IsEmpty = count == 0;
    }

    private static void AddItems(SheetReponsitory page, int count)
    {
        for (var i = 0; i < count; i++)
        {
            page.ViewModel.ListData.Add(new SheetItemViewModel
            {
                Id = page.ViewModel.ListData.Count,
                Name = $"Test sheet {page.ViewModel.ListData.Count}",
                YpCount = 1
            });
        }
    }

    private static void Settle(FrameworkElement root, int milliseconds = 650)
    {
        root.UpdateLayout();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            root.UpdateLayout();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        root.UpdateLayout();
    }

    private static void AssertAtTop(AnimatedScrollViewer viewer)
    {
        AssertNear(0, viewer.TargetVerticalOffset, "Target offset");
        AssertNear(0, viewer.VerticalScrollOffset, "Animation offset");
        AssertNear(0, viewer.VerticalOffset, "Actual offset");
        var scrollBar = (System.Windows.Controls.Primitives.ScrollBar)viewer.Template.FindName("PART_AniVerticalScrollBar", viewer);
        AssertNear(0, scrollBar.Value, "Visible scroll bar value");
    }

    private static void AssertNear(double expected, double actual, string name)
    {
        Assert(Math.Abs(expected - actual) < 0.1, $"{name}: expected {expected}, got {actual}.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Pass(string message) => Console.WriteLine($"PASS: {message}");

}
