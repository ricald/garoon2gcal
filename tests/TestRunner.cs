namespace Garoon2GCal.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using Garoon2GCal.Application;
    using Garoon2GCal.Domain;
    using Garoon2GCal.Infrastructure;

    /// <summary>テスト用: ログを画面に出すだけのロガー</summary>
    public class FakeLogger : ILogger
    {
        public void Info(string message)
        {
            Console.WriteLine("    [INFO ] " + message);
        }

        public void Error(string message)
        {
            Console.WriteLine("    [ERROR] " + message);
        }
    }

    /// <summary>テスト用: あらかじめ決めた予定を返す偽の Garoon</summary>
    public class FakeSource : IScheduleSource
    {
        public List<ScheduleEvent> Events = new List<ScheduleEvent>();

        public List<ScheduleEvent> GetEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            return this.Events;
        }
    }

    /// <summary>テスト用: 呼ばれた操作を記録するだけの偽の Google カレンダー</summary>
    public class FakeCalendar : ICalendarRepository
    {
        public List<SyncedEvent> InRange = new List<SyncedEvent>();
        public List<SyncedEvent> OutOfRange = new List<SyncedEvent>();
        public List<string> CreatedKeys = new List<string>();
        public List<string> UpdatedIds = new List<string>();
        public List<string> DeletedIds = new List<string>();

        public List<SyncedEvent> GetSyncedEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd)
        {
            return this.InRange;
        }

        public List<SyncedEvent> GetAllSyncedEvents()
        {
            var all = new List<SyncedEvent>();
            all.AddRange(this.InRange);
            all.AddRange(this.OutOfRange);
            return all;
        }

        public void Create(ScheduleEvent schedule)
        {
            this.CreatedKeys.Add(schedule.Key);
        }

        public void Update(string googleEventId, ScheduleEvent schedule)
        {
            this.UpdatedIds.Add(googleEventId);
        }

        public void Delete(string googleEventId)
        {
            this.DeletedIds.Add(googleEventId);
        }
    }

    /// <summary>
    /// すべてのテストを実行する。1つでも失敗すると終了コード 1 を返す。
    /// </summary>
    public static class TestRunner
    {
        private static int failures = 0;

        public static int Main()
        {
            Console.WriteLine("=== SyncUseCase ===");
            TestSyncKeepsOutsideRangeByDefault();
            TestSyncDeletesOutsideRangeWhenEnabled();
            TestCleanupDeletesEverything();

            Console.WriteLine("=== Json ===");
            TestJsonParsingAndSerialization();

            Console.WriteLine("=== ConfigLoader ===");
            TestConfigDefaults();
            TestConfigFullValues();
            TestConfigErrors();

            Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void TestSyncKeepsOutsideRangeByDefault()
        {
            FakeSource source = BuildSource();
            FakeCalendar calendar = BuildCalendar();
            SyncReport report = RunSync(source, calendar, false);

            Check("既定: 新規 1件", report.CreatedCount == 1 && calendar.CreatedKeys.Contains("1:"));
            Check("既定: 更新 1件 (g3)", report.UpdatedCount == 1 && calendar.UpdatedIds.Contains("g3"));
            Check("既定: Garoonから消えた予定と重複を削除", report.DeletedCount == 2 && calendar.DeletedIds.Contains("g9") && calendar.DeletedIds.Contains("g9dup"));
            Check("既定: 範囲外の過去予定 gOld は残る", !calendar.DeletedIds.Contains("gOld"));
            Check("既定: 変更なし 1件 / 失敗 0件", report.UnchangedCount == 1 && report.FailedCount == 0);
        }

        private static void TestSyncDeletesOutsideRangeWhenEnabled()
        {
            FakeSource source = BuildSource();
            FakeCalendar calendar = BuildCalendar();
            SyncReport report = RunSync(source, calendar, true);

            Check("範囲外削除ON: gOld も削除される", calendar.DeletedIds.Contains("gOld"));
            Check("範囲外削除ON: 削除合計 3件", report.DeletedCount == 3);
            Check("範囲外削除ON: 範囲内の動きは同じ", report.CreatedCount == 1 && report.UpdatedCount == 1 && report.UnchangedCount == 1);
        }

        private static void TestCleanupDeletesEverything()
        {
            FakeCalendar calendar = BuildCalendar();
            var cleanup = new CleanupUseCase(calendar, new FakeLogger());
            int count = cleanup.CountTargets();
            int failed = cleanup.Execute();

            Check("クリーンアップ: 対象 5件(範囲内4+範囲外1)", count == 5);
            Check("クリーンアップ: 全削除・失敗なし", failed == 0 && calendar.DeletedIds.Count == 5 && calendar.DeletedIds.Contains("gOld"));
        }

        private static void TestJsonParsingAndSerialization()
        {
            string garoonResponse = "{\"events\":[{\"id\":\"123\",\"subject\":\"会議\",\"isAllDay\":true,"
                + "\"start\":{\"dateTime\":\"2026-06-12T00:00:00+09:00\",\"timeZone\":\"Asia/Tokyo\"}}],\"hasNext\":false}";

            Dictionary<string, object> root = Json.AsObject(Json.Parse(garoonResponse));
            object[] events = Json.GetArray(root, "events");
            Dictionary<string, object> first = Json.AsObject(events[0]);

            Check("解析: events 配列", events != null && events.Length == 1);
            Check("解析: 文字列", Json.GetString(first, "subject") == "会議");
            Check("解析: bool", Json.GetBool(first, "isAllDay"));
            Check("解析: 入れ子オブジェクト", Json.GetString(Json.GetObject(first, "start"), "timeZone") == "Asia/Tokyo");
            Check("解析: 存在しないキーは null", Json.GetString(first, "missing") == null);

            var inner = new Dictionary<string, object>();
            inner.Add("garoonEventId", "123");
            var body = new Dictionary<string, object>();
            body.Add("summary", "社内:会議");
            body.Add("private", inner);
            string serialized = Json.Serialize(body);
            Dictionary<string, object> back = Json.AsObject(Json.Parse(serialized));

            Check("生成: 入れ子辞書と日本語", serialized.Contains("\"garoonEventId\":\"123\"") && Json.GetString(back, "summary") == "社内:会議");
        }

        private static void TestConfigDefaults()
        {
            AppConfig config = LoadConfigFromText(
                "{\"garoonBaseUrl\":\"https://example.com/grn.cgi/\",\"garoonUserName\":\"u\",\"garoonPassword\":\"p\","
                + "\"googleClientId\":\"cid\",\"googleClientSecret\":\"cs\"}");

            Check("既定値: calendarId=primary", config.GoogleCalendarId == "primary");
            Check("既定値: syncRangeDays=90", config.SyncRangeDays == 90);
            Check("既定値: 範囲外削除=false", !config.DeleteOutsideRange);
            Check("既定値: logDirectory=logs", config.LogDirectory == "logs");
            Check("URL 末尾のスラッシュは除去", config.GaroonBaseUrl == "https://example.com/grn.cgi");
        }

        private static void TestConfigFullValues()
        {
            AppConfig config = LoadConfigFromText(
                "{\"garoonBaseUrl\":\"https://example.com/grn.cgi\",\"garoonUserName\":\"u\",\"garoonPassword\":\"p\","
                + "\"googleClientId\":\"cid\",\"googleClientSecret\":\"cs\",\"googleCalendarId\":\"abc@group.calendar.google.com\","
                + "\"syncRangeDays\":30,\"deleteEventsOutsideSyncRange\":true,\"logDirectory\":\"\"}");

            Check("指定値: syncRangeDays=30", config.SyncRangeDays == 30);
            Check("指定値: 範囲外削除=true", config.DeleteOutsideRange);
            Check("指定値: logDirectory 空文字(ファイルログなし)", config.LogDirectory == string.Empty);
        }

        private static void TestConfigErrors()
        {
            Check("エラー: 必須キー欠落で止まる", LoadConfigFails("{\"garoonBaseUrl\":\"https://example.com\"}", "garoonUserName"));
            Check("エラー: 範囲外削除に不正な値で止まる", LoadConfigFails(
                "{\"garoonBaseUrl\":\"https://example.com\",\"garoonUserName\":\"u\",\"garoonPassword\":\"p\","
                + "\"googleClientId\":\"cid\",\"googleClientSecret\":\"cs\",\"deleteEventsOutsideSyncRange\":\"hai\"}",
                "deleteEventsOutsideSyncRange"));
        }

        private static AppConfig LoadConfigFromText(string jsonText)
        {
            string dir = Path.Combine(Path.GetTempPath(), "g2g_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.json");
                File.WriteAllText(path, jsonText, Encoding.UTF8);
                return ConfigLoader.Load(path);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static bool LoadConfigFails(string jsonText, string expectedKeyInMessage)
        {
            try
            {
                LoadConfigFromText(jsonText);
                return false;
            }
            catch (InvalidOperationException ex)
            {
                return ex.Message.Contains(expectedKeyInMessage);
            }
        }

        private static SyncReport RunSync(FakeSource source, FakeCalendar calendar, bool deleteOutsideRange)
        {
            return new SyncUseCase(source, calendar, new FakeLogger()).Execute(
                new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
                deleteOutsideRange);
        }

        private static FakeSource BuildSource()
        {
            var source = new FakeSource();
            source.Events.Add(Ev("1", null, "新規の予定", "2026-06-01T10:00:00Z"));
            source.Events.Add(Ev("2", null, "変更なしの予定", "2026-06-01T10:00:00Z"));
            source.Events.Add(Ev("3", "r1", "更新された予定", "2026-06-02T10:00:00Z"));
            return source;
        }

        private static FakeCalendar BuildCalendar()
        {
            var calendar = new FakeCalendar();
            calendar.InRange.Add(Sy("g2", "2:", "2026-06-01T10:00:00Z"));
            calendar.InRange.Add(Sy("g3", "3:r1", "2026-05-01T00:00:00Z"));
            calendar.InRange.Add(Sy("g9", "9:", "2026-06-01T10:00:00Z"));
            calendar.InRange.Add(Sy("g9dup", "9:", "2026-06-01T10:00:00Z"));
            calendar.OutOfRange.Add(Sy("gOld", "100:", "2025-01-01T00:00:00Z"));
            return calendar;
        }

        private static ScheduleEvent Ev(string id, string repeatId, string subject, string updatedAt)
        {
            var ev = new ScheduleEvent();
            ev.GaroonEventId = id;
            ev.RepeatId = repeatId;
            ev.Subject = subject;
            ev.UpdatedAt = updatedAt;
            ev.StartDateTime = "2026-06-01T09:00:00+09:00";
            ev.EndDateTime = "2026-06-01T10:00:00+09:00";
            return ev;
        }

        private static SyncedEvent Sy(string googleId, string key, string updatedAt)
        {
            var sy = new SyncedEvent();
            sy.GoogleEventId = googleId;
            sy.GaroonKey = key;
            sy.GaroonUpdatedAt = updatedAt;
            return sy;
        }

        private static void Check(string name, bool condition)
        {
            Console.WriteLine((condition ? "  PASS: " : "  FAIL: ") + name);
            if (!condition)
            {
                failures++;
            }
        }
    }
}
