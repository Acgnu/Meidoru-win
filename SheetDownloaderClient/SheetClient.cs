using System.Net.Http;
using System.Net.Http.Json;
using System.Text;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 乐谱库下载服务客户端 (后端 Go 服务, 见 api.md)
    /// 服务地址通过地址提供者实时获取, 修改配置后下一次请求立即生效
    /// 业务失败(包络 code != 0)统一抛出 InvalidOperationException, 携带后端 msg
    /// </summary>
    public class SheetClient
    {
        private readonly SheetApiConnection _connection;

        /// <summary>
        /// 创建客户端
        /// </summary>
        /// <param name="serverUrlProvider">服务地址提供者, 每次请求时调用以获取最新配置, 返回空表示未配置</param>
        /// <param name="httpClient">可选 HTTP 客户端，用于自定义传输或离线检查</param>
        public SheetClient(Func<string> serverUrlProvider = null, HttpClient? httpClient = null)
        {
            _connection = new SheetApiConnection(serverUrlProvider, httpClient);
        }

        /// <summary>
        /// 查询已下载乐谱列表 (GET /api/music)
        /// </summary>
        /// <param name="query">查询意图, 可通过 SheetSearchQuery.Parse 从用户输入解析</param>
        /// <returns>乐谱列表及总数</returns>
        public async Task<SheetMusicListData> FindAsync(SheetSearchQuery query, CancellationToken cancellationToken = default)
        {
            query ??= new SheetSearchQuery();
            var url = BuildMusicUrl(query);
            return await _connection.SendAsync<SheetMusicListData>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        }

        /// <summary>
        /// 按 ypid 查询乐谱基础信息 (GET /api/music/info)
        /// </summary>
        /// <param name="id">乐谱 ypid</param>
        /// <returns>乐谱信息(含 origin_data 原始数据)</returns>
        public async Task<Tan8Sheet> FindByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/music/info?ypid=" + id;
            return await _connection.SendAsync<Tan8Sheet>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        }

        /// <summary>
        /// 收藏 / 取消收藏乐谱 (PUT /api/music/star)
        /// </summary>
        /// <param name="id">乐谱 ypid</param>
        /// <param name="star">目标收藏状态: true=收藏, false=取消</param>
        public async Task UpdateStarAsync(int id, bool star, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/music/star";
            var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetStarRequest { Ypid = id, Star = star }, options: SheetApiConnection.JsonOptions)
            };
            await _connection.SendAsync<SheetStarResult>(request, cancellationToken);
        }

        /// <summary>
        /// 查询乐谱播放文件类型 (GET /api/replay?ypid=)
        /// 后端按优先级判定: play.ypa2 / play.ypdx / play.mp3 / none
        /// </summary>
        /// <param name="id">乐谱 ypid</param>
        /// <returns>播放器类型与版本(sheetPlayer/77player/musicPlayer/none)</returns>
        public async Task<SheetReplayData> GetReplayAsync(int id, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/replay?ypid=" + id;
            return await _connection.SendAsync<SheetReplayData>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        }

        /// <summary>
        /// 仅根据 replay 判断：77player 的 version=2/3 转换一次，失败时回退到已有播放入口。
        /// </summary>
        public async Task<SheetReplayData> GetReplayForPlaybackAsync(int id, CancellationToken cancellationToken = default)
        {
            var replay = await GetReplayAsync(id, cancellationToken);
            var needsConversion = replay.Replay == "77player" && replay.Version is 2 or 3;
            if (needsConversion)
            {
                var fallback = ((replay.Replay == "musicPlayer" && !string.IsNullOrWhiteSpace(replay.PlayFile))
                    || (replay.Replay == "77player" && replay.Version == 2))
                    ? replay : null;
                try
                {
                    await ConvertAsync(id, cancellationToken);
                    var convertedReplay = await GetReplayAsync(id, cancellationToken);
                    if (convertedReplay == null
                        || !(convertedReplay.Replay == "sheetPlayer"
                            || (convertedReplay.Replay == "77player" && convertedReplay.Version is 1 or 2)
                            || (convertedReplay.Replay == "musicPlayer" && !string.IsNullOrWhiteSpace(convertedReplay.PlayFile))))
                    {
                        throw new InvalidOperationException("转换后仍无可播放文件，本次播放已结束");
                    }
                    return convertedReplay;
                }
                catch (Exception ex) when (fallback != null && !cancellationToken.IsCancellationRequested
                    && (ex is InvalidOperationException or HttpRequestException or System.Text.Json.JsonException or OperationCanceledException))
                {
                    return fallback;
                }
            }
            return replay;
        }

        /// <summary>
        /// 同步请求服务端转换播放文件，不自动重试。
        /// </summary>
        public async Task<SheetConvertResult> ConvertAsync(int id, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/music/convert";
            using var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetConvertRequest { Ypid = id }, options: SheetApiConnection.JsonOptions)
            };
            return await _connection.SendAsync<SheetConvertResult>(request, cancellationToken);
        }

        /// <summary>
        /// 下载播放文件原始字节 (playfile 为接口返回的相对路径, 例如 /api/resource/123777/play.mp3)
        /// </summary>
        /// <param name="playFile">接口返回的播放文件相对路径</param>
        public async Task<byte[]> DownloadPlayFileAsync(string playFile, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + playFile;
            return await _connection.DownloadBytesAsync(url, cancellationToken);
        }

        /// <summary>
        /// 修改乐谱名称 (PUT /api/music/name)
        /// </summary>
        /// <param name="id">乐谱 ypid</param>
        /// <param name="name">新名称, 不能为空</param>
        public async Task UpdateNameAsync(int id, string name, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("乐谱名称不能为空");
            }
            var url = _connection.GetBaseUrl() + "/api/music/name";
            var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetNameRequest { Ypid = id, YpName = name }, options: SheetApiConnection.JsonOptions)
            };
            await _connection.SendAsync<Tan8Sheet>(request, cancellationToken);
        }

        /// <summary>
        /// 删除已下载乐谱 (DELETE /api/music), 后端同时删除数据库记录与磁盘乐谱目录
        /// </summary>
        /// <param name="id">乐谱 ypid</param>
        public async Task DeleteByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/music?ypid=" + id;
            await _connection.SendAsync<Tan8Sheet>(new HttpRequestMessage(HttpMethod.Delete, url), cancellationToken);
        }

        /// <summary>
        /// 拼接 /api/music 查询 URL
        /// </summary>
        private string BuildMusicUrl(SheetSearchQuery query)
        {
            var sb = new StringBuilder(_connection.GetBaseUrl()).Append("/api/music");
            var args = new List<string>();
            if (!string.IsNullOrEmpty(query.Keyword))
            {
                args.Add("keyword=" + Uri.EscapeDataString(query.Keyword));
            }
            if (!string.IsNullOrEmpty(query.SearchType))
            {
                args.Add("searchType=" + query.SearchType);
            }
            if (query.Star.HasValue)
            {
                args.Add("star=" + (query.Star.Value ? "true" : "false"));
            }
            if (!string.IsNullOrEmpty(query.OrderBy))
            {
                args.Add("orderBy=" + query.OrderBy);
            }
            args.Add("limit=" + query.Limit);
            args.Add("offset=" + query.Offset);
            if (args.Count > 0)
            {
                sb.Append('?').Append(string.Join('&', args));
            }
            return sb.ToString();
        }
    }
}
