using System;
using System.Threading;
using System.Xml.Linq;
using Artionet.Twint.Soap;
using Artionet.Twint.Testing;

namespace ConsoleDemo
{
    /// <summary>
    /// A scripted TWINT for the demo: it answers like the Merchant Service (messages that conform to the WSDL v10)
    /// and simulates a customer who scans, approves, and shares data in the Express Checkout.
    /// </summary>
    internal static class SimulatedTwint
    {
        private const string Qr = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAB0AAAAdAQAAAAB+6FqiAAAAcElEQVR4XmP4////DwY04oP4gQqG7zfjKxi+RFwEEiGBQCIYSHy/cr+C4YOoQwXD/2/1Pxi+uzQDxfJyfjB8ZTtSwfBp6aQfDJ8DZYGmfJQBqhO2Aiq5k/WD4UsAUPZLXBaQiDkIFLs/BWQHUAkWywHxKVTo7R9lFgAAAABJRU5ErkJggg==";

        public static ScriptedSoapTransport Create()
        {
            var transport = new ScriptedSoapTransport();
            var paymentOrder = Guid.NewGuid();
            var expressOrder = Guid.NewGuid();
            var pairing = Guid.NewGuid();
            var monitorCalls = 0;
            var express = false;
            var current = "0.00";

            transport.SetDefault("CheckSystemStatus", Envelope("<mer:CheckSystemStatusResponseElement><mer:Status>OK</mer:Status></mer:CheckSystemStatusResponseElement>"));
            transport.SetDefault("EnrollCashRegister", Envelope(
                "<mer:EnrollCashRegisterResponseElement><mer:MessageHeader><mer:ExchangeId>" + Guid.NewGuid() + "</mer:ExchangeId>"
                + "<mer:MessageDateTime>2027-01-01T10:00:00Z</mer:MessageDateTime></mer:MessageHeader>"
                + "<mer:MerchantReference><mer:MerchantAliasId>demo</mer:MerchantAliasId></mer:MerchantReference>"
                + "<mer:Terminal><mer:TerminalExternalId>webshop-demo</mer:TerminalExternalId></mer:Terminal></mer:EnrollCashRegisterResponseElement>"));
            transport.SetDefault("GetCertificateValidity", Envelope(
                "<mer:GetCertificateValidityResponseElement><mer:CertificateExpiryDate>2028-06-30</mer:CertificateExpiryDate>"
                + "<mer:RenewalAllowed>false</mer:RenewalAllowed></mer:GetCertificateValidityResponseElement>"));

            // 1. Regular payment: QR code, then the customer approves; the shop confirms.
            transport.Enqueue("StartOrder", request => Ok(
                Remember(ref current, request) + "<mer:StartOrderResponseElement><mer:OrderUuid>" + paymentOrder + "</mer:OrderUuid>"
                + Status("IN_PROGRESS", 1, "ORDER_RECEIVED", 10)
                + "<mer:Token>" + new Random().Next(10000, 99999) + "</mer:Token><mer:QRCode>" + Qr + "</mer:QRCode>"
                + "<mer:CustomerInformation/><mer:PairingStatus>PAIRING_IN_PROGRESS</mer:PairingStatus></mer:StartOrderResponseElement>"));

            // 2. Express Checkout: check-in, then the customer picks a shipping method and shares the data.
            var checkInCalls = 0;
            transport.Enqueue("RequestFastCheckoutCheckIn", _ => Ok(
                "<mer:RequestFastCheckoutCheckInResponseElement><mer:CheckInNotification>" + MerchantInformation()
                + "<mer:PairingUuid>" + pairing + "</mer:PairingUuid><mer:PairingStatus>PAIRING_IN_PROGRESS</mer:PairingStatus></mer:CheckInNotification>"
                + "<mer:Token><base:DisplayToken>D3M0X7</base:DisplayToken><base:APIToken>demo-api-token</base:APIToken><base:QRCodeImage>" + Qr + "</base:QRCodeImage></mer:Token>"
                + "<mer:QRCode>" + Qr + "</mer:QRCode></mer:RequestFastCheckoutCheckInResponseElement>"));
            for (var i = 0; i < 20; i++)
            {
                transport.Enqueue("MonitorFastCheckoutCheckIn", _ =>
                {
                    var n = Interlocked.Increment(ref checkInCalls);
                    var active = n >= 3;
                    var data = active
                        ? "<mer:ShippingMethodId>post-priority</mer:ShippingMethodId><mer:CustomerData>"
                          + Field("shipping_address", "Lea|Muster|Bahnhofstrasse 10|8001|Zürich|CH")
                          + Field("email", "lea.muster@example.ch") + Field("phone_number", "+41791234567") + Field("date_of_birth", "24/05/1990")
                          + "</mer:CustomerData>"
                        : string.Empty;
                    return Ok("<mer:MonitorFastCheckoutCheckInResponseElement><mer:CheckInNotification>" + MerchantInformation()
                        + "<mer:PairingUuid>" + pairing + "</mer:PairingUuid><mer:PairingStatus>" + (active ? "PAIRING_ACTIVE" : "PAIRING_IN_PROGRESS")
                        + "</mer:PairingStatus></mer:CheckInNotification>" + data + "</mer:MonitorFastCheckoutCheckInResponseElement>");
                });
            }

            transport.Enqueue("StartOrder", request =>
            {
                Remember(ref current, request);
                express = true;
                monitorCalls = 0;
                return Ok("<mer:StartOrderResponseElement><mer:OrderUuid>" + expressOrder + "</mer:OrderUuid>"
                    + Status("IN_PROGRESS", 1, "ORDER_PENDING", 80)
                    + "<mer:CustomerInformation/><mer:PairingStatus>PAIRING_ACTIVE</mer:PairingStatus></mer:StartOrderResponseElement>");
            });

            // 3. Partial refund of the Express Checkout order.
            transport.Enqueue("StartOrder", _ => Ok(
                "<mer:StartOrderResponseElement><mer:OrderUuid>" + Guid.NewGuid() + "</mer:OrderUuid>"
                + Status("SUCCESS", 0, "ORDER_OK", 0)
                + "<mer:CustomerInformation/><mer:PairingStatus>NO_PAIRING</mer:PairingStatus></mer:StartOrderResponseElement>"));

            for (var i = 0; i < 40; i++)
            {
                transport.Enqueue("MonitorOrder", request =>
                {
                    var n = Interlocked.Increment(ref monitorCalls);
                    var reason = n < 2 ? ("ORDER_RECEIVED", 10) : n < 4 ? ("ORDER_PENDING", 80) : ("ORDER_CONFIRMATION_PENDING", 90);
                    return Ok("<mer:MonitorOrderResponseElement>" + MerchantInformation()
                        + Order(express ? expressOrder : paymentOrder, "IN_PROGRESS", 1, reason.Item1, reason.Item2, current)
                        + "<mer:PairingStatus>PAIRING_ACTIVE</mer:PairingStatus></mer:MonitorOrderResponseElement>");
                });
            }

            for (var i = 0; i < 2; i++)
            {
                transport.Enqueue("ConfirmOrder", request => Ok("<mer:ConfirmOrderResponseElement>" + MerchantInformation()
                    + Order(express ? expressOrder : paymentOrder, "SUCCESS", 0, "ORDER_OK", 0, RequestedAmount(request))
                    + "</mer:ConfirmOrderResponseElement>"));
            }

            return transport;
        }

        private static readonly XNamespace Base = "http://service.twint.ch/base/types/v10";

        /// <summary>Amount of a request (the first base:Amount of the body).</summary>
        private static string RequestedAmount(SoapRequest request)
        {
            foreach (var amount in XDocument.Parse(request.Envelope).Descendants(Base + "Amount")) return amount.Value;
            return "0.00";
        }

        /// <summary>Remembers the amount of a StartOrder, so that MonitorOrder answers with it.</summary>
        private static string Remember(ref string current, SoapRequest request)
        {
            current = RequestedAmount(request);
            return string.Empty;
        }

        private static SoapResponse Ok(string body) => new SoapResponse(200, Envelope(body));

        private static string Field(string name, string value) =>
            "<mer:Field><mer:Name>" + name + "</mer:Name><mer:Value>" + System.Security.SecurityElement.Escape(value) + "</mer:Value></mer:Field>";

        private static string Status(string status, int code, string reason, int reasonCode) =>
            "<mer:OrderStatus><mer:Status code=\"" + code + "\">" + status + "</mer:Status><mer:Reason code=\"" + reasonCode + "\">" + reason + "</mer:Reason></mer:OrderStatus>";

        private static string MerchantInformation() =>
            "<mer:MerchantInformation><base:MerchantAliasId>demo</base:MerchantAliasId><base:CashRegisterId>webshop-demo</base:CashRegisterId></mer:MerchantInformation>";

        private static string Order(Guid uuid, string status, int code, string reason, int reasonCode, string amount) =>
            "<mer:Order type=\"PAYMENT_IMMEDIATE\" confirmationNeeded=\"true\"><mer:PostingType>GOODS</mer:PostingType>"
            + "<mer:RequestedAmount><base:Amount>" + amount + "</base:Amount><base:Currency>CHF</base:Currency></mer:RequestedAmount>"
            + "<mer:MerchantTransactionReference>demo</mer:MerchantTransactionReference><mer:Uuid>" + uuid + "</mer:Uuid>"
            + "<mer:Status><mer:Status code=\"" + code + "\">" + status + "</mer:Status><mer:Reason code=\"" + reasonCode + "\">" + reason + "</mer:Reason></mer:Status>"
            + "<mer:CreationTimestamp>" + DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + "</mer:CreationTimestamp>"
            + (status == "SUCCESS" ? "<mer:AuthorizedAmount><base:Amount>" + amount + "</base:Amount><base:Currency>CHF</base:Currency></mer:AuthorizedAmount>" : string.Empty)
            + "<mer:PaymentAmount><mer:PaymentMethod>DEBIT</mer:PaymentMethod><mer:Amount><base:Amount>" + amount + "</base:Amount><base:Currency>CHF</base:Currency></mer:Amount></mer:PaymentAmount>"
            + "</mer:Order>";

        private static string Envelope(string body) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\""
            + " xmlns:hdr=\"http://service.twint.ch/header/types/v10\" xmlns:mer=\"http://service.twint.ch/merchant/types/v10\""
            + " xmlns:base=\"http://service.twint.ch/base/types/v10\"><soapenv:Header><hdr:ResponseHeaderElement><hdr:MessageId>"
            + Guid.NewGuid() + "</hdr:MessageId></hdr:ResponseHeaderElement></soapenv:Header><soapenv:Body>" + body + "</soapenv:Body></soapenv:Envelope>";
    }
}
