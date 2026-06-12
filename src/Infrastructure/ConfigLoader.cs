namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    /// <summary>
    /// config.json を読み込んで AppConfig に変換する。
    /// </summary>
    public static class ConfigLoader
    {
        /// <summary>
        /// config.json を読み込んで内容を検証し、AppConfig に変換する。
        /// ファイルが無い・形式が壊れている・必須項目が無い場合は、
        /// 直し方が分かるメッセージ付きのエラーにする。
        /// </summary>
        /// <param name="path">config.json のパス</param>
        /// <returns>読み込んだ設定</returns>
        public static AppConfig Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new InvalidOperationException(
                    "config.json が見つかりません (" + path + ")。config.sample.json をコピーして config.json を作成し、接続情報を記入してください。");
            }

            Dictionary<string, object> root;
            try
            {
                root = Json.AsObject(Json.Parse(File.ReadAllText(path, Encoding.UTF8)));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("config.json の形式が正しくありません: " + ex.Message, ex);
            }

            if (root == null)
            {
                throw new InvalidOperationException("config.json の形式が正しくありません(JSON オブジェクトではありません)。");
            }

            var config = new AppConfig();
            config.GaroonBaseUrl = Required(root, "garoonBaseUrl").TrimEnd('/');
            config.GaroonUserName = Required(root, "garoonUserName");
            config.GaroonPassword = Required(root, "garoonPassword");
            config.GoogleClientId = Required(root, "googleClientId");
            config.GoogleClientSecret = Required(root, "googleClientSecret");
            config.GoogleCalendarId = Optional(root, "googleCalendarId", "primary");
            config.SyncRangeDays = OptionalInt(root, "syncRangeDays", 90);
            config.DeleteOutsideRange = OptionalBool(root, "deleteEventsOutsideSyncRange", false);
            config.LogDirectory = OptionalAllowEmpty(root, "logDirectory", "logs");
            return config;
        }

        /// <summary>
        /// 必須項目を取り出す。設定されていなければエラーにする。
        /// </summary>
        /// <param name="root">config.json の解析結果</param>
        /// <param name="key">項目名</param>
        /// <returns>設定された値</returns>
        private static string Required(Dictionary<string, object> root, string key)
        {
            string value = Json.GetString(root, key);
            if (string.IsNullOrEmpty(value))
            {
                throw new InvalidOperationException("config.json に \"" + key + "\" が設定されていません。");
            }

            return value;
        }

        /// <summary>
        /// 任意項目を取り出す。設定されていなければ既定値を返す。
        /// </summary>
        /// <param name="root">config.json の解析結果</param>
        /// <param name="key">項目名</param>
        /// <param name="defaultValue">設定されていない場合に使う値</param>
        /// <returns>設定された値、または既定値</returns>
        private static string Optional(Dictionary<string, object> root, string key, string defaultValue)
        {
            string value = Json.GetString(root, key);
            if (string.IsNullOrEmpty(value))
            {
                return defaultValue;
            }

            return value;
        }

        /// <summary>
        /// 任意項目を取り出す。キー自体が無ければ既定値を返すが、
        /// 空文字が明示されている場合は「空」として尊重する(ログ出力なし等)。
        /// </summary>
        /// <param name="root">config.json の解析結果</param>
        /// <param name="key">項目名</param>
        /// <param name="defaultValue">キーが無い場合に使う値</param>
        /// <returns>設定された値(空文字を含む)、または既定値</returns>
        private static string OptionalAllowEmpty(Dictionary<string, object> root, string key, string defaultValue)
        {
            if (!root.ContainsKey(key))
            {
                return defaultValue;
            }

            return Json.GetString(root, key) ?? string.Empty;
        }

        /// <summary>
        /// 任意の true/false 項目を取り出す。設定されていなければ既定値を返し、
        /// true/false 以外が書かれていればエラーにする。
        /// </summary>
        /// <param name="root">config.json の解析結果</param>
        /// <param name="key">項目名</param>
        /// <param name="defaultValue">設定されていない場合に使う値</param>
        /// <returns>設定された値、または既定値</returns>
        private static bool OptionalBool(Dictionary<string, object> root, string key, bool defaultValue)
        {
            object value;
            if (!root.TryGetValue(key, out value) || value == null)
            {
                return defaultValue;
            }

            if (value is bool)
            {
                return (bool)value;
            }

            throw new InvalidOperationException("config.json の \"" + key + "\" は true か false で指定してください。");
        }

        /// <summary>
        /// 任意の数値項目を取り出す。設定されていなければ既定値を返し、
        /// 正の整数以外が書かれていればエラーにする。
        /// </summary>
        /// <param name="root">config.json の解析結果</param>
        /// <param name="key">項目名</param>
        /// <param name="defaultValue">設定されていない場合に使う値</param>
        /// <returns>設定された値、または既定値</returns>
        private static int OptionalInt(Dictionary<string, object> root, string key, int defaultValue)
        {
            string value = Json.GetString(root, key);
            if (string.IsNullOrEmpty(value))
            {
                return defaultValue;
            }

            int parsed;
            if (!int.TryParse(value, out parsed) || parsed <= 0)
            {
                throw new InvalidOperationException("config.json の \"" + key + "\" は正の整数で指定してください。");
            }

            return parsed;
        }
    }
}
