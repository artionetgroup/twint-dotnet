using System;

namespace Artionet.Twint
{
    /// <summary>
    /// A TWINT environment: the SOAP endpoint of the Merchant Service and the URL of the iOS app-switch configuration.
    /// </summary>
    public sealed class TwintEnvironment
    {
        private const string ServicePath = "/merchant/service/TWINTMerchantServiceV10";
        private const string AppSchemePath = "/appSwitch/v1/configs";

        private TwintEnvironment(string name, Uri soapEndpoint, Uri? appSchemeConfigUrl)
        {
            Name = name;
            SoapEndpoint = soapEndpoint;
            AppSchemeConfigUrl = appSchemeConfigUrl;
        }

        /// <summary>Test environment (PAT): <c>https://service-pat.twint.ch</c>.</summary>
        public static TwintEnvironment Test { get; } = new TwintEnvironment(
            "Test",
            new Uri("https://service-pat.twint.ch" + ServicePath),
            new Uri("https://app.scheme-pat.twint.ch" + AppSchemePath));

        /// <summary>Production environment: <c>https://service.twint.ch</c>.</summary>
        public static TwintEnvironment Production { get; } = new TwintEnvironment(
            "Production",
            new Uri("https://service.twint.ch" + ServicePath),
            new Uri("https://app.scheme.twint.ch" + AppSchemePath));

        /// <summary>
        /// A custom endpoint, for example a local mock server or a proxy.
        /// </summary>
        /// <param name="soapEndpoint">Full URL of the SOAP endpoint (HTTPS strongly recommended).</param>
        /// <param name="appSchemeConfigUrl">Optional URL of the iOS app-switch configuration.</param>
        public static TwintEnvironment Custom(Uri soapEndpoint, Uri? appSchemeConfigUrl = null)
        {
            if (soapEndpoint == null) throw new ArgumentNullException(nameof(soapEndpoint));
            if (!soapEndpoint.IsAbsoluteUri) throw new ArgumentException("The endpoint must be an absolute URL.", nameof(soapEndpoint));
            return new TwintEnvironment("Custom", soapEndpoint, appSchemeConfigUrl);
        }

        /// <summary>Parses <c>Test</c>, <c>Production</c> or an absolute URL (custom endpoint), for configuration files.</summary>
        public static TwintEnvironment Parse(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Empty environment.", nameof(value));
            var trimmed = value.Trim();
            if (string.Equals(trimmed, "Test", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "PAT", StringComparison.OrdinalIgnoreCase))
            {
                return Test;
            }

            if (string.Equals(trimmed, "Production", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Prod", StringComparison.OrdinalIgnoreCase))
            {
                return Production;
            }

            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return Custom(uri);
            throw new FormatException($"Unknown TWINT environment '{value}'. Use Test, Production or an absolute URL.");
        }

        /// <summary>Name: Test, Production or Custom.</summary>
        public string Name { get; }

        /// <summary>URL of the SOAP endpoint.</summary>
        public Uri SoapEndpoint { get; }

        /// <summary>URL of the iOS app-switch configuration (list of issuer apps), if known.</summary>
        public Uri? AppSchemeConfigUrl { get; }

        /// <inheritdoc />
        public override string ToString() => Name + " (" + SoapEndpoint + ")";
    }
}
