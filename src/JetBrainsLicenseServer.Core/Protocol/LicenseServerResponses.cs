namespace JetBrainsLicenseServer.Core.Protocol;

public abstract class LicenseServerResponse
{
    public string? Action { get; init; }

    public string? ConfirmationStamp { get; init; }

    public string? LeaseSignature { get; init; }

    public string? Message { get; init; }

    public string? ResponseCode { get; init; }

    public string? Salt { get; init; }

    public string? ServerLease { get; init; }

    public string? ServerUid { get; init; }

    public string? ValidationDeadlinePeriod { get; init; }

    public string? ValidationPeriod { get; init; }

    public abstract string RootName { get; }

    public abstract IReadOnlyList<KeyValuePair<string, string?>> GetFields();
}

public sealed class PingResponse : LicenseServerResponse
{
    public override string RootName => nameof(PingResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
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

public sealed class ProlongTicketResponse : LicenseServerResponse
{
    public override string RootName => nameof(ProlongTicketResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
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

public sealed class ReleaseTicketResponse : LicenseServerResponse
{
    public override string RootName => nameof(ReleaseTicketResponse);

    public override IReadOnlyList<KeyValuePair<string, string?>> GetFields()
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

public sealed class ObtainTicketResponse : LicenseServerResponse
{
    public string? ProlongationPeriod { get; init; }

    public string? TicketId { get; init; }

    public string? TicketProperties { get; init; }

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
