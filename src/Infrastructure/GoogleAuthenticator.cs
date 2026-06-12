namespace Garoon2GCal.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Text;
    using Garoon2GCal.Application;

    /// <summary>
    /// Google OAuth 2.0(デスクトップアプリ型)の認可とアクセストークン管理。
    ///
    /// - 初回(--auth): ブラウザで認可 → PC 内で認可コードを受け取り(ループバック方式)、
    ///   リフレッシュトークンを token.json に保存する
    /// - 毎回の同期時: リフレッシュトークンからアクセストークンを取得する
    /// </summary>
    public class GoogleAuthenticator
    {
        private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        private const string Scope = "https://www.googleapis.com/auth/calendar.events";

        private readonly string clientId;
        private readonly string clientSecret;
        private readonly string tokenFilePath;

        public GoogleAuthenticator(string clientId, string clientSecret, string tokenFilePath)
        {
            this.clientId = clientId;
            this.clientSecret = clientSecret;
            this.tokenFilePath = tokenFilePath;
        }

        /// <summary>初回のみ: ブラウザで認可してリフレッシュトークンを保存する</summary>
        public void AuthorizeInteractive(ILogger logger)
        {
            int port = FindFreePort();
            string redirectUri = "http://localhost:" + port + "/";
            string state = Guid.NewGuid().ToString("N");

            string authUrl = AuthEndpoint
                + "?response_type=code"
                + "&client_id=" + Uri.EscapeDataString(this.clientId)
                + "&redirect_uri=" + Uri.EscapeDataString(redirectUri)
                + "&scope=" + Uri.EscapeDataString(Scope)
                + "&access_type=offline"
                + "&prompt=consent"
                + "&state=" + state;

            string code;
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add(redirectUri);
                listener.Start();

                logger.Info("ブラウザを開きます。Google アカウントでログインし、アクセスを許可してください。");
                logger.Info("ブラウザが自動で開かない場合は、次の URL をブラウザに貼り付けてください:");
                logger.Info(authUrl);
                TryOpenBrowser(authUrl);

                code = WaitForAuthorizationCode(listener, state);
            }

            var values = new Dictionary<string, string>();
            values.Add("grant_type", "authorization_code");
            values.Add("code", code);
            values.Add("client_id", this.clientId);
            values.Add("client_secret", this.clientSecret);
            values.Add("redirect_uri", redirectUri);

            string responseText = WebApi.Request(
                "POST", TokenEndpoint, null, WebApi.FormEncode(values), "application/x-www-form-urlencoded");

            string refreshToken = Json.GetString(Json.AsObject(Json.Parse(responseText)), "refresh_token");
            if (string.IsNullOrEmpty(refreshToken))
            {
                throw new InvalidOperationException("Google からリフレッシュトークンを取得できませんでした。もう一度 --auth を実行してください。");
            }

            var tokenFile = new Dictionary<string, object>();
            tokenFile.Add("refresh_token", refreshToken);
            File.WriteAllText(this.tokenFilePath, Json.Serialize(tokenFile), Encoding.UTF8);
        }

        /// <summary>保存済みのリフレッシュトークンからアクセストークンを取得する</summary>
        public string GetAccessToken()
        {
            if (!File.Exists(this.tokenFilePath))
            {
                throw new InvalidOperationException(
                    "Google の認可情報(token.json)がありません。先に garoon2gcal.exe --auth を実行してください。");
            }

            string refreshToken = Json.GetString(
                Json.AsObject(Json.Parse(File.ReadAllText(this.tokenFilePath, Encoding.UTF8))), "refresh_token");
            if (string.IsNullOrEmpty(refreshToken))
            {
                throw new InvalidOperationException(
                    "token.json の内容が不正です。garoon2gcal.exe --auth を実行し直してください。");
            }

            var values = new Dictionary<string, string>();
            values.Add("grant_type", "refresh_token");
            values.Add("refresh_token", refreshToken);
            values.Add("client_id", this.clientId);
            values.Add("client_secret", this.clientSecret);

            string responseText;
            try
            {
                responseText = WebApi.Request(
                    "POST", TokenEndpoint, null, WebApi.FormEncode(values), "application/x-www-form-urlencoded");
            }
            catch (WebApiException ex)
            {
                if (ex.ResponseBody != null && ex.ResponseBody.Contains("invalid_grant"))
                {
                    throw new InvalidOperationException(
                        "Google の認可が無効になっています。garoon2gcal.exe --auth を実行して再認可してください。", ex);
                }

                throw new InvalidOperationException("Google のアクセストークンを取得できませんでした: " + ex.Message, ex);
            }

            string accessToken = Json.GetString(Json.AsObject(Json.Parse(responseText)), "access_token");
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new InvalidOperationException("Google の応答にアクセストークンが含まれていませんでした。");
            }

            return accessToken;
        }

        private static string WaitForAuthorizationCode(HttpListener listener, string expectedState)
        {
            // ブラウザからのリダイレクト(認可コード付き)が届くまで待つ。
            // favicon 取得など関係ないリクエストは読み飛ばす。
            while (true)
            {
                HttpListenerContext context = listener.GetContext();
                string code = context.Request.QueryString["code"];
                string error = context.Request.QueryString["error"];
                string state = context.Request.QueryString["state"];

                if (code == null && error == null)
                {
                    Respond(context, 404, "Not Found");
                    continue;
                }

                if (state != expectedState)
                {
                    Respond(context, 400, "リクエストの検証に失敗しました。コマンド画面から認可をやり直してください。");
                    throw new InvalidOperationException("認可リクエストの検証(state)に失敗しました。もう一度 --auth を実行してください。");
                }

                if (error != null)
                {
                    Respond(context, 400, "認可がキャンセルされました。この画面を閉じてください。");
                    throw new InvalidOperationException("Google の認可が許可されませんでした (" + error + ")。");
                }

                Respond(context, 200, "認可が完了しました。この画面を閉じて、コマンド画面に戻ってください。");
                return code;
            }
        }

        private static void Respond(HttpListenerContext context, int statusCode, string message)
        {
            string html = "<html><head><meta charset=\"utf-8\"><title>garoon2gcal</title></head><body><p>"
                + message + "</p></body></html>";
            byte[] bytes = Encoding.UTF8.GetBytes(html);
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }

        private static int FindFreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private static void TryOpenBrowser(string url)
        {
            try
            {
                Process.Start(url);
            }
            catch (Exception)
            {
                // 開けなければコンソールに表示済みの URL を手動で開いてもらう
            }
        }
    }
}
