using System;
using System.Threading.Tasks;
using Artionet.Twint.Soap;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class ErrorTests
    {
        [Theory]
        [InlineData("Fault_StatusTransition", typeof(TwintStatusTransitionException), TwintFaultKind.StatusTransition, false)]
        [InlineData("Fault_InvalidMerchant", typeof(TwintValidationException), TwintFaultKind.Validation, false)]
        [InlineData("Fault_InvalidAmount", typeof(TwintValidationException), TwintFaultKind.Validation, false)]
        [InlineData("Fault_SystemError", typeof(TwintSystemException), TwintFaultKind.System, true)]
        [InlineData("Fault_Authorization", typeof(TwintPaymentRefusedException), TwintFaultKind.Refused, false)]
        [InlineData("Fault_Reversal", typeof(TwintReversalException), TwintFaultKind.Reversal, false)]
        [InlineData("Fault_CertificateRenewalNotAllowed", typeof(TwintCertificateRenewalException), TwintFaultKind.CertificateRenewal, false)]
        [InlineData("Fault_ActivePairing", typeof(TwintPairingException), TwintFaultKind.Pairing, false)]
        public async Task Faults_become_typed_exceptions(string fixture, Type type, TwintFaultKind kind, bool transient)
        {
            var h = new Harness().Reply("MonitorOrder", fixture);

            var ex = await Assert.ThrowsAnyAsync<TwintFaultException>(() => h.Client.MonitorOrderAsync(Ids.Order));

            Assert.IsType(type, ex);
            Assert.Equal(kind, ex.Kind);
            Assert.Equal(transient, ex.IsTransient);
            Assert.False(string.IsNullOrEmpty(ex.ErrorCode));
            Assert.False(string.IsNullOrEmpty(ex.Fault.DetailCode));
            Assert.Contains(ex.Fault.Name!, ex.Message);
        }

        [Theory]
        [InlineData(null, "1200", "STATUS_TRANSITION_ERROR", TwintFaultKind.StatusTransition)]
        [InlineData("SomethingNew", null, "SYSTEM_ERROR", TwintFaultKind.System)]
        [InlineData("SomethingNew", "1113", "INPUT_ERROR_AMOUNT", TwintFaultKind.Validation)]
        [InlineData("SomethingNew", "1209", "WHATEVER", TwintFaultKind.Refused)]
        [InlineData("SomethingNew", "42", "WHATEVER", TwintFaultKind.Unknown)]
        [InlineData("UofNotAllowed", null, null, TwintFaultKind.Business)]
        [InlineData("ExpressCheckoutCredentialsInvalid", null, null, TwintFaultKind.ExpressCheckout)]
        public void Faults_are_classified_by_element_then_status_then_code(string? name, string? code, string? status, TwintFaultKind expected)
        {
            Assert.Equal(expected, new TwintFault(name, null, null, code, status, null, null).Kind);
        }

        [Fact]
        public async Task Soap_fault_without_detail_is_a_generic_fault()
        {
            const string xml = "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body><soapenv:Fault>"
                + "<faultcode>soapenv:Client</faultcode><faultstring>Unmarshalling Error</faultstring></soapenv:Fault></soapenv:Body></soapenv:Envelope>";
            var h = new Harness();
            h.Transport.Enqueue("MonitorOrder", xml, 500);

            var ex = await Assert.ThrowsAsync<TwintFaultException>(() => h.Client.MonitorOrderAsync(Ids.Order));

            Assert.Equal(TwintFaultKind.Unknown, ex.Kind);
            Assert.Equal("Unmarshalling Error", ex.Fault.FaultString);
            Assert.Contains("Unmarshalling Error", ex.Message);
        }

        [Fact]
        public async Task Html_error_page_is_a_transport_error_with_status_and_body()
        {
            var h = new Harness();
            h.Transport.Enqueue("StartOrder", Fixture.Load("Http503.html"), 503);

            var ex = await Assert.ThrowsAsync<TwintTransportException>(() => h.Client.StartOrderAsync(new StartOrderRequest("SO-1", Money.Chf(1m))));

            Assert.Equal(503, ex.HttpStatusCode);
            Assert.Contains("Service Unavailable", ex.ResponseBody);
        }

        [Fact]
        public async Task Http_error_with_a_valid_body_is_a_transport_error()
        {
            var h = new Harness();
            h.Transport.Enqueue("MonitorOrder", Fixture.Load("MonitorOrder_Success"), 502);
            var ex = await Assert.ThrowsAsync<TwintTransportException>(() => h.Client.MonitorOrderAsync(Ids.Order));
            Assert.Equal(502, ex.HttpStatusCode);
        }

        [Fact]
        public async Task Xml_that_is_not_soap_is_a_transport_error()
        {
            var h = new Harness();
            h.Transport.Enqueue("MonitorOrder", "<html><body>proxy</body></html>", 200);
            await Assert.ThrowsAsync<TwintTransportException>(() => h.Client.MonitorOrderAsync(Ids.Order));
        }

        [Fact]
        public async Task Unexpected_answer_element_is_a_protocol_error()
        {
            var h = new Harness();
            h.Transport.Enqueue("MonitorOrder", Fixture.Load("CancelCheckIn_Ok"), 200);
            var ex = await Assert.ThrowsAsync<TwintProtocolException>(() => h.Client.MonitorOrderAsync(Ids.Order));
            Assert.Contains("MonitorOrderResponseElement", ex.Message);
        }

        [Fact]
        public async Task Missing_required_element_is_a_protocol_error()
        {
            var h = new Harness();
            var broken = Fixture.Load("MonitorOrder_Success").Replace("<mer:Uuid>3b0c7a52-9d4e-4e8f-a1b2-6c3d5e7f9a10</mer:Uuid>", string.Empty);
            h.Transport.Enqueue("MonitorOrder", broken, 200);
            await Assert.ThrowsAsync<TwintProtocolException>(() => h.Client.MonitorOrderAsync(Ids.Order));
        }

        [Fact]
        public async Task Network_error_is_a_transport_error()
        {
            var h = new Harness();
            h.Transport.EnqueueNetworkError("CheckSystemStatus");
            await Assert.ThrowsAsync<TwintTransportException>(() => h.Client.CheckSystemStatusAsync());
        }

        [Fact]
        public async Task Cancelled_token_stops_the_call()
        {
            var h = new Harness().Reply("CheckSystemStatus", "CheckSystemStatus_Ok");
            using (var cts = new System.Threading.CancellationTokenSource())
            {
                cts.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.CheckSystemStatusAsync(cts.Token));
            }
        }

        [Fact]
        public async Task Missing_script_is_reported_clearly()
        {
            var h = new Harness();
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Client.GetOrderAsync(Ids.Order));
            Assert.Contains("GetOrder", ex.Message);
        }
    }
}
