using System;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Artionet.Twint.Soap
{
    /// <summary>Builds SOAP 1.1 envelopes and reads answers.</summary>
    internal static class SoapEnvelope
    {
        public static string Build(Guid messageId, string softwareName, string softwareVersion, XElement body)
        {
            var envelope = new XElement(Ns.Soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", Ns.Soap),
                new XAttribute(XNamespace.Xmlns + "hdr", Ns.Header),
                new XAttribute(XNamespace.Xmlns + "mer", Ns.Merchant),
                new XAttribute(XNamespace.Xmlns + "base", Ns.Base),
                new XElement(Ns.Soap + "Header",
                    new XElement(Ns.Header + "RequestHeaderElement",
                        new XElement(Ns.Header + "MessageId", messageId.ToString("D")),
                        new XElement(Ns.Header + "ClientSoftwareName", softwareName),
                        new XElement(Ns.Header + "ClientSoftwareVersion", softwareVersion))),
                new XElement(Ns.Soap + "Body", body));
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + envelope.ToString(SaveOptions.DisableFormatting);
        }

        /// <summary>Returns the first element of the body, or throws the matching exception for faults and non-SOAP answers.</summary>
        public static XElement ReadBody(SoapResponse response, string action, string expectedElement)
        {
            XDocument document;
            try
            {
                document = XDocument.Parse(response.Body);
            }
            catch (XmlException ex)
            {
                throw new TwintTransportException(
                    $"TWINT answered {action} with HTTP {response.StatusCode} and no SOAP message.",
                    response.StatusCode,
                    Truncate(response.Body),
                    ex);
            }

            var body = document.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Body");
            if (document.Root?.Name.LocalName != "Envelope" || body == null)
            {
                throw new TwintTransportException(
                    $"TWINT answered {action} with HTTP {response.StatusCode} and no SOAP envelope.",
                    response.StatusCode,
                    Truncate(response.Body));
            }

            var first = body.Elements().FirstOrDefault();
            if (first != null && first.Name.LocalName == "Fault")
            {
                throw FaultClassifier.ToException(FaultClassifier.Parse(first));
            }

            if (response.StatusCode < 200 || response.StatusCode > 299)
            {
                throw new TwintTransportException(
                    $"TWINT answered {action} with HTTP {response.StatusCode}.",
                    response.StatusCode,
                    Truncate(response.Body));
            }

            if (first == null || first.Name.LocalName != expectedElement)
            {
                throw new TwintProtocolException(
                    $"Unexpected answer to {action}: expected {expectedElement}, got {(first == null ? "an empty body" : first.Name.LocalName)}.");
            }

            return first;
        }

        private static string Truncate(string body) => body.Length <= 2000 ? body : body.Substring(0, 2000);
    }

    /// <summary>Namespace-tolerant readers (TWINT answers are matched by local name).</summary>
    internal static class Xml
    {
        public static XElement? Child(this XElement? parent, string localName) =>
            parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

        public static XElement Required(this XElement parent, string localName) =>
            parent.Child(localName) ?? throw new TwintProtocolException($"Missing element {localName} in {parent.Name.LocalName}.");

        public static System.Collections.Generic.IEnumerable<XElement> Children(this XElement? parent, string localName) =>
            parent == null
                ? Enumerable.Empty<XElement>()
                : parent.Elements().Where(e => e.Name.LocalName == localName);

        public static string? Text(this XElement? parent, string localName)
        {
            var value = parent.Child(localName)?.Value;
            return value == null ? null : value.Trim();
        }

        public static string RequiredText(this XElement parent, string localName) => parent.Required(localName).Value.Trim();

        public static Guid RequiredGuid(this XElement parent, string localName)
        {
            var text = parent.RequiredText(localName);
            return Guid.TryParse(text, out var value)
                ? value
                : throw new TwintProtocolException($"Invalid UUID '{text}' in {localName}.");
        }

        public static Guid? OptionalGuid(this XElement? parent, string localName)
        {
            var text = parent.Text(localName);
            if (string.IsNullOrEmpty(text)) return null;
            return Guid.TryParse(text, out var value)
                ? value
                : throw new TwintProtocolException($"Invalid UUID '{text}' in {localName}.");
        }

        public static bool? OptionalBool(this XElement? parent, string localName)
        {
            var text = parent.Text(localName);
            if (string.IsNullOrEmpty(text)) return null;
            return XmlConvert.ToBoolean(text);
        }

        public static DateTimeOffset? OptionalDateTime(this XElement? parent, string localName)
        {
            var text = parent.Text(localName);
            if (string.IsNullOrEmpty(text)) return null;
            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
                ? value
                : throw new TwintProtocolException($"Invalid date '{text}' in {localName}.");
        }

        public static Money? OptionalMoney(this XElement? parent, string localName)
        {
            var element = parent.Child(localName);
            if (element == null) return null;
            try
            {
                return Money.FromXml(element.RequiredText("Amount"), element.Text("Currency") ?? Money.ChfCurrency);
            }
            catch (FormatException ex)
            {
                throw new TwintProtocolException($"Invalid amount in {localName}.", ex);
            }
        }

        public static Money RequiredMoney(this XElement parent, string localName) =>
            parent.OptionalMoney(localName) ?? throw new TwintProtocolException($"Missing element {localName} in {parent.Name.LocalName}.");

        public static int? CodeAttribute(this XElement? element)
        {
            var attribute = element?.Attribute("code");
            return attribute != null && int.TryParse(attribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code)
                ? code
                : (int?)null;
        }
    }
}
