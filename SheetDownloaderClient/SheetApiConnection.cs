using System.Net.Http;
using System.Text.Json;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 下载服务 HTTP 连接基础: 服务地址实时获取 + 统一包络解析
    /// </summary>
    internal class SheetApiConnection
    {
        // 未配置服务地址时的提示
        private const string SERVER_URL_NOT_CONFIGURED = "尚未配置下载服务地址, 请先在设置页填写";

        private readonly HttpClient _httpClient;
        private readonly Func<string> _serverUrlProvider;

        // 后端字段为小写 snake_case, 反序列化时统一转换
        internal static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            PropertyNameCaseInsensitive = true
        };

        internal SheetApiConnection(Func<string> serverUrlProvider = null, HttpClient? httpClient = null)
        {
            _serverUrlProvider = serverUrlProvider ?? (() => null);
            //下载耗时较长(如批量/大文件), 超时放宽到 10 分钟
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        }

        /// <summary>
        /// 获取当前配置的服务地址, 未配置时抛出提示
        /// </summary>
        internal string GetBaseUrl()
        {
            var serverUrl = _serverUrlProvider();
            if (string.IsNullOrWhiteSpace(serverUrl))
            {
                throw new InvalidOperationException(SERVER_URL_NOT_CONFIGURED);
            }
            return serverUrl.TrimEnd('/');
        }

        /// <summary>
        /// 发送请求并解析统一包络, code != 0 时抛异常
        /// </summary>
        internal async Task<TData> SendAsync<TData>(HttpRequestMessage request, CancellationToken cancellationToken = default)
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var envelope = JsonSerializer.Deserialize<SheetApiEnvelope<TData>>(json, JsonOptions);
            if (envelope == null)
            {
                throw new InvalidOperationException("下载服务无响应");
            }
            if (envelope.Code != 0)
            {
                throw new InvalidOperationException(string.IsNullOrEmpty(envelope.Msg) ? "请求失败" : envelope.Msg);
            }
            return envelope.Data;
        }

        /// <summary>
        /// 下载原始文件字节 (如 play.mp3), 不做包络解析, 返回文件内容
        /// </summary>
        internal async Task<byte[]> DownloadBytesAsync(string url, CancellationToken cancellationToken = default)
        {
            return await _httpClient.GetByteArrayAsync(url, cancellationToken);
        }
    }
}
