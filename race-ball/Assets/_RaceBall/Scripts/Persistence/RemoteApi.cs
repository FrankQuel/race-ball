using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RaceBall.StageThree
{
    /// <summary>
    /// HTTPS client for the Race Ball data API (race-ball-api). Every call runs on a worker thread; the
    /// physics loop and the UI never wait for it. The client never holds a database connection string.
    /// </summary>
    internal sealed class RemoteApi
    {
        internal readonly struct Response
        {
            public readonly int status;
            public readonly string body;
            public Response(int status, string body) { this.status = status; this.body = body; }
            public bool Ok => status is >= 200 and < 300;
            /// <summary>No answer, timeout, rate limit or server failure: the same request can be retried later.</summary>
            public bool Retry => status == 0 || status == 408 || status == 429 || status >= 500;
        }

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private readonly Uri root;

        private RemoteApi(Uri root) => this.root = root;

        /// <summary>Reads RACE_BALL_API_URL. HTTPS is required except for a loopback development API.</summary>
        internal static RemoteApi FromEnvironment()
        {
            string value = RaceEnvironment.Read("RACE_BALL_API_URL");
            if (!Uri.TryCreate(value.EndsWith("/") ? value : value + "/", UriKind.Absolute, out Uri uri)
                || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new IOException("RACE_BALL_STORAGE=remote needs RACE_BALL_API_URL with an https address (http only for localhost).");
            return new RemoteApi(uri);
        }

        internal static bool ValidToken(string token) => token != null && token.Length == 64 && token.All(Uri.IsHexDigit);

        internal async Task<Response> Send(string method, string path, string json, string token, CancellationToken cancel,
            long? ifMatch = null)
        {
            try
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(root, path));
                if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (ifMatch.HasValue) request.Headers.TryAddWithoutValidation("If-Match", "\"" + ifMatch.Value + "\"");
                if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                using HttpResponseMessage response = await Http.SendAsync(request, cancel).ConfigureAwait(false);
                string body = response.Content != null ? await response.Content.ReadAsStringAsync().ConfigureAwait(false) : "";
                return new Response((int)response.StatusCode, body);
            }
            catch (Exception error) when (error is HttpRequestException || error is IOException
                || (error is TaskCanceledException && !cancel.IsCancellationRequested))
            {
                return new Response(0, error.Message);
            }
        }
    }
}
