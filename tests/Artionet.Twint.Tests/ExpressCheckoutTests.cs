using System;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Artionet.Twint.Soap;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class ExpressCheckoutTests
    {
        private static readonly XNamespace M = Ns.Merchant;
        private static readonly XNamespace B = Ns.Base;

        private static FastCheckoutCheckInRequest Cart() =>
            new FastCheckoutCheckInRequest(
                Money.Chf(84.50m),
                CustomerDataScopes.All,
                new[]
                {
                    new ShippingMethod("post-priority", "Post Priority", Money.Chf(9m), "1 working day"),
                    new ShippingMethod("post-economy", "Post Economy", Money.Chf(7m)),
                    new ShippingMethod("pickup", "Retrait au magasin (Genève)", Money.ZeroChf),
                });

        [Fact]
        public async Task RequestFastCheckoutCheckIn_sends_priced_shipping_methods_and_scopes()
        {
            var h = new Harness().Reply("RequestFastCheckoutCheckIn", "RequestFastCheckoutCheckIn_Ok");

            var checkIn = await h.Client.RequestFastCheckoutCheckInAsync(Cart());

            Assert.Equal(Ids.Pairing, checkIn.PairingUuid);
            Assert.Equal(PairingStatus.PairingInProgress, checkIn.PairingStatus);
            Assert.Equal("A1B2C3", checkIn.DisplayToken);
            Assert.Equal("A1B2C3", checkIn.QrCodePayload);
            Assert.Equal("0123456789abcdef", checkIn.ApiToken);
            Assert.NotNull(checkIn.TokenQrCode);
            Assert.NotNull(checkIn.BestQrCode);

            var body = h.Body("RequestFastCheckoutCheckIn");
            Assert.Equal("84.50", body.Element(M + "NetAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal(new[] { "date_of_birth", "email", "phone_number", "shipping_address" }, body.Elements(M + "RequestedScopes").Select(e => e.Value));
            var methods = body.Elements(M + "ShippingMethods").ToList();
            Assert.Equal(3, methods.Count);
            Assert.Equal("post-priority", methods[0].Element(M + "ShippingMethodId")!.Value);
            Assert.Equal("1 working day", methods[0].Element(M + "ShippingMethodDescription")!.Value);
            Assert.Equal("9.00", methods[0].Element(M + "ShippingMethodAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal("Retrait au magasin (Genève)", methods[2].Element(M + "ShippingMethodLabel")!.Value);
            Assert.Equal("0.00", methods[2].Element(M + "ShippingMethodAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal("true", body.Element(M + "QRCodeRendering")!.Value);
        }

        [Fact]
        public async Task RequestFastCheckoutCheckIn_payment_page_and_single_scope()
        {
            var h = new Harness().Reply("RequestFastCheckoutCheckIn", "RequestFastCheckoutCheckIn_PaymentPage");
            var request = new FastCheckoutCheckInRequest(Money.Chf(20m), CustomerDataScopes.Email) { Rendering = PaymentRendering.PaymentPage };

            var checkIn = await h.Client.RequestFastCheckoutCheckInAsync(request);

            Assert.Equal(new Uri("https://pay.example.test/twint/express/c6f1d2e3"), checkIn.TwintUrl);
            Assert.Null(checkIn.QrCode);
            var body = h.Body("RequestFastCheckoutCheckIn");
            Assert.Equal("email", body.Elements(M + "RequestedScopes").Single().Value);
            Assert.Empty(body.Elements(M + "ShippingMethods"));
            Assert.Equal("PAYMENT_PAGE", body.Element(M + "PaymentLayerRendering")!.Value);
        }

        [Fact]
        public async Task RequestFastCheckoutCheckIn_rejects_invalid_requests()
        {
            var h = new Harness();
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.RequestFastCheckoutCheckInAsync(new FastCheckoutCheckInRequest(Money.Chf(1m), CustomerDataScopes.None)));
            var duplicate = new FastCheckoutCheckInRequest(Money.Chf(1m), CustomerDataScopes.Email, new[]
            {
                new ShippingMethod("a", "A", Money.Chf(1m)),
                new ShippingMethod("a", "B", Money.Chf(2m)),
            });
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.RequestFastCheckoutCheckInAsync(duplicate));
            var tooMany = new FastCheckoutCheckInRequest(Money.Chf(1m), CustomerDataScopes.Email,
                Enumerable.Range(1, 21).Select(i => new ShippingMethod("m" + i, "M" + i, Money.Chf(1m))));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.RequestFastCheckoutCheckInAsync(tooMany));
            var otherCurrency = new FastCheckoutCheckInRequest(Money.Chf(1m), CustomerDataScopes.Email, new[] { new ShippingMethod("eu", "EU", new Money(5m, "EUR")) });
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.RequestFastCheckoutCheckInAsync(otherCurrency));
            Assert.Empty(h.Transport.Requests);
        }

        [Fact]
        public async Task Monitor_in_progress_then_active_with_all_customer_data()
        {
            var h = new Harness()
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_InProgress")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_ActiveFullData");

            var waiting = await h.Client.MonitorFastCheckoutCheckInAsync(Ids.Pairing);
            Assert.True(waiting.IsPending);
            Assert.Null(waiting.CustomerData);
            Assert.Null(waiting.ShippingMethodId);

            var state = await h.Client.MonitorFastCheckoutCheckInAsync(Ids.Pairing);
            Assert.True(state.IsPaired);
            Assert.Equal("post-priority", state.ShippingMethodId);
            var data = state.CustomerData!;
            Assert.Equal(new TwintAddress("John", "Doe", "Rue de l'Écuyer 23A", "8004", "Zürich", "CH"), data.ShippingAddress);
            Assert.Equal("max.muster@example.ch", data.Email);
            Assert.Equal("+41791234567", data.PhoneNumber);
            Assert.Equal(new DateTime(1998, 12, 13), data.DateOfBirth);
            Assert.Equal(28, data.AgeOn(new DateTime(2027, 1, 1)));
            Assert.Equal(4, data.Fields.Count);

            var body = h.Body("MonitorFastCheckoutCheckIn");
            Assert.Equal(Ids.Pairing.ToString("D"), body.Element(M + "PairingUuid")!.Value);
        }

        [Fact]
        public async Task Monitor_active_without_data_and_aborted()
        {
            var h = new Harness()
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_ActiveNoData")
                .Reply("MonitorFastCheckoutCheckIn", "MonitorFastCheckout_Aborted");

            var active = await h.Client.MonitorFastCheckoutCheckInAsync(Ids.Pairing);
            Assert.True(active.IsPaired);
            Assert.Equal("pickup", active.ShippingMethodId);
            Assert.Null(active.CustomerData);

            var aborted = await h.Client.MonitorFastCheckoutCheckInAsync(Ids.Pairing);
            Assert.True(aborted.IsAborted);
        }

        [Fact]
        public async Task Start_order_for_the_chosen_shipping_with_the_total_amount()
        {
            var cart = Cart();
            var h = new Harness().Reply("StartOrder", "StartFastCheckoutOrder_Pending");
            var total = cart.TotalFor("post-priority");
            Assert.Equal(Money.Chf(93.50m), total);

            var order = await h.Client.StartFastCheckoutOrderAsync(Ids.Pairing, "SO-2001", total);

            Assert.Equal(OrderReason.OrderPending, order.Reason);
            Assert.Equal(PairingStatus.PairingActive, order.PairingStatus);
            var body = h.Body("StartOrder");
            Assert.Equal(Ids.Pairing.ToString("D"), body.Element(M + "PairingUuid")!.Value);
            Assert.Null(body.Element(M + "UnidentifiedCustomer"));
            Assert.Equal("93.50", body.Element(M + "Order")!.Element(M + "RequestedAmount")!.Element(B + "Amount")!.Value);
        }

        [Fact]
        public void TotalFor_without_shipping_and_with_unknown_shipping()
        {
            var cart = Cart();
            Assert.Equal(Money.Chf(84.50m), cart.TotalFor(null));
            Assert.Equal(Money.Chf(84.50m), cart.TotalFor("pickup"));
            Assert.Throws<ArgumentException>(() => cart.TotalFor("drone"));
        }

        [Fact]
        public async Task CancelCheckIn_ok_and_error()
        {
            var h = new Harness().Reply("CancelCheckIn", "CancelCheckIn_Ok").Reply("CancelCheckIn", "CancelCheckIn_Error");

            await h.Client.CancelCheckInAsync(Ids.Pairing);
            var body = h.Body("CancelCheckIn");
            Assert.Equal("PAYMENT_ABORT", body.Element(M + "Reason")!.Value);
            Assert.Equal(Ids.Pairing.ToString("D"), body.Element(M + "PairingUuid")!.Value);

            var ex = await Assert.ThrowsAsync<TwintOperationFailedException>(() => h.Client.CancelCheckInAsync(Ids.Pairing, CancelCheckInReason.OtherPaymentMethod));
            Assert.Equal("CancelCheckIn", ex.Operation);
            Assert.Equal("OTHER_PAYMENT_METHOD", h.Body("CancelCheckIn").Element(M + "Reason")!.Value);
        }

        [Fact]
        public async Task Invalid_shipping_method_fault_is_a_validation_error()
        {
            var h = new Harness().Reply("RequestFastCheckoutCheckIn", "Fault_InvalidShippingMethod");
            var ex = await Assert.ThrowsAsync<TwintValidationException>(() => h.Client.RequestFastCheckoutCheckInAsync(Cart()));
            Assert.Equal("InvalidShippingMethod", ex.Fault.Name);
        }

        [Fact]
        public void Shipping_labels_are_reduced_to_what_twint_accepts()
        {
            Assert.Equal("Livraison € 5.– (Zürich)", new ShippingMethod("a", "Livraison € 5.– (Zürich)", Money.Chf(5m)).Label);
            Assert.Equal("Express", new ShippingMethod("a", "Express 🚀", Money.Chf(5m)).Label);
            // Ł has no base letter and is dropped; ó is Latin-1 and kept; ź is reduced to z.
            Assert.Equal("Centre ódz", new ShippingMethod("a", "Centre Łódź", Money.Chf(5m)).Label);
            Assert.Equal("ódz", new ShippingMethod("a", "Łódź 🚚", Money.Chf(5m)).Label);
            Assert.Equal("Poste", new ShippingMethod("a", "  Poste \n ", Money.Chf(5m)).Label);
            Assert.Throws<ArgumentException>(() => new ShippingMethod("a", "🚀", Money.Chf(5m)));
            Assert.Throws<ArgumentException>(() => new ShippingMethod("a b", "Label", Money.Chf(5m)));
            Assert.Throws<ArgumentException>(() => new ShippingMethod(new string('x', 129), "Label", Money.Chf(5m)));
            Assert.Throws<ArgumentException>(() => new ShippingMethod("a", new string('x', 257), Money.Chf(5m)));
        }
    }
}
