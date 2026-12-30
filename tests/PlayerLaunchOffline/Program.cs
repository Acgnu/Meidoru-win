using System.Diagnostics;
using SharedLib.Utils;

var directory = Path.Combine(Path.GetTempPath(), "Meidoru player checks", Guid.NewGuid().ToString("N"), "\u64ad\u653e\u5668");
Directory.CreateDirectory(directory);
try
{
    Expect<InvalidOperationException>(() => SheetPlayUtil.CreatePlayerStartInfo(100, 1, false));
    Expect<InvalidOperationException>(() => SheetPlayUtil.CreatePlayerStartInfo(100, 1, false, " "));
    Expect<FileNotFoundException>(() => SheetPlayUtil.CreatePlayerStartInfo(100, 1, false, directory));

    // A placeholder verifies path validation without ever launching a player.
    File.WriteAllBytes(Path.Combine(directory, "SheetPlayer.exe"), []);
    const string gateway = " http://sheet.lan:4633/path/?name=a b&value=1 ";
    var first = SheetPlayUtil.CreatePlayerStartInfo(100, 1, false, directory, gateway);
    Assert(first.FileName == Path.Combine(directory, "SheetPlayer.exe"), "Executable path");
    Assert(first.WorkingDirectory == directory, "Player working directory");
    Assert(!first.UseShellExecute, "Structured argument invocation");
    Assert(first.ArgumentList.SequenceEqual(new[] { "--ypid", "100", "--gateway=" + gateway }), "v1 ID and unmodified gateway arguments");
    Assert(first.WindowStyle == ProcessWindowStyle.Normal, "Visible launch");
    var repeated = SheetPlayUtil.CreatePlayerStartInfo(100, 1, false, directory, gateway);
    Assert(repeated.ArgumentList.SequenceEqual(first.ArgumentList), "Repeated IDs are forwarded unchanged");
    var next = SheetPlayUtil.CreatePlayerStartInfo(120313, 1, true, directory, gateway);
    Assert(next.ArgumentList.SequenceEqual(new[] { "--ypid", "120313", "--gateway=" + gateway }), "Changed ID includes gateway");
    Assert(next.WindowStyle == ProcessWindowStyle.Hidden, "Existing hidden launch option");
    foreach (var value in new string?[] { null, "", "http://sheet.lan:4633/", "https://sheet.lan:4633" })
    {
        var info = SheetPlayUtil.CreatePlayerStartInfo(100, 1, false, directory, value);
        Assert(info.ArgumentList.Last() == "--gateway=" + value, "Gateway is always included unchanged");
    }

    var v2 = SheetPlayUtil.CreatePlayerStartInfo(456, 2, false, directory, gateway);
    Assert(v2.FileName == Path.Combine(Environment.CurrentDirectory, "Assets", "exe", "77player.exe"), "v2 executable unchanged");
    Assert(v2.Arguments == "file=http://www.fucktan8.com/open_yp.php?ypid=456&uid=999999999", "v2 arguments unchanged");
    Assert(v2.ArgumentList.Count == 0 && v2.WorkingDirectory == "", "v2 invocation defaults unchanged");
    Assert(v2.WindowStyle == ProcessWindowStyle.Normal, "v2 visible launch unchanged");
    Assert(SheetPlayUtil.CreatePlayerStartInfo(456, 2, true).WindowStyle == ProcessWindowStyle.Hidden, "v2 hidden launch unchanged");
    Expect<Exception>(() => SheetPlayUtil.CreatePlayerStartInfo(100, 3, false));

    Console.WriteLine("PASS: v1 configuration, paths, IDs, unconditional unmodified gateway and repeated requests; v2 invocation unchanged.");
    Console.WriteLine("No player process or network request was started.");
}
finally
{
    File.Delete(Path.Combine(directory, "SheetPlayer.exe"));
    Directory.Delete(directory);
    Directory.Delete(Path.GetDirectoryName(directory)!);
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Expect<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}
