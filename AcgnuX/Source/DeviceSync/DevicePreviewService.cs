using AcgnuX.Source.Bussiness.Constants;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace AcgnuX.Source.DeviceSync;

public sealed class DevicePreviewService(IDeviceFileService files)
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _cacheLocks = new(StringComparer.OrdinalIgnoreCase);

    public async Task ClearCacheAsync(CancellationToken token)
    {
        await Task.Run(() =>
        {
            Directory.CreateDirectory(DevicePath.CacheDirectory);
            foreach (var entry in Directory.EnumerateFileSystemEntries(DevicePath.CacheDirectory))
            {
                token.ThrowIfCancellationRequested();
                if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
                else File.Delete(entry);
            }
        }, token).ConfigureAwait(false);
    }

    public async Task<string> GetLocalCopyAsync(DeviceLocation location, DeviceFile file, CancellationToken token)
    {
        var path = DevicePath.CachePath(location, file);
        var gate = _cacheLocks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (File.Exists(path)) return path;
            await files.DownloadAsync(location, file, path, token).ConfigureAwait(false);
            return path;
        }
        finally { gate.Release(); }
    }

    public string? TryGetCachedCopy(DeviceLocation location, DeviceFile file)
    {
        var path = DevicePath.CachePath(location, file);
        return File.Exists(path) ? path : null;
    }

    public Task CopyCachedToAsync(DeviceLocation location, DeviceFile file, string localPath,
        CancellationToken token)
    {
        var cached = TryGetCachedCopy(location, file)
            ?? throw new FileNotFoundException("预览缓存不存在，请重新读取设备文件。");
        return Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var directory = Path.GetDirectoryName(Path.GetFullPath(localPath))!;
            Directory.CreateDirectory(directory);
            File.Copy(cached, Path.GetFullPath(localPath), overwrite: true);
        }, token);
    }

    public async Task<byte[]?> GetThumbnailAsync(string localPath, SyncContentType type, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (type != SyncContentType.VIDEO)
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                if (type == SyncContentType.AUDIO)
                {
                    using var audio = TagLib.File.Create(localPath);
                    return audio.Tag.Pictures.FirstOrDefault()?.Data.Data;
                }
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 128;
                image.UriSource = new Uri(localPath);
                image.EndInit();
                image.Freeze();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                return stream.ToArray();
            }, token).ConfigureAwait(false);
        }

        // Use installed Windows thumbnail handlers, without installing software on the phone.
        var completion = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            IShellItemImageFactory? factory = null;
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                token.ThrowIfCancellationRequested();
                var id = typeof(IShellItemImageFactory).GUID;
                Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(localPath, IntPtr.Zero, ref id, out factory));
                Marshal.ThrowExceptionForHR(factory.GetImage(new NativeSize { Width = 128, Height = 128 }, 0x08, out bitmap));
                using var image = System.Drawing.Image.FromHbitmap(bitmap);
                using var stream = new MemoryStream();
                image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                completion.TrySetResult(stream.ToArray());
            }
            catch (Exception ex) { completion.TrySetException(ex); }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (factory != null) Marshal.FinalReleaseComObject(factory);
            }
        }) { IsBackground = true, Name = "Device video thumbnail" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return await completion.Task.WaitAsync(TimeSpan.FromSeconds(15), token).ConfigureAwait(false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Width; public int Height; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid id,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}
