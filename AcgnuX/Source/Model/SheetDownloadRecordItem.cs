namespace AcgnuX.Source.Model
{
    /// <summary>
    /// 曲谱下载记录
    /// </summary>
    public class SheetDownloadRecordItem
    {
        //记录id (后端为 int64 时间戳, 超出 int32 范围)
        public long Id { get; set; }
        //下载的乐谱id
        public int Ypid { get; set; }
        //乐谱名称
        public string Name { get; set; }
        //记录时间
        public string Create_time { get; set; }
        //下载结果
        public string Result { get; set; }
    }
}
