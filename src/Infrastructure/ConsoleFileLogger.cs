namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.IO;
    using System.Text;
    using Garoon2GCal.Application;

    /// <summary>
    /// コンソールと日付別ログファイル(logs/sync_yyyy-MM-dd.log)の両方に出力するロガー。
    /// ログフォルダに null を渡すとファイル出力なし(コンソールのみ)になる。
    /// </summary>
    public class ConsoleFileLogger : ILogger
    {
        private readonly string logFilePath;

        public ConsoleFileLogger(string logDirectory)
        {
            if (string.IsNullOrEmpty(logDirectory))
            {
                this.logFilePath = null;
                return;
            }

            Directory.CreateDirectory(logDirectory);
            this.logFilePath = Path.Combine(logDirectory, "sync_" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");
        }

        public void Info(string message)
        {
            this.Write("INFO ", message, Console.Out);
        }

        public void Error(string message)
        {
            this.Write("ERROR", message, Console.Error);
        }

        private void Write(string level, string message, TextWriter console)
        {
            string line = string.Format("{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}", DateTime.Now, level, message);
            console.WriteLine(line);

            if (this.logFilePath == null)
            {
                return;
            }

            try
            {
                File.AppendAllText(this.logFilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException)
            {
                // ログファイルに書けなくても同期処理は止めない(コンソールには出力済み)
            }
        }
    }
}
