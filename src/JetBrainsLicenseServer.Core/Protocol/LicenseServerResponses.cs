namespace JetBrainsLicenseServer.Core.Protocol;

public abstract class LicenseServerResponse
{
    public string? Action { get; set; }

    public string? ConfirmationStamp { get; set; }

    public string? LeaseSignature { get; set; }

    public string? Message { get; set; }

    public string? ResponseCode { get; set; }

    public string? Salt { get; set; }

    public string? ServerLease { get; set; }

    public string? ServerUid { get; set; }

    public string? ValidationDeadlinePeriod { get; set; }

    public string? ValidationPeriod { get; set; }

    public abstract string RootName { get; }

    public abstract IReadOnlyList<KeyValuePair<string, string?>> GetFields();

    protected IReadOnlyList<KeyValuePair<string, string?>> GetStandardFields()
    {
        return
        [
            new("action", Action),
            new("confirmationStamp", ConfirmationStamp),
            new("leaseSignature", LeaseSignature),
            new("message", Message),
            new("responseCode", ResponseCode),
            new("salt", Salt),
            new("serverLease", ServerLease),
            new("serverUid", ServerUid),
            new("validationDeadlinePeriod", ValidationDeadlinePeriod),
            new("validationPeriod", ValidationPeriod),
        ];
    }
}

public sealed class PingResponse : LicenseServerResponse
{
    public override string RootName => nameof(PingResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
    {
        return GetStandardFields();
    }
}

public sealed class ProlongTicketResponse : LicenseServerResponse
{
    public override string RootName => nameof(ProlongTicketResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
    {
        return GetStandardFields();
    }
}

public sealed class ReleaseTicketResponse : LicenseServerResponse
{
    public override string RootName => nameof(ReleaseTicketResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
    {
        return GetStandardFields();
    }
}

public sealed class ObtainTicketResponse : LicenseServerResponse
{
    public string? ProlongationPeriod { get; set; }

    public string? TicketId { get; set; }

    public string? TicketProperties { get; set; }

    public override string RootName => nameof(ObtainTicketResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
    {
        return
        [
            new("action", Action),
            new("confirmationStamp", ConfirmationStamp),
            new("leaseSignature", LeaseSignature),
            new("message", Message),
            new("prolongationPeriod", ProlongationPeriod),
            new("responseCode", ResponseCode),
            new("salt", Salt),
            new("serverLease", ServerLease),
            new("serverUid", ServerUid),
            new("ticketId", TicketId),
            new("ticketProperties", TicketProperties),
            new("validationDeadlinePeriod", ValidationDeadlinePeriod),
            new("validationPeriod", ValidationPeriod),
        ];
    }
}
