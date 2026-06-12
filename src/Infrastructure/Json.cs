namespace Garoon2GCal.Infrastructure
{
    using System.Collections.Generic;
    using System.Web.Script.Serialization;

    /// <summary>
    /// JavaScriptSerializer(.NET Framework 標準)の薄いラッパー。
    /// 追加ライブラリなしで JSON の読み書きを行う。
    /// </summary>
    public static class Json
    {
        /// <summary>JSON 文字列を解析する(オブジェクトは Dictionary、配列は object[] になる)</summary>
        public static object Parse(string text)
        {
            return CreateSerializer().DeserializeObject(text);
        }

        /// <summary>オブジェクトを JSON 文字列にする</summary>
        public static string Serialize(object value)
        {
            return CreateSerializer().Serialize(value);
        }

        /// <summary>
        /// 解析結果を JSON オブジェクト(辞書)として扱う。オブジェクトでなければ null。
        /// </summary>
        /// <param name="node">Parse の戻り値など</param>
        /// <returns>辞書。オブジェクトでない場合は null</returns>
        public static Dictionary<string, object> AsObject(object node)
        {
            return node as Dictionary<string, object>;
        }

        /// <summary>
        /// 辞書から文字列の値を取り出す。キーが無い・値が null の場合は null。
        /// </summary>
        /// <param name="obj">取り出し元の辞書(null でもよい)</param>
        /// <param name="key">キー名</param>
        /// <returns>値の文字列。取れない場合は null</returns>
        public static string GetString(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value) && value != null)
            {
                return value.ToString();
            }

            return null;
        }

        /// <summary>
        /// 辞書から true/false の値を取り出す。キーが無い・bool でない場合は false。
        /// </summary>
        /// <param name="obj">取り出し元の辞書(null でもよい)</param>
        /// <param name="key">キー名</param>
        /// <returns>値。取れない場合は false</returns>
        public static bool GetBool(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value) && value is bool)
            {
                return (bool)value;
            }

            return false;
        }

        /// <summary>
        /// 辞書から入れ子のオブジェクト(辞書)を取り出す。取れない場合は null。
        /// </summary>
        /// <param name="obj">取り出し元の辞書(null でもよい)</param>
        /// <param name="key">キー名</param>
        /// <returns>入れ子の辞書。取れない場合は null</returns>
        public static Dictionary<string, object> GetObject(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value))
            {
                return value as Dictionary<string, object>;
            }

            return null;
        }

        /// <summary>
        /// 辞書から配列を取り出す。取れない場合は null。
        /// </summary>
        /// <param name="obj">取り出し元の辞書(null でもよい)</param>
        /// <param name="key">キー名</param>
        /// <returns>配列。取れない場合は null</returns>
        public static object[] GetArray(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value))
            {
                return value as object[];
            }

            return null;
        }

        /// <summary>
        /// 大きな応答(予定1000件など)でも扱えるよう、文字数上限を緩めたシリアライザを作る。
        /// </summary>
        /// <returns>設定済みのシリアライザ</returns>
        private static JavaScriptSerializer CreateSerializer()
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }
    }
}
