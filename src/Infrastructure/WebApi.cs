namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Text;

    /// <summary>
    /// HttpWebRequest(.NET Framework 標準)による HTTP 呼び出しの共通処理。
    /// </summary>
    public static class WebApi
    {
        /// <summary>
        /// HTTP リクエストを送り、レスポンス本文を文字列で返す。
        /// HTTP エラー時は WebApiException を投げる。
        /// </summary>
        public static string Request(string method, string url, Dictionary<string, string> headers, string body, string contentType)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Timeout = 60 * 1000;
            request.Accept = "application/json";

            if (headers != null)
            {
                foreach (KeyValuePair<string, string> header in headers)
                {
                    request.Headers.Add(header.Key, header.Value);
                }
            }

            if (body != null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                request.ContentType = contentType;
                using (Stream stream = request.GetRequestStream())
                {
                    stream.Write(bytes, 0, bytes.Length);
                }
            }

            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    return ReadBody(response);
                }
            }
            catch (WebException ex)
            {
                var errorResponse = ex.Response as HttpWebResponse;
                if (errorResponse == null)
                {
                    throw new WebApiException(0, null, "接続できませんでした: " + ex.Message);
                }

                string errorBody;
                using (errorResponse)
                {
                    errorBody = ReadBody(errorResponse);
                }

                throw new WebApiException(
                    (int)errorResponse.StatusCode,
                    errorBody,
                    "HTTP " + (int)errorResponse.StatusCode + " " + Shorten(errorBody));
            }
        }

        /// <summary>キーと値を application/x-www-form-urlencoded 形式に変換する</summary>
        public static string FormEncode(Dictionary<string, string> values)
        {
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, string> pair in values)
            {
                if (builder.Length > 0)
                {
                    builder.Append("&");
                }

                builder.Append(Uri.EscapeDataString(pair.Key));
                builder.Append("=");
                builder.Append(Uri.EscapeDataString(pair.Value));
            }

            return builder.ToString();
        }

        /// <summary>ログ用にレスポンス本文を1行・300文字以内に丸める</summary>
        public static string Shorten(string text)
        {
            if (text == null)
            {
                return string.Empty;
            }

            string singleLine = text.Replace("\r", " ").Replace("\n", " ");
            if (singleLine.Length > 300)
            {
                return singleLine.Substring(0, 300) + "...";
            }

            return singleLine;
        }

        private static string ReadBody(HttpWebResponse response)
        {
            Stream stream = response.GetResponseStream();
            if (stream == null)
            {
                return string.Empty;
            }

            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }
    }

    /// <summary>HTTP エラー(4xx/5xx・接続失敗)を表す例外</summary>
    public class WebApiException : Exception
    {
        public WebApiException(int statusCode, string responseBody, string message)
            : base(message)
        {
            this.StatusCode = statusCode;
            this.ResponseBody = responseBody;
        }

        /// <summary>HTTP ステータスコード(接続自体に失敗した場合は 0)</summary>
        public int StatusCode { get; private set; }

        /// <summary>エラーレスポンスの本文</summary>
        public string ResponseBody { get; private set; }
    }
}
