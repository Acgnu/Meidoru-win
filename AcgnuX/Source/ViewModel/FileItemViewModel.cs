using AcgnuX.Source.Bussiness.Constants;
using AcgnuX.Source.DeviceSync;
using AcgnuX.Source.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Windows.Input;

namespace AcgnuX.Source.ViewModel;

public class FileItemViewModel : ObservableObject
{
    public string Name { get; set; } = "";
    public SyncContentType ContentType;
    private ByteArray? _previewImg;
    public ByteArray? PreviewImg
    {
        get => _previewImg;
        set { if (SetProperty(ref _previewImg, value)) OnPropertyChanged(nameof(PreviewImgType)); }
    }
    public int PreviewImgType => PreviewImg?.Data?.Length > 0 ? 0 : (int)ContentType;
    public string? Conflict { get; init; }
    public string ToolTipText => Conflict == null ? Name : $"{Name}\n{Conflict}";
    public DeviceLocation? Location { get; init; }
    public DeviceFile? Metadata { get; init; }
    public string PcFolder { get; init; } = "";
    public FileItemsListViewModel FileItemsListViewModel { get; set; } = null!;
    public DeviceSyncViewModel DeviceSyncViewModel { get; set; } = null!;
    public ICommand ItemLeftClickCommand { get; }
    public ICommand ItemRightClickCommand { get; }
    public ICommand ItemDeleteKeyCommand { get; }

    public FileItemViewModel()
    {
        ItemLeftClickCommand = new AsyncRelayCommand(() => DeviceSyncViewModel?.OpenFileAsync(this) ?? Task.CompletedTask);
        ItemRightClickCommand = new RelayCommand(() =>
        {
            if (DeviceSyncViewModel?.CanEditFiles == true) FileItemsListViewModel.FileItems.Remove(this);
        });
        ItemDeleteKeyCommand = new AsyncRelayCommand(() => DeviceSyncViewModel?.DeleteFileAsync(this) ?? Task.CompletedTask);
    }
}
