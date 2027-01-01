using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Artionet.Twint
{
    /// <summary>One TWINT app on iOS (each issuing bank has its own app and URL scheme).</summary>
    public sealed class IosAppScheme
    {
        // Schemes published by TWINT have the form twint-issuerN:// (see the app-switch configuration). Anything else
        // (javascript:, http:, control characters, extra path...) is refused, so that a tampered list cannot turn the
        // link into something else.
        private static readonly Regex SchemePattern = new Regex(@"\Atwint-[a-z0-9.+-]+://\z", RegexOptions.CultureInvariant);

        /// <summary>Creates an entry. Throws <see cref="ArgumentException"/> when the scheme is not a TWINT scheme.</summary>
        public IosAppScheme(string urlScheme, string displayName)
        {
            if (!IsValidScheme(urlScheme)) throw new ArgumentException("Not a TWINT app URL scheme (expected twint-...://).", nameof(urlScheme));
            UrlScheme = urlScheme.ToLowerInvariant();
            DisplayName = displayName ?? string.Empty;
        }

        /// <summary>Whether <paramref name="urlScheme"/> has the form <c>twint-xxx://</c> (letters, digits, <c>.+-</c>).</summary>
        public static bool IsValidScheme(string? urlScheme) =>
            urlScheme != null && SchemePattern.IsMatch(urlScheme.ToLowerInvariant());

        /// <summary>URL scheme, for example <c>twint-issuer1://</c>.</summary>
        public string UrlScheme { get; }

        /// <summary>Name to show, for example <c>UBS TWINT</c>.</summary>
        public string DisplayName { get; }
    }

    /// <summary>
    /// App switch: on a phone, open the TWINT app directly instead of showing the QR code.
    /// The URL formats are the ones of the official TWINT PHP SDK.
    /// </summary>
    public static class TwintAppSwitch
    {
        /// <summary>Detects iOS or Android from the <c>User-Agent</c> header.</summary>
        public static DeviceType DetectDevice(string? userAgent)
        {
            if (string.IsNullOrEmpty(userAgent)) return DeviceType.Other;
            if (userAgent!.IndexOf("iPhone", StringComparison.Ordinal) >= 0 || userAgent.IndexOf("iPad", StringComparison.Ordinal) >= 0) return DeviceType.Ios;
            if (userAgent.IndexOf("Android", StringComparison.Ordinal) >= 0) return DeviceType.Android;
            return DeviceType.Other;
        }

        /// <summary>
        /// Android intent URL: <c>intent://payment#Intent;action=ch.twint.action.TWINT_PAYMENT;scheme=twint;S.code=TOKEN;S.startingOrigin=EXTERNAL_WEB_BROWSER;S.browser_fallback_url=;end</c>.
        /// </summary>
        /// <param name="token">The pairing token: <see cref="TwintOrder.Token"/> or <see cref="FastCheckoutCheckIn.DisplayToken"/>.</param>
        /// <param name="browserFallbackUrl">Optional page opened when no TWINT app is installed.</param>
        public static string BuildAndroidIntentUrl(string token, string? browserFallbackUrl = null)
        {
            CheckToken(token);
            if (browserFallbackUrl != null
                && (!Uri.TryCreate(browserFallbackUrl, UriKind.Absolute, out var fallback)
                    || (fallback.Scheme != Uri.UriSchemeHttps && fallback.Scheme != Uri.UriSchemeHttp)))
            {
                throw new ArgumentException("The fallback URL must be an absolute http(s) URL.", nameof(browserFallbackUrl));
            }

            // Every value coming from outside is percent-encoded: no ';', '#' or '&' can end the intent early.
            var parts = new[]
            {
                "action=ch.twint.action.TWINT_PAYMENT",
                "scheme=twint",
                "S.code=" + Uri.EscapeDataString(token),
                "S.startingOrigin=EXTERNAL_WEB_BROWSER",
                "S.browser_fallback_url=" + (browserFallbackUrl == null ? string.Empty : Uri.EscapeDataString(browserFallbackUrl)),
            };
            return "intent://payment#Intent;" + string.Join(";", parts) + ";end";
        }

        /// <summary>Android intent URL for a numeric token.</summary>
        public static string BuildAndroidIntentUrl(int token, string? browserFallbackUrl = null) =>
            BuildAndroidIntentUrl(token.ToString(System.Globalization.CultureInfo.InvariantCulture), browserFallbackUrl);

        /// <summary>
        /// iOS URL for one issuer app: <c>{scheme}applinks/?al_applink_data={json}</c>, where the JSON carries the token.
        /// The JSON is percent-encoded (the official PHP SDK sends it decoded; both are read the same by a URL parser).
        /// Show one link per entry of <see cref="GetIosAppSchemesAsync"/> and let the customer choose their bank.
        /// </summary>
        public static string BuildIosAppUrl(IosAppScheme app, string token)
        {
            if (app == null) throw new ArgumentNullException(nameof(app));
            CheckToken(token);
            var json = "{\"app_action_type\":\"TWINT_PAYMENT\",\"extras\":{\"code\":\"" + JsonEscape(token) + "\"},"
                + "\"referer_app_link\":{\"target_url\":\"\",\"url\":\"\",\"app_name\":\"EXTERNAL_WEB_BROWSER\"},\"version\":\"6.0\"}";
            if (!IosAppScheme.IsValidScheme(app.UrlScheme)) throw new ArgumentException("Not a TWINT app URL scheme.", nameof(app));
            return app.UrlScheme + "applinks/?al_applink_data=" + Uri.EscapeDataString(json);
        }

        /// <summary>iOS URL for a numeric token.</summary>
        public static string BuildIosAppUrl(IosAppScheme app, int token) =>
            BuildIosAppUrl(app, token.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>
        /// Downloads the list of TWINT apps for iOS (public JSON, no certificate needed). Cache the result (for example one hour).
        /// </summary>
        public static async Task<IReadOnlyList<IosAppScheme>> GetIosAppSchemesAsync(HttpClient httpClient, TwintEnvironment environment, CancellationToken cancellationToken = default)
        {
            if (httpClient == null) throw new ArgumentNullException(nameof(httpClient));
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            var url = environment.AppSchemeConfigUrl ?? throw new InvalidOperationException("This environment has no app-switch configuration URL.");
            try
            {
                using (var response = await httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false))
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new TwintTransportException("The app-switch configuration answered HTTP " + (int)response.StatusCode + ".", (int)response.StatusCode, body);
                    }

                    return ParseIosAppSchemes(body);
                }
            }
            catch (HttpRequestException ex)
            {
                throw new TwintTransportException("The app-switch configuration could not be read: " + ex.Message, innerException: ex);
            }
        }

        /// <summary>Reads the JSON <c>{"appSwitchConfigList":[{"issuerUrlScheme":"...","displayName":"..."}]}</c>.</summary>
        public static IReadOnlyList<IosAppScheme> ParseIosAppSchemes(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            AppSwitchConfig? config;
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(AppSwitchConfig));
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    config = serializer.ReadObject(stream) as AppSwitchConfig;
                }
            }
            catch (SerializationException ex)
            {
                throw new TwintProtocolException("Invalid app-switch configuration.", ex);
            }

            // Entries whose scheme is not a TWINT scheme are dropped.
            return (config?.List ?? new List<AppSwitchEntry>())
                .Where(e => IosAppScheme.IsValidScheme(e.Scheme))
                .Select(e => new IosAppScheme(e.Scheme!, e.Name ?? string.Empty))
                .ToList();
        }

        private static readonly Regex TokenPattern = new Regex(@"\A[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant);

        private static void CheckToken(string token)
        {
            // Numeric tokens (StartOrder) and display tokens (Express Checkout) are short alphanumeric strings.
            if (token == null || !TokenPattern.IsMatch(token)) throw new ArgumentException("The token must be 1 to 64 letters, digits, '-' or '_'.", nameof(token));
        }

        private static string JsonEscape(string value)
        {
            var builder = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '/': builder.Append("\\/"); break;
                    default:
                        if (c < ' ') builder.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                        else builder.Append(c);
                        break;
                }
            }

            return builder.ToString();
        }

        [DataContract]
        internal sealed class AppSwitchConfig
        {
            [DataMember(Name = "appSwitchConfigList")]
            public List<AppSwitchEntry>? List { get; set; }
        }

        [DataContract]
        internal sealed class AppSwitchEntry
        {
            [DataMember(Name = "issuerUrlScheme")]
            public string? Scheme { get; set; }

            [DataMember(Name = "displayName")]
            public string? Name { get; set; }
        }
    }
}
