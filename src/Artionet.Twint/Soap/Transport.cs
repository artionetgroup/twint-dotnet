using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Artionet.Twint.Soap
{
    /// <summary>One SOAP call: the action and the complete envelope.</summary>
    public sealed class SoapRequest
    {
        /// <summary>Creates a request.</summary>
        public SoapRequest(Uri endpoint, string action, string envelope)
        {
            Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
            Action = action ?? throw new ArgumentNullException(nameof(action));
            Envelope = envelope ?? throw new ArgumentNullException(nameof(envelope));
        }

        /// <summary>URL of the SOAP endpoint.</summary>
        public Uri Endpoint { get; }

        /// <summary>SOAP action (operation name), for example <c>StartOrder</c>.</summary>
        public string Action { get; }

        /// <summary>Complete SOAP 1.1 envelope.</summary>
        public string Envelope { get; }
    }

    /// <summary>Raw answer of a SOAP call.</summary>
    public sealed class SoapResponse
    {
        /// <summary>Creates a response.</summary>
        public SoapResponse(int statusCode, string body)
        {
            StatusCode = statusCode;
            Body = body ?? string.Empty;
        }

        /// <summary>HTTP status code. SOAP faults come with 500.</summary>
        public int StatusCode { get; }

        /// <summary>Body of the answer.</summary>
        public string Body { get; }
    }

    /// <summary>
    /// Sends SOAP envelopes. The default implementation is <see cref="HttpSoapTransport"/>; tests replace it with
    /// <see cref="Testing.ScriptedSoapTransport"/>.
    /// </summary>
    public interface ISoapTransport
    {
        /// <summary>Sends the request and returns the raw answer. Throws <see cref="TwintTransportException"/> on network errors.</summary>
        Task<SoapResponse> SendAsync(SoapRequest request, CancellationToken cancellationToken);
    }

    /// <summary>SOAP 1.1 over HTTPS with <see cref="HttpClient"/>. The client certificate is configured on the handler.</summary>
    public sealed class HttpSoapTransport : ISoapTransport, IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly bool _ownsClient;

        /// <summary>
        /// Uses an existing <see cref="HttpClient"/> whose handler already presents the merchant certificate
        /// (see <see cref="TwintHttpClientFactory"/>). The caller keeps ownership of the client.
        /// </summary>
        public HttpSoapTransport(HttpClient httpClient)
            : this(httpClient, ownsClient: false)
        {
        }

        internal HttpSoapTransport(HttpClient httpClient, bool ownsClient)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _ownsClient = ownsClient;
        }

        /// <inheritdoc />
        public async Task<SoapResponse> SendAsync(SoapRequest request, CancellationToken cancellationToken)
        {
            using (var message = new HttpRequestMessage(HttpMethod.Post, request.Endpoint))
            {
                message.Content = new StringContent(request.Envelope, Encoding.UTF8, "text/xml");
                message.Headers.TryAddWithoutValidation("SOAPAction", "\"" + request.Action + "\"");
                try
                {
                    using (var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false))
                    {
                        var body = response.Content == null
                            ? string.Empty
                            : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return new SoapResponse((int)response.StatusCode, body);
                    }
                }
                catch (HttpRequestException ex)
                {
                    throw new TwintTransportException("TWINT could not be reached: " + ex.Message, innerException: ex);
                }
                catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TwintTransportException("TWINT did not answer in time.", innerException: ex);
                }
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_ownsClient) _httpClient.Dispose();
        }
    }
}
