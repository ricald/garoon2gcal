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

        public static Dictionary<string, object> AsObject(object node)
        {
            return node as Dictionary<string, object>;
        }

        public static string GetString(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value) && value != null)
            {
                return value.ToString();
            }

            return null;
        }

        public static bool GetBool(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value) && value is bool)
            {
                return (bool)value;
            }

            return false;
        }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value))
            {
                return value as Dictionary<string, object>;
            }

            return null;
        }

        public static object[] GetArray(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj != null && obj.TryGetValue(key, out value))
            {
                return value as object[];
            }

            return null;
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }
    }
}
