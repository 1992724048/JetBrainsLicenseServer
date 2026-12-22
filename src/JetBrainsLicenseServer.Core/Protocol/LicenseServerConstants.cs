namespace JetBrainsLicenseServer.Core.Protocol;

public static class LicenseServerConstants
{
    public const string ServerUid = "bluesky";

    public const string LeaseContent = "4102415999000:" + ServerUid;

    public const string TicketMetadata = "0120211231PSAN000005";

    public const string ValidationPeriod = "600000";

    public const string ValidationDeadlinePeriod = "-1";

    public const string ProlongationPeriod = "600000";

    // Hutool 5.8.28 RandomUtil.BASE_CHAR_NUMBER（RandomUtil.randomString 使用的字符集）
    public const string TicketIdAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public const int TicketIdLength = 10;
}
