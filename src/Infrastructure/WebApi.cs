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
        /// HTTP リクエストを送り、応答の本文を文字列で返す。
        /// HTTP エラー(4xx/5xx)や接続失敗の場合は WebApiException を投げる。
        /// </summary>
        /// <param name="method">HTTP メソッド(GET / POST / PUT / DELETE)</param>
        /// <param name="url">呼び出す URL</param>
        /// <param name="headers">追加のヘッダ(不要なら null)</param>
        /// <param name="body">送信する本文(送らない場合は null)</param>
        /// <param name="contentType">本文の種類(body が null なら未使用)</param>
        /// <returns>応答の本文</returns>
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

        /// <summary>
        /// キーと値を application/x-www-form-urlencoded 形式(a=b&amp;c=d)に変換する。
        /// </summary>
        /// <param name="values">変換するキーと値</param>
        /// <returns>変換した文字列</returns>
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

        /// <summary>
        /// ログ用に応答の本文を1行・300文字以内に丸める。
        /// </summary>
        /// <param name="text">丸める文字列(null でもよい)</param>
        /// <returns>丸めた文字列</returns>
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

        /// <summary>
        /// 応答の本文を UTF-8 の文字列として読み取る。
        /// </summary>
        /// <param name="response">読み取り元の応答</param>
        /// <returns>本文。空の場合は空文字</returns>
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
        /// <summary>
        /// エラーの内容を受け取る。
        /// </summary>
        /// <param name="statusCode">HTTP ステータスコード(接続失敗は 0)</param>
        /// <param name="responseBody">エラー応答の本文</param>
        /// <param name="message">エラーメッセージ</param>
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
