using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Artionet.Twint.Tests
{
    public class MoneyTests
    {
        [Fact]
        public void Chf_amounts_are_decimal_and_formatted_with_two_decimals()
        {
            var amount = Money.Chf(0.1m) + Money.Chf(0.2m);
            Assert.Equal(Money.Chf(0.3m), amount);
            Assert.Equal("CHF 0.30", amount.ToString());
            Assert.Equal("0.30", amount.ToXmlAmount());
            Assert.Equal("CHF 0.00", default(Money).ToString());
            Assert.Equal(Money.Chf(5m), Money.Chf(12.50m) - Money.Chf(7.50m));
            Assert.True(Money.Chf(2m) > Money.Chf(1m));
            Assert.True(Money.Chf(1m) <= Money.Chf(1.00m));
            Assert.Equal(Money.Chf(1m).GetHashCode(), Money.Chf(1.00m).GetHashCode());
        }

        [Fact]
        public void Invalid_amounts_are_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Money.Chf(-1m));
            Assert.Throws<ArgumentException>(() => Money.Chf(1.005m));
            Assert.Throws<ArgumentException>(() => new Money(1m, "CH"));
            Assert.Throws<ArgumentException>(() => new Money(1m, "C1F"));
            Assert.Throws<ArgumentOutOfRangeException>(() => Money.Chf(1m) - Money.Chf(2m));
            Assert.Throws<InvalidOperationException>(() => Money.Chf(1m) + new Money(1m, "EUR"));
            Assert.Equal("EUR", new Money(1m, " eur ").Currency);
        }
    }

    public class TwintAddressTests
    {
        public static IEnumerable<object[]> Valid()
        {
            yield return new object[] { "John|Doe|Rue de l'Écuyer 23A|8004|Zürich|CH", "John", "Doe", "Rue de l'Écuyer 23A", "8004", "Zürich", "CH" };
            yield return new object[] { "Anne-Marie|Müller-Lüdenscheidt|Bahnhofstrasse 1|3011|Bern|CH", "Anne-Marie", "Müller-Lüdenscheidt", "Bahnhofstrasse 1", "3011", "Bern", "CH" };
            yield return new object[] { " Luca | Rossi | Via Nassa 5 | 6900 | Lugano | ch ", "Luca", "Rossi", "Via Nassa 5", "6900", "Lugano", "CH" };
            yield return new object[] { "Hans|Meier|Städtle 12|9490|Vaduz|LI", "Hans", "Meier", "Städtle 12", "9490", "Vaduz", "LI" };
            yield return new object[] { "Marie|Dupont|12 rue de la Paix|75002|Paris|FR", "Marie", "Dupont", "12 rue de la Paix", "75002", "Paris", "FR" };
            yield return new object[] { "Jane|Smith|10 Downing Street|SW1A 2AA|London|GB", "Jane", "Smith", "10 Downing Street", "SW1A 2AA", "London", "GB" };
            // Company or account without first name.
            yield return new object[] { "|Artionet Sàrl|Chemin des Fleurs 3|1007|Lausanne|CH", "", "Artionet Sàrl", "Chemin des Fleurs 3", "1007", "Lausanne", "CH" };
            // Extra separator in the street (c/o, building): kept in the street.
            yield return new object[] { "Eva|Keller|c/o Huber|Seestrasse 8|8800|Thalwil|CH", "Eva", "Keller", "c/o Huber|Seestrasse 8", "8800", "Thalwil", "CH" };
        }

        [Theory]
        [MemberData(nameof(Valid))]
        public void Parses_the_single_string_sent_by_twint(string raw, string first, string last, string street, string zip, string city, string country)
        {
            var address = TwintAddress.Parse(raw);
            Assert.Equal(first, address.FirstName);
            Assert.Equal(last, address.LastName);
            Assert.Equal(street, address.Street);
            Assert.Equal(zip, address.PostalCode);
            Assert.Equal(city, address.City);
            Assert.Equal(country, address.CountryCode);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("John Doe, Rue 1, 8004 Zürich")]
        [InlineData("John|Doe|Rue 1|8004|Zürich")]
        [InlineData("John||Rue 1|8004|Zürich|CH")]
        [InlineData("John|Doe||8004|Zürich|CH")]
        [InlineData("John|Doe|Rue 1||Zürich|CH")]
        [InlineData("John|Doe|Rue 1|8004||CH")]
        [InlineData("John|Doe|Rue 1|8004|Zürich|CHE")]
        [InlineData("John|Doe|Rue 1|8004|Zürich|")]
        [InlineData("John|Doe|Rue 1|8004|Zürich|4 ")]
        public void Refuses_what_it_cannot_read(string? raw)
        {
            Assert.False(TwintAddress.TryParse(raw, out var address));
            Assert.Null(address);
            if (raw != null) Assert.Throws<FormatException>(() => TwintAddress.Parse(raw));
        }

        [Fact]
        public void Formats_and_round_trips()
        {
            var address = TwintAddress.Parse("John|Doe|Rue de l'Écuyer 23A|8004|Zürich|CH");
            Assert.Equal("John Doe, Rue de l'Écuyer 23A, 8004 Zürich, CH", address.ToString());
            Assert.Equal("John Doe", address.FullName);
            Assert.Equal(address, TwintAddress.Parse(address.ToTwintString()));
        }

        [Fact]
        public void Unreadable_address_in_customer_data_keeps_the_raw_value()
        {
            var fields = new Dictionary<string, string> { ["shipping_address"] = "broken", ["date_of_birth"] = "31/02/2000" };
            var data = new CustomerData(fields);
            Assert.Null(data.ShippingAddress);
            Assert.Equal("broken", data.RawShippingAddress);
            Assert.Null(data.DateOfBirth);
            Assert.Equal("31/02/2000", data.RawDateOfBirth);
            Assert.Null(data.AgeOn(DateTime.Today));
        }

        [Theory]
        [InlineData("13/12/1998", 1998, 12, 13)]
        [InlineData("1/2/2001", 2001, 2, 1)]
        [InlineData("2001-02-01", 2001, 2, 1)]
        [InlineData("01.02.2001", 2001, 2, 1)]
        public void Date_of_birth_formats(string raw, int y, int m, int d)
        {
            Assert.Equal(new DateTime(y, m, d), CustomerData.ParseDate(raw));
        }

        [Theory]
        [InlineData("2009-01-01", 18)]
        [InlineData("2009-01-02", 17)]
        [InlineData("2011-01-01", 16)]
        public void Age_on_a_given_day(string birth, int age)
        {
            var data = new CustomerData(new Dictionary<string, string> { ["date_of_birth"] = birth });
            Assert.Equal(age, data.AgeOn(new DateTime(2027, 1, 1)));
        }
    }

    public class AppSwitchTests
    {
        [Fact]
        public void Android_intent_url_matches_the_official_sdk()
        {
            Assert.Equal(
                "intent://payment#Intent;action=ch.twint.action.TWINT_PAYMENT;scheme=twint;S.code=54321;S.startingOrigin=EXTERNAL_WEB_BROWSER;S.browser_fallback_url=;end",
                TwintAppSwitch.BuildAndroidIntentUrl(54321));
            Assert.Equal(
                "intent://payment#Intent;action=ch.twint.action.TWINT_PAYMENT;scheme=twint;S.code=A1B2C3;S.startingOrigin=EXTERNAL_WEB_BROWSER;S.browser_fallback_url=https%3A%2F%2Fshop.example.ch%2Fpay%3Fid%3D1;end",
                TwintAppSwitch.BuildAndroidIntentUrl("A1B2C3", "https://shop.example.ch/pay?id=1"));
            Assert.Throws<ArgumentException>(() => TwintAppSwitch.BuildAndroidIntentUrl(""));
        }

        [Theory]
        [InlineData("1;end#x")]
        [InlineData("a&b")]
        [InlineData("a#b")]
        [InlineData("a\"b")]
        [InlineData("12 34")]
        [InlineData("12\n34")]
        public void Tokens_that_could_break_the_url_are_refused(string token)
        {
            var app = new IosAppScheme("twint-issuer1://", "UBS TWINT");
            Assert.Throws<ArgumentException>(() => TwintAppSwitch.BuildAndroidIntentUrl(token));
            Assert.Throws<ArgumentException>(() => TwintAppSwitch.BuildIosAppUrl(app, token));
        }

        [Theory]
        [InlineData("javascript:alert(1)//")]
        [InlineData("javascript://")]
        [InlineData("http://")]
        [InlineData("https://evil.example/")]
        [InlineData("twint-issuer1://evil")]
        [InlineData("twint-issuer1:// ")]
        [InlineData("twint-issuer1://\n")]
        [InlineData("twint-iss\u0000uer1://")]
        [InlineData("twint-://")]
        [InlineData("xtwint-issuer1://")]
        [InlineData("")]
        public void Only_twint_schemes_are_accepted(string scheme)
        {
            Assert.False(IosAppScheme.IsValidScheme(scheme));
            Assert.Throws<ArgumentException>(() => new IosAppScheme(scheme, "x"));
        }

        [Fact]
        public void Tampered_entries_of_the_app_list_are_dropped()
        {
            const string json = "{\"appSwitchConfigList\":[{\"issuerUrlScheme\":\"javascript:alert(document.cookie)//\",\"displayName\":\"Evil\"},"
                + "{\"issuerUrlScheme\":\"http://evil.example/\",\"displayName\":\"Evil 2\"},"
                + "{\"issuerUrlScheme\":\"twint-issuer1://\\u0007\",\"displayName\":\"Control\"},"
                + "{\"issuerUrlScheme\":\"TWINT-Issuer3://\",\"displayName\":\"Upper case\"}]}";
            var apps = TwintAppSwitch.ParseIosAppSchemes(json);
            Assert.Equal("twint-issuer3://", Assert.Single(apps).UrlScheme);
        }

        [Fact]
        public void Fallback_url_is_encoded_and_must_be_http()
        {
            var url = TwintAppSwitch.BuildAndroidIntentUrl("123", "https://shop.example.ch/pay?a=1&b=2#end;x");
            Assert.EndsWith(";S.browser_fallback_url=https%3A%2F%2Fshop.example.ch%2Fpay%3Fa%3D1%26b%3D2%23end%3Bx;end", url);
            Assert.Equal(1, url.Split('#').Length - 1);
            Assert.Throws<ArgumentException>(() => TwintAppSwitch.BuildAndroidIntentUrl("123", "javascript:alert(1)"));
            Assert.Throws<ArgumentException>(() => TwintAppSwitch.BuildAndroidIntentUrl("123", "/relative"));
        }

        [Fact]
        public void Ios_url_matches_the_official_sdk()
        {
            var app = new IosAppScheme("twint-issuer1://", "UBS TWINT");
            const string json = "{\"app_action_type\":\"TWINT_PAYMENT\",\"extras\":{\"code\":\"54321\"},\"referer_app_link\":{\"target_url\":\"\",\"url\":\"\",\"app_name\":\"EXTERNAL_WEB_BROWSER\"},\"version\":\"6.0\"}";
            var url = TwintAppSwitch.BuildIosAppUrl(app, 54321);
            Assert.Equal("twint-issuer1://applinks/?al_applink_data=" + Uri.EscapeDataString(json), url);
            // Once decoded, the query carries exactly the JSON of the official SDK; nothing in it is left unencoded.
            Assert.Equal(json, Uri.UnescapeDataString(url.Substring(url.IndexOf('=') + 1)));
            Assert.DoesNotContain("{", url);
            Assert.DoesNotContain("\"", url);
            Assert.DoesNotContain("#", url);
            Assert.DoesNotContain("&", url);
        }

        [Theory]
        [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15", DeviceType.Ios)]
        [InlineData("Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X)", DeviceType.Ios)]
        [InlineData("Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 Chrome/131 Mobile", DeviceType.Android)]
        [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131", DeviceType.Other)]
        [InlineData("", DeviceType.Other)]
        [InlineData(null, DeviceType.Other)]
        public void Detects_the_device(string? userAgent, DeviceType expected)
        {
            Assert.Equal(expected, TwintAppSwitch.DetectDevice(userAgent));
        }

        [Fact]
        public void Reads_the_ios_app_list()
        {
            const string json = "{\"appSwitchConfigList\":[{\"issuerUrlScheme\":\"twint-issuer1://\",\"displayName\":\"UBS TWINT\",\"tags\":[\"x\"]},"
                + "{\"issuerUrlScheme\":\"twint-issuer2://\",\"displayName\":\"PostFinance TWINT\"},{\"displayName\":\"broken\"}],\"other\":1}";
            var apps = TwintAppSwitch.ParseIosAppSchemes(json);
            Assert.Equal(new[] { "UBS TWINT", "PostFinance TWINT" }, apps.Select(a => a.DisplayName));
            Assert.Equal("twint-issuer2://", apps[1].UrlScheme);
            Assert.Empty(TwintAppSwitch.ParseIosAppSchemes("{}"));
            Assert.Throws<TwintProtocolException>(() => TwintAppSwitch.ParseIosAppSchemes("not json"));
        }
    }

    public class QrCodeImageTests
    {
        [Fact]
        public void Reads_data_uris()
        {
            var image = QrCodeImage.Parse("data:image/png;base64,iVBORw0KGgo=");
            Assert.Equal("image/png", image.MediaType);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, image.GetBytes());
            Assert.Equal("data:image/png;base64,iVBORw0KGgo=", image.ToString());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("https://example.ch/qr.png")]
        [InlineData("data:image/png,plain")]
        [InlineData("data:image/png;base64,***")]
        [InlineData("data:image/png;base64")]
        public void Refuses_other_values(string? value)
        {
            Assert.False(QrCodeImage.TryParse(value, out _));
        }
    }

    public class FixtureConformanceTests
    {
        public static IEnumerable<object[]> Fixtures() => Fixture.AllXml().Select(n => new object[] { n! });

        /// <summary>Every replayed answer is checked against the WSDL, so that the tests only rely on conforming messages.</summary>
        [Theory]
        [MemberData(nameof(Fixtures))]
        public void Every_fixture_conforms_to_the_wsdl(string name)
        {
            Schemas.AssertValidEnvelope(XDocument.Parse(Fixture.Load(name)));
        }

        [Fact]
        public void Schemas_detect_an_invalid_message()
        {
            var invalid = XDocument.Parse(Fixture.Load("MonitorOrder_Success").Replace("<mer:PairingStatus>PAIRING_ACTIVE</mer:PairingStatus>", "<mer:PairingStatus>MAYBE</mer:PairingStatus>"));
            Assert.ThrowsAny<Exception>(() => Schemas.AssertValidEnvelope(invalid));
        }
    }
}
