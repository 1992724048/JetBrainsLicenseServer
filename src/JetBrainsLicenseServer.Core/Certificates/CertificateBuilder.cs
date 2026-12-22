using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace JetBrainsLicenseServer.Core.Certificates;

internal static class CertificateBuilder
{
    private const string Sha256WithRsaOid = "1.2.840.113549.1.1.11";
    private const string CommonNameOid = "2.5.4.3";
    private const string ExtendedKeyUsageOid = "2.5.29.37";
    private const string SubjectAlternativeNameOid = "2.5.29.17";
    private const string KeyUsageOid = "2.5.29.15";
    private const string AuthorityKeyIdentifierOid = "2.5.29.35";
    private const string SubjectKeyIdentifierOid = "2.5.29.14";
    private const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";
    private const int CertificateVersionV3 = 2;

    // Java 版三张证书由同一密钥签发但 issuer 与 subject 不同，CertificateRequest 无法自定义 issuer，故手工构造 TBSCertificate
    public static byte[] Build(
        string issuerCommonName,
        string subjectCommonName,
        RSA key,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter,
        long serialNumber,
        IReadOnlyList<X509Extension>? extensions = null)
    {
        byte[] tbsCertificate = BuildTbsCertificate(
            issuerCommonName,
            subjectCommonName,
            key,
            notBefore,
            notAfter,
            serialNumber,
            extensions);
        byte[] signature = key.SignData(tbsCertificate, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteEncodedValue(tbsCertificate);
            WriteSignatureAlgorithm(writer);
            writer.WriteBitString(signature);
        }

        return writer.Encode();
    }

    public static byte[] ComputeKeyIdentifier(RSA key)
    {
        return SHA1.HashData(key.ExportRSAPublicKey());
    }

    public static X509Extension[] CreateServerChildExtensions(
        byte[] authorityKeyIdentifier,
        byte[] subjectKeyIdentifier,
        string serverSubjectCommonName)
    {
        return
        [
            new X509Extension(ExtendedKeyUsageOid, EncodeExtendedKeyUsage(), critical: false),
            new X509Extension(
                SubjectAlternativeNameOid,
                EncodeSubjectAlternativeName("CN=" + serverSubjectCommonName),
                critical: false),
            new X509Extension(KeyUsageOid, EncodeKeyUsage(), critical: true),
            new X509Extension(
                AuthorityKeyIdentifierOid,
                EncodeAuthorityKeyIdentifier(authorityKeyIdentifier),
                critical: false),
            new X509Extension(SubjectKeyIdentifierOid, EncodeSubjectKeyIdentifier(subjectKeyIdentifier), critical: false),
        ];
    }

    private static byte[] BuildTbsCertificate(
        string issuerCommonName,
        string subjectCommonName,
        RSA key,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter,
        long serialNumber,
        IReadOnlyList<X509Extension>? extensions)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            {
                writer.WriteInteger(CertificateVersionV3);
            }

            writer.WriteInteger(serialNumber);
            WriteSignatureAlgorithm(writer);
            WriteName(writer, issuerCommonName);
            WriteValidity(writer, notBefore, notAfter);
            WriteName(writer, subjectCommonName);
            writer.WriteEncodedValue(key.ExportSubjectPublicKeyInfo());

            if (extensions is { Count: > 0 })
            {
                WriteExtensions(writer, extensions);
            }
        }

        return writer.Encode();
    }

    private static void WriteSignatureAlgorithm(AsnWriter writer)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(Sha256WithRsaOid);
            writer.WriteNull();
        }
    }

    private static void WriteName(AsnWriter writer, string commonName)
    {
        using (writer.PushSequence())
        {
            using (writer.PushSetOf())
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(CommonNameOid);
                    writer.WriteCharacterString(UniversalTagNumber.UTF8String, commonName);
                }
            }
        }
    }

    private static void WriteValidity(AsnWriter writer, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using (writer.PushSequence())
        {
            WriteTime(writer, notBefore);
            WriteTime(writer, notAfter);
        }
    }

    private static void WriteTime(AsnWriter writer, DateTimeOffset value)
    {
        DateTimeOffset utcValue = value.ToUniversalTime();
        if (utcValue.Year is >= 1950 and <= 2049)
        {
            writer.WriteUtcTime(utcValue);
        }
        else
        {
            writer.WriteGeneralizedTime(utcValue, omitFractionalSeconds: true);
        }
    }

    private static void WriteExtensions(AsnWriter writer, IReadOnlyList<X509Extension> extensions)
    {
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3, isConstructed: true)))
        {
            using (writer.PushSequence())
            {
                foreach (X509Extension extension in extensions)
                {
                    WriteExtension(writer, extension);
                }
            }
        }
    }

    private static void WriteExtension(AsnWriter writer, X509Extension extension)
    {
        string oidValue = extension.Oid?.Value
            ?? throw new CryptographicException("Certificate extension is missing an OID.");

        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oidValue);
            if (extension.Critical)
            {
                writer.WriteBoolean(true);
            }

            writer.WriteOctetString(extension.RawData);
        }
    }

    private static byte[] EncodeExtendedKeyUsage()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(ServerAuthOid);
            writer.WriteObjectIdentifier(ClientAuthOid);
        }

        return writer.Encode();
    }

    private static byte[] EncodeSubjectAlternativeName(string dnsName)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(
                UniversalTagNumber.IA5String,
                dnsName,
                new Asn1Tag(TagClass.ContextSpecific, 2, isConstructed: false));
        }

        return writer.Encode();
    }

    private static byte[] EncodeKeyUsage()
    {
        // digitalSignature | keyEncipherment | keyAgreement
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteBitString([0xA8], unusedBitCount: 3);
        return writer.Encode();
    }

    private static byte[] EncodeAuthorityKeyIdentifier(byte[] keyIdentifier)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteOctetString(
                keyIdentifier,
                new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: false));
        }

        return writer.Encode();
    }

    private static byte[] EncodeSubjectKeyIdentifier(byte[] keyIdentifier)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteOctetString(keyIdentifier);
        return writer.Encode();
    }
}
