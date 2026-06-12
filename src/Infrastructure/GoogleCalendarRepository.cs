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

        public GoogleCalendarRepository(string calendarId, string accessToken)
        {
            this.eventsUrl = "https://www.googleapis.com/calendar/v3/calendars/" + Uri.EscapeDataString(calendarId) + "/events";
            this.authHeaders = new Dictionary<string, string>();
            this.authHeaders.Add("Authorization", "Bearer " + accessToken);
        }

        public List<SyncedEvent> GetSyncedEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            return this.ListSyncedEvents(
                "&timeMin=" + Uri.EscapeDataString(FormatDateTime(rangeStart))
                + "&timeMax=" + Uri.EscapeDataString(FormatDateTime(rangeEnd)));
        }

        public List<SyncedEvent> GetAllSyncedEvents()
        {
            return this.ListSyncedEvents(string.Empty);
        }

        private List<SyncedEvent> ListSyncedEvents(string timeRangeQuery)
        {
            var results = new List<SyncedEvent>();
            string pageToken = null;

            do
            {
                string url = this.eventsUrl
                    + "?privateExtendedProperty=" + Uri.EscapeDataString(SyncMarkerKey + "=" + SyncMarkerValue)
                    + timeRangeQuery
                    + "&maxResults=2500&showDeleted=false";
                if (pageToken != null)
                {
                    url += "&pageToken=" + Uri.EscapeDataString(pageToken);
                }

                string responseText = WebApi.Request("GET", url, this.authHeaders, null, null);
                Dictionary<string, object> root = Json.AsObject(Json.Parse(responseText));
                object[] items = Json.GetArray(root, "items");

                foreach (object item in items ?? new object[0])
                {
                    Dictionary<string, object> eventObject = Json.AsObject(item);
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

                    results.Add(synced);
                }

                pageToken = Json.GetString(root, "nextPageToken");
            }
            while (pageToken != null);

            return results;
        }

        public void Create(ScheduleEvent schedule)
        {
            WebApi.Request("POST", this.eventsUrl, this.authHeaders, Json.Serialize(BuildEventBody(schedule)), "application/json");
        }

        public void Update(string googleEventId, ScheduleEvent schedule)
        {
            string url = this.eventsUrl + "/" + Uri.EscapeDataString(googleEventId);
            WebApi.Request("PUT", url, this.authHeaders, Json.Serialize(BuildEventBody(schedule)), "application/json");
        }

        public void Delete(string googleEventId)
        {
            string url = this.eventsUrl + "/" + Uri.EscapeDataString(googleEventId);
            try
            {
                WebApi.Request("DELETE", url, this.authHeaders, null, null);
            }
            catch (WebApiException ex)
            {
                // すでに存在しない場合は削除済みとして成功扱いにする
                if (ex.StatusCode != 404 && ex.StatusCode != 410)
                {
                    throw;
                }
            }
        }

        private static Dictionary<string, object> BuildEventBody(ScheduleEvent schedule)
        {
            var privateProperties = new Dictionary<string, object>();
            privateProperties.Add(SyncMarkerKey, SyncMarkerValue);
            privateProperties.Add("garoonEventId", schedule.GaroonEventId);
            privateProperties.Add("garoonRepeatId", schedule.RepeatId ?? string.Empty);
            privateProperties.Add("garoonUpdatedAt", schedule.UpdatedAt ?? string.Empty);

            var extendedProperties = new Dictionary<string, object>();
            extendedProperties.Add("private", privateProperties);

            var body = new Dictionary<string, object>();
            body.Add("summary", schedule.DisplaySummary);
            if (!string.IsNullOrEmpty(schedule.Description))
            {
                body.Add("description", schedule.Description);
            }

            body.Add("start", BuildEventTime(schedule.StartDateTime, schedule.StartTimeZone, schedule.IsAllDay, false));
            body.Add("end", BuildEventTime(schedule.EndDateTime, schedule.EndTimeZone, schedule.IsAllDay, true));
            body.Add("extendedProperties", extendedProperties);
            return body;
        }

        private static Dictionary<string, object> BuildEventTime(string dateTime, string timeZone, bool isAllDay, bool isEnd)
        {
            var time = new Dictionary<string, object>();
            if (isAllDay)
            {
                // 終日予定は日付のみで指定する。
                // Google の終了日は「その日の手前まで」を意味するため、終了側は1日進める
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

        private static string FormatDateTime(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
        }
    }
}
