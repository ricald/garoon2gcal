namespace Garoon2GCal.Application
{
    /// <summary>
    /// ログ出力の窓口。出力先(コンソール・ファイル等)は Infrastructure 層で実装する。
    /// </summary>
    public interface ILogger
    {
        /// <summary>通常の情報ログ</summary>
        void Info(string message);

        /// <summary>エラーログ</summary>
        void Error(string message);
    }
}
