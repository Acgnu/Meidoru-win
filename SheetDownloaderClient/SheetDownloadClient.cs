using System.Net.Http;
using System.Net.Http.Json;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 乐谱下载任务与配置客户端 (后端 Go 服务, 见 api.md)
    /// 服务地址通过地址提供者实时获取, 修改配置后下一次请求立即生效
    /// </summary>
    public class SheetDownloadClient
    {
        private readonly SheetApiConnection _connection;

        /// <summary>
        /// 创建客户端
        /// </summary>
        /// <param name="serverUrlProvider">服务地址提供者, 每次请求时调用以获取最新配置, 返回空表示未配置</param>
        public SheetDownloadClient(Func<string> serverUrlProvider = null)
        {
            _connection = new SheetApiConnection(serverUrlProvider);
        }

        /// <summary>
        /// 添加批量下载任务 (PUT /api/downloads)
        /// </summary>
        /// <param name="ypids">乐谱ID列表</param>
        /// <param name="ypName">乐谱名称, 仅当 ypids 为单个值时生效</param>
        /// <returns>添加结果 (added/count/skipped)</returns>
        public async Task<SheetAddDownloadsResult> AddDownloadsAsync(List<int> ypids, string ypName = null, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/downloads";
            var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetAddDownloadsRequest { Ypids = ypids, YpName = ypName }, options: SheetApiConnection.JsonOptions)
            };
            return await _connection.SendAsync<SheetAddDownloadsResult>(request, cancellationToken);
        }

        /// <summary>
        /// 修改自动下载起点 (PUT /api/next_ypid)
        /// </summary>
        /// <param name="nextYpid">自动下载起点 ypid (非负整数)</param>
        /// <returns>修改后的 next_ypid</returns>
        public async Task<SheetNextYpidResult> SetNextYpidAsync(long nextYpid, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/next_ypid";
            var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetNextYpidRequest { NextYpid = nextYpid }, options: SheetApiConnection.JsonOptions)
            };
            return await _connection.SendAsync<SheetNextYpidResult>(request, cancellationToken);
        }

        /// <summary>
        /// 查询系统配置 (GET /api/config)
        /// </summary>
        /// <returns>系统配置(含 auto_download / next_ypid 只读展示)</returns>
        public async Task<SheetConfig> GetConfigAsync(CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/config";
            return await _connection.SendAsync<SheetConfig>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        }

        /// <summary>
        /// 修改自动下载开关 (PUT /api/auto_download)
        /// </summary>
        /// <param name="autoDownload">true=开启, false=关闭</param>
        /// <returns>修改后的开关状态与当前 next_ypid</returns>
        public async Task<SheetAutoDownloadResult> SetAutoDownloadAsync(bool autoDownload, CancellationToken cancellationToken = default)
        {
            var url = _connection.GetBaseUrl() + "/api/auto_download";
            var request = new HttpRequestMessage(HttpMethod.Put, url)
            {
                Content = JsonContent.Create(new SheetAutoDownloadRequest { AutoDownload = autoDownload }, options: SheetApiConnection.JsonOptions)
            };
            return await _connection.SendAsync<SheetAutoDownloadResult>(request, cancellationToken);
        }
    }
}
