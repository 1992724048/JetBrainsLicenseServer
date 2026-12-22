using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Protocol;
using JetBrainsLicenseServer.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class LicenseServerControllerTests : IClassFixture<TestWebAppFactory>
{
    private const string XmlContentType = "text/xml; charset=UTF-8";
    private const string SignatureCommentPrefix = "<!-- SHA1withRSA-";
    private const string SignatureCommentSuffix = " -->\n";

    private readonly TestWebAppFactory _factory;
    private readonly HttpClient _client;

    public LicenseServerControllerTests(TestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public void TestFactory_UsesIsolatedExternalRoot()
    {
        Assert.True(File.Exists(Path.Combine(_factory.ExternalRoot, "certificate", "private.key")));
        Assert.True(File.Exists(Path.Combine(_factory.ExternalRoot, "data", "product.json")));
        Assert.True(File.Exists(Path.Combine(_factory.ExternalRoot, "agent", "ja-netfilter.zip")));
    }

    [Fact]
    public async Task PingAction_ReturnsSignedXml_WithSaltEcho()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();
        long beforeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        HttpResponseMessage response = await _client.GetAsync("/rpc/ping.action?hostName=H&machineId=M&salt=S");

        long afterMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SignedResponse signed = await ReadSignedResponseAsync(response, snapshot);

        Assert.Contains("<salt>S</salt>", signed.Body, StringComparison.Ordinal);
        Assert.Contains("<serverUid>bluesky</serverUid>", signed.Body, StringComparison.Ordinal);

        XElement root = signed.Document.Root!;
        Assert.Equal("PingResponse", root.Name.LocalName);
        AssertStandardFields(root, expectedSalt: "S");
        AssertConfirmationStamp(root.Element("confirmationStamp")!.Value, "M", beforeMs, afterMs, snapshot);
        AssertLeaseSignature(root.Element("leaseSignature")!.Value, snapshot);
    }

    [Fact]
    public async Task ObtainTicketAction_HasTicketFields()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();

        HttpResponseMessage response = await _client.GetAsync("/rpc/obtainTicket.action?hostName=H&machineId=M&salt=S");

        SignedResponse signed = await ReadSignedResponseAsync(response, snapshot);
        XElement root = signed.Document.Root!;
        Assert.Equal("ObtainTicketResponse", root.Name.LocalName);
        AssertStandardFields(root, expectedSalt: "S");
        Assert.Equal("600000", root.Element("prolongationPeriod")?.Value);
        Assert.Equal(
            "licensee=H\tlicenseeType=5\tmetadata=0120211231PSAN000005",
            root.Element("ticketProperties")?.Value);
        Assert.Matches("^[A-Za-z0-9]{10}$", root.Element("ticketId")?.Value ?? string.Empty);
    }

    [Fact]
    public async Task ProlongAndRelease_ReturnOwnRootNames()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();

        HttpResponseMessage prolongResponse = await _client.GetAsync(
            "/rpc/prolongTicket.action?hostName=H&machineId=M&salt=S");
        SignedResponse prolong = await ReadSignedResponseAsync(prolongResponse, snapshot);
        XElement prolongRoot = prolong.Document.Root!;
        Assert.Equal("ProlongTicketResponse", prolongRoot.Name.LocalName);
        AssertStandardFields(prolongRoot, expectedSalt: "S");
        Assert.Null(prolongRoot.Element("ticketId"));
        Assert.Null(prolongRoot.Element("prolongationPeriod"));
        Assert.Null(prolongRoot.Element("ticketProperties"));

        HttpResponseMessage releaseResponse = await _client.GetAsync(
            "/rpc/releaseTicket.action?hostName=H&machineId=M&salt=S");
        SignedResponse release = await ReadSignedResponseAsync(releaseResponse, snapshot);
        XElement releaseRoot = release.Document.Root!;
        Assert.Equal("ReleaseTicketResponse", releaseRoot.Name.LocalName);
        AssertStandardFields(releaseRoot, expectedSalt: "S");
        Assert.Null(releaseRoot.Element("ticketId"));
        Assert.Null(releaseRoot.Element("prolongationPeriod"));
        Assert.Null(releaseRoot.Element("ticketProperties"));
    }

    [Fact]
    public async Task PostForm_IsAlsoAccepted()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();

        using FormUrlEncodedContent pingForm = new(new Dictionary<string, string>
        {
            ["hostName"] = "FormHost",
            ["machineId"] = "FormMachine",
            ["salt"] = "FormSalt",
        });
        HttpResponseMessage pingResponse = await _client.PostAsync("/rpc/ping.action", pingForm);
        SignedResponse ping = await ReadSignedResponseAsync(pingResponse, snapshot);
        XElement pingRoot = ping.Document.Root!;
        Assert.Equal("PingResponse", pingRoot.Name.LocalName);
        Assert.Equal("FormSalt", pingRoot.Element("salt")?.Value);
        Assert.Equal("FormMachine", pingRoot.Element("confirmationStamp")!.Value.Split(':')[1]);

        using FormUrlEncodedContent obtainForm = new(new Dictionary<string, string>
        {
            ["hostName"] = "FormHost",
            ["machineId"] = "FormMachine",
            ["salt"] = "FormSalt",
        });
        HttpResponseMessage obtainResponse = await _client.PostAsync("/rpc/obtainTicket.action", obtainForm);
        SignedResponse obtain = await ReadSignedResponseAsync(obtainResponse, snapshot);
        XElement obtainRoot = obtain.Document.Root!;
        Assert.Equal("ObtainTicketResponse", obtainRoot.Name.LocalName);
        Assert.Equal(
            "licensee=FormHost\tlicenseeType=5\tmetadata=0120211231PSAN000005",
            obtainRoot.Element("ticketProperties")?.Value);
    }

    [Fact]
    public async Task MissingSalt_OmitsSaltElement()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();

        HttpResponseMessage response = await _client.GetAsync("/rpc/ping.action?hostName=H&machineId=M");

        SignedResponse signed = await ReadSignedResponseAsync(response, snapshot);
        Assert.DoesNotContain("<salt", signed.Body, StringComparison.Ordinal);
        AssertStandardFields(signed.Document.Root!, expectedSalt: null);
    }

    [Fact]
    public async Task MissingHostNameAndMachineId_UseJavaNullLiteral()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();
        long beforeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        HttpResponseMessage response = await _client.GetAsync("/rpc/obtainTicket.action");

        long afterMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SignedResponse signed = await ReadSignedResponseAsync(response, snapshot);
        XElement root = signed.Document.Root!;
        Assert.Equal(
            "licensee=null\tlicenseeType=5\tmetadata=0120211231PSAN000005",
            root.Element("ticketProperties")?.Value);
        AssertConfirmationStamp(root.Element("confirmationStamp")!.Value, "null", beforeMs, afterMs, snapshot);
        AssertStandardFields(root, expectedSalt: null);
    }

    [Fact]
    public async Task SpecialCharactersInHostName_AreEscapedInXml()
    {
        using CertificateSnapshot snapshot = GetCertificateSnapshot();

        HttpResponseMessage response = await _client.GetAsync(
            "/rpc/obtainTicket.action?hostName=" + Uri.EscapeDataString("A&B<C>\"D") + "&machineId=M&salt=S");

        SignedResponse signed = await ReadSignedResponseAsync(response, snapshot);
        Assert.Contains("licensee=A&amp;B&lt;C", signed.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("<C>", signed.Body, StringComparison.Ordinal);
        Assert.Equal(
            "licensee=A&B<C>\"D\tlicenseeType=5\tmetadata=0120211231PSAN000005",
            signed.Document.Root!.Element("ticketProperties")?.Value);
    }

    private CertificateSnapshot GetCertificateSnapshot()
    {
        return _factory.Services.GetRequiredService<CertificateService>().GetSnapshot();
    }

    private static async Task<SignedResponse> ReadSignedResponseAsync(
        HttpResponseMessage response,
        CertificateSnapshot snapshot)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(XmlContentType, response.Content.Headers.ContentType?.ToString());

        string body = await response.Content.ReadAsStringAsync();
        Assert.StartsWith(SignatureCommentPrefix, body, StringComparison.Ordinal);

        int suffixIndex = body.IndexOf(SignatureCommentSuffix, StringComparison.Ordinal);
        Assert.True(suffixIndex > SignatureCommentPrefix.Length, "Signature comment suffix not found.");
        string signatureSegment = body[SignatureCommentPrefix.Length..suffixIndex];
        string xml = body[(suffixIndex + SignatureCommentSuffix.Length)..];
        Assert.DoesNotContain("<?xml", xml, StringComparison.Ordinal);
        Assert.Contains("<message></message>", xml, StringComparison.Ordinal);

        string[] parts = signatureSegment.Split('-');
        Assert.Equal(2, parts.Length);
        Assert.Equal(Convert.ToBase64String(snapshot.ServerChildCaDer), parts[1]);
        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes(xml),
            Convert.FromBase64String(parts[0]),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1));

        return new SignedResponse(body, XDocument.Parse(xml));
    }

    private static void AssertStandardFields(XElement root, string? expectedSalt)
    {
        Assert.Equal("NONE", root.Element("action")?.Value);
        Assert.Equal(string.Empty, root.Element("message")?.Value);
        Assert.Equal("OK", root.Element("responseCode")?.Value);
        Assert.Equal("4102415999000:bluesky", root.Element("serverLease")?.Value);
        Assert.Equal("bluesky", root.Element("serverUid")?.Value);
        Assert.Equal("-1", root.Element("validationDeadlinePeriod")?.Value);
        Assert.Equal("600000", root.Element("validationPeriod")?.Value);

        if (expectedSalt is null)
        {
            Assert.Null(root.Element("salt"));
        }
        else
        {
            Assert.Equal(expectedSalt, root.Element("salt")?.Value);
        }
    }

    private static void AssertConfirmationStamp(
        string confirmationStamp,
        string expectedMachineId,
        long beforeMs,
        long afterMs,
        CertificateSnapshot snapshot)
    {
        string[] parts = confirmationStamp.Split(':');
        Assert.Equal(5, parts.Length);
        Assert.True(long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long timestampMs));
        Assert.InRange(timestampMs, beforeMs, afterMs);
        Assert.Equal(expectedMachineId, parts[1]);
        Assert.Equal("SHA1withRSA", parts[2]);
        Assert.Equal(Convert.ToBase64String(snapshot.ServerChildCaDer), parts[4]);

        using RSA publicKey = GetPublicKey(snapshot.ServerChildCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes($"{parts[0]}:{parts[1]}"),
            Convert.FromBase64String(parts[3]),
            HashAlgorithmName.SHA1,
            RSASignaturePadding.Pkcs1));
    }

    private static void AssertLeaseSignature(string leaseSignature, CertificateSnapshot snapshot)
    {
        const string prefix = "SHA512withRSA-";
        Assert.StartsWith(prefix, leaseSignature, StringComparison.Ordinal);

        string remainder = leaseSignature[prefix.Length..];
        int separatorIndex = remainder.LastIndexOf('-');
        Assert.True(separatorIndex > 0);
        string signatureBase64 = remainder[..separatorIndex];
        string certificateBase64 = remainder[(separatorIndex + 1)..];
        Assert.Equal(Convert.ToBase64String(snapshot.CodeCaDer), certificateBase64);

        using RSA publicKey = GetPublicKey(snapshot.CodeCaDer);
        Assert.True(publicKey.VerifyData(
            Encoding.UTF8.GetBytes(LicenseServerConstants.LeaseContent),
            Convert.FromBase64String(signatureBase64),
            HashAlgorithmName.SHA512,
            RSASignaturePadding.Pkcs1));
    }

    private static RSA GetPublicKey(byte[] certificateDer)
    {
        using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(certificateDer);
        return certificate.GetRSAPublicKey()
            ?? throw new InvalidOperationException("Certificate does not contain an RSA public key.");
    }

    private sealed record SignedResponse(string Body, XDocument Document);
}
