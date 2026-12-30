using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AcgnuX.SheetDownloader
{
    /// <summary>
    /// 乐谱数据对象(对应后端 /api/music 的 MusicRow)
    /// </summary>
    public class Tan8Sheet
    {
        // 对应乐谱平台的乐谱id
        public int Ypid { get; set; }
        // 乐谱名称
        public string Name { get; set; }
        // 是否收藏: 1=已收藏, 0=未收藏
        public int Star { get; set; }
        // 乐谱页数
        public int YpCount { get; set; }
        // 版本 1, 2, 3
        public int Ver { get; set; }
        // 封面图相对URL(不包含域名, 例如 /img/1, 由客户端拼接乐谱服务地址得到完整URL)
        public string CoverImgUrl { get; set; }
        // 原始数据(下载时保存的源站返回原文, 仅 GET /api/music/info 返回)
        public string OriginData { get; set; }
    }

    /// <summary>
    /// 后端统一响应包络 { code, msg, data }
    /// code = 0 成功; code = 1 业务失败(HTTP 仍为 200)
    /// </summary>
    public class SheetApiEnvelope<T>
    {
        public int Code { get; set; }
        public string Msg { get; set; }
        public T Data { get; set; }
    }

    /// <summary>
    /// GET /api/replay 响应 data (查询乐谱播放文件类型)
    /// replay: sheetPlayer / 77player / musicPlayer / none
    /// 77player 的 version: 1=旧 Flash, 2=旧 Exe, 3=无旧播放器；sheetPlayer 不按版本分流。
    /// </summary>
    public class SheetReplayData
    {
        // 播放器类型: sheetPlayer / 77player / musicPlayer / none
        public string Replay { get; set; }
        // 旧播放器版本仅在 Replay 为 77player 时参与分流。
        public int Version { get; set; }
        // 播放文件相对URL(不包含域名, 例如 /api/resource/123777/play.mp3, 由客户端拼接乐谱服务地址得到完整URL)
        // 字段名连写为 playfile, 与 SnakeCaseLower 策略转换出的 play_file 不一致, 需显式指定原始字段名
        [JsonPropertyName("playfile")]
        public string PlayFile { get; set; }
    }

    /// <summary>
    /// PUT /api/music/convert 响应 data；Ver 保持 3，Version 为生成文件的播放版本。
    /// </summary>
    public class SheetConvertResult
    {
        public int Ypid { get; set; }
        public int Ver { get; set; }
        public int Version { get; set; }
        [JsonPropertyName("playfile")]
        public string PlayFile { get; set; } = "";
    }

    /// <summary>
    /// GET /api/music 列表响应 data
    /// </summary>
    public class SheetMusicListData
    {
        public List<Tan8Sheet> Music { get; set; }
        public int Total { get; set; }
        public int Limit { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>
    /// PUT /api/music/star 响应 data { ypid, star }
    /// </summary>
    public class SheetStarResult
    {
        public int Ypid { get; set; }
        public bool Star { get; set; }
    }

    /// <summary>
    /// 下载历史记录 (GET /api/records 的 DownloadRecord)
    /// </summary>
    public class SheetDownloadRecord
    {
        // 记录id: 后端为 int64 时间戳主键, 超出 int32 范围
        public long Id { get; set; }
        public int Ypid { get; set; }
        public string Name { get; set; }
        public int Code { get; set; }
        public string Result { get; set; }
        public string CreateTime { get; set; }
        public int IsAuto { get; set; }
    }

    /// <summary>
    /// PUT /api/next_ypid 响应 data { next_ypid }
    /// </summary>
    public class SheetNextYpidResult
    {
        public long NextYpid { get; set; }
    }

    /// <summary>
    /// DELETE /api/records 响应 data { deleted, count, affected }
    /// </summary>
    public class SheetDeleteRecordsResult
    {
        public List<long> Deleted { get; set; }
        public int Count { get; set; }
        public int Affected { get; set; }
    }

    /// <summary>
    /// GET /api/records 响应 data
    /// </summary>
    public class SheetDownloadRecordListData
    {
        public List<SheetDownloadRecord> Records { get; set; }
        public int Total { get; set; }
        [JsonPropertyName("orderBy")]
        public string OrderBy { get; set; }
        public int Limit { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>
    /// 系统配置 (GET /api/config, PUT /api/config)
    /// </summary>
    public class SheetConfig
    {
        public string SqlitePath { get; set; }
        public string SheetPath { get; set; }
        public int MaxQueue { get; set; }
        public int SpeedLimit { get; set; }
        // 自动下载开关 (只读查询, 修改用 PUT /api/auto_download)
        public bool AutoDownload { get; set; }
        // 自动下载起点 ypid (只读查询, 修改用 PUT /api/next_ypid)
        public long NextYpid { get; set; }
        public bool UseProxy { get; set; }
        public string ProxyAddr { get; set; }
        public string LogPath { get; set; }
    }

    /// <summary>
    /// PUT /api/auto_download 响应 data { auto_download, next_ypid }
    /// </summary>
    public class SheetAutoDownloadResult
    {
        public bool AutoDownload { get; set; }
        public long NextYpid { get; set; }
    }

    /// <summary>
    /// PUT /api/downloads 响应 data { added, count, skipped } (单下载与批量统一)
    /// </summary>
    public class SheetAddDownloadsResult
    {
        public List<int> Added { get; set; }
        public int Count { get; set; }
        public List<int> Skipped { get; set; }
    }

    /// <summary>
    /// 活动下载任务 (GET /api/events 与 GET /api/downloads 的 TaskView)
    /// </summary>
    public class SheetDownloadTask
    {
        public long Ypid { get; set; }
        public string Name { get; set; }
        // pending / downloading / cancelled / completed / error / deleted
        public string Status { get; set; }
        // 下载进度 0-100
        public int Progress { get; set; }
        // 已下载字节数 (预留, 当前恒为 0)
        public long Downloaded { get; set; }
        // 总字节数 (预留, 当前恒为 0)
        public long Total { get; set; }
        // 当前阶段描述
        public string Message { get; set; }
        // 最终结果码 (终态有意义)
        public int ResultCode { get; set; }
        // 最终结果描述
        public string ResultMsg { get; set; }
        // 错误信息 (失败时可能非空)
        public string Error { get; set; }
        // 任务创建时间 (Unix 秒)
        public long CreatedAt { get; set; }
        // 进入终态时间 (Unix 秒)
        public long FinishedAt { get; set; }
    }
}
