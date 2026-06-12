namespace Garoon2GCal.Application
{
    using System;
    using System.Collections.Generic;
    using Garoon2GCal.Domain;

    /// <summary>
    /// 同期元(Garoon)から予定を取得する窓口。
    /// </summary>
    public interface IScheduleSource
    {
        /// <summary>指定期間に含まれる自分の予定をすべて取得する</summary>
        List<ScheduleEvent> GetEvents(DateTimeOffset rangeStart, DateTimeOffset rangeEnd);
    }
}
