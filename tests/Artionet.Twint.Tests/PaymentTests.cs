using System;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Artionet.Twint.Soap;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class PaymentTests
    {
        private static readonly XNamespace M = Ns.Merchant;
        private static readonly XNamespace B = Ns.Base;

        [Fact]
        public async Task StartOrder_with_qr_code_sends_a_valid_request_and_reads_token_and_image()
        {
            var h = new Harness().Reply("StartOrder", "StartOrder_QrCode");

            var order = await h.Client.StartOrderAsync(new StartOrderRequest("SO-1001", Money.Chf(49.90m)));

            Assert.Equal(Ids.Order, order.OrderUuid);
            Assert.Equal(OrderStatus.InProgress, order.Status);
            Assert.Equal(OrderReason.OrderReceived, order.Reason);
            Assert.Equal(10, order.ReasonCode);
            Assert.True(order.RequiresCustomerAction);
            Assert.Equal(54321, order.Token);
            Assert.Equal("54321", order.QrCodePayload);
            Assert.Equal("image/png", order.QrCode!.MediaType);
            Assert.Equal(0x89, order.QrCode.GetBytes()[0]);
            Assert.Equal(PairingStatus.PairingInProgress, order.PairingStatus);
            Assert.Equal(Money.Chf(49.90m), order.RequestedAmount);

            var body = h.Body("StartOrder");
            var xmlOrder = body.Element(M + "Order")!;
            Assert.Equal("PAYMENT_IMMEDIATE", (string?)xmlOrder.Attribute("type"));
            Assert.Equal("true", (string?)xmlOrder.Attribute("confirmationNeeded"));
            Assert.Equal("49.90", xmlOrder.Element(M + "RequestedAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal("CHF", xmlOrder.Element(M + "RequestedAmount")!.Element(B + "Currency")!.Value);
            Assert.Equal("SO-1001", xmlOrder.Element(M + "MerchantTransactionReference")!.Value);
            Assert.Equal("true", body.Element(M + "UnidentifiedCustomer")!.Value);
            Assert.Equal("true", body.Element(M + "QRCodeRendering")!.Value);
            Assert.Equal(Ids.Merchant.ToString("D"), body.Element(M + "MerchantInformation")!.Element(B + "MerchantUuid")!.Value);
            Assert.Equal("webshop-1", body.Element(M + "MerchantInformation")!.Element(B + "CashRegisterId")!.Value);
        }

        [Fact]
        public async Task Every_request_carries_the_header_with_message_id_and_software()
        {
            var h = new Harness().Reply("CheckSystemStatus", "CheckSystemStatus_Ok");
            await h.Client.CheckSystemStatusAsync();

            var request = h.Last("CheckSystemStatus");
            Assert.Equal(TwintEnvironment.Test.SoapEndpoint, request.Endpoint);
            var header = XDocument.Parse(request.Envelope).Root!.Element(Ns.Soap + "Header")!.Element(Ns.Header + "RequestHeaderElement")!;
            Assert.Equal(Ids.Message.ToString("D"), header.Element(Ns.Header + "MessageId")!.Value);
            Assert.Equal("Artionet.Twint.Tests", header.Element(Ns.Header + "ClientSoftwareName")!.Value);
            Assert.Equal("1.0", header.Element(Ns.Header + "ClientSoftwareVersion")!.Value);
            h.Body("CheckSystemStatus");
        }

        [Fact]
        public async Task StartOrder_with_payment_page_returns_the_url_and_sends_the_notification_url()
        {
            var h = new Harness().Reply("StartOrder", "StartOrder_PaymentPage");
            var request = new StartOrderRequest("SO-1002", Money.Chf(12m))
            {
                Rendering = PaymentRendering.PaymentPage,
                ConfirmationNeeded = false,
                OrderUpdateNotificationUrl = "https://shop.example.ch/twint/notify",
                EReceiptUrl = "https://shop.example.ch/receipt/SO-1002",
                AuthorizationType = PaymentAuthorizationType.FinalAuth,
            };

            var order = await h.Client.StartOrderAsync(request);

            Assert.Equal(new Uri("https://pay.example.test/twint/payment/3b0c7a52"), order.TwintUrl);
            Assert.Null(order.QrCode);
            var body = h.Body("StartOrder");
            Assert.Equal("PAYMENT_PAGE", body.Element(M + "PaymentLayerRendering")!.Value);
            Assert.Equal("https://shop.example.ch/twint/notify", body.Element(M + "OrderUpdateNotificationURL")!.Value);
            Assert.Null(body.Element(M + "QRCodeRendering"));
            Assert.Equal("false", (string?)body.Element(M + "Order")!.Attribute("confirmationNeeded"));
            Assert.Equal("12.00", body.Element(M + "Order")!.Element(M + "RequestedAmount")!.Element(B + "Amount")!.Value);
        }

        [Fact]
        public async Task StartOrder_rejects_invalid_input_before_calling_twint()
        {
            var h = new Harness();
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.StartOrderAsync(new StartOrderRequest("", Money.Chf(1m))));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.StartOrderAsync(new StartOrderRequest(new string('x', 51), Money.Chf(1m))));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.StartOrderAsync(new StartOrderRequest("SO-1", Money.Chf(0m))));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.StartOrderAsync(new StartOrderRequest("SO-1", Money.Chf(1m)) { OrderUpdateNotificationUrl = "https://x.example/n" }));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.StartOrderAsync(new StartOrderRequest("SO-1", Money.Chf(1m)) { EReceiptUrl = "not a url" }));
            Assert.Empty(h.Transport.Requests);
        }

        [Theory]
        [InlineData("MonitorOrder_Received", OrderStatus.InProgress, OrderReason.OrderReceived, PairingStatus.PairingInProgress)]
        [InlineData("MonitorOrder_Pending", OrderStatus.InProgress, OrderReason.OrderPending, PairingStatus.PairingActive)]
        [InlineData("MonitorOrder_ConfirmationPending", OrderStatus.InProgress, OrderReason.OrderConfirmationPending, PairingStatus.PairingActive)]
        [InlineData("MonitorOrder_Success", OrderStatus.Success, OrderReason.OrderOk, PairingStatus.PairingActive)]
        [InlineData("MonitorOrder_ClientTimeout", OrderStatus.Failure, OrderReason.ClientTimeout, PairingStatus.NoPairing)]
        [InlineData("MonitorOrder_CustomerAbort", OrderStatus.Failure, OrderReason.CustomerAbort, PairingStatus.NoPairing)]
        [InlineData("MonitorOrder_IssuerAbort", OrderStatus.Failure, OrderReason.IssuerAbort, PairingStatus.NoPairing)]
        [InlineData("MonitorOrder_GeneralError", OrderStatus.Failure, OrderReason.GeneralError, PairingStatus.NoPairing)]
        [InlineData("MonitorOrder_UnknownReason", OrderStatus.InProgress, OrderReason.Unknown, PairingStatus.PairingActive)]
        public async Task MonitorOrder_reads_every_state(string fixture, OrderStatus status, OrderReason reason, PairingStatus pairing)
        {
            var h = new Harness().Reply("MonitorOrder", fixture);

            var order = await h.Client.MonitorOrderAsync(Ids.Order);

            Assert.Equal(status, order.Status);
            Assert.Equal(reason, order.Reason);
            Assert.Equal(pairing, order.PairingStatus);
            Assert.Equal(OrderKind.PaymentImmediate, order.Kind);
            Assert.Equal("SO-1001", order.MerchantTransactionReference);
            Assert.Equal(Money.Chf(49.90m), order.RequestedAmount);
            Assert.Equal(new DateTimeOffset(2027, 1, 1, 10, 15, 30, TimeSpan.FromHours(1)), order.CreationTimestamp);

            var body = h.Body("MonitorOrder");
            Assert.Equal(Ids.Order.ToString("D"), body.Element(M + "OrderUuid")!.Value);
            Assert.Equal("false", body.Element(M + "WaitForResponse")!.Value);
        }

        [Fact]
        public async Task Success_exposes_helpers_amounts_and_fee()
        {
            var h = new Harness().Reply("MonitorOrder", "MonitorOrder_Success");
            var order = await h.Client.MonitorOrderAsync(OrderReference.ByMerchantReference("SO-1001"));

            Assert.True(order.IsSuccessful);
            Assert.False(order.IsPending);
            Assert.False(order.IsFailed);
            Assert.Equal(Money.Chf(49.90m), order.AuthorizedAmount);
            Assert.Equal(Money.Chf(0.65m), order.Fee);
            Assert.Equal("DEBIT", order.PaymentAmounts.Single().PaymentMethod);
            Assert.True(order.ConfirmationNeeded);
            Assert.Equal("SO-1001", h.Body("MonitorOrder").Element(M + "MerchantTransactionReference")!.Value);
        }

        [Fact]
        public async Task Failure_states_are_distinguishable()
        {
            var h = new Harness().Reply("MonitorOrder", "MonitorOrder_ClientTimeout").Reply("MonitorOrder", "MonitorOrder_CustomerAbort");
            var expired = await h.Client.MonitorOrderAsync(Ids.Order);
            var declined = await h.Client.MonitorOrderAsync(Ids.Order);

            Assert.True(expired.IsFailed);
            Assert.True(expired.IsExpired);
            Assert.True(declined.IsFailed);
            Assert.False(declined.IsExpired);
        }

        [Fact]
        public async Task ConfirmOrder_sends_amount_and_partial_flag()
        {
            var h = new Harness().Reply("ConfirmOrder", "ConfirmOrder_Success").Reply("ConfirmOrder", "ConfirmOrder_Success");

            var order = await h.Client.ConfirmOrderAsync(Ids.Order, Money.Chf(49.90m));
            Assert.True(order.IsSuccessful);
            var body = h.Body("ConfirmOrder");
            Assert.Equal("49.90", body.Element(M + "RequestedAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal("false", body.Element(M + "PartialConfirmation")!.Value);

            await h.Client.ConfirmOrderAsync(Ids.Order, Money.Chf(30m), partial: true);
            Assert.Equal("true", h.Body("ConfirmOrder").Element(M + "PartialConfirmation")!.Value);
        }

        [Fact]
        public async Task CancelOrder_returns_the_cancelled_order()
        {
            var h = new Harness().Reply("CancelOrder", "CancelOrder_MerchantAbort");

            var order = await h.Client.CancelOrderAsync(Ids.Order);

            Assert.True(order.IsFailed);
            Assert.Equal(OrderReason.MerchantAbort, order.Reason);
            Assert.Equal(Ids.Order.ToString("D"), h.Body("CancelOrder").Element(M + "OrderUuid")!.Value);
        }

        [Fact]
        public async Task CancelOrder_on_a_final_order_raises_a_status_transition_error()
        {
            var h = new Harness().Reply("CancelOrder", "Fault_StatusTransition");

            var ex = await Assert.ThrowsAsync<TwintStatusTransitionException>(() => h.Client.CancelOrderAsync(Ids.Order));

            Assert.Equal("1200", ex.ErrorCode);
            Assert.Equal("STATUS_TRANSITION_ERROR", ex.ErrorStatus);
            Assert.Equal(TwintFaultKind.StatusTransition, ex.Kind);
        }

        [Fact]
        public async Task Full_reversal_links_to_the_original_order()
        {
            var h = new Harness().Reply("StartOrder", "Reversal_Success");

            var reversal = await h.Client.ReverseOrderAsync("SO-1001-R1", Ids.Order, Money.Chf(49.90m));

            Assert.Equal(Ids.Reversal, reversal.OrderUuid);
            Assert.Equal(OrderKind.Reversal, reversal.Kind);
            Assert.True(reversal.IsSuccessful);
            Assert.Equal("SO-1001-R1", reversal.MerchantTransactionReference);

            var order = h.Body("StartOrder").Element(M + "Order")!;
            Assert.Equal("REVERSAL", (string?)order.Attribute("type"));
            Assert.Equal("false", (string?)order.Attribute("confirmationNeeded"));
            Assert.Equal(Ids.Order.ToString("D"), order.Element(M + "Link")!.Element(M + "OrderUuid")!.Value);
            Assert.Null(h.Body("StartOrder").Element(M + "QRCodeRendering"));
        }

        [Fact]
        public async Task Partial_reversal_by_merchant_reference()
        {
            var h = new Harness().Reply("StartOrder", "Reversal_Success");

            var reversal = await h.Client.ReverseOrderAsync("SO-1001-R2", OrderReference.ByMerchantReference("SO-1001"), Money.Chf(10m));

            Assert.Equal(Money.Chf(10m), reversal.RequestedAmount);
            var order = h.Body("StartOrder").Element(M + "Order")!;
            Assert.Equal("10.00", order.Element(M + "RequestedAmount")!.Element(B + "Amount")!.Value);
            Assert.Equal("SO-1001", order.Element(M + "Link")!.Element(M + "MerchantTransactionReference")!.Value);
        }

        [Fact]
        public async Task Reversal_refused_by_twint_raises_a_reversal_error()
        {
            var h = new Harness().Reply("StartOrder", "Fault_Reversal");
            var ex = await Assert.ThrowsAsync<TwintReversalException>(() => h.Client.ReverseOrderAsync("SO-1001-R3", Ids.Order, Money.Chf(99m)));
            Assert.Contains("exceeds", ex.Message);
        }

        [Fact]
        public async Task Reversal_needs_its_own_reference()
        {
            var h = new Harness();
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.ReverseOrderAsync("SO-1001", OrderReference.ByMerchantReference("SO-1001"), Money.Chf(1m)));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.ReverseOrderAsync("SO-1001-R", Ids.Order, Money.Chf(0m)));
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.ReverseOrderAsync("SO-1001-R", default(OrderReference), Money.Chf(1m)));
        }

        [Fact]
        public async Task GetOrder_and_FindOrder()
        {
            var h = new Harness().Reply("GetOrder", "GetOrder_Success").Reply("FindOrder", "FindOrder_Two").Reply("FindOrder", "FindOrder_Empty");

            var order = await h.Client.GetOrderAsync(Ids.Order);
            Assert.Equal("api-token-123", order.ApiToken);
            Assert.Equal(Ids.Merchant.ToString("D"), h.Body("GetOrder").Element(M + "MerchantUuid")!.Value);

            var found = await h.Client.FindOrdersAsync(
                new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero));
            Assert.Equal(2, found.Count);
            Assert.Equal(OrderKind.Reversal, found[1].Kind);
            Assert.Equal(Ids.Reversal, found[1].OrderUuid);
            Assert.NotNull(h.Body("FindOrder").Element(M + "SearchStartDate"));

            var none = await h.Client.FindOrdersAsync(OrderReference.ByMerchantReference("nope"));
            Assert.Empty(none);
            Assert.Equal("nope", h.Body("FindOrder").Element(M + "MerchantTransactionReference")!.Value);
        }

        [Fact]
        public async Task Cash_register_is_enrolled_once_before_the_first_order_operation()
        {
            var h = new Harness(autoEnroll: true)
                .Reply("StartOrder", "StartOrder_QrCode")
                .Reply("MonitorOrder", "MonitorOrder_Success");

            await h.Client.StartOrderAsync(new StartOrderRequest("SO-1001", Money.Chf(49.90m)));
            await h.Client.MonitorOrderAsync(Ids.Order);

            Assert.Equal(new[] { "EnrollCashRegister", "StartOrder", "MonitorOrder" }, h.Transport.Requests.Select(r => r.Action));
            var body = h.Body("EnrollCashRegister");
            Assert.Equal("EPOS", body.Element(M + "CashRegisterType")!.Value);
        }

        [Fact]
        public async Task Merchant_alias_and_service_agent_are_sent_when_configured()
        {
            var agent = Guid.Parse("99999999-8888-4777-8666-555555555555");
            var h = new Harness(configure: o =>
            {
                o.MerchantUuid = null;
                o.MerchantAliasId = "artionet-demo";
                o.ServiceAgentUuid = agent;
            }).Reply("MonitorOrder", "MonitorOrder_Success").Reply("GetCertificateValidity", "GetCertificateValidity_Ok");

            await h.Client.MonitorOrderAsync(Ids.Order);
            var info = h.Body("MonitorOrder").Element(M + "MerchantInformation")!;
            Assert.Equal("artionet-demo", info.Element(B + "MerchantAliasId")!.Value);
            Assert.Equal(agent.ToString("D"), info.Element(B + "ServiceAgentUuid")!.Value);

            await h.Client.GetCertificateValidityAsync();
            Assert.Equal("artionet-demo", h.Body("GetCertificateValidity").Element(M + "MerchantAliasId")!.Value);
        }
    }
}
