using AcgnuX.Source.ViewModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AcgnuX.Controls;

public partial class FileItemListControl : UserControl
{
    private readonly HashSet<FileItemViewModel> _attempted = [];
    private CancellationTokenSource? _previewSequenceCancellation;
    private FileItemsListViewModel? _items;
    private bool _isLoadingPreviews;

    public FileItemListControl()
    {
        InitializeComponent();
        Loaded += (_, _) => StartPreviewLoading();
        DataContextChanged += (_, _) => StartPreviewLoading();
    }

    private void StartPreviewLoading()
    {
        if (!IsLoaded || DataContext is not FileItemsListViewModel items) return;
        if (!ReferenceEquals(_items, items))
        {
            if (_items != null) _items.FileItems.CollectionChanged -= OnFileItemsChanged;
            _items = items;
            _items.FileItems.CollectionChanged += OnFileItemsChanged;
        }
        _previewSequenceCancellation ??= new CancellationTokenSource();
        _ = LoadPreviewsSequentiallyAsync(_previewSequenceCancellation.Token);
    }

    private void OnFileItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        StartPreviewLoading();

    private async Task LoadPreviewsSequentiallyAsync(CancellationToken token)
    {
        if (_isLoadingPreviews || _items == null) return;
        _isLoadingPreviews = true;
        try
        {
            for (var index = 0; index < _items.FileItems.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var item = _items.FileItems[index];
                if (item.PreviewImg != null || item.DeviceSyncViewModel == null ||
                    item.ContentType == AcgnuX.Source.Bussiness.Constants.SyncContentType.OTHER ||
                    _attempted.Contains(item)) continue;

                while (item.DeviceSyncViewModel.HasActiveOperation)
                    await Task.Delay(350, token);

                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
                try
                {
                    await item.DeviceSyncViewModel.LoadPreviewAsync(item, cancellation.Token);
                    if (!cancellation.IsCancellationRequested && !item.DeviceSyncViewModel.HasActiveOperation)
                        _attempted.Add(item);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                }
                catch (Exception)
                {
                    // A missing decoder or inaccessible media file keeps the existing type icon.
                    _attempted.Add(item);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { _isLoadingPreviews = false; }
    }

    private void OnFileItemPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem container && VisualTreeHelper.GetChildrenCount(container) > 0 &&
            VisualTreeHelper.GetChild(container, 0) is Border border) border.Focus();
    }

    private void PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Leave wheel events to the page's original scroll viewer.
    }

    private void SubItemOnKeyDown(object sender, KeyEventArgs e)
    {
        // File commands remain bound to the focused border in the item template.
    }
}
