namespace Garoon2GCal.Infrastructure
{
    /// <summary>
    /// config.json の内容。
    /// </summary>
    public class AppConfig
    {
        /// <summary>Garoon の URL(例: https://server/cgi-bin/cbgrn/grn.cgi)</summary>
        public string GaroonBaseUrl { get; set; }

        /// <summary>Garoon のログイン名</summary>
        public string GaroonUserName { get; set; }

        /// <summary>Garoon のパスワード</summary>
        public string GaroonPassword { get; set; }

        /// <summary>Google OAuth クライアントID</summary>
        public string GoogleClientId { get; set; }

        /// <summary>Google OAuth クライアントシークレット</summary>
        public string GoogleClientSecret { get; set; }

        /// <summary>同期先カレンダーID("primary" = 自分のメインカレンダー)</summary>
        public string GoogleCalendarId { get; set; }

        /// <summary>同期範囲(今日から前後この日数)</summary>
        public int SyncRangeDays { get; set; }

        /// <summary>
        /// true: 同期範囲の外に出た同期済み予定も削除する(旧ツールと同じ動き)
        /// false: 範囲外の予定には触れない=過去の予定が残り続ける(既定)
        /// </summary>
        public bool DeleteOutsideRange { get; set; }

        /// <summary>ログ出力フォルダ(空文字にするとファイル出力なし=標準出力のみ)</summary>
        public string LogDirectory { get; set; }
    }
}
