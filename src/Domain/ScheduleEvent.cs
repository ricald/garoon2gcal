namespace Garoon2GCal.Domain
{
    /// <summary>
    /// Garoon から取得した予定1件を表すモデル(連携先サービスに依存しない形)。
    /// </summary>
    public class ScheduleEvent
    {
        /// <summary>Garoon のイベントID</summary>
        public string GaroonEventId { get; set; }

        /// <summary>繰り返し予定の回ごとのID(繰り返しでない場合は null)</summary>
        public string RepeatId { get; set; }

        /// <summary>予定メニュー(「会議」「外出」など)</summary>
        public string EventMenu { get; set; }

        /// <summary>タイトル</summary>
        public string Subject { get; set; }

        /// <summary>メモ</summary>
        public string Description { get; set; }

        /// <summary>終日予定かどうか</summary>
        public bool IsAllDay { get; set; }

        /// <summary>開始日時(例: 2026-06-12T10:00:00+09:00)</summary>
        public string StartDateTime { get; set; }

        /// <summary>開始日時のタイムゾーン(例: Asia/Tokyo)</summary>
        public string StartTimeZone { get; set; }

        /// <summary>終了日時</summary>
        public string EndDateTime { get; set; }

        /// <summary>終了日時のタイムゾーン</summary>
        public string EndTimeZone { get; set; }

        /// <summary>Garoon 側の最終更新日時(変更検知に使う)</summary>
        public string UpdatedAt { get; set; }

        /// <summary>新規/更新/削除の突き合わせに使う一意キー</summary>
        public string Key
        {
            get { return this.GaroonEventId + ":" + (this.RepeatId ?? string.Empty); }
        }

        /// <summary>Google カレンダーに表示するタイトル(予定メニューがあれば「メニュー:タイトル」)</summary>
        public string DisplaySummary
        {
            get
            {
                if (string.IsNullOrEmpty(this.EventMenu))
                {
                    return this.Subject;
                }

                return this.EventMenu + ":" + this.Subject;
            }
        }
    }
}
