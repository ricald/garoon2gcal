namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Garoon2GCal.Application;
    using Garoon2GCal.Domain;

    /// <summary>
    /// Google Calendar API v3 を REST で直接呼び出すリポジトリ。
    ///
    /// このツールが作成した予定には extendedProperties.private に
    /// 目印(garoonSync=1)と Garoon のイベントID等を埋め込む。
    /// 取得時はこの目印で絞り込むため、ユーザーが手で入れた予定には触れない。
    /// </summary>
    public class GoogleCalendarRepository : ICalendarRepository
    {
        private const string SyncMarkerKey = "garoonSync";
        private const string SyncMarkerValue = "1";

        private readonly string eventsUrl;
        private readonly Dictionary<string, string> authHeaders;

        /// <summary>
        /// 接続に必要な情報を受け取る。
        /// </summary>
        /// <param name="calendarId">同期先カレンダーのID("primary" = メインカレンダー)</param>
        /// <param name="accessToken">Google API のアクセストークン</param>
        public GoogleCalendarRepository(string calendarId, string accessToken)
        {
            this.eventsUrl = "https://www.googleapis.com/calendar/v3/calendars/" + Uri.EscapeDataString(calendarId) + "/events";
            this.authHeaders = new Dictionary<string, string>();
            this.authHeaders.Add("Authorization", "Bearer " + accessToken);
        }

        /// <summary>
        /// 指定期間内にある「このツールが同期した予定」をすべて取得する。
        /// </summary>
        /// <param name="rangeStart">取得範囲の開始日時</param>
        /// <param name="rangeEnd">取得範囲の終了日時</param>
        /// <returns>同期済み予定の一覧</returns>
        public List<SyncedEvent> GetSyncedEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            return this.ListSyncedEvents(
                "&timeMin=" + Uri.EscapeDataString(FormatDateTime(rangeStart))
                + "&timeMax=" + Uri.EscapeDataString(FormatDateTime(rangeEnd)));
        }

        /// <summary>
        /// 期間を限定せず「このツールが同期した予定」をすべて取得する。
        /// (範囲外削除やクリーンアップで使う)
        /// </summary>
        /// <returns>同期済み予定の一覧</returns>
        public List<SyncedEvent> GetAllSyncedEvents()
        {
            return this.ListSyncedEvents(string.Empty);
        }

        /// <summary>
        /// Google カレンダーに予定を新規登録する。
        /// </summary>
        /// <param name="schedule">登録する Garoon の予定</param>
        public void Create(ScheduleEvent schedule)
        {
            WebApi.Request("POST", this.eventsUrl, this.authHeaders, Json.Serialize(BuildEventBody(schedule)), "application/json");
        }

        /// <summary>
        /// Google カレンダーの既存の予定を上書き更新する。
        /// </summary>
        /// <param name="googleEventId">更新する Google 側のイベントID</param>
        /// <param name="schedule">新しい内容となる Garoon の予定</param>
        public void Update(string googleEventId, ScheduleEvent schedule)
        {
            string url = this.eventsUrl + "/" + Uri.EscapeDataString(googleEventId);
            WebApi.Request("PUT", url, this.authHeaders, Json.Serialize(BuildEventBody(schedule)), "application/json");
        }

        /// <summary>
        /// Google カレンダーから予定を削除する。すでに存在しない場合も成功として扱う。
        /// </summary>
        /// <param name="googleEventId">削除する Google 側のイベントID</param>
        public void Delete(string googleEventId)
        {
            string url = this.eventsUrl + "/" + Uri.EscapeDataString(googleEventId);
            try
            {
                WebApi.Request("DELETE", url, this.authHeaders, null, null);
            }
            catch (WebApiException ex)
            {
                // すでに消えている(404/410)場合は削除済みとして扱う
                if (ex.StatusCode != 404 && ex.StatusCode != 410)
                {
                    throw;
                }
            }
        }

        /// <summary>
        /// 目印(garoonSync=1)が付いた予定を、続きがなくなるまで繰り返し取得する。
        /// </summary>
        /// <param name="timeRangeQuery">期間の絞り込み条件(URL の一部)。期間指定なしの場合は空文字</param>
        /// <returns>同期済み予定の一覧</returns>
        private List<SyncedEvent> ListSyncedEvents(string timeRangeQuery)
        {
            var results = new List<SyncedEvent>();
            string pageToken = null;

            do
            {
                string url = this.BuildListUrl(timeRangeQuery, pageToken);
                Dictionary<string, object> root = Json.AsObject(Json.Parse(WebApi.Request("GET", url, this.authHeaders, null, null)));

                foreach (object item in Json.GetArray(root, "items") ?? new object[0])
                {
                    results.Add(ToSyncedEvent(Json.AsObject(item)));
                }

                pageToken = Json.GetString(root, "nextPageToken");
            }
            while (pageToken != null);

            return results;
        }

        /// <summary>
        /// 予定一覧 API の URL(目印の絞り込み・期間・ページ指定付き)を組み立てる。
        /// </summary>
        /// <param name="timeRangeQuery">期間の絞り込み条件(URL の一部)</param>
        /// <param name="pageToken">2ページ目以降を取得するためのトークン。先頭ページは null</param>
        /// <returns>呼び出す URL</returns>
        private string BuildListUrl(string timeRangeQuery, string pageToken)
        {
            string url = this.eventsUrl
                + "?privateExtendedProperty=" + Uri.EscapeDataString(SyncMarkerKey + "=" + SyncMarkerValue)
                + timeRangeQuery
                + "&maxResults=2500&showDeleted=false";
            if (pageToken != null)
            {
                url += "&pageToken=" + Uri.EscapeDataString(pageToken);
            }

            return url;
        }

        /// <summary>
        /// Google の応答1件分を SyncedEvent に変換する。
        /// 予定に埋め込んだ Garoon のイベントID等を取り出してキーを復元する。
        /// </summary>
        /// <param name="eventObject">Google の予定1件分の解析済みデータ</param>
        /// <returns>変換した同期済み予定</returns>
        private static SyncedEvent ToSyncedEvent(Dictionary<string, object> eventObject)
        {
            Dictionary<string, object> privateProperties =
                Json.GetObject(Json.GetObject(eventObject, "extendedProperties"), "private");

            var synced = new SyncedEvent();
            synced.GoogleEventId = Json.GetString(eventObject, "id");
            synced.GaroonUpdatedAt = Json.GetString(privateProperties, "garoonUpdatedAt");

            string garoonEventId = Json.GetString(privateProperties, "garoonEventId");
            if (garoonEventId != null)
            {
                string repeatId = Json.GetString(privateProperties, "garoonRepeatId");
                synced.GaroonKey = garoonEventId + ":" + (repeatId ?? string.Empty);
            }

            return synced;
        }

        /// <summary>
        /// Google に送る予定データ(タイトル・日時・目印など)を組み立てる。
        /// </summary>
        /// <param name="schedule">元になる Garoon の予定</param>
        /// <returns>API に送る予定データ</returns>
        private static Dictionary<string, object> BuildEventBody(ScheduleEvent schedule)
        {
            var body = new Dictionary<string, object>();
            body.Add("summary", schedule.DisplaySummary);
            if (!string.IsNullOrEmpty(schedule.Description))
            {
                body.Add("description", schedule.Description);
            }

            body.Add("start", BuildEventTime(schedule.StartDateTime, schedule.StartTimeZone, schedule.IsAllDay, false));
            body.Add("end", BuildEventTime(schedule.EndDateTime, schedule.EndTimeZone, schedule.IsAllDay, true));
            body.Add("extendedProperties", BuildExtendedProperties(schedule));
            return body;
        }

        /// <summary>
        /// 予定に埋め込む目印(garoonSync=1 と Garoon のイベントID等)を組み立てる。
        /// この目印が、次回以降の同期の突き合わせとクリーンアップの判定に使われる。
        /// </summary>
        /// <param name="schedule">元になる Garoon の予定</param>
        /// <returns>extendedProperties に設定するデータ</returns>
        private static Dictionary<string, object> BuildExtendedProperties(ScheduleEvent schedule)
        {
            var privateProperties = new Dictionary<string, object>();
            privateProperties.Add(SyncMarkerKey, SyncMarkerValue);
            privateProperties.Add("garoonEventId", schedule.GaroonEventId);
            privateProperties.Add("garoonRepeatId", schedule.RepeatId ?? string.Empty);
            privateProperties.Add("garoonUpdatedAt", schedule.UpdatedAt ?? string.Empty);

            var extendedProperties = new Dictionary<string, object>();
            extendedProperties.Add("private", privateProperties);
            return extendedProperties;
        }

        /// <summary>
        /// 予定の開始/終了日時のデータを組み立てる。
        /// 終日予定は日付のみで指定する。Google の終了日は「その日の手前まで」を
        /// 意味するため、終了側は1日進める。
        /// </summary>
        /// <param name="dateTime">日時(例: 2026-06-12T10:00:00+09:00)</param>
        /// <param name="timeZone">タイムゾーン(例: Asia/Tokyo)</param>
        /// <param name="isAllDay">終日予定かどうか</param>
        /// <param name="isEnd">終了側の日時かどうか</param>
        /// <returns>API に送る日時データ</returns>
        private static Dictionary<string, object> BuildEventTime(string dateTime, string timeZone, bool isAllDay, bool isEnd)
        {
            var time = new Dictionary<string, object>();
            if (isAllDay)
            {
                DateTime date = DateTimeOffset.Parse(dateTime, CultureInfo.InvariantCulture).Date;
                if (isEnd)
                {
                    date = date.AddDays(1);
                }

                time.Add("date", date.ToString("yyyy-MM-dd"));
            }
            else
            {
                time.Add("dateTime", dateTime);
                if (!string.IsNullOrEmpty(timeZone))
                {
                    time.Add("timeZone", timeZone);
                }
            }

            return time;
        }

        /// <summary>
        /// 日時を Google API が受け付ける形式(例: 2026-06-12T00:00:00+09:00)にする。
        /// </summary>
        /// <param name="value">変換する日時</param>
        /// <returns>変換した文字列</returns>
        private static string FormatDateTime(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
        }
    }
}
