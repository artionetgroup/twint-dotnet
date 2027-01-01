using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class PollingTests
    {
        private static readonly PollingPolicy Fast = new PollingPolicy
        {
            InitialDelay = TimeSpan.FromSeconds(1),
            MaxDelay = TimeSpan.FromSeconds(4),
            BackoffFactor = 2,
            Timeout = TimeSpan.FromSeconds(30),
        };

        [Fact]
        public async Task Waits_with_increasing_delay_until_success()
        {
            var h = new Harness()
                .Reply("MonitorOrder", "MonitorOrder_Received")
                .Reply("MonitorOrder", "MonitorOrder_Pending")
                .Reply("MonitorOrder", "MonitorOrder_Pending")
                .Reply("MonitorOrder", "MonitorOrder_Pending")
                .Reply("MonitorOrder", "MonitorOrder_Success");

            var order = await h.Client.WaitForOrderAsync(Ids.Order, Fast);

            Assert.True(order.IsSuccessful);
            Assert.Equal(new[] { 1.0, 2.0, 4.0, 4.0 }, h.Delays.Select(d => d.TotalSeconds));
            Assert.Equal(0, h.Transport.Pending);
        }

        [Fact]
        public async Task Stops_when_the_merchant_has_to_confirm()
        {
            var h = new Harness()
                .Reply("MonitorOrder", "MonitorOrder_Pending")
                .Reply("MonitorOrder", "MonitorOrder_ConfirmationPending")
                .Reply("ConfirmOrder", "ConfirmOrder_Success");

            var order = await h.Client.WaitForOrderAsync(Ids.Order, Fast);
            Assert.True(order.IsConfirmationPending);

            var confirmed = await h.Client.ConfirmOrderAsync(order.OrderUuid, order.AuthorizedAmount ?? order.RequestedAmount);
            Assert.True(confirmed.IsSuccessful);
        }

        [Theory]
        [InlineData("MonitorOrder_ClientTimeout", OrderReason.ClientTimeout)]
        [InlineData("MonitorOrder_CustomerAbort", OrderReason.CustomerAbort)]
        [InlineData("MonitorOrder_GeneralError", OrderReason.GeneralError)]
        public async Task Stops_on_failure(string fixture, OrderReason reason)
        {
            var h = new Harness().Reply("MonitorOrder", "MonitorOrder_Pending").Reply("MonitorOrder", fixture);
            var order = await h.Client.WaitForOrderAsync(Ids.Order, Fast);
            Assert.True(order.IsFailed);
            Assert.Equal(reason, order.Reason);
        }

        [Fact]
        public async Task Gives_up_after_the_timeout_with_the_last_state()
        {
            var h = new Harness();
            h.Transport.SetDefault("MonitorOrder", Fixture.Load("MonitorOrder_Pending"));
            var policy = new PollingPolicy { InitialDelay = TimeSpan.FromSeconds(2), MaxDelay = TimeSpan.FromSeconds(10), Timeout = TimeSpan.FromSeconds(60) };

            var ex = await Assert.ThrowsAsync<TwintPollingTimeoutException>(() => h.Client.WaitForOrderAsync(Ids.Order, policy));

            var last = Assert.IsType<TwintOrder>(ex.LastResult);
            Assert.Equal(OrderReason.OrderPending, last.Reason);
            Assert.True(ex.Attempts > 3);
            Assert.Equal(TimeSpan.FromSeconds(60), TimeSpan.FromTicks(h.Delays.Sum(d => d.Ticks)));
            Assert.All(h.Delays, d => Assert.True(d <= TimeSpan.FromSeconds(10)));
        }

        [Fact]
        public async Task Cancellation_stops_polling()
        {
            var h = new Harness();
            h.Transport.SetDefault("MonitorOrder", Fixture.Load("MonitorOrder_Pending"));
            using (var cts = new CancellationTokenSource())
            {
                var calls = 0;
                h.Transport.SetDefault("MonitorOrder", Fixture.Load("MonitorOrder_Pending"));
                var policy = new PollingPolicy { Timeout = TimeSpan.FromHours(1) };
                var task = TwintPolling.PollAsync<int>(
                    async ct =>
                    {
                        await h.Client.MonitorOrderAsync(Ids.Order, false, ct);
                        if (++calls == 3) cts.Cancel();
                        return calls;
                    },
                    _ => false,
                    policy,
                    cts.Token,
                    (d, ct) => { ct.ThrowIfCancellationRequested(); return Task.CompletedTask; },
                    () => h.Now);

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
                Assert.Equal(3, calls);
            }
        }

        [Fact]
        public async Task Transient_errors_are_retried()
        {
            var h = new Harness()
                .Reply("MonitorOrder", "MonitorOrder_Pending")
                .Reply("MonitorOrder", "Fault_SystemError");
            h.Transport.EnqueueNetworkError("MonitorOrder");
            h.Reply("MonitorOrder", "MonitorOrder_Success");

            var order = await h.Client.WaitForOrderAsync(Ids.Order, Fast);

            Assert.True(order.IsSuccessful);
            Assert.Equal(4, h.Transport.Requests.Count);
        }

        [Fact]
        public async Task Too_many_transient_errors_are_thrown()
        {
            var h = new Harness();
            for (var i = 0; i < 4; i++) h.Transport.EnqueueNetworkError("MonitorOrder");
            await Assert.ThrowsAsync<TwintTransportException>(() => h.Client.WaitForOrderAsync(Ids.Order, Fast));
            Assert.Equal(4, h.Transport.Requests.Count);
        }

        [Fact]
        public async Task Business_errors_are_not_retried()
        {
            var h = new Harness().Reply("MonitorOrder", "Fault_InvalidMerchant");
            await Assert.ThrowsAsync<TwintValidationException>(() => h.Client.WaitForOrderAsync(Ids.Order, Fast));
            Assert.Single(h.Transport.Requests);
        }

        [Fact]
        public async Task Express_checkout_waits_until_paired_or_aborted()
        {
            var h = new Harness()
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_InProgress")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_InProgress")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_ActiveFullData")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_InProgress")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_Aborted");

            var paired = await h.Client.WaitForFastCheckoutCheckInAsync(Ids.Pairing, Fast);
            Assert.True(paired.IsPaired);
            Assert.NotNull(paired.CustomerData);

            var aborted = await h.Client.WaitForFastCheckoutCheckInAsync(Ids.Pairing, Fast);
            Assert.True(aborted.IsAborted);
        }

        [Fact]
        public async Task Policy_is_validated_and_presets_match_the_official_plugins()
        {
            Assert.Equal(TimeSpan.FromSeconds(2), PollingPolicy.Payment.InitialDelay);
            Assert.Equal(TimeSpan.FromSeconds(10), PollingPolicy.Payment.MaxDelay);
            Assert.Equal(TimeSpan.FromMinutes(10), PollingPolicy.ExpressCheckout.Timeout);
            Assert.NotSame(PollingPolicy.Payment, PollingPolicy.Payment);

            Task Run(PollingPolicy p) => TwintPolling.PollAsync(_ => Task.FromResult(1), _ => true, p);
            await Assert.ThrowsAsync<ArgumentException>(() => Run(new PollingPolicy { BackoffFactor = 0.5 }));
            await Assert.ThrowsAsync<ArgumentException>(() => Run(new PollingPolicy { MaxDelay = TimeSpan.FromSeconds(1) }));
            await Assert.ThrowsAsync<ArgumentException>(() => Run(new PollingPolicy { Timeout = TimeSpan.Zero }));
        }

        [Fact]
        public async Task First_call_delay_is_applied()
        {
            var h = new Harness().Reply("MonitorOrder", "MonitorOrder_Success");
            var policy = new PollingPolicy { FirstCallDelay = TimeSpan.FromSeconds(3) };
            await h.Client.WaitForOrderAsync(Ids.Order, policy);
            Assert.Equal(new[] { TimeSpan.FromSeconds(3) }, h.Delays);
        }

        [Fact]
        public async Task Public_poll_helper_really_waits()
        {
            var calls = 0;
            var result = await TwintPolling.PollAsync(
                _ => Task.FromResult(++calls),
                n => n == 2,
                new PollingPolicy { InitialDelay = TimeSpan.FromMilliseconds(10), MaxDelay = TimeSpan.FromMilliseconds(10), Timeout = TimeSpan.FromSeconds(5) });
            Assert.Equal(2, result);
        }
    }
}
