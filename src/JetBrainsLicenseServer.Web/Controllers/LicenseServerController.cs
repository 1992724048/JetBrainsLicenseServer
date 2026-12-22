using System.Security.Cryptography;
using JetBrainsLicenseServer.Core.Certificates;
using JetBrainsLicenseServer.Core.Protocol;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace JetBrainsLicenseServer.Web.Controllers;

[Route("rpc")]
public sealed class LicenseServerController : ControllerBase
{
    private const string ActionNone = "NONE";
    private const string ResponseOk = "OK";
    private const string ResponseContentType = "text/xml; charset=UTF-8";
    private const string HostNameParameter = "hostName";
    private const string MachineIdParameter = "machineId";
    private const string SaltParameter = "salt";
    private const string NullLiteral = "null";

    private readonly CertificateService _certificateService;

    public LicenseServerController(CertificateService certificateService)
    {
        ArgumentNullException.ThrowIfNull(certificateService);

        _certificateService = certificateService;
    }

    [Route("obtainTicket.action")]
    public async Task<IActionResult> ObtainTicket()
    {
        RequestParameters parameters = await ReadParametersAsync();
        using CertificateSnapshot snapshot = _certificateService.GetSnapshot();
        long timestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        ObtainTicketResponse response = new()
        {
            Action = ActionNone,
            ConfirmationStamp = CreateConfirmationStamp(snapshot, parameters.MachineId, timestampMs),
            LeaseSignature = LicenseServerSignatures.LeaseSignature(snapshot.PrivateKey, snapshot.CodeCaDer),
            Message = string.Empty,
            ProlongationPeriod = LicenseServerConstants.ProlongationPeriod,
            ResponseCode = ResponseOk,
            Salt = parameters.Salt,
            ServerLease = LicenseServerConstants.LeaseContent,
            ServerUid = LicenseServerConstants.ServerUid,
            TicketId = CreateTicketId(),
            TicketProperties = CreateTicketProperties(parameters.HostName),
            ValidationDeadlinePeriod = LicenseServerConstants.ValidationDeadlinePeriod,
            ValidationPeriod = LicenseServerConstants.ValidationPeriod,
        };
        return CreateSignedContent(response, snapshot);
    }

    [Route("ping.action")]
    public Task<IActionResult> Ping()
    {
        return CreateStandardResponseAsync<PingResponse>();
    }

    [Route("prolongTicket.action")]
    public Task<IActionResult> ProlongTicket()
    {
        return CreateStandardResponseAsync<ProlongTicketResponse>();
    }

    [Route("releaseTicket.action")]
    public Task<IActionResult> ReleaseTicket()
    {
        return CreateStandardResponseAsync<ReleaseTicketResponse>();
    }

    private async Task<IActionResult> CreateStandardResponseAsync<TResponse>()
        where TResponse : LicenseServerResponse, new()
    {
        RequestParameters parameters = await ReadParametersAsync();
        using CertificateSnapshot snapshot = _certificateService.GetSnapshot();
        long timestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        TResponse response = new()
        {
            Action = ActionNone,
            ConfirmationStamp = CreateConfirmationStamp(snapshot, parameters.MachineId, timestampMs),
            LeaseSignature = LicenseServerSignatures.LeaseSignature(snapshot.PrivateKey, snapshot.CodeCaDer),
            Message = string.Empty,
            ResponseCode = ResponseOk,
            Salt = parameters.Salt,
            ServerLease = LicenseServerConstants.LeaseContent,
            ServerUid = LicenseServerConstants.ServerUid,
            ValidationDeadlinePeriod = LicenseServerConstants.ValidationDeadlinePeriod,
            ValidationPeriod = LicenseServerConstants.ValidationPeriod,
        };
        return CreateSignedContent(response, snapshot);
    }

    private IActionResult CreateSignedContent(LicenseServerResponse response, CertificateSnapshot snapshot)
    {
        string signedXml = LicenseServerXml.BuildSignedResponse(response, snapshot.PrivateKey, snapshot.ServerChildCaDer);
        return Content(signedXml, ResponseContentType);
    }

    private static string CreateConfirmationStamp(CertificateSnapshot snapshot, string? machineId, long timestampMs)
    {
        return LicenseServerSignatures.ConfirmationStamp(
            snapshot.PrivateKey,
            snapshot.ServerChildCaDer,
            machineId,
            timestampMs);
    }

    private static string CreateTicketProperties(string? hostName)
    {
        return $"licensee={hostName ?? NullLiteral}\tlicenseeType=5\tmetadata={LicenseServerConstants.TicketMetadata}";
    }

    private static string CreateTicketId()
    {
        char[] ticketId = new char[LicenseServerConstants.TicketIdLength];
        for (int index = 0; index < ticketId.Length; index++)
        {
            int alphabetIndex = RandomNumberGenerator.GetInt32(LicenseServerConstants.TicketIdAlphabet.Length);
            ticketId[index] = LicenseServerConstants.TicketIdAlphabet[alphabetIndex];
        }

        return new string(ticketId);
    }

    private async Task<RequestParameters> ReadParametersAsync()
    {
        IFormCollection? form = null;
        if (Request.HasFormContentType)
        {
            form = await Request.ReadFormAsync(HttpContext.RequestAborted);
        }

        return new RequestParameters(
            ReadParameter(HostNameParameter, form),
            ReadParameter(MachineIdParameter, form),
            ReadParameter(SaltParameter, form));
    }

    private string? ReadParameter(string name, IFormCollection? form)
    {
        StringValues queryValues = Request.Query[name];
        if (queryValues.Count > 0)
        {
            return queryValues[0];
        }

        if (form is null)
        {
            return null;
        }

        StringValues formValues = form[name];
        return formValues.Count > 0 ? formValues[0] : null;
    }

    private sealed record RequestParameters(string? HostName, string? MachineId, string? Salt);
}
