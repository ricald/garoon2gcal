namespace Garoon2GCal.Application
{
    using System;
    using System.Collections.Generic;
    using Garoon2GCal.Domain;

    /// <summary>
    /// 同期先(Google カレンダー)への読み書きの窓口。
    /// </summary>
    public interface ICalendarRepository
    {
        /// <summary>指定期間内にある「このツールが同期した予定」をすべて取得する</summary>
        List<SyncedEvent> GetSyncedEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd);

        /// <summary>期間を限定せず「このツールが同期した予定」をすべて取得する</summary>
        List<SyncedEvent> GetAllSyncedEvents();

        /// <summary>予定を新規登録する</summary>
        void Create(ScheduleEvent schedule);

        /// <summary>既存の予定を上書き更新する</summary>
        void Update(string googleEventId, ScheduleEvent schedule);

        /// <summary>予定を削除する(既に存在しない場合も成功として扱う)</summary>
        void Delete(string googleEventId);
    }
}
