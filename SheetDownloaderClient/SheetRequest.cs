using SharedLib.Utils;
using System.Text.Json.Serialization;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 乐谱查询意图, 客户端解析用户输入后生成, 与后端 GET /api/music 参数一一对应
    /// </summary>
    public class SheetSearchQuery
    {
        // 搜索关键字(已去除前缀)
        public string Keyword { get; set; }
        // 名称搜索类型: EXACTLY / PRE / SUF; 不填则默认模糊匹配
        public string SearchType { get; set; }
        // 收藏过滤: true=只查已收藏, false=只查未收藏; null=不过滤
        public bool? Star { get; set; }
        // 排序: ypid=按 ypid 降序, star=收藏置顶; 不填=DB 自然序 (默认 star 收藏置顶)
        public string OrderBy { get; set; } = "star";
        // 分页大小
        public int Limit { get; set; } = 100;
        // 偏移量
        public int Offset { get; set; } = 0;

        /// <summary>
        /// 解析用户输入的搜索关键字, 支持前缀用法:
        ///   f: 完整名称/ID 精确匹配 (纯数字时同时匹配 ypid)
        ///   s: 以关键字开头
        ///   e: 以关键字结尾
        ///   r: 原始条件 (下载服务不支持任意 SQL, 仅识别 star=/ypid= 简单形式, 其余忽略)
        ///   无前缀: 默认名称模糊匹配; 纯数字按 ID 精确匹配 (与旧版行为一致)
        /// </summary>
        /// <param name="rawKeyword">用户原始输入</param>
        /// <param name="limit">分页大小</param>
        /// <param name="offset">偏移量</param>
        /// <returns></returns>
        public static SheetSearchQuery Parse(string rawKeyword, int limit = 100, int offset = 0)
        {
            var query = new SheetSearchQuery { Limit = limit, Offset = offset };
            if (string.IsNullOrEmpty(rawKeyword)) return query;

            // 前缀解析 (复刻旧版逻辑: 长度>2 且包含 ':' 时才拆分)
            string prefix = null;
            string keyword = rawKeyword;
            if (rawKeyword.Length > 2)
            {
                var parts = rawKeyword.Split(':');
                if (parts.Length > 1
                    && (parts[0] == "f" || parts[0] == "s" || parts[0] == "e" || parts[0] == "r"))
                {
                    prefix = parts[0];
                    keyword = parts[1];
                }
            }

            switch (prefix)
            {
                case "f":
                    // 完整名称/ID 精确匹配
                    query.Keyword = keyword;
                    query.SearchType = "EXACTLY";
                    break;
                case "s":
                    // 以关键字开头
                    query.Keyword = keyword;
                    query.SearchType = "PRE";
                    break;
                case "e":
                    // 以关键字结尾
                    query.Keyword = keyword;
                    query.SearchType = "SUF";
                    break;
                case "r":
                    // 原始条件: 下载服务无法表达任意 SQL, 仅识别常见简单形式
                    if (keyword.StartsWith("star=", StringComparison.OrdinalIgnoreCase))
                    {
                        var starVal = keyword.Substring("star=".Length);
                        if (starVal == "1") query.Star = true;
                        else if (starVal == "0") query.Star = false;
                    }
                    else if (keyword.StartsWith("ypid=", StringComparison.OrdinalIgnoreCase)
                        && DataUtil.IsNum(keyword.Substring("ypid=".Length)))
                    {
                        query.Keyword = keyword.Substring("ypid=".Length);
                        query.SearchType = "EXACTLY";
                    }
                    // 其余任意条件忽略(当作全量查询)
                    break;
                default:
                    // 无前缀: 默认名称模糊; 纯数字按 ID 精确匹配
                    query.Keyword = rawKeyword;
                    if (DataUtil.IsNum(rawKeyword))
                    {
                        query.SearchType = "EXACTLY";
                    }
                    break;
            }
            return query;
        }
    }

    /// <summary>
    /// PUT /api/music/convert 请求体 { ypid }
    /// </summary>
    public class SheetConvertRequest
    {
        public int Ypid { get; set; }
    }

    /// <summary>
    /// PUT /api/music/name 请求体 { ypid, ypName }
    /// </summary>
    public class SheetNameRequest
    {
        [JsonPropertyName("ypid")]
        public int Ypid { get; set; }
        [JsonPropertyName("ypName")]
        public string YpName { get; set; }
    }

    /// <summary>
    /// PUT /api/music/star 请求体 { ypid, star }
    /// </summary>
    public class SheetStarRequest
    {
        [JsonPropertyName("ypid")]
        public int Ypid { get; set; }
        [JsonPropertyName("star")]
        public bool Star { get; set; }
    }

    /// <summary>
    /// PUT /api/downloads 请求体 { ypids, ypName }
    /// </summary>
    public class SheetAddDownloadsRequest
    {
        [JsonPropertyName("ypids")]
        public List<int> Ypids { get; set; }
        [JsonPropertyName("ypName")]
        public string YpName { get; set; }
    }

    /// <summary>
    /// PUT /api/auto_download 请求体 { auto_download }
    /// </summary>
    public class SheetAutoDownloadRequest
    {
        [JsonPropertyName("auto_download")]
        public bool AutoDownload { get; set; }
    }

    /// <summary>
    /// PUT /api/next_ypid 请求体 { next_ypid }
    /// </summary>
    public class SheetNextYpidRequest
    {
        [JsonPropertyName("next_ypid")]
        public long NextYpid { get; set; }
    }
}
