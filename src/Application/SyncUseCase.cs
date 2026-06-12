namespace Garoon2GCal.Application
{
    using System;
    using System.Collections.Generic;
    using Garoon2GCal.Domain;

    /// <summary>
    /// Garoon → Google カレンダーの1サイクル分の同期を実行する。
    ///
    /// 突き合わせの考え方:
    ///   - Google 側の予定に埋め込んだ Garoon イベントID(キー)で対応付ける
    ///   - Garoon にだけある        → 新規登録
    ///   - 両方にあり更新日時が違う  → 上書き更新
    ///   - Google にだけある        → 削除(Garoon 側で消された予定)
    /// 同期範囲(前後N日)の外にある予定は、deleteOutsideRange が false なら
    /// 一切触れない(過去に同期した古い予定が消えない)。true なら削除する。
    /// </summary>
    public class SyncUseCase
    {
        private readonly IScheduleSource source;
        private readonly ICalendarRepository calendar;
        private readonly ILogger logger;

        public SyncUseCase(IScheduleSource source, ICalendarRepository calendar, ILogger logger)
        {
            this.source = source;
            this.calendar = calendar;
            this.logger = logger;
        }

        /// <summary>同期を1サイクル実行して結果を返す</summary>
        public SyncReport Execute(DateTimeOffset rangeStart, DateTimeOffset rangeEnd, bool deleteOutsideRange)
        {
            var report = new SyncReport();

            this.logger.Info(string.Format("同期範囲: {0:yyyy-MM-dd} ~ {1:yyyy-MM-dd}", rangeStart, rangeEnd.AddDays(-1)));

            List<ScheduleEvent> garoonEvents = this.source.GetEvents(rangeStart, rangeEnd);
            this.logger.Info("Garoon の予定: " + garoonEvents.Count + " 件");

            List<SyncedEvent> googleEvents = this.calendar.GetSyncedEvents(rangeStart, rangeEnd);
            this.logger.Info("Google 側の同期済み予定: " + googleEvents.Count + " 件");

            // Google 側の予定をキーで引けるようにする。
            // キーが取れないものや重複しているもの(過去の異常終了の名残)は削除対象に回す。
            var googleByKey = new Dictionary<string, SyncedEvent>();
            var deleteTargets = new List<SyncedEvent>();

            // 設定で有効化した場合のみ、同期範囲の外に出た同期済み予定も削除対象にする
            if (deleteOutsideRange)
            {
                var inRangeIds = new HashSet<string>();
                foreach (SyncedEvent synced in googleEvents)
                {
                    inRangeIds.Add(synced.GoogleEventId);
                }

                int outsideCount = 0;
                foreach (SyncedEvent synced in this.calendar.GetAllSyncedEvents())
                {
                    if (!inRangeIds.Contains(synced.GoogleEventId))
                    {
                        deleteTargets.Add(synced);
                        outsideCount++;
                    }
                }

                this.logger.Info("同期範囲外の予定(削除対象): " + outsideCount + " 件");
            }

            foreach (SyncedEvent synced in googleEvents)
            {
                if (string.IsNullOrEmpty(synced.GaroonKey) || googleByKey.ContainsKey(synced.GaroonKey))
                {
                    deleteTargets.Add(synced);
                }
                else
                {
                    googleByKey.Add(synced.GaroonKey, synced);
                }
            }

            var processedKeys = new HashSet<string>();
            foreach (ScheduleEvent schedule in garoonEvents)
            {
                if (!processedKeys.Add(schedule.Key))
                {
                    continue;
                }

                SyncedEvent existing;
                if (googleByKey.TryGetValue(schedule.Key, out existing))
                {
                    googleByKey.Remove(schedule.Key);

                    if (existing.GaroonUpdatedAt == schedule.UpdatedAt)
                    {
                        report.UnchangedCount++;
                        continue;
                    }

                    try
                    {
                        this.calendar.Update(existing.GoogleEventId, schedule);
                        report.UpdatedCount++;
                        this.logger.Info("更新: " + schedule.DisplaySummary);
                    }
                    catch (Exception ex)
                    {
                        report.FailedCount++;
                        this.logger.Error("更新に失敗: " + schedule.DisplaySummary + " / " + ex.Message);
                    }
                }
                else
                {
                    try
                    {
                        this.calendar.Create(schedule);
                        report.CreatedCount++;
                        this.logger.Info("新規登録: " + schedule.DisplaySummary);
                    }
                    catch (Exception ex)
                    {
                        report.FailedCount++;
                        this.logger.Error("新規登録に失敗: " + schedule.DisplaySummary + " / " + ex.Message);
                    }
                }
            }

            // 突き合わせで残った Google 側の予定は、Garoon で削除された予定
            deleteTargets.AddRange(googleByKey.Values);
            foreach (SyncedEvent synced in deleteTargets)
            {
                try
                {
                    this.calendar.Delete(synced.GoogleEventId);
                    report.DeletedCount++;
                    this.logger.Info("削除: GoogleイベントID " + synced.GoogleEventId);
                }
                catch (Exception ex)
                {
                    report.FailedCount++;
                    this.logger.Error("削除に失敗: GoogleイベントID " + synced.GoogleEventId + " / " + ex.Message);
                }
            }

            this.logger.Info(string.Format(
                "同期結果: 新規 {0} / 更新 {1} / 削除 {2} / 変更なし {3} / 失敗 {4}",
                report.CreatedCount,
                report.UpdatedCount,
                report.DeletedCount,
                report.UnchangedCount,
                report.FailedCount));

            return report;
        }
    }
}
