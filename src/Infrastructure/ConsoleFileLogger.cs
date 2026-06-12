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

        /// <summary>
        /// ログの出力先を準備する。
        /// </summary>
        /// <param name="logDirectory">ログファイルの出力先フォルダ。null ならファイル出力なし</param>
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

        /// <summary>
        /// 通常の情報ログを出力する。
        /// </summary>
        /// <param name="message">出力する文章</param>
        public void Info(string message)
        {
            this.Write("INFO ", message, Console.Out);
        }

        /// <summary>
        /// エラーログを出力する(コンソールはエラー出力へ)。
        /// </summary>
        /// <param name="message">出力する文章</param>
        public void Error(string message)
        {
            this.Write("ERROR", message, Console.Error);
        }

        /// <summary>
        /// 日時とレベルを付けた1行を、コンソールとログファイルの両方へ書き出す。
        /// </summary>
        /// <param name="level">ログレベルの表示(INFO / ERROR)</param>
        /// <param name="message">出力する文章</param>
        /// <param name="console">コンソール側の出力先(標準出力 or エラー出力)</param>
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
