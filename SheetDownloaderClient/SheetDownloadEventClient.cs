using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// SSE 事件类型
    /// </summary>
    public enum SheetSseEventType
    {
        /// <summary>全量快照(连接建立时推送)</summary>
        Snapshot,
        /// <summary>增量更新(变动的任务)</summary>
        Update,
        /// <summary>移除(被移除/过期的任务)</summary>
        Remove
    }

    /// <summary>
    /// SSE 事件参数
    /// </summary>
    public class SheetSseEventArgs
    {
        public SheetSseEventType Type { get; set; }
        // snapshot / update 的任务列表
        public List<SheetDownloadTask> Tasks { get; set; }
        // remove 的 ypid 列表
        public List<long> RemovedYpids { get; set; }
    }

    /// <summary>
    /// 乐谱下载进度事件客户端 (SSE, GET /api/events)
    /// 后台线程解析事件并回调, 断线自动指数退避重连, 重连后服务端会重新推送全量快照
    /// </summary>
    public class SheetDownloadEventClient
    {
        private readonly Func<string> _serverUrlProvider;
        private CancellationTokenSource _cts;
        private Task _listenTask;
        private readonly object _lock = new object();

        /// <summary>
        /// 事件回调 (后台线程触发, 订阅方需自行 marshal 到 UI 线程)
        /// </summary>
        public event Action<SheetSseEventArgs> EventReceived;

        /// <summary>
        /// 创建事件客户端
        /// </summary>
        /// <param name="serverUrlProvider">服务地址提供者, 每次(重连)时调用获取最新配置, 返回空表示未配置</param>
        public SheetDownloadEventClient(Func<string> serverUrlProvider = null)
        {
            _serverUrlProvider = serverUrlProvider ?? (() => null);
        }

        /// <summary>
        /// 开始监听 (重复调用无副作用)
        /// </summary>
        public void Start()
        {
            lock (_lock)
            {
                if (_listenTask != null && !_listenTask.IsCompleted) return;
                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _listenTask = Task.Run(() => ListenLoopAsync(token));
            }
        }

        /// <summary>
        /// 停止监听
        /// </summary>
        public void Stop()
        {
            lock (_lock)
            {
                try { _cts?.Cancel(); } catch { }
                _cts = null;
            }
        }

        /// <summary>
        /// 监听循环: 连接 -> 按行解析 SSE 帧 -> 断线退避重连
        /// </summary>
        private async Task ListenLoopAsync(CancellationToken ct)
        {
            var backoff = TimeSpan.FromSeconds(1);
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    var url = GetBaseUrl() + "/api/events";
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                    response.EnsureSuccessStatusCode();
                    using var stream = await response.Content.ReadAsStreamAsync(ct);
                    using var reader = new StreamReader(stream);

                    //连接成功, 重置退避
                    backoff = TimeSpan.FromSeconds(1);

                    //按行解析 SSE 帧 (event:/data:, 空行分隔)
                    string eventType = null;
                    var dataBuilder = new StringBuilder();
                    string line;
                    while ((line = await reader.ReadLineAsync(ct)) != null)
                    {
                        if (string.IsNullOrEmpty(line))
                        {
                            //空行 = 帧结束
                            if (eventType != null)
                            {
                                DispatchFrame(eventType, dataBuilder.ToString());
                            }
                            eventType = null;
                            dataBuilder.Clear();
                            continue;
                        }
                        if (line.StartsWith("event:"))
                        {
                            eventType = line.Substring("event:".Length).Trim();
                        }
                        else if (line.StartsWith("data:"))
                        {
                            //data 可能多行, 按规范逐行追加
                            dataBuilder.AppendLine(line.Substring("data:".Length).TrimStart());
                        }
                    }
                    //服务端正常断开(流结束), 走退避重连
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    //连接失败 / 读取异常, 退避重连
                }

                if (ct.IsCancellationRequested) break;
                try
                {
                    await Task.Delay(backoff, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                //指数退避, 上限30秒
                backoff = TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 2, 30000));
            }
        }

        /// <summary>
        /// 解析并派发一帧事件
        /// </summary>
        private void DispatchFrame(string eventType, string data)
        {
            var args = new SheetSseEventArgs();
            switch (eventType)
            {
                case "snapshot":
                    args.Type = SheetSseEventType.Snapshot;
                    args.Tasks = DeserializeTasks(data);
                    break;
                case "update":
                    args.Type = SheetSseEventType.Update;
                    args.Tasks = DeserializeTasks(data);
                    break;
                case "remove":
                    args.Type = SheetSseEventType.Remove;
                    args.RemovedYpids = DeserializeRemovedYpids(data);
                    break;
                default:
                    //忽略未知事件类型
                    return;
            }
            EventReceived?.Invoke(args);
        }

        private static List<SheetDownloadTask> DeserializeTasks(string data)
        {
            if (string.IsNullOrWhiteSpace(data)) return new List<SheetDownloadTask>();
            try
            {
                return JsonSerializer.Deserialize<List<SheetDownloadTask>>(data, SheetApiConnection.JsonOptions)
                    ?? new List<SheetDownloadTask>();
            }
            catch (JsonException)
            {
                return new List<SheetDownloadTask>();
            }
        }

        private static List<long> DeserializeRemovedYpids(string data)
        {
            if (string.IsNullOrWhiteSpace(data)) return new List<long>();
            try
            {
                return JsonSerializer.Deserialize<List<long>>(data, SheetApiConnection.JsonOptions)
                    ?? new List<long>();
            }
            catch (JsonException)
            {
                return new List<long>();
            }
        }

        private string GetBaseUrl()
        {
            var serverUrl = _serverUrlProvider();
            if (string.IsNullOrWhiteSpace(serverUrl))
            {
                throw new InvalidOperationException("尚未配置下载服务地址, 请先在设置页填写");
            }
            return serverUrl.TrimEnd('/');
        }
    }
}
