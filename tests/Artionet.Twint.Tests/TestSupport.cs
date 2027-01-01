using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Artionet.Twint.Soap;
using Artionet.Twint.Testing;
using Xunit;

namespace Artionet.Twint.Tests
{
    internal static class Ids
    {
        public static readonly Guid Merchant = Guid.Parse("8d2c5b8e-3f4a-4b7e-9c1d-2a6f0e5b7c91");
        public static readonly Guid Order = Guid.Parse("3b0c7a52-9d4e-4e8f-a1b2-6c3d5e7f9a10");
        public static readonly Guid Reversal = Guid.Parse("7e6d5c4b-3a29-4817-a6b5-c4d3e2f1a0b9");
        public static readonly Guid Pairing = Guid.Parse("c6f1d2e3-4a5b-4c6d-8e7f-9a0b1c2d3e4f");
        public static readonly Guid Message = Guid.Parse("11111111-2222-4333-8444-555555555555");
    }

    internal static class Fixture
    {
        public static string Load(string name) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name.EndsWith(".html", StringComparison.Ordinal) ? name : name + ".xml"));

        public static IEnumerable<string> AllXml() =>
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*.xml").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n)!;
    }

    /// <summary>A client on a scripted transport, with a fake clock and delays that do not wait.</summary>
    internal sealed class Harness
    {
        public Harness(bool autoEnroll = false, Action<TwintClientOptions>? configure = null)
        {
            Transport = new ScriptedSoapTransport();
            Transport.SetDefault("EnrollCashRegister", Fixture.Load("EnrollCashRegister_Ok"));
            var options = new TwintClientOptions
            {
                Environment = TwintEnvironment.Test,
                MerchantUuid = Ids.Merchant,
                CashRegisterId = "webshop-1",
                ClientSoftwareName = "Artionet.Twint.Tests",
                ClientSoftwareVersion = "1.0",
                AutoEnrollCashRegister = autoEnroll,
                MessageIdGenerator = () => Ids.Message,
            };
            configure?.Invoke(options);
            Client = new TwintClient(options, Transport)
            {
                Delay = (delay, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    Delays.Add(delay);
                    Now += delay;
                    return Task.CompletedTask;
                },
                UtcNow = () => Now,
            };
        }

        public ScriptedSoapTransport Transport { get; }

        public TwintClient Client { get; }

        public List<TimeSpan> Delays { get; } = new List<TimeSpan>();

        public DateTimeOffset Now { get; set; } = new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.FromHours(1));

        public Harness Reply(string action, string fixture, int status = 200)
        {
            Transport.Enqueue(action, Fixture.Load(fixture), fixture.StartsWith("Fault_", StringComparison.Ordinal) ? 500 : status);
            return this;
        }

        public SoapRequest Last(string action) => Transport.Requests.Last(r => r.Action == action);

        /// <summary>Body element of the last request of <paramref name="action"/>, validated against the XSD.</summary>
        public XElement Body(string action)
        {
            var request = Last(action);
            var envelope = XDocument.Parse(request.Envelope);
            Schemas.AssertValidEnvelope(envelope);
            return envelope.Root!.Element(Ns.Soap + "Body")!.Elements().Single();
        }
    }

    internal static class Schemas
    {
        private static readonly Lazy<XmlSchemaSet> Set = new Lazy<XmlSchemaSet>(Load);

        public static XmlSchemaSet Value => Set.Value;

        private static XmlSchemaSet Load()
        {
            var directory = Path.Combine(AppContext.BaseDirectory, "wsdl", "v10");
            var set = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
            foreach (var file in new[] { "twint_base_types_v10.xsd", "twint_header_types_v10.xsd", "twint_fault_types_v10.xsd", "twint_merchant_service_v10.xsd" })
            {
                using (var reader = XmlReader.Create(Path.Combine(directory, file), new XmlReaderSettings { XmlResolver = new XmlUrlResolver(), DtdProcessing = DtdProcessing.Prohibit }))
                {
                    set.Add(null, reader);
                }
            }

            set.Compile();
            return set;
        }

        public static void AssertValid(XElement element)
        {
            var errors = new List<string>();
            new XDocument(new XElement(element)).Validate(Value, (_, e) => errors.Add(e.Severity + ": " + e.Message));
            Assert.True(errors.Count == 0, element.Name.LocalName + " is not valid against the WSDL:\n" + string.Join("\n", errors) + "\n" + element);
        }

        /// <summary>Validates the header and the body of an envelope, or the fault detail.</summary>
        public static void AssertValidEnvelope(XDocument envelope)
        {
            var root = envelope.Root!;
            Assert.Equal(Ns.Soap + "Envelope", root.Name);
            foreach (var header in root.Element(Ns.Soap + "Header")?.Elements() ?? Enumerable.Empty<XElement>()) AssertValid(header);
            var body = root.Element(Ns.Soap + "Body");
            Assert.NotNull(body);
            var content = body!.Elements().Single();
            if (content.Name == Ns.Soap + "Fault")
            {
                var detail = content.Element("detail");
                Assert.NotNull(detail);
                AssertValid(detail!.Elements().Single());
            }
            else
            {
                AssertValid(content);
            }
        }
    }
}
