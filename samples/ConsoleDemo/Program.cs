using System;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Artionet.Twint;

namespace ConsoleDemo
{
    /// <summary>
    /// End-to-end demo: a regular payment, an Express Checkout and a partial refund.
    ///
    ///   dotnet run --project samples/ConsoleDemo                 simulated TWINT (no certificate, no network)
    ///   dotnet run --project samples/ConsoleDemo -- --live       TWINT test environment, configured by environment variables:
    ///
    ///     TWINT_ENVIRONMENT        Test (default), Production or a URL
    ///     TWINT_MERCHANT_UUID      store UUID given by TWINT (or TWINT_MERCHANT_ALIAS)
    ///     TWINT_CASH_REGISTER_ID   default: artionet-demo
    ///     TWINT_CERT_PATH          path of the .p12 file, outside the repository
    ///     TWINT_CERT_PASSWORD      its password (read from the environment only, never written anywhere)
    /// </summary>
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            var live = args.Contains("--live");
            using (var cancel = new CancellationTokenSource())
            {
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    cancel.Cancel();
                };

                try
                {
                    using (var client = live ? CreateLiveClient() : CreateSimulatedClient())
                    {
                        var polling = live
                            ? PollingPolicy.Payment
                            : new PollingPolicy { InitialDelay = TimeSpan.FromMilliseconds(100), MaxDelay = TimeSpan.FromMilliseconds(300), Timeout = TimeSpan.FromSeconds(30) };

                        Console.WriteLine("== TWINT demo (" + (live ? client.Options.Environment.ToString() : "simulated") + ")");
                        Console.WriteLine("System status: " + await client.CheckSystemStatusAsync(cancel.Token));
                        var validity = await client.GetCertificateValidityAsync(cancel.Token);
                        Console.WriteLine($"Certificate valid until {validity.ExpiryDate:yyyy-MM-dd} ({validity.DaysLeft(DateTime.Today)} days), renewal allowed: {validity.RenewalAllowed}");

                        await RegularPaymentAsync(client, polling, cancel.Token);
                        var expressOrder = await ExpressCheckoutAsync(client, polling, cancel.Token);
                        if (expressOrder != null)
                        {
                            Console.WriteLine();
                            Console.WriteLine("-- Partial refund of CHF 7.00 (shipping)");
                            var refund = await client.ReverseOrderAsync(expressOrder.MerchantTransactionReference + "-R1", expressOrder.OrderUuid, Money.Chf(7m), cancel.Token);
                            Console.WriteLine("Refund " + refund.OrderUuid + ": " + refund.Status + " / " + refund.Reason);
                        }
                    }

                    return 0;
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("Cancelled.");
                    return 2;
                }
                catch (TwintException ex)
                {
                    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
                    return 1;
                }
            }
        }

        private static async Task RegularPaymentAsync(TwintClient client, PollingPolicy polling, CancellationToken ct)
        {
            Console.WriteLine();
            Console.WriteLine("-- Regular payment of CHF 49.90");
            var reference = "DEMO-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            var order = await client.StartOrderAsync(new StartOrderRequest(reference, Money.Chf(49.90m)), ct);
            Console.WriteLine("Order " + order.OrderUuid + ", token to type in the app: " + order.Token);
            Console.WriteLine("QR code image: " + (order.QrCode?.MediaType ?? "none") + ", " + (order.QrCode?.GetBytes().Length ?? 0) + " bytes; payload to draw your own: " + order.QrCodePayload);
            Console.WriteLine("Android app switch: " + TwintAppSwitch.BuildAndroidIntentUrl(order.Token ?? 0));
            Console.WriteLine("iOS app switch (first app): " + TwintAppSwitch.BuildIosAppUrl(new IosAppScheme("twint-issuer1://", "Example"), order.Token ?? 0));
            Console.WriteLine("Waiting for the customer (scan the code with the TWINT test app)...");

            try
            {
                order = await client.WaitForOrderAsync(order.OrderUuid, polling, ct);
            }
            catch (TwintPollingTimeoutException)
            {
                Console.WriteLine("No answer in time: cancelling the order.");
                await client.CancelOrderAsync(order.OrderUuid, ct);
                return;
            }

            Console.WriteLine("State: " + order.Status + " / " + order.Reason);
            if (order.IsConfirmationPending)
            {
                // The shop records the order first, then confirms. If recording fails, call CancelOrderAsync instead.
                order = await client.ConfirmOrderAsync(order.OrderUuid, order.RequestedAmount, cancellationToken: ct);
                Console.WriteLine("Confirmed: " + order.Status + " / " + order.Reason);
            }
        }

        private static async Task<TwintOrder?> ExpressCheckoutAsync(TwintClient client, PollingPolicy polling, CancellationToken ct)
        {
            Console.WriteLine();
            Console.WriteLine("-- Express Checkout: cart CHF 84.50 without shipping");
            var cart = new FastCheckoutCheckInRequest(
                Money.Chf(84.50m),
                CustomerDataScopes.All,
                new[]
                {
                    new ShippingMethod("post-priority", "Post Priority", Money.Chf(9m), "Next working day"),
                    new ShippingMethod("post-economy", "Post Economy", Money.Chf(7m)),
                    new ShippingMethod("pickup", "Retrait en magasin", Money.ZeroChf),
                });
            var checkIn = await client.RequestFastCheckoutCheckInAsync(cart, ct);
            Console.WriteLine("Pairing " + checkIn.PairingUuid + ", token: " + checkIn.DisplayToken);

            FastCheckoutState state;
            try
            {
                state = await client.WaitForFastCheckoutCheckInAsync(checkIn.PairingUuid, polling, ct);
            }
            catch (TwintPollingTimeoutException)
            {
                await client.CancelCheckInAsync(checkIn.PairingUuid, CancelCheckInReason.PaymentAbort, ct);
                Console.WriteLine("No answer in time: check-in cancelled.");
                return null;
            }

            if (!state.IsPaired)
            {
                Console.WriteLine("The customer cancelled.");
                return null;
            }

            var data = state.CustomerData;
            Console.WriteLine("Shipping: " + state.ShippingMethodId);
            Console.WriteLine("Address: " + (data?.ShippingAddress?.ToString() ?? data?.RawShippingAddress ?? "-"));
            Console.WriteLine("E-mail: " + data?.Email + ", phone: " + data?.PhoneNumber + ", age: " + data?.AgeOn(DateTime.Today));

            var total = cart.TotalFor(state.ShippingMethodId);
            var reference = "DEMO-X-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            var order = await client.StartFastCheckoutOrderAsync(checkIn.PairingUuid, reference, total, cancellationToken: ct);
            Console.WriteLine("Order " + order.OrderUuid + " for " + total);
            order = await client.WaitForOrderAsync(order.OrderUuid, polling, ct);
            if (order.IsConfirmationPending)
            {
                order = await client.ConfirmOrderAsync(order.OrderUuid, total, cancellationToken: ct);
            }

            Console.WriteLine("State: " + order.Status + " / " + order.Reason);
            return order.IsSuccessful ? order : null;
        }

        private static TwintClient CreateSimulatedClient()
        {
            var options = new TwintClientOptions { MerchantAliasId = "demo", CashRegisterId = "webshop-demo", ClientSoftwareName = "Artionet.Twint ConsoleDemo" };
            return new TwintClient(options, SimulatedTwint.Create());
        }

        private static TwintClient CreateLiveClient()
        {
            string Required(string name) =>
                Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
                    ? value
                    : throw new InvalidOperationException("Missing environment variable " + name + ".");

            var options = new TwintClientOptions
            {
                Environment = TwintEnvironment.Parse(Environment.GetEnvironmentVariable("TWINT_ENVIRONMENT") ?? "Test"),
                CashRegisterId = Environment.GetEnvironmentVariable("TWINT_CASH_REGISTER_ID") ?? "artionet-demo",
                ClientSoftwareName = "Artionet.Twint ConsoleDemo",
            };
            var alias = Environment.GetEnvironmentVariable("TWINT_MERCHANT_ALIAS");
            if (!string.IsNullOrEmpty(alias)) options.MerchantAliasId = alias;
            else options.MerchantUuid = Guid.Parse(Required("TWINT_MERCHANT_UUID"));

            // The certificate is loaded here, by the application, and never stored by the library.
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(
                Required("TWINT_CERT_PATH"),
                Required("TWINT_CERT_PASSWORD"),
                // Windows (SChannel) needs a key it can reach for client authentication; elsewhere keep it in memory only.
                OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet);
            Console.WriteLine($"Certificate {certificate.Subject}, valid until {certificate.NotAfter:yyyy-MM-dd}");
            return TwintClient.Create(options, certificate);
        }
    }
}
