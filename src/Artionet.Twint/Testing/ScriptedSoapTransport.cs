using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Artionet.Twint.Soap;

namespace Artionet.Twint.Testing
{
    /// <summary>
    /// Fake transport that replays prepared answers, per SOAP action and in order, and records every request.
    /// Meant for unit tests of applications that use this library, and for demos without a TWINT certificate.
    /// </summary>
    public sealed class ScriptedSoapTransport : ISoapTransport
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, Queue<Func<SoapRequest, SoapResponse>>> _queues =
            new Dictionary<string, Queue<Func<SoapRequest, SoapResponse>>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Func<SoapRequest, SoapResponse>> _defaults =
            new Dictionary<string, Func<SoapRequest, SoapResponse>>(StringComparer.Ordinal);
        private readonly List<SoapRequest> _requests = new List<SoapRequest>();

        /// <summary>Requests received, in order.</summary>
        public IReadOnlyList<SoapRequest> Requests
        {
            get
            {
                lock (_gate) return _requests.ToArray();
            }
        }

        /// <summary>Adds an answer for the next call of <paramref name="action"/>.</summary>
        public ScriptedSoapTransport Enqueue(string action, string responseXml, int statusCode = 200) =>
            Enqueue(action, _ => new SoapResponse(statusCode, responseXml));

        /// <summary>Adds a computed answer for the next call of <paramref name="action"/>.</summary>
        public ScriptedSoapTransport Enqueue(string action, Func<SoapRequest, SoapResponse> responder)
        {
            lock (_gate)
            {
                if (!_queues.TryGetValue(action, out var queue))
                {
                    queue = new Queue<Func<SoapRequest, SoapResponse>>();
                    _queues[action] = queue;
                }

                queue.Enqueue(responder);
            }

            return this;
        }

        /// <summary>Answer used for <paramref name="action"/> when its queue is empty (for example EnrollCashRegister).</summary>
        public ScriptedSoapTransport SetDefault(string action, string responseXml, int statusCode = 200)
        {
            lock (_gate) _defaults[action] = _ => new SoapResponse(statusCode, responseXml);
            return this;
        }

        /// <summary>Makes the next call of <paramref name="action"/> fail as a network error.</summary>
        public ScriptedSoapTransport EnqueueNetworkError(string action, string message = "Simulated network error") =>
            Enqueue(action, _ => throw new TwintTransportException(message));

        /// <summary>Number of prepared answers not used yet.</summary>
        public int Pending
        {
            get
            {
                lock (_gate)
                {
                    var count = 0;
                    foreach (var queue in _queues.Values) count += queue.Count;
                    return count;
                }
            }
        }

        /// <inheritdoc />
        public Task<SoapResponse> SendAsync(SoapRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Func<SoapRequest, SoapResponse>? responder;
            lock (_gate)
            {
                _requests.Add(request);
                if (_queues.TryGetValue(request.Action, out var queue) && queue.Count > 0)
                {
                    responder = queue.Dequeue();
                }
                else if (!_defaults.TryGetValue(request.Action, out responder))
                {
                    throw new InvalidOperationException("ScriptedSoapTransport: no answer prepared for " + request.Action + ".");
                }
            }

            return Task.FromResult(responder(request));
        }
    }
}
