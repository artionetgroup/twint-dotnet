using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Artionet.Twint.Soap;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class SystemAndCertificateTests
    {
        private static readonly XNamespace M = Ns.Merchant;

        [Theory]
        [InlineData("CheckSystemStatus_Ok", SystemStatus.Ok)]
        [InlineData("CheckSystemStatus_Error", SystemStatus.Error)]
        public async Task CheckSystemStatus(string fixture, SystemStatus expected)
        {
            var h = new Harness().Reply("CheckSystemStatus", fixture);
            Assert.Equal(expected, await h.Client.CheckSystemStatusAsync());
            Assert.NotNull(h.Body("CheckSystemStatus").Element(M + "MerchantInformation"));
        }

        [Fact]
        public async Task CheckSystemStatus_with_a_wrong_merchant_raises_a_validation_error()
        {
            var h = new Harness().Reply("CheckSystemStatus", "Fault_InvalidMerchant");
            var ex = await Assert.ThrowsAsync<TwintValidationException>(() => h.Client.CheckSystemStatusAsync());
            Assert.Equal("InvalidMerchant", ex.Fault.Name);
            Assert.Equal("1111", ex.ErrorCode);
            Assert.Equal("Unknown merchant", ex.Fault.DetailDescription);
            Assert.Equal("soapenv:Server", ex.Fault.FaultCode);
        }

        [Fact]
        public async Task EnrollCashRegister_reads_terminals_and_problems()
        {
            var h = new Harness();
            var result = await h.Client.EnrollCashRegisterAsync(CashRegisterType.Epos, "webshop-old");

            Assert.Equal(Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), result.ExchangeId);
            Assert.Equal(2, result.Terminals.Count);
            Assert.Equal(Guid.Parse("1f2e3d4c-5b6a-4978-8695-a4b3c2d1e0f9"), result.Terminals[0].TerminalUuid);
            Assert.Empty(result.Terminals[0].Problems);
            Assert.Equal("webshop-old", result.Terminals[1].TerminalExternalId);
            Assert.Equal(new[] { TerminalProblem.InvalidIban, TerminalProblem.InvalidMcc }, result.Terminals[1].Problems);

            var body = h.Body("EnrollCashRegister");
            Assert.Equal("webshop-old", body.Element(M + "FormerCashRegisterId")!.Value);
        }

        [Theory]
        [InlineData(CashRegisterType.Epos, "EPOS")]
        [InlineData(CashRegisterType.Mpos, "MPOS")]
        [InlineData(CashRegisterType.PosServiced, "POS-Serviced")]
        [InlineData(CashRegisterType.PosSelfservice, "POS-Selfservice")]
        [InlineData(CashRegisterType.PosVendingMachine, "POS-VendingMachine")]
        public async Task EnrollCashRegister_types(CashRegisterType type, string wire)
        {
            var h = new Harness();
            await h.Client.EnrollCashRegisterAsync(type);
            Assert.Equal(wire, h.Body("EnrollCashRegister").Element(M + "CashRegisterType")!.Value);
        }

        [Fact]
        public async Task GetCertificateValidity_reads_the_date_with_time_zone()
        {
            var h = new Harness().Reply("GetCertificateValidity", "GetCertificateValidity_Ok");

            var validity = await h.Client.GetCertificateValidityAsync();

            Assert.Equal(new DateTime(2027, 3, 31), validity.ExpiryDate);
            Assert.True(validity.RenewalAllowed);
            Assert.Equal(89, validity.DaysLeft(new DateTime(2027, 1, 1)));
            Assert.Equal(Ids.Merchant.ToString("D"), h.Body("GetCertificateValidity").Element(M + "MerchantUuid")!.Value);
        }

        [Fact]
        public async Task RenewCertificate_sends_the_password_in_base64_and_returns_the_pkcs12()
        {
            var h = new Harness().Reply("RenewCertificate", "RenewCertificate_Ok");

            var renewed = await h.Client.RenewCertificateAsync("nouveau-mot-de-passe");

            Assert.Equal(Convert.FromBase64String("RkFLRS1QS0NTMTItRk9SLVRFU1RTLU9OTFk="), renewed.GetPkcs12());
            Assert.Equal(new DateTimeOffset(2029, 3, 31, 23, 59, 59, TimeSpan.FromHours(2)), renewed.ExpirationDate);
            var sent = h.Body("RenewCertificate").Element(M + "CertificatePassword")!.Value;
            Assert.Equal("nouveau-mot-de-passe", Encoding.UTF8.GetString(Convert.FromBase64String(sent)));

            // A copy: changing it does not change the result.
            renewed.GetPkcs12()[0] = 0;
            Assert.NotEqual(0, renewed.GetPkcs12()[0]);
        }

        [Fact]
        public async Task RenewCertificate_not_allowed_yet()
        {
            var h = new Harness().Reply("RenewCertificate", "Fault_CertificateRenewalNotAllowed");
            var ex = await Assert.ThrowsAsync<TwintCertificateRenewalException>(() => h.Client.RenewCertificateAsync("x"));
            Assert.Equal(TwintFaultKind.CertificateRenewal, ex.Kind);
            await Assert.ThrowsAsync<ArgumentException>(() => h.Client.RenewCertificateAsync(""));
        }

        [Fact]
        public void Options_are_validated()
        {
            var transport = new Testing.ScriptedSoapTransport();
            Assert.Throws<ArgumentException>(() => new TwintClient(new TwintClientOptions(), transport));
            Assert.Throws<ArgumentException>(() => new TwintClient(new TwintClientOptions { MerchantUuid = Ids.Merchant, MerchantAliasId = "both" }, transport));
            Assert.Throws<ArgumentException>(() => new TwintClient(new TwintClientOptions { MerchantUuid = Ids.Merchant, CashRegisterId = new string('x', 51) }, transport));
            Assert.Throws<ArgumentException>(() => new TwintClient(new TwintClientOptions { MerchantUuid = Ids.Merchant, CashRegisterId = " " }, transport));
            using (var client = new TwintClient(new TwintClientOptions { MerchantAliasId = "alias" }, transport))
            {
                Assert.Equal("Artionet.Twint", client.Options.ClientSoftwareName);
            }
        }

        [Fact]
        public void Environments()
        {
            Assert.Equal("https://service-pat.twint.ch/merchant/service/TWINTMerchantServiceV10", TwintEnvironment.Test.SoapEndpoint.ToString());
            Assert.Equal("https://service.twint.ch/merchant/service/TWINTMerchantServiceV10", TwintEnvironment.Production.SoapEndpoint.ToString());
            Assert.Equal("https://app.scheme-pat.twint.ch/appSwitch/v1/configs", TwintEnvironment.Test.AppSchemeConfigUrl!.ToString());
            Assert.Same(TwintEnvironment.Test, TwintEnvironment.Parse("test"));
            Assert.Same(TwintEnvironment.Production, TwintEnvironment.Parse("Production"));
            var custom = TwintEnvironment.Parse("http://localhost:8080/twint");
            Assert.Equal("Custom", custom.Name);
            Assert.Null(custom.AppSchemeConfigUrl);
            Assert.Throws<FormatException>(() => TwintEnvironment.Parse("staging"));
            Assert.Throws<ArgumentException>(() => TwintEnvironment.Custom(new Uri("/relative", UriKind.Relative)));
        }

        [Fact]
        public async Task Custom_environment_is_used_as_endpoint()
        {
            var endpoint = new Uri("https://proxy.example.ch/twint");
            var h = new Harness(configure: o => o.Environment = TwintEnvironment.Custom(endpoint)).Reply("CheckSystemStatus", "CheckSystemStatus_Ok");
            await h.Client.CheckSystemStatusAsync();
            Assert.Equal(endpoint, h.Transport.Requests.Single().Endpoint);
        }
    }
}
