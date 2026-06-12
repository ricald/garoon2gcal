namespace Garoon2GCal.Application
{
    using System;
    using System.Collections.Generic;
    using Garoon2GCal.Domain;

    /// <summary>
    /// このツールが Google カレンダーに登録したすべての予定を削除する(クリーンアップ)。
    /// 目印(extendedProperties)が付いた予定だけが対象のため、
    /// ユーザーが手で入れた予定が消えることはない。
    /// </summary>
    public class CleanupUseCase
    {
        private readonly ICalendarRepository calendar;
        private readonly ILogger logger;
        private List<SyncedEvent> targets;

        /// <summary>
        /// クリーンアップに必要な部品を受け取る。
        /// </summary>
        /// <param name="calendar">同期先(Google カレンダー)への読み書きの窓口</param>
        /// <param name="logger">ログの出力先</param>
        public CleanupUseCase(ICalendarRepository calendar, ILogger logger)
        {
            this.calendar = calendar;
            this.logger = logger;
        }

        /// <summary>削除対象の件数を数える(実行前の確認用)</summary>
        public int CountTargets()
        {
            this.targets = this.calendar.GetAllSyncedEvents();
            return this.targets.Count;
        }

        /// <summary>削除を実行し、失敗した件数を返す</summary>
        public int Execute()
        {
            if (this.targets == null)
            {
                this.CountTargets();
            }

            int deleted = 0;
            int failed = 0;
            foreach (SyncedEvent synced in this.targets)
            {
                try
                {
                    this.calendar.Delete(synced.GoogleEventId);
                    deleted++;
                }
                catch (Exception ex)
                {
                    failed++;
                    this.logger.Error("削除に失敗: GoogleイベントID " + synced.GoogleEventId + " / " + ex.Message);
                }
            }

            this.logger.Info("クリーンアップ結果: 削除 " + deleted + " 件 / 失敗 " + failed + " 件");
            return failed;
        }
    }
}
