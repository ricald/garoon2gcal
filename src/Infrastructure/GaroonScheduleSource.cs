namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using Garoon2GCal.Application;
    using Garoon2GCal.Domain;

    /// <summary>
    /// Garoon(オンプレミス版)REST API から自分の予定を取得する。
    /// 認証は X-Cybozu-Authorization ヘッダ(ログイン名:パスワード の Base64)。
    /// </summary>
    public class GaroonScheduleSource : IScheduleSource
    {
        private const int PageSize = 1000;

        private readonly string baseUrl;
        private readonly string authHeaderValue;

        public GaroonScheduleSource(string baseUrl, string userName, string password)
        {
            this.baseUrl = baseUrl;
            this.authHeaderValue = Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password));
        }

        public List<ScheduleEvent> GetEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            var results = new List<ScheduleEvent>();
            int offset = 0;

            // limit 件ずつ取得し、hasNext が false になるまで繰り返す
            while (true)
            {
                string url = this.baseUrl + "/api/v1/schedule/events"
                    + "?rangeStart=" + Uri.EscapeDataString(FormatDateTime(rangeStart))
                    + "&rangeEnd=" + Uri.EscapeDataString(FormatDateTime(rangeEnd))
                    + "&limit=" + PageSize
                    + "&offset=" + offset;

                var headers = new Dictionary<string, string>();
                headers.Add("X-Cybozu-Authorization", this.authHeaderValue);

                string responseText;
                try
                {
                    responseText = WebApi.Request("GET", url, headers, null, null);
                }
                catch (WebApiException ex)
                {
                    throw new InvalidOperationException(
                        "Garoon から予定を取得できませんでした。接続先 URL・ログイン名・パスワードを確認してください。(" + ex.Message + ")", ex);
                }

                Dictionary<string, object> root = Json.AsObject(Json.Parse(responseText));
                object[] events = Json.GetArray(root, "events");
                if (events == null)
                {
                    throw new InvalidOperationException("Garoon の応答を解釈できませんでした: " + WebApi.Shorten(responseText));
                }

                foreach (object item in events)
                {
                    ScheduleEvent schedule = ToScheduleEvent(Json.AsObject(item));
                    if (schedule != null)
                    {
                        results.Add(schedule);
                    }
                }

                if (!Json.GetBool(root, "hasNext"))
                {
                    break;
                }

                offset += events.Length;
            }

            return results;
        }

        private static ScheduleEvent ToScheduleEvent(Dictionary<string, object> item)
        {
            if (item == null)
            {
                return null;
            }

            var schedule = new ScheduleEvent();
            schedule.GaroonEventId = Json.GetString(item, "id");
            schedule.RepeatId = Json.GetString(item, "repeatId");
            schedule.EventMenu = Json.GetString(item, "eventMenu");
            schedule.Subject = Json.GetString(item, "subject");
            schedule.Description = Json.GetString(item, "notes");
            schedule.IsAllDay = Json.GetBool(item, "isAllDay");
            schedule.UpdatedAt = Json.GetString(item, "updatedAt");

            Dictionary<string, object> start = Json.GetObject(item, "start");
            schedule.StartDateTime = Json.GetString(start, "dateTime");
            schedule.StartTimeZone = Json.GetString(start, "timeZone");

            Dictionary<string, object> end = Json.GetObject(item, "end");
            if (end == null)
            {
                // 終了未指定(開始時刻のみ)の予定は、開始時刻を終了時刻として扱う
                schedule.EndDateTime = schedule.StartDateTime;
                schedule.EndTimeZone = schedule.StartTimeZone;
            }
            else
            {
                schedule.EndDateTime = Json.GetString(end, "dateTime");
                schedule.EndTimeZone = Json.GetString(end, "timeZone");
            }

            // ID か開始日時が取れない予定は同期対象にできないため読み飛ばす
            if (schedule.GaroonEventId == null || schedule.StartDateTime == null)
            {
                return null;
            }

            return schedule;
        }

        private static string FormatDateTime(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
        }
    }
}
