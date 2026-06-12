namespace Garoon2GCal
{
    using System;
    using System.IO;
    using System.Net;
    using Garoon2GCal.Application;
    using Garoon2GCal.Infrastructure;

    /// <summary>
    /// エントリポイント。各部品の組み立てと終了コードの決定だけを行う。
    ///
    /// 使い方:
    ///   garoon2gcal.exe            1サイクル分の同期を実行して終了する
    ///   garoon2gcal.exe --auth     初回のみ: ブラウザで Google の認可を行う
    ///   garoon2gcal.exe --cleanup  このツールが Google に登録した予定をすべて削除する(確認あり)
    ///
    /// 終了コード:
    ///   0 = 成功 / 1 = 一部の予定の同期に失敗 / 2 = 実行不能(設定・認証・接続エラー)
    /// </summary>
    internal static class Program
    {
        private const int ExitSuccess = 0;
        private const int ExitPartialFailure = 1;
        private const int ExitFatal = 2;

        /// <summary>
        /// プログラムの入口。設定とログの準備をして、引数に応じた処理へ振り分ける。
        /// </summary>
        /// <param name="args">コマンドライン引数(--auth / --cleanup / なし)</param>
        /// <returns>終了コード(0=成功 / 1=一部失敗 / 2=実行不能)</returns>
        private static int Main(string[] args)
        {
            // .NET Framework 4.x の既定設定が古い環境でも TLS 1.2 で接続できるようにする
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            // タスクスケジューラ起動時は作業フォルダが exe の場所と異なるため、
            // 設定・トークン・ログはすべて exe と同じフォルダを基準にする
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;

            AppConfig config = LoadConfigOrNull(baseDirectory);
            if (config == null)
            {
                return ExitFatal;
            }

            ILogger logger = CreateLoggerOrNull(config, baseDirectory);
            if (logger == null)
            {
                return ExitFatal;
            }

            var authenticator = new GoogleAuthenticator(
                config.GoogleClientId,
                config.GoogleClientSecret,
                Path.Combine(baseDirectory, "token.json"));

            if (args.Length > 0 && args[0] == "--auth")
            {
                return RunAuthorization(authenticator, logger);
            }

            if (args.Length > 0 && args[0] == "--cleanup")
            {
                return RunCleanup(config, authenticator, logger);
            }

            return RunSync(config, authenticator, logger);
        }

        /// <summary>
        /// config.json を読み込む。失敗した場合はエラーを表示して null を返す。
        /// </summary>
        /// <param name="baseDirectory">exe のあるフォルダ</param>
        /// <returns>読み込んだ設定。失敗した場合は null</returns>
        private static AppConfig LoadConfigOrNull(string baseDirectory)
        {
            try
            {
                return ConfigLoader.Load(Path.Combine(baseDirectory, "config.json"));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[ERROR] " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// ロガーを準備する。失敗した場合はエラーを表示して null を返す。
        /// </summary>
        /// <param name="config">読み込み済みの設定</param>
        /// <param name="baseDirectory">exe のあるフォルダ</param>
        /// <returns>準備できたロガー。失敗した場合は null</returns>
        private static ILogger CreateLoggerOrNull(AppConfig config, string baseDirectory)
        {
            try
            {
                // logDirectory が空文字の場合はファイル出力なし(標準出力のみ)
                string logDirectory = string.IsNullOrEmpty(config.LogDirectory)
                    ? null
                    : Path.Combine(baseDirectory, config.LogDirectory);
                return new ConsoleFileLogger(logDirectory);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[ERROR] ログフォルダを作成できませんでした: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// --auth: ブラウザで Google の認可を行い、認可情報を保存する。
        /// </summary>
        /// <param name="authenticator">Google 認可の処理担当</param>
        /// <param name="logger">ログの出力先</param>
        /// <returns>終了コード</returns>
        private static int RunAuthorization(GoogleAuthenticator authenticator, ILogger logger)
        {
            try
            {
                authenticator.AuthorizeInteractive(logger);
                logger.Info("Google の認可が完了しました。以後は garoon2gcal.exe の実行だけで同期できます。");
                return ExitSuccess;
            }
            catch (Exception ex)
            {
                logger.Error("Google の認可に失敗しました: " + ex.Message);
                return ExitFatal;
            }
        }

        /// <summary>
        /// --cleanup: このツールが Google に登録した予定を、件数の確認後にすべて削除する。
        /// </summary>
        /// <param name="config">読み込み済みの設定</param>
        /// <param name="authenticator">Google 認可の処理担当</param>
        /// <param name="logger">ログの出力先</param>
        /// <returns>終了コード</returns>
        private static int RunCleanup(AppConfig config, GoogleAuthenticator authenticator, ILogger logger)
        {
            try
            {
                string accessToken = authenticator.GetAccessToken();
                var calendar = new GoogleCalendarRepository(config.GoogleCalendarId, accessToken);
                var useCase = new CleanupUseCase(calendar, logger);

                int count = useCase.CountTargets();
                if (count == 0)
                {
                    logger.Info("削除対象はありません(このツールが登録した予定は見つかりませんでした)。");
                    return ExitSuccess;
                }

                Console.Write("このツールが Google カレンダーに登録した予定 " + count + " 件をすべて削除します。よろしいですか? (y/N): ");
                string answer = Console.ReadLine();
                if (answer == null || answer.Trim().ToLowerInvariant() != "y")
                {
                    logger.Info("クリーンアップを中止しました(何も削除していません)。");
                    return ExitSuccess;
                }

                int failed = useCase.Execute();
                return failed > 0 ? ExitPartialFailure : ExitSuccess;
            }
            catch (Exception ex)
            {
                logger.Error("クリーンアップを完了できませんでした: " + ex.Message);
                return ExitFatal;
            }
        }

        /// <summary>
        /// 引数なし: 1サイクル分の同期を実行する。
        /// </summary>
        /// <param name="config">読み込み済みの設定</param>
        /// <param name="authenticator">Google 認可の処理担当</param>
        /// <param name="logger">ログの出力先</param>
        /// <returns>終了コード</returns>
        private static int RunSync(AppConfig config, GoogleAuthenticator authenticator, ILogger logger)
        {
            try
            {
                logger.Info("同期を開始します。");

                string accessToken = authenticator.GetAccessToken();
                var source = new GaroonScheduleSource(config.GaroonBaseUrl, config.GaroonUserName, config.GaroonPassword);
                var calendar = new GoogleCalendarRepository(config.GoogleCalendarId, accessToken);
                var useCase = new SyncUseCase(source, calendar, logger);

                var today = new DateTimeOffset(DateTime.Today);
                SyncReport report = useCase.Execute(
                    today.AddDays(-config.SyncRangeDays),
                    today.AddDays(config.SyncRangeDays + 1),
                    config.DeleteOutsideRange);

                if (report.FailedCount > 0)
                {
                    logger.Error("一部の予定の同期に失敗しました(失敗 " + report.FailedCount + " 件)。詳細は上記ログを確認してください。");
                    return ExitPartialFailure;
                }

                logger.Info("同期が正常に完了しました。");
                return ExitSuccess;
            }
            catch (Exception ex)
            {
                logger.Error("同期を完了できませんでした: " + ex.Message);
                return ExitFatal;
            }
        }
    }
}
