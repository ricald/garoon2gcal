namespace Garoon2GCal.Application
{
    /// <summary>
    /// 同期1サイクルの実行結果。
    /// </summary>
    public class SyncReport
    {
        /// <summary>新規登録した件数</summary>
        public int CreatedCount { get; set; }

        /// <summary>更新した件数</summary>
        public int UpdatedCount { get; set; }

        /// <summary>削除した件数</summary>
        public int DeletedCount { get; set; }

        /// <summary>変更がなかった件数</summary>
        public int UnchangedCount { get; set; }

        /// <summary>失敗した件数</summary>
        public int FailedCount { get; set; }
    }
}
