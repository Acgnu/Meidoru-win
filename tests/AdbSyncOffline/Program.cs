using AcgnuX.Source.DeviceSync;
using System.Text;

internal static class Program
{
    private static int _checks;

    private static async Task<int> Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "MeidoruAdbOffline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Equal("DCIM/Camera", DevicePath.NormalizeFolder(@"\\DCIM\Camera"));
            Throws<ArgumentException>(() => DevicePath.NormalizeFolder("DCIM/../Music"));
            Throws<ArgumentException>(() => DevicePath.NormalizeFolder("/"));
            Throws<ArgumentException>(() => DevicePath.NormalizeFolder("C:\\Music"));
            Throws<ArgumentException>(() => DevicePath.ValidateRoot("/data"));
            Equal("/storage/ABCD-1234", DevicePath.ValidateRoot("/storage/ABCD-1234"));
            Equal("'a'\"'\"'b;$(x)'", DevicePath.Quote("a'b;$(x)"));
            Throws<ArgumentException>(() => DevicePath.Quote("a\0b"));
            Throws<ArgumentException>(() => DevicePath.LocalFile(root, "../bad"));
            Assert(!DevicePath.IsWindowsName("CON.mp3"), "Windows reserved names");
            Assert(!DevicePath.IsWindowsName("trailing."), "Windows trailing dots");
            var location = new DeviceLocation("test-serial", "/sdcard", "Music");
            Throws<ArgumentException>(() => DevicePath.File(location, "../bad"));
            Equal("/sdcard/Music/a'b.mp3", DevicePath.File(location, "a'b.mp3"));

            var devices = AdbDeviceService.ParseDevices(
                "List of devices attached\r\none device product:p model:Pixel_8 transport_id:1\r\n" +
                "two unauthorized\r\nthree offline\r\n");
            Equal(3, devices.Count);
            Assert(devices[0].IsReady && !devices[1].IsReady && !devices[2].IsReady, "Device states");
            Equal("Pixel 8", devices[0].Model);
            var entries = AdbDeviceService.ParseFiles("hello world.mp3\0line\nname ' $.mp3\0");
            Equal(2, entries.Count);
            Equal("line\nname ' $.mp3", entries[1].Name);
            Throws<InvalidDataException>(() => AdbDeviceService.ParseFiles("broken"));
            Throws<InvalidDataException>(() => AdbDeviceService.ParseFiles("a\0a\0"));
            Throws<InvalidDataException>(() => AdbDeviceService.ParseFiles("../a\0"));
            Throws<InvalidDataException>(() => AdbDeviceService.ParseFiles("a/b\0"));
            Assert(DevicePath.CachePath(location, entries[0]) !=
                DevicePath.CachePath(location with { Serial = "other" }, entries[0]), "Cache keys include serial");
            Assert(DevicePath.CachePath(location, entries[0]).StartsWith(DevicePath.CacheDirectory,
                StringComparison.OrdinalIgnoreCase), "Preview cache uses the application subdirectory");

            var fake = new FakeRunner();
            var service = new AdbDeviceService(fake);
            fake.Handler = (_, _) => Task.FromResult(new AdbResult(0, "one.mp3\0", ""));
            Equal(1, (await service.GetFilesAsync(location, CancellationToken.None)).Count);
            Assert(fake.Calls[0][0] == "-s" && fake.Calls[0][1] == "test-serial", "Explicit serial");
            Assert(fake.Calls[0][^1].Contains("Path escapes selected storage"), "Directory containment guard");

            fake.Calls.Clear();
            fake.Handler = (_, _) => Task.FromResult(new AdbResult(1, "", "Permission denied"));
            await ThrowsAsync<IOException>(() => service.GetFilesAsync(location, CancellationToken.None));
            fake.Calls.Clear();
            var tricky = new DeviceFile("a ' ; $(x)\r\n.mp3");
            fake.Handler = (_, _) => Task.FromResult(new AdbResult(0, "", ""));
            await service.DeleteAsync(location, tricky, CancellationToken.None);
            var delete = fake.Calls[0][^1];
            Assert(delete.Contains("rm -f " + DevicePath.Quote(DevicePath.File(location, tricky.Name))),
                "Literal single-file delete");
            Assert(!delete.Contains("File changed since scan") && !delete.Contains("rm -r"),
                "Deletion does not reject a changed or missing file");

            fake.Calls.Clear();
            await service.RenameAsync(location, tricky, "renamed ' song.mp3", CancellationToken.None);
            var rename = fake.Calls[0][^1];
            Assert(rename.Contains("mv -n " + DevicePath.Quote(DevicePath.File(location, tricky.Name)) +
                " " + DevicePath.Quote(DevicePath.File(location, "renamed ' song.mp3"))), "Rename quotes both literal names");
            Assert(!rename.Contains("File changed since scan") && rename.Contains("Target already exists") &&
                rename.Contains("File was not renamed"), "Rename does not check scanned metadata");
            Assert(fake.Calls.All(c => c[0] == "-s" && c[1] == location.Serial), "Rename captures selected serial");
            fake.Calls.Clear();
            fake.Handler = (_, _) => Task.FromResult(new AdbResult(1, "", "Target already exists"));
            await ThrowsAsync<IOException>(() => service.RenameAsync(location, tricky, "existing.mp3", CancellationToken.None));
            Equal(1, fake.Calls.Count);
            fake.Handler = (_, _) => Task.FromResult(new AdbResult(0, "", ""));
            using (var renameCancellation = new CancellationTokenSource())
            {
                renameCancellation.Cancel();
                fake.Calls.Clear();
                await ThrowsAsync<OperationCanceledException>(() =>
                    service.RenameAsync(location, tricky, "new.mp3", renameCancellation.Token));
                Equal(0, fake.Calls.Count);
            }

            var source = Path.Combine(root, "source.txt");
            await File.WriteAllTextAsync(source, "hello", new UTF8Encoding(false));
            fake.Calls.Clear();
            await service.UploadAsync(location, "target ' name.txt", source, CancellationToken.None);
            var push = fake.Calls.Single(c => c.Length > 2 && c[2] == "push");
            Assert(push[^1].EndsWith(".part") && !push[^1].EndsWith("target ' name.txt"), "Upload targets a partial file");
            Assert(fake.Calls.Any(c => c[^1].Contains("mv -f ") && !c[^1].Contains("Target already exists")),
                "Upload commit allows replacing an existing target");

            var download = Path.Combine(root, "download.txt");
            fake.Handler = async (args, token) =>
            {
                if (args[2] == "pull") await File.WriteAllTextAsync(args[^1], "hello", new UTF8Encoding(false), token);
                return new AdbResult(0, "", "");
            };
            await service.DownloadAsync(location, new DeviceFile("source.txt"), download, CancellationToken.None);
            Equal("hello", await File.ReadAllTextAsync(download));
            Assert(!Directory.EnumerateFiles(root, "*.part").Any(), "Successful pull has no partial file");
            await service.DownloadAsync(location, new DeviceFile("source.txt"), download, CancellationToken.None);
            Equal("hello", await File.ReadAllTextAsync(download));

            var shortDownload = Path.Combine(root, "short.txt");
            await service.DownloadAsync(location, new DeviceFile("source.txt"), shortDownload, CancellationToken.None);
            Equal("hello", await File.ReadAllTextAsync(shortDownload));
            Assert(!Directory.EnumerateFiles(root, "*.part").Any(), "Changed metadata does not block a completed pull");
            var canceledDownload = Path.Combine(root, "canceled.txt");
            fake.Handler = async (args, _) =>
            {
                if (args[2] == "pull")
                {
                    await File.WriteAllTextAsync(args[^1], "partial");
                    throw new OperationCanceledException();
                }
                return new AdbResult(0, "", "");
            };
            await ThrowsAsync<OperationCanceledException>(() => service.DownloadAsync(location,
                new DeviceFile("source.txt"), canceledDownload, CancellationToken.None));
            Assert(!File.Exists(canceledDownload) && !Directory.EnumerateFiles(root, "*.part").Any(), "Canceled pull cleans only its partial");

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            fake.Calls.Clear();
            await ThrowsAsync<OperationCanceledException>(() => service.DeleteAsync(location, tricky, cancellation.Token));
            Equal(0, fake.Calls.Count);
            var active = 0;
            var maxActive = 0;
            fake.Handler = async (_, token) =>
            {
                var count = Interlocked.Increment(ref active);
                maxActive = Math.Max(maxActive, count);
                await Task.Delay(10, token);
                Interlocked.Decrement(ref active);
                return new AdbResult(0, "", "");
            };
            await Task.WhenAll(service.DeleteAsync(location, tricky, CancellationToken.None),
                service.DeleteAsync(location, tricky with { Name = "other" }, CancellationToken.None));
            Equal(1, maxActive);
            Assert(fake.Calls.All(c => !c.Contains("kill-server")), "Shared ADB server is never killed");
            Console.WriteLine($"PASS: {_checks} offline assertions. No ADB process or device was used.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            // Only this invocation's flat, generated scratch directory is removed.
            foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file);
            Directory.Delete(root);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }

    private static void Equal<T>(T expected, T actual) =>
        Assert(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}");

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { _checks++; return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }

    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { _checks++; return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }

    private sealed class FakeRunner : IAdbProcessRunner
    {
        public List<string[]> Calls { get; } = [];
        public Func<string[], CancellationToken, Task<AdbResult>> Handler { get; set; } =
            (_, _) => Task.FromResult(new AdbResult(0, "", ""));

        public Task<AdbResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken,
            TimeSpan? timeout = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var args = arguments.ToArray();
            Calls.Add(args);
            return Handler(args, cancellationToken);
        }
    }
}
