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

        /// <summary>
        /// 認可に必要な情報を受け取る。
        /// </summary>
        /// <param name="clientId">Google OAuth クライアントID</param>
        /// <param name="clientSecret">Google OAuth クライアントシークレット</param>
        /// <param name="tokenFilePath">リフレッシュトークンを保存するファイルのパス</param>
        public GoogleAuthenticator(string clientId, string clientSecret, string tokenFilePath)
        {
            this.clientId = clientId;
            this.clientSecret = clientSecret;
            this.tokenFilePath = tokenFilePath;
        }

        /// <summary>
        /// 初回のみ: ブラウザで Google の認可を行い、リフレッシュトークンを保存する。
        /// 完了するまで(ユーザーがブラウザで許可するまで)この場で待機する。
        /// </summary>
        /// <param name="logger">案内メッセージの出力先</param>
        public void AuthorizeInteractive(ILogger logger)
        {
            int port = FindFreePort();
            string redirectUri = "http://localhost:" + port + "/";
            string state = Guid.NewGuid().ToString("N");
            string authUrl = this.BuildAuthorizationUrl(redirectUri, state);

            string code = ReceiveAuthorizationCode(redirectUri, state, authUrl, logger);
            string refreshToken = this.ExchangeCodeForRefreshToken(code, redirectUri);
            this.SaveRefreshToken(refreshToken);
        }

        /// <summary>
        /// 保存済みのリフレッシュトークンを使って、API 呼び出し用のアクセストークンを取得する。
        /// </summary>
        /// <returns>Google API に渡すアクセストークン</returns>
        public string GetAccessToken()
        {
            string refreshToken = this.LoadRefreshToken();
            return this.RequestAccessToken(refreshToken);
        }

        /// <summary>
        /// ブラウザに表示する認可ページの URL を組み立てる。
        /// </summary>
        /// <param name="redirectUri">認可後にブラウザが戻ってくる PC 内のアドレス</param>
        /// <param name="state">リクエストの正当性確認用のランダム文字列</param>
        /// <returns>認可ページの URL</returns>
        private string BuildAuthorizationUrl(string redirectUri, string state)
        {
            return AuthEndpoint
                + "?response_type=code"
                + "&client_id=" + Uri.EscapeDataString(this.clientId)
                + "&redirect_uri=" + Uri.EscapeDataString(redirectUri)
                + "&scope=" + Uri.EscapeDataString(Scope)
                + "&access_type=offline"
                + "&prompt=consent"
                + "&state=" + state;
        }

        /// <summary>
        /// ブラウザを開いてユーザーに認可してもらい、認可コードを受け取る。
        /// </summary>
        /// <param name="redirectUri">認可コードを受け取る PC 内のアドレス</param>
        /// <param name="expectedState">正当なリクエストか確認するための文字列</param>
        /// <param name="authUrl">ブラウザに表示する認可ページの URL</param>
        /// <param name="logger">案内メッセージの出力先</param>
        /// <returns>Google が発行した認可コード</returns>
        private static string ReceiveAuthorizationCode(string redirectUri, string expectedState, string authUrl, ILogger logger)
        {
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add(redirectUri);
                listener.Start();

                logger.Info("ブラウザを開きます。Google アカウントでログインし、アクセスを許可してください。");
                logger.Info("ブラウザが自動で開かない場合は、次の URL をブラウザに貼り付けてください:");
                logger.Info(authUrl);
                TryOpenBrowser(authUrl);

                return WaitForAuthorizationCode(listener, expectedState);
            }
        }

        /// <summary>
        /// ブラウザからのリダイレクト(認可コード付き)が届くまで待つ。
        /// favicon 取得など関係ないリクエストは読み飛ばす。
        /// </summary>
        /// <param name="listener">PC 内で待ち受けている HTTP リスナー</param>
        /// <param name="expectedState">正当なリクエストか確認するための文字列</param>
        /// <returns>Google が発行した認可コード</returns>
        private static string WaitForAuthorizationCode(HttpListener listener, string expectedState)
        {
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

        /// <summary>
        /// 認可コードを Google に送り、リフレッシュトークンと引き換える。
        /// </summary>
        /// <param name="code">ブラウザ経由で受け取った認可コード</param>
        /// <param name="redirectUri">認可時に使ったアドレス(検証のため同じものを送る)</param>
        /// <returns>リフレッシュトークン</returns>
        private string ExchangeCodeForRefreshToken(string code, string redirectUri)
        {
            var values = new Dictionary<string, string>();
            values.Add("grant_type", "authorization_code");
            values.Add("code", code);
            values.Add("client_id", this.clientId);
            values.Add("client_secret", this.clientSecret);
            values.Add("redirect_uri", redirectUri);

            string responseText = PostToTokenEndpoint(values);
            string refreshToken = Json.GetString(Json.AsObject(Json.Parse(responseText)), "refresh_token");
            if (string.IsNullOrEmpty(refreshToken))
            {
                throw new InvalidOperationException("Google からリフレッシュトークンを取得できませんでした。もう一度 --auth を実行してください。");
            }

            return refreshToken;
        }

        /// <summary>
        /// リフレッシュトークンを token.json に保存する。
        /// </summary>
        /// <param name="refreshToken">保存するリフレッシュトークン</param>
        private void SaveRefreshToken(string refreshToken)
        {
            var tokenFile = new Dictionary<string, object>();
            tokenFile.Add("refresh_token", refreshToken);
            File.WriteAllText(this.tokenFilePath, Json.Serialize(tokenFile), Encoding.UTF8);
        }

        /// <summary>
        /// token.json からリフレッシュトークンを読み込む。
        /// ファイルが無い・内容が壊れている場合は、--auth の実行を促すエラーにする。
        /// </summary>
        /// <returns>保存されていたリフレッシュトークン</returns>
        private string LoadRefreshToken()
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

            return refreshToken;
        }

        /// <summary>
        /// リフレッシュトークンを Google に送り、アクセストークンを取得する。
        /// 認可が無効になっている場合は、--auth による再認可を促すエラーにする。
        /// </summary>
        /// <param name="refreshToken">保存済みのリフレッシュトークン</param>
        /// <returns>Google API に渡すアクセストークン</returns>
        private string RequestAccessToken(string refreshToken)
        {
            var values = new Dictionary<string, string>();
            values.Add("grant_type", "refresh_token");
            values.Add("refresh_token", refreshToken);
            values.Add("client_id", this.clientId);
            values.Add("client_secret", this.clientSecret);

            string responseText;
            try
            {
                responseText = PostToTokenEndpoint(values);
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

        /// <summary>
        /// Google のトークン発行 API に POST し、応答の本文を返す。
        /// </summary>
        /// <param name="values">送信するキーと値</param>
        /// <returns>応答の本文(JSON 文字列)</returns>
        private static string PostToTokenEndpoint(Dictionary<string, string> values)
        {
            return WebApi.Request("POST", TokenEndpoint, null, WebApi.FormEncode(values), "application/x-www-form-urlencoded");
        }

        /// <summary>
        /// ブラウザに簡単な HTML ページを返す(認可完了・エラーの案内表示用)。
        /// </summary>
        /// <param name="context">応答先のリクエスト</param>
        /// <param name="statusCode">HTTP ステータスコード</param>
        /// <param name="message">画面に表示する文章</param>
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

        /// <summary>
        /// 使われていないポート番号を OS に割り当ててもらう。
        /// (認可コードを受け取る一時的な待ち受けに使う)
        /// </summary>
        /// <returns>空いているポート番号</returns>
        private static int FindFreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        /// <summary>
        /// 既定のブラウザで URL を開く。開けない環境でもエラーにはせず、
        /// コンソールに表示済みの URL を手動で開いてもらう。
        /// </summary>
        /// <param name="url">開く URL</param>
        private static void TryOpenBrowser(string url)
        {
            try
            {
                Process.Start(url);
            }
            catch (Exception)
            {
                // 開けなければ手動で開いてもらう(URL は表示済み)
            }
        }
    }
}
