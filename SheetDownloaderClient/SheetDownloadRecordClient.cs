using System.Net.Http;
using System.Text;
using SharedLib.Utils;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 乐谱下载历史记录客户端 (后端 Go 服务, 见 api.md)
    /// 服务地址通过地址提供者实时获取, 修改配置后下一次请求立即生效
    /// </summary>
    public class SheetDownloadRecordClient
    {
        private readonly SheetApiConnection _connection;

        /// <summary>
        /// 创建客户端
        /// </summary>
        /// <param name="serverUrlProvider">服务地址提供者, 每次请求时调用以获取最新配置, 返回空表示未配置</param>
        public SheetDownloadRecordClient(Func<string> serverUrlProvider = null)
        {
            _connection = new SheetApiConnection(serverUrlProvider);
        }

        /// <summary>
        /// 查询下载历史记录 (GET /api/records)
        /// </summary>
        /// <param name="codes">结果码过滤, 逗号分隔; 为空查询全部</param>
        /// <returns>历史记录列表及总数</returns>
        public async Task<SheetDownloadRecordListData> FindAsync(List<int> codes, CancellationToken cancellationToken = default)
        {
            var url = BuildRecordsUrl(codes);
            return await _connection.SendAsync<SheetDownloadRecordListData>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);
        }

        /// <summary>
        /// 批量删除下载历史记录 (DELETE /api/records), 仅删除数据库记录, 不影响已下载的乐谱文件
        /// </summary>
        /// <param name="ids">记录 id 列表</param>
        /// <returns>删除结果 (deleted/count/affected)</returns>
        public async Task<SheetDeleteRecordsResult> DeleteByIdsAsync(List<long> ids, CancellationToken cancellationToken = default)
        {
            if (DataUtil.IsEmptyCollection(ids))
            {
                return new SheetDeleteRecordsResult { Deleted = new List<long>(), Count = 0, Affected = 0 };
            }
            var url = _connection.GetBaseUrl() + "/api/records?ypids=" + string.Join(",", ids);
            return await _connection.SendAsync<SheetDeleteRecordsResult>(new HttpRequestMessage(HttpMethod.Delete, url), cancellationToken);
        }

        /// <summary>
        /// 拼接 /api/records 查询 URL
        /// </summary>
        private string BuildRecordsUrl(List<int> codes)
        {
            var sb = new StringBuilder(_connection.GetBaseUrl()).Append("/api/records");
            var args = new List<string>();
            if (!DataUtil.IsEmptyCollection(codes))
            {
                args.Add("codes=" + string.Join(",", codes));
            }
            args.Add("limit=100");
            args.Add("offset=0");
            sb.Append('?').Append(string.Join('&', args));
            return sb.ToString();
        }
    }
}
