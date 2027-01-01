using System;
using System.Net.Http;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Artionet.Twint
{
    /// <summary>
    /// Creates an <see cref="HttpClient"/> that presents the merchant certificate (mutual TLS).
    /// The certificate is loaded and owned by the caller; this library never stores it nor its password.
    /// </summary>
    public static class TwintHttpClientFactory
    {
        /// <summary>Creates a handler that presents <paramref name="certificate"/> to TWINT.</summary>
        /// <param name="certificate">The merchant certificate, with its private key (loaded from the .p12 file by the caller).</param>
        public static HttpClientHandler CreateHandler(X509Certificate2 certificate)
        {
            if (certificate == null) throw new ArgumentNullException(nameof(certificate));
            if (!certificate.HasPrivateKey)
            {
                throw new ArgumentException("The TWINT certificate must contain its private key (load the .p12 file, not a .cer).", nameof(certificate));
            }

            var handler = new HttpClientHandler
            {
                ClientCertificateOptions = ClientCertificateOption.Manual,
                UseCookies = false,
                AllowAutoRedirect = false,
            };
#if NETFRAMEWORK
            // .NET Framework 4.8: TLS 1.2 explicitly, the default depends on the machine configuration.
            handler.SslProtocols = SslProtocols.Tls12;
#else
            // .NET 10: let the operating system choose (TLS 1.2 or 1.3).
            handler.SslProtocols = SslProtocols.None;
#endif
            handler.ClientCertificates.Add(certificate);
            return handler;
        }

        /// <summary>Creates an <see cref="HttpClient"/> that presents <paramref name="certificate"/> to TWINT.</summary>
        public static HttpClient Create(X509Certificate2 certificate, TimeSpan? timeout = null)
        {
            var client = new HttpClient(CreateHandler(certificate), disposeHandler: true)
            {
                Timeout = timeout ?? TimeSpan.FromSeconds(30),
            };
            return client;
        }
    }
}
