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

        /// <summary>
        /// 接続に必要な情報を受け取る。
        /// </summary>
        /// <param name="baseUrl">Garoon の URL(例: https://server/cgi-bin/cbgrn/grn.cgi)</param>
        /// <param name="userName">Garoon のログイン名</param>
        /// <param name="password">Garoon のパスワード</param>
        public GaroonScheduleSource(string baseUrl, string userName, string password)
        {
            this.baseUrl = baseUrl;
            this.authHeaderValue = Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password));
        }

        /// <summary>
        /// 指定期間に含まれる自分の予定をすべて取得する。
        /// 1回で取り切れない場合は、続きがなくなるまで繰り返し取得する。
        /// </summary>
        /// <param name="rangeStart">取得範囲の開始日時</param>
        /// <param name="rangeEnd">取得範囲の終了日時</param>
        /// <returns>取得した予定の一覧</returns>
        public List<ScheduleEvent> GetEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            var results = new List<ScheduleEvent>();
            int offset = 0;

            while (true)
            {
                Dictionary<string, object> page = this.FetchPage(rangeStart, rangeEnd, offset);
                object[] events = Json.GetArray(page, "events");

                foreach (object item in events)
                {
                    ScheduleEvent schedule = ToScheduleEvent(Json.AsObject(item));
                    if (schedule != null)
                    {
                        results.Add(schedule);
                    }
                }

                if (!Json.GetBool(page, "hasNext"))
                {
                    break;
                }

                offset += events.Length;
            }

            return results;
        }

        /// <summary>
        /// Garoon API を1回呼び出し、予定一覧の1ページ分を取得する。
        /// 接続失敗や応答の形式異常は、確認すべき点を添えたエラーにする。
        /// </summary>
        /// <param name="rangeStart">取得範囲の開始日時</param>
        /// <param name="rangeEnd">取得範囲の終了日時</param>
        /// <param name="offset">何件目から取得するか(2ページ目以降の続き取得用)</param>
        /// <returns>解析済みの応答(events 配列と hasNext を含む)</returns>
        private Dictionary<string, object> FetchPage(DateTimeOffset rangeStart, DateTimeOffset rangeEnd, int offset)
        {
            string url = this.BuildEventsUrl(rangeStart, rangeEnd, offset);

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
            if (Json.GetArray(root, "events") == null)
            {
                throw new InvalidOperationException("Garoon の応答を解釈できませんでした: " + WebApi.Shorten(responseText));
            }

            return root;
        }

        /// <summary>
        /// 予定一覧 API の URL(取得範囲・件数の指定付き)を組み立てる。
        /// </summary>
        /// <param name="rangeStart">取得範囲の開始日時</param>
        /// <param name="rangeEnd">取得範囲の終了日時</param>
        /// <param name="offset">何件目から取得するか</param>
        /// <returns>呼び出す URL</returns>
        private string BuildEventsUrl(DateTimeOffset rangeStart, DateTimeOffset rangeEnd, int offset)
        {
            return this.baseUrl + "/api/v1/schedule/events"
                + "?rangeStart=" + Uri.EscapeDataString(FormatDateTime(rangeStart))
                + "&rangeEnd=" + Uri.EscapeDataString(FormatDateTime(rangeEnd))
                + "&limit=" + PageSize
                + "&offset=" + offset;
        }

        /// <summary>
        /// Garoon の応答1件分を ScheduleEvent に変換する。
        /// ID や開始日時が取れない予定は同期対象にできないため null を返す。
        /// </summary>
        /// <param name="item">Garoon の予定1件分の解析済みデータ</param>
        /// <returns>変換した予定。変換できない場合は null</returns>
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
            SetEventTimes(schedule, item);

            if (schedule.GaroonEventId == null || schedule.StartDateTime == null)
            {
                return null;
            }

            return schedule;
        }

        /// <summary>
        /// 予定の開始日時・終了日時を設定する。
        /// 終了未指定(開始時刻のみ)の予定は、開始時刻を終了時刻として扱う。
        /// </summary>
        /// <param name="schedule">設定先の予定</param>
        /// <param name="item">Garoon の予定1件分の解析済みデータ</param>
        private static void SetEventTimes(ScheduleEvent schedule, Dictionary<string, object> item)
        {
            Dictionary<string, object> start = Json.GetObject(item, "start");
            schedule.StartDateTime = Json.GetString(start, "dateTime");
            schedule.StartTimeZone = Json.GetString(start, "timeZone");

            Dictionary<string, object> end = Json.GetObject(item, "end");
            if (end == null)
            {
                schedule.EndDateTime = schedule.StartDateTime;
                schedule.EndTimeZone = schedule.StartTimeZone;
            }
            else
            {
                schedule.EndDateTime = Json.GetString(end, "dateTime");
                schedule.EndTimeZone = Json.GetString(end, "timeZone");
            }
        }

        /// <summary>
        /// 日時を Garoon API が受け付ける形式(例: 2026-06-12T00:00:00+09:00)にする。
        /// </summary>
        /// <param name="value">変換する日時</param>
        /// <returns>変換した文字列</returns>
        private static string FormatDateTime(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz");
        }
    }
}
