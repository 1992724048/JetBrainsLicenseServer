using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Protocol;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace JetBrainsLicenseServer.Tests.Protocol;

public sealed class ProtocolCertificateFixture : IDisposable
{
    private readonly TempExternal _temp = new();
    private readonly CertificateSnapshot _snapshot;

    public ProtocolCertificateFixture()
    {
        CertificateService certificates = new(_temp.Paths, NullLogger<CertificateService>.Instance);
        certificates.EnsureCertificates();
        _snapshot = certificates.GetSnapshot();
    }

    public CertificateSnapshot Snapshot => _snapshot;

    public void Dispose()
    {
        _snapshot.Dispose();
        _temp.Dispose();
    }
}

public sealed class LicenseServerProtocolTests : IClassFixture<ProtocolCertificateFixture>
{
    private const string PingXml =
        "<PingResponse><action>NONE</action><confirmationStamp>stamp</confirmationStamp>"
        + "<leaseSignature>lease</leaseSignature><message></message><responseCode>OK</responseCode>"
        + "<salt>abc</salt><serverLease>4102415999000:bluesky</serverLease><serverUid>bluesky</serverUid>"
        + "<validationDeadlinePeriod>-1</validationDeadlinePeriod><validationPeriod>600000</validationPeriod>"
        + "</PingResponse>";

    private readonly ProtocolCertificateFixture _certificates;

    public LicenseServerProtocolTests(ProtocolCertificateFixture certificates)
    {
        _certificates = certificates;
    }

    [Fact]
    public void Constants_MatchJavaProtocolValues()
    {
        Assert.Equal("bluesky", LicenseServerConstants.ServerUid);
        Assert.Equal("4102415999000:bluesky", LicenseServerConstants.LeaseContent);
        Assert.Equal("0120211231PSAN000005", LicenseServerConstants.TicketMetadata);
        Assert.Equal("600000", LicenseServerConstants.ValidationPeriod);
        Assert.Equal("-1", LicenseServerConstants.ValidationDeadlinePeriod);
        Assert.Equal("600000", LicenseServerConstants.ProlongationPeriod);
        Assert.Equal("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", LicenseServerConstants.TicketIdAlphabet);
        Assert.Equal(10, LicenseServerConstants.TicketIdLength);
    }

    [Fact]
    public void PingResponse_XmlShape_MatchesJaxbOrderAndEmptyElementForm()
    {
        PingResponse response = new()
        {
            Action = "NONE",
            ConfirmationStamp = "stamp",
            LeaseSignature = "lease",
            Message = "",
            ResponseCode = "OK",
            Salt = "abc",
            ServerLease = "4102415999000:bluesky",
            ServerUid = "bluesky",
            ValidationDeadlinePeriod = "-1",
            ValidationPeriod = "600000",
        };

        string xml = LicenseServerXml.Serialize(response);

        Assert.Equal(PingXml, xml);
    }

    [Fact]
    public void ObtainTicketResponse_XmlShape_InterleavesProlongationAfterMessage()
    {
        ObtainTicketResponse response = new()
        {
            Action = "NONE",
            ConfirmationStamp = "stamp",
            LeaseSignature = "lease",
            Message = "",
            ProlongationPeriod = "600000",
            ResponseCode = "OK",
            Salt = "abc",
            ServerLease = "4102415999000:bluesky",
            ServerUid = "bluesky",
            TicketId = "abc1234567",
            TicketProperties = "licensee=host\tlicenseeType=5\tmetadata=0120211231PSAN000005",
            ValidationDeadlinePeriod = "-1",
            ValidationPeriod = "600000",
        };

        string xml = LicenseServerXml.Serialize(response);

        const string expected =
            "<ObtainTicketResponse><action>NONE</action><confirmationStamp>stamp</confirmationStamp>"
            + "<leaseSignature>lease</leaseSignature><message></message>"
            + "<prolongationPeriod>600000</prolongationPeriod><responseCode>OK</responseCode>"
            + "<salt>abc</salt><serverLease>4102415999000:bluesky</serverLease><serverUid>bluesky</serverUid>"
            + "<ticketId>abc1234567</ticketId>"
            + "<ticketProperties>licensee=host\tlicenseeType=5\tmetadata=0120211231PSAN000005</ticketProperties>"
            + "<validationDeadlinePeriod>-1</validationDeadlinePeriod><validationPeriod>600000</validationPeriod>"
            + "</ObtainTicketResponse>";
        Assert.Equal(expected, xml);
    }

    [Fact]
    public void ProlongAndReleaseTicketResponses_UseOwnRootNamesWithStandardFieldOrder()
    {
        ProlongTicketResponse prolong = new()
        {
            Action = "NONE",
            ConfirmationStamp = "stamp",
            LeaseSignature = "lease",
            Message = "",
            ResponseCode = "OK",
            Salt = "abc",
            ServerLease = "4102415999000:bluesky",
            ServerUid = "bluesky",
            ValidationDeadlinePeriod = "-1",
            ValidationPeriod = "600000",
        };
        ReleaseTicketResponse release = new()
        {
            Action = "NONE",
            ConfirmationStamp = "stamp",
            LeaseSignature = "lease",
            Message = "",
            ResponseCode = "OK",
            Salt = "abc",
            ServerLease = "4102415999000:bluesky",
            ServerUid = "bluesky",
            ValidationDeadlinePeriod = "-1",
            ValidationPeriod = "600000",
        };

        const string body =
            "<action>NONE</action><confirmationStamp>stamp</confirmationStamp>"
            + "<leaseSignature>lease</leaseSignature><message></message><responseCode>OK</responseCode>"
            + "<salt>abc</salt><serverLease>4102415999000:bluesky</serverLease><serverUid>bluesky</serverUid>"
            + "<validationDeadlinePeriod>-1</validationDeadlinePeriod><validationPeriod>600000</validationPeriod>";

        Assert.Equal($"<ProlongTicketResponse>{body}</ProlongTicketResponse>", LicenseServerXml.Serialize(prolong));
        Assert.Equal($"<ReleaseTicketResponse>{body}</ReleaseTicketResponse>", LicenseServerXml.Serialize(release));
    }

    [Fact]
    public void Serialize_OmitsNullFields_AndEscapesSpecialCharacters()
    {
        const string ticketProperties = "licensee=张三 \"AI\" & <Co>\tlicenseeType=5\tmetadata=0120211231PSAN000005";
        ObtainTicketResponse response = new()
        {
            Action = "NONE",
            Message = "",
            ResponseCode = "OK",
            TicketProperties = ticketProperties,
        };

        string xml = LicenseServerXml.Serialize(response);

        Assert.DoesNotContain("<confirmationStamp", xml);
        Assert.DoesNotContain("<leaseSignature", xml);
        Assert.DoesNotContain("<prolongationPeriod", xml);
        Assert.DoesNotContain("<salt", xml);
        Assert.DoesNotContain("<serverLease", xml);
        Assert.DoesNotContain("<serverUid", xml);
        Assert.DoesNotContain("<ticketId", xml);
        Assert.DoesNotContain("<validationDeadlinePeriod", xml);
        Assert.DoesNotContain("<validationPeriod", xml);
        Assert.Contains("<message></message>", xml);
        Assert.Contains("&amp;", xml);
        Assert.Contains("&lt;", xml);
        Assert.DoesNotContain("<Co>", xml);

        XDocument document = XDocument.Parse(xml);
        Assert.Equal("ObtainTicketResponse", document.Root!.Name.LocalName);
        Assert.Equal("NONE", document.Root.Element("action")!.Value);
        Assert.Equal(ticketProperties, document.Root.Element("ticketProperties")!.Value);
    }

    [Fact]
    public void Serialize_AllNullFields_ProducesEmptyRootElement()
    {
        string xml = LicenseServerXml.Serialize(new PingResponse());

        Assert.Equal("<PingResponse></PingResponse>", xml);
    }

    [Fact]
    public void GetFields_ReturnsAllFieldsInJaxbOrder_IncludingNullValues()
    {
        PingResponse ping = new();
        Assert.Equal(
            [
                "action", "confirmationStamp", "leaseSignature", "message", "responseCode",
                "salt", "serverLease", "serverUid", "validationDeadlinePeriod", "validationPeriod",
            ],
            ping.GetFields().Select(field => field.Key).ToArray());
        Assert.All(ping.GetFields(), field => Assert.Null(field.Value));

        ObtainTicketResponse obtain = new();
        Assert.Equal(
            [
                "action", "confirmationStamp", "leaseSignature", "message", "prolongationPeriod",
                "responseCode", "salt", "serverLease", "serverUid", "ticketId", "ticketProperties",
                "validationDeadlinePeriod", "validationPeriod",
            ],
            obtain.GetFields().Select(field => field.Key).ToArray());
        Assert.All(obtain.GetFields(), field => Assert.Null(field.Value));

        string[] standardFieldNames = ping.GetFields().Select(field => field.Key).ToArray();
        Assert.Equal(standardFieldNames, new ProlongTicketResponse().GetFields().Select(field => field.Key).ToArray());
        Assert.Equal(standardFieldNames, new ReleaseTicketResponse().GetFields().Select(field => field.Key).ToArray());
    }

    [Fact]
    public void SignContent_ProducesVerifiableSignatureOverUtf8Bytes()
    {
        const string content = "确认内容 hello 世界";
        CertificateSnapshot snapshot = _certificates.Snapshot;
        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);

        string signature = LicenseServerSignatures.SignContent(content, snapshot.PrivateKey, HashAlgorithmName.SHA256);

        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes(content),
            Convert.FromBase64String(signature),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void BuildSignedResponse_PrefixesComment_AndSignatureVerifies()
    {
        PingResponse response = CreatePopulatedPingResponse();
        CertificateSnapshot snapshot = _certificates.Snapshot;
        string expectedXml = LicenseServerXml.Serialize(response);

        string signed = LicenseServerXml.BuildSignedResponse(response, snapshot.PrivateKey, snapshot.ServerChildCaDer);

        const string commentPrefix = "<!-- SHA1withRSA-";
        const string commentSuffix = " -->\n";
        Assert.StartsWith(commentPrefix, signed);
        int suffixIndex = signed.IndexOf(commentSuffix, StringComparison.Ordinal);
        Assert.True(suffixIndex > commentPrefix.Length);

        string signatureAndCertificate = signed[commentPrefix.Length..suffixIndex];
        string xml = signed[(suffixIndex + commentSuffix.Length)..];
        Assert.Equal(expectedXml, xml);

        string[] parts = signatureAndCertificate.Split('-');
        Assert.Equal(2, parts.Length);
        Assert.Equal(Convert.ToBase64String(snapshot.ServerChildCaDer), parts[1]);

        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes(xml),
            Convert.FromBase64String(parts[0]),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1));

        XDocument document = XDocument.Parse(signed);
        Assert.Equal("PingResponse", document.Root!.Name.LocalName);
    }

    [Fact]
    public void ConfirmationStamp_HasExpectedFormat_AndSignatureVerifies()
    {
        const long timestampMs = 1700000000000;
        CertificateSnapshot snapshot = _certificates.Snapshot;

        string stamp = LicenseServerSignatures.ConfirmationStamp(
            snapshot.PrivateKey,
            snapshot.ServerChildCaDer,
            "M1",
            timestampMs);

        string[] parts = stamp.Split(':');
        Assert.Equal(5, parts.Length);
        Assert.Equal("1700000000000", parts[0]);
        Assert.Equal("M1", parts[1]);
        Assert.Equal("SHA1withRSA", parts[2]);
        Assert.Equal(Convert.ToBase64String(snapshot.ServerChildCaDer), parts[4]);

        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes("1700000000000:M1"),
            Convert.FromBase64String(parts[3]),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void ConfirmationStamp_UsesJavaNullSemantics_WhenMachineIdMissing()
    {
        const long timestampMs = 1700000000000;
        CertificateSnapshot snapshot = _certificates.Snapshot;

        string stamp = LicenseServerSignatures.ConfirmationStamp(
            snapshot.PrivateKey,
            snapshot.ServerChildCaDer,
            null,
            timestampMs);

        string[] parts = stamp.Split(':');
        Assert.Equal(5, parts.Length);
        Assert.Equal("1700000000000", parts[0]);
        Assert.Equal("null", parts[1]);

        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes("1700000000000:null"),
            Convert.FromBase64String(parts[3]),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void LeaseSignature_IsSha512OverLeaseContent_WithCodeCaCert()
    {
        CertificateSnapshot snapshot = _certificates.Snapshot;

        string leaseSignature = LicenseServerSignatures.LeaseSignature(snapshot.PrivateKey, snapshot.CodeCaDer);

        const string prefix = "SHA512withRSA-";
        Assert.StartsWith(prefix, leaseSignature);
        string remainder = leaseSignature[prefix.Length..];
        int separatorIndex = remainder.LastIndexOf('-');
        Assert.True(separatorIndex > 0);
        string signatureBase64 = remainder[..separatorIndex];
        string certificateBase64 = remainder[(separatorIndex + 1)..];
        Assert.Equal(Convert.ToBase64String(snapshot.CodeCaDer), certificateBase64);

        using RSA publicKey = GetPublicKey(snapshot.CodeCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes("4102415999000:bluesky"),
            Convert.FromBase64String(signatureBase64),
            HashAlgorithmName.SHA512,
            RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void SerializationAndSigning_RejectNullArguments()
    {
        CertificateSnapshot snapshot = _certificates.Snapshot;
        PingResponse response = new();

        Assert.Throws<ArgumentNullException>(() => LicenseServerXml.Serialize(null!));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerXml.BuildSignedResponse(null!, snapshot.PrivateKey, snapshot.ServerChildCaDer));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerXml.BuildSignedResponse(response, null!, snapshot.ServerChildCaDer));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerXml.BuildSignedResponse(response, snapshot.PrivateKey, null!));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.SignContent(null!, snapshot.PrivateKey, HashAlgorithmName.SHA1));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.SignContent("content", null!, HashAlgorithmName.SHA1));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.ConfirmationStamp(null!, snapshot.ServerChildCaDer, "M1", 0));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.ConfirmationStamp(snapshot.PrivateKey, null!, "M1", 0));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.LeaseSignature(null!, snapshot.CodeCaDer));
        Assert.Throws<ArgumentNullException>(
            () => LicenseServerSignatures.LeaseSignature(snapshot.PrivateKey, null!));
    }

    private static PingResponse CreatePopulatedPingResponse()
    {
        return new PingResponse
        {
            Action = "NONE",
            ConfirmationStamp = "stamp",
            LeaseSignature = "lease",
            Message = "",
            ResponseCode = "OK",
            Salt = "abc",
            ServerLease = LicenseServerConstants.LeaseContent,
            ServerUid = LicenseServerConstants.ServerUid,
            ValidationDeadlinePeriod = LicenseServerConstants.ValidationDeadlinePeriod,
            ValidationPeriod = LicenseServerConstants.ValidationPeriod,
        };
    }

    private static RSA GetPublicKey(byte[] certificateDer)
    {
        using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(certificateDer);
        return certificate.GetRSAPublicKey()
            ?? throw new InvalidOperationException("Certificate does not contain an RSA public key.");
    }
}
