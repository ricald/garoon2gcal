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

        /// <summary>
        /// 同期に必要な部品を受け取る。
        /// </summary>
        /// <param name="source">同期元(Garoon)から予定を取得する窓口</param>
        /// <param name="calendar">同期先(Google カレンダー)への読み書きの窓口</param>
        /// <param name="logger">ログの出力先</param>
        public SyncUseCase(IScheduleSource source, ICalendarRepository calendar, ILogger logger)
        {
            this.source = source;
            this.calendar = calendar;
            this.logger = logger;
        }

        /// <summary>
        /// 同期を1サイクル実行して結果を返す。
        /// </summary>
        /// <param name="rangeStart">同期範囲の開始日時</param>
        /// <param name="rangeEnd">同期範囲の終了日時(この日時ちょうどは含まない)</param>
        /// <param name="deleteOutsideRange">同期範囲の外に出た同期済み予定も削除する場合は true</param>
        /// <returns>新規・更新・削除・変更なし・失敗の件数をまとめた実行結果</returns>
        public SyncReport Execute(DateTimeOffset rangeStart, DateTimeOffset rangeEnd, bool deleteOutsideRange)
        {
            var report = new SyncReport();
            this.logger.Info(string.Format("同期範囲: {0:yyyy-MM-dd} ~ {1:yyyy-MM-dd}", rangeStart, rangeEnd.AddDays(-1)));

            List<ScheduleEvent> garoonEvents = this.source.GetEvents(rangeStart, rangeEnd);
            this.logger.Info("Garoon の予定: " + garoonEvents.Count + " 件");

            List<SyncedEvent> googleEvents = this.calendar.GetSyncedEvents(rangeStart, rangeEnd);
            this.logger.Info("Google 側の同期済み予定: " + googleEvents.Count + " 件");

            var deleteTargets = new List<SyncedEvent>();
            Dictionary<string, SyncedEvent> googleByKey = this.IndexByKey(googleEvents, deleteTargets);

            if (deleteOutsideRange)
            {
                this.CollectOutsideRangeTargets(googleEvents, deleteTargets);
            }

            this.ApplyGaroonEvents(garoonEvents, googleByKey, report);

            // 突き合わせ後も googleByKey に残った予定は、Garoon 側で削除された予定
            deleteTargets.AddRange(googleByKey.Values);
            this.DeleteEvents(deleteTargets, report);

            this.LogSummary(report);
            return report;
        }

        /// <summary>
        /// Google 側の予定一覧を、Garoon キーで引ける辞書に変換する。
        /// キーが取れないものやキーが重複しているもの(過去の異常終了の名残)は
        /// 辞書に入れず、削除対象リストへ追加する。
        /// </summary>
        /// <param name="googleEvents">Google 側の同期済み予定の一覧</param>
        /// <param name="deleteTargets">削除対象の追加先リスト</param>
        /// <returns>Garoon キー → Google 側予定 の辞書</returns>
        private Dictionary<string, SyncedEvent> IndexByKey(List<SyncedEvent> googleEvents, List<SyncedEvent> deleteTargets)
        {
            var googleByKey = new Dictionary<string, SyncedEvent>();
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

            return googleByKey;
        }

        /// <summary>
        /// 同期範囲の外にある同期済み予定を、削除対象リストへ追加する。
        /// (設定 deleteEventsOutsideSyncRange が true の場合のみ呼ばれる)
        /// </summary>
        /// <param name="inRangeEvents">同期範囲内の予定一覧(ここに含まれないものが範囲外)</param>
        /// <param name="deleteTargets">削除対象の追加先リスト</param>
        private void CollectOutsideRangeTargets(List<SyncedEvent> inRangeEvents, List<SyncedEvent> deleteTargets)
        {
            var inRangeIds = new HashSet<string>();
            foreach (SyncedEvent synced in inRangeEvents)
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

        /// <summary>
        /// Garoon の予定を1件ずつ Google 側と突き合わせ、新規登録または更新を行う。
        /// 対応する Google 側の予定は googleByKey から取り除かれるため、
        /// 最後まで辞書に残ったものが「Garoon で削除された予定」となる。
        /// </summary>
        /// <param name="garoonEvents">Garoon から取得した予定の一覧</param>
        /// <param name="googleByKey">Garoon キーで引ける Google 側予定の辞書</param>
        /// <param name="report">件数の記録先</param>
        private void ApplyGaroonEvents(List<ScheduleEvent> garoonEvents, Dictionary<string, SyncedEvent> googleByKey, SyncReport report)
        {
            var processedKeys = new HashSet<string>();
            foreach (ScheduleEvent schedule in garoonEvents)
            {
                // 同じキーが2回来た場合(想定外の重複データ)は読み飛ばす
                if (!processedKeys.Add(schedule.Key))
                {
                    continue;
                }

                SyncedEvent existing;
                if (googleByKey.TryGetValue(schedule.Key, out existing))
                {
                    googleByKey.Remove(schedule.Key);
                    this.UpdateIfChanged(existing, schedule, report);
                }
                else
                {
                    this.CreateEvent(schedule, report);
                }
            }
        }

        /// <summary>
        /// Garoon 側の更新日時が前回同期時から変わっている場合のみ、
        /// Google 側の予定を上書き更新する。失敗してもログに残して処理を続ける。
        /// </summary>
        /// <param name="existing">Google 側にある既存の予定</param>
        /// <param name="schedule">Garoon 側の最新の予定</param>
        /// <param name="report">件数の記録先</param>
        private void UpdateIfChanged(SyncedEvent existing, ScheduleEvent schedule, SyncReport report)
        {
            if (existing.GaroonUpdatedAt == schedule.UpdatedAt)
            {
                report.UnchangedCount++;
                return;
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

        /// <summary>
        /// Google カレンダーに予定を新規登録する。失敗してもログに残して処理を続ける。
        /// </summary>
        /// <param name="schedule">登録する Garoon の予定</param>
        /// <param name="report">件数の記録先</param>
        private void CreateEvent(ScheduleEvent schedule, SyncReport report)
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

        /// <summary>
        /// 削除対象の予定を Google カレンダーから1件ずつ削除する。
        /// 失敗してもログに残して処理を続ける。
        /// </summary>
        /// <param name="deleteTargets">削除対象の予定一覧</param>
        /// <param name="report">件数の記録先</param>
        private void DeleteEvents(List<SyncedEvent> deleteTargets, SyncReport report)
        {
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
        }

        /// <summary>
        /// 同期結果の件数をまとめてログに出力する。
        /// </summary>
        /// <param name="report">出力する実行結果</param>
        private void LogSummary(SyncReport report)
        {
            this.logger.Info(string.Format(
                "同期結果: 新規 {0} / 更新 {1} / 削除 {2} / 変更なし {3} / 失敗 {4}",
                report.CreatedCount,
                report.UpdatedCount,
                report.DeletedCount,
                report.UnchangedCount,
                report.FailedCount));
        }
    }
}
