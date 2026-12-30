using System.Net;
using System.Text;
using System.Text.Json;
using AcgnuX.SheetDownloader;

const string none = """{"code":0,"data":{"replay":"none","version":-1}}""";
const string v1 = """{"code":0,"data":{"replay":"77player","version":1,"playfile":"/api/resource/124114/play.ypa2"}}""";
const string v2 = """{"code":0,"data":{"replay":"77player","version":2,"playfile":"/api/resource/124114/play.ypdx"}}""";
const string v3 = """{"code":0,"data":{"replay":"77player","version":3,"playfile":"/api/resource/124114/play.ypn1"}}""";
const string mp3 = """{"code":0,"data":{"replay":"musicPlayer","version":-1,"playfile":"/api/resource/124114/play.mp3"}}""";
const string converted = """{"code":0,"data":{"ypid":124114,"ver":3,"version":1,"playfile":"/api/resource/124114/play.ypa2"}}""";
var passed = 0;

foreach (var version in new[] { -1, 0, 1, 2, 3, 99 })
{
    var sheetPlayer = JsonSerializer.Serialize(new { code = 0, data = new { replay = "sheetPlayer", version } });
    await Check($"sheetPlayer version={version} bypasses conversion", [sheetPlayer], "sheetPlayer", version);
    await Check($"Conversion selects sheetPlayer version={version}", [v3, converted, sheetPlayer], "sheetPlayer", version);
}

await Check("Legacy Flash is returned for the UI to show the removal error", [v1], "77player", 1);
await Check("MP3 plays directly", [mp3], "musicPlayer", -1);
await Check("none remains unchanged", [none], "none", -1);
await Check("Unknown version does not convert", ["""{"code":0,"data":{"replay":"77player","version":4}}"""], "77player", 4);
await Check("musicPlayer does not convert even if version=2",
    ["""{"code":0,"data":{"replay":"musicPlayer","version":2,"playfile":"/api/resource/124114/play.mp3"}}"""], "musicPlayer", 2);
await Check("version=3 converts once", [v3, converted, v1], "77player", 1);
await Check("Second replay can select v2", [v3, converted, v2], "77player", 2);
await Check("Second replay can select MP3", [v3, converted, mp3], "musicPlayer", -1);
await Check("version=3 reported success without output stops", [v3, converted, none], error: "转换后仍无可播放文件");
await Check("version=3 business failure stops before another replay",
    [v3, """{"code":1,"msg":"missing conversion key","data":null}"""], error: "missing conversion key");
await Check("Malformed conversion response stops", [v3, "invalid JSON"], error: "");
await Check("Initial replay failure does not convert",
    ["""{"code":1,"msg":"replay unavailable","data":null}"""], error: "replay unavailable");
await Check("Second replay failure does not convert again",
    [v3, converted, """{"code":1,"msg":"second replay failed","data":null}"""], error: "second replay failed");
await Check("version=2 converts once", [v2, converted, v1], "77player", 1);
await Check("version=2 business failure falls back to YPDX",
    [v2, """{"code":1,"msg":"conversion failed"}"""], "77player", 2);
await Check("version=2 transport failure falls back to YPDX", [v2, converted], "77player", 2, failAt: 1);
await Check("version=2 no output falls back to YPDX", [v2, converted, none], "77player", 2);
await Check("Empty second replay falls back to YPDX", [v2, converted, """{"code":0,"data":null}"""], "77player", 2);
await Check("Unusable second MP3 falls back to YPDX",
    [v2, converted, """{"code":0,"data":{"replay":"musicPlayer","version":-1}}"""], "77player", 2);
await Check("version=2 second replay failure falls back to YPDX", [v2, converted, v1], "77player", 2, failAt: 2);
await Check("Second replay version=2 does not convert again", [v2, converted, v2], "77player", 2);
await Check("Second replay version=3 does not convert again", [v3, converted, v3], error: "转换后仍无可播放文件");
await Check("Conversion transport failure is not retried", [v3, converted], error: "transport failure", failAt: 1);
await Check("Second replay transport failure is not retried", [v3, converted, v1], error: "transport failure", failAt: 2);
await Check("A new click may try conversion again", [v3, converted, v1], "77player", 1);
Console.WriteLine($"All {passed} offline replay conversion checks passed. No network or player was used.");

async Task Check(string name, string[] responses, string? replay = null, int? version = null, string? error = null, int? failAt = null)
{
    using var handler = new ScriptedHandler(responses, failAt);
    using var http = new HttpClient(handler);
    var client = new SheetClient(() => "http://offline.invalid", http);
    Exception? failure = null;
    SheetReplayData? result = null;
    try { result = await client.GetReplayForPlaybackAsync(124114); }
    catch (Exception ex) { failure = ex; }
    if (error is null)
    {
        Assert(failure is null, $"{name}: {failure}");
        Assert(result?.Replay == replay && result.Version == version, $"{name}: wrong replay result");
        if (replay == "77player" && version == 1)
            Assert(result!.PlayFile.EndsWith("play.ypa2"), $"{name}: playfile mapping");
        if (replay == "musicPlayer")
            Assert(result!.PlayFile == "/api/resource/124114/play.mp3", $"{name}: MP3 resource path");
    }
    else
    {
        Assert(failure is not null && failure.Message.Contains(error), $"{name}: wrong error: {failure}");
    }
    Assert(handler.Requests.Count == responses.Length, $"{name}: unexpected number of requests");
    Assert(handler.Requests[0] == "GET /api/replay?ypid=124114", $"{name}: initial query");
    if (responses.Length > 1)
        Assert(handler.Requests[1] == "PUT /api/music/convert", $"{name}: conversion method/path");
    if (responses.Length > 2)
        Assert(handler.Requests[2] == "GET /api/replay?ypid=124114", $"{name}: second query");
    passed++;
    Console.WriteLine($"PASS: {name}");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class ScriptedHandler(string[] responses, int? failAt) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = Requests.Count;
        Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
        if (index >= responses.Length) throw new InvalidOperationException("Unexpected extra request");
        if (request.Method == HttpMethod.Put)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (json.RootElement.GetProperty("ypid").GetInt32() != 124114)
                throw new InvalidOperationException("Wrong conversion ID");
        }
        if (index == failAt) throw new HttpRequestException("transport failure");
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responses[index], Encoding.UTF8, "application/json")
        };
    }
}
