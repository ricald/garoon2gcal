namespace Garoon2GCal.Domain
{
    /// <summary>
    /// Google カレンダー側に存在する「このツールが同期した予定」1件を表すモデル。
    /// </summary>
    public class SyncedEvent
    {
        /// <summary>Google カレンダー上のイベントID</summary>
        public string GoogleEventId { get; set; }

        /// <summary>同期元 Garoon 予定のキー(ScheduleEvent.Key と同じ形式)</summary>
        public string GaroonKey { get; set; }

        /// <summary>同期した時点の Garoon 側最終更新日時</summary>
        public string GaroonUpdatedAt { get; set; }
    }
}
