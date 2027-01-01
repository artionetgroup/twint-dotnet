using System;
using System.Threading;
using System.Threading.Tasks;

namespace Artionet.Twint
{
    /// <summary>
    /// Timing of the polling helpers. TWINT sends no webhook for the SOAP API: the shop asks for the state regularly.
    /// The delay starts at <see cref="InitialDelay"/> and grows by <see cref="BackoffFactor"/> up to <see cref="MaxDelay"/>.
    /// </summary>
    public sealed class PollingPolicy
    {
        /// <summary>Delay before the first call. Default 0 (call at once).</summary>
        public TimeSpan FirstCallDelay { get; set; } = TimeSpan.Zero;

        /// <summary>Delay after the first call. Default 2 s, as the official plugins.</summary>
        public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Maximum delay between two calls. Default 10 s, as the official plugins.</summary>
        public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Growth of the delay after each call. Default 1.5. Use 1 for a fixed delay.</summary>
        public double BackoffFactor { get; set; } = 1.5;

        /// <summary>Total time after which the helper gives up with <see cref="TwintPollingTimeoutException"/>.</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Number of network or TWINT system errors in a row that are tolerated (the call is simply repeated). Default 3.
        /// </summary>
        public int MaxConsecutiveTransientErrors { get; set; } = 3;

        /// <summary>Regular payment: 2 s growing to 10 s, for at most 5 minutes.</summary>
        public static PollingPolicy Payment => new PollingPolicy();

        /// <summary>Express Checkout: 2 s growing to 10 s, for at most 10 minutes (the customer fills in data in the app).</summary>
        public static PollingPolicy ExpressCheckout => new PollingPolicy { Timeout = TimeSpan.FromMinutes(10) };

        internal void Validate()
        {
            if (InitialDelay < TimeSpan.Zero || MaxDelay < TimeSpan.Zero || FirstCallDelay < TimeSpan.Zero) throw new ArgumentException("Delays cannot be negative.");
            if (MaxDelay < InitialDelay) throw new ArgumentException("MaxDelay cannot be smaller than InitialDelay.");
            if (BackoffFactor < 1.0 || double.IsNaN(BackoffFactor) || double.IsInfinity(BackoffFactor)) throw new ArgumentException("BackoffFactor must be at least 1.");
            if (Timeout <= TimeSpan.Zero) throw new ArgumentException("Timeout must be positive.");
            if (MaxConsecutiveTransientErrors < 0) throw new ArgumentException("MaxConsecutiveTransientErrors cannot be negative.");
        }

        internal TimeSpan Next(TimeSpan current)
        {
            var ticks = current.Ticks * BackoffFactor;
            return ticks >= MaxDelay.Ticks ? MaxDelay : TimeSpan.FromTicks((long)ticks);
        }
    }

    /// <summary>Generic polling with increasing delay and cancellation.</summary>
    public static class TwintPolling
    {
        /// <summary>
        /// Calls <paramref name="probe"/> until <paramref name="isFinal"/> returns <c>true</c>, waiting longer between calls.
        /// </summary>
        /// <exception cref="TwintPollingTimeoutException">The timeout of <paramref name="policy"/> was reached.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
        public static Task<T> PollAsync<T>(
            Func<CancellationToken, Task<T>> probe,
            Func<T, bool> isFinal,
            PollingPolicy policy,
            CancellationToken cancellationToken = default) =>
            PollAsync(probe, isFinal, policy, cancellationToken, (d, ct) => Task.Delay(d, ct), () => DateTimeOffset.UtcNow);

        internal static async Task<T> PollAsync<T>(
            Func<CancellationToken, Task<T>> probe,
            Func<T, bool> isFinal,
            PollingPolicy policy,
            CancellationToken cancellationToken,
            Func<TimeSpan, CancellationToken, Task> delay,
            Func<DateTimeOffset> utcNow)
        {
            if (probe == null) throw new ArgumentNullException(nameof(probe));
            if (isFinal == null) throw new ArgumentNullException(nameof(isFinal));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            policy.Validate();

            var deadline = utcNow() + policy.Timeout;
            var wait = policy.InitialDelay;
            var attempts = 0;
            var transientErrors = 0;
            object? last = null;

            if (policy.FirstCallDelay > TimeSpan.Zero) await delay(policy.FirstCallDelay, cancellationToken).ConfigureAwait(false);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                attempts++;
                try
                {
                    var result = await probe(cancellationToken).ConfigureAwait(false);
                    transientErrors = 0;
                    last = result;
                    if (isFinal(result)) return result;
                }
                catch (Exception ex) when (IsTransient(ex) && transientErrors < policy.MaxConsecutiveTransientErrors)
                {
                    transientErrors++;
                }

                var remaining = deadline - utcNow();
                if (remaining <= TimeSpan.Zero)
                {
                    throw new TwintPollingTimeoutException(
                        $"No final state after {attempts} calls ({policy.Timeout.TotalSeconds:0} s).", last, attempts);
                }

                await delay(wait < remaining ? wait : remaining, cancellationToken).ConfigureAwait(false);
                wait = policy.Next(wait);
            }
        }

        private static bool IsTransient(Exception ex) =>
            ex is TwintTransportException || (ex is TwintFaultException fault && fault.IsTransient);
    }
}
