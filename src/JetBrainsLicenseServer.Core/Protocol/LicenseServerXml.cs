using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace JetBrainsLicenseServer.Core.Protocol;

public static class LicenseServerXml
{
    private const string SignatureCommentPrefix = "<!-- SHA1withRSA-";
    private const string SignatureCommentSuffix = " -->\n";

    public static string Serialize(LicenseServerResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        StringBuilder builder = new();
        XmlWriterSettings settings = new()
        {
            OmitXmlDeclaration = true,
            Indent = false,
        };
        using XmlWriter writer = XmlWriter.Create(builder, settings);

        writer.WriteStartElement(response.RootName);
        foreach (KeyValuePair<string, string?> field in response.GetFields())
        {
            if (field.Value is null)
            {
                continue;
            }

            writer.WriteStartElement(field.Key);
            writer.WriteString(field.Value);
            writer.WriteFullEndElement();
        }

        writer.WriteFullEndElement();
        writer.Flush();
        return builder.ToString();
    }

    public static string BuildSignedResponse(LicenseServerResponse response, RSA privateKey, byte[] serverChildCaDer)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(privateKey);
        ArgumentNullException.ThrowIfNull(serverChildCaDer);

        string xml = Serialize(response);
        string signature = LicenseServerSignatures.SignContent(xml, privateKey, HashAlgorithmName.SHA1);
        string certificate = Convert.ToBase64String(serverChildCaDer);
        return $"{SignatureCommentPrefix}{signature}-{certificate}{SignatureCommentSuffix}{xml}";
    }
}
