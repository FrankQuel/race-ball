using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RaceBall.StageThree
{
    /// <summary>
    /// Reads the server PFX (created by Install-RaceBallServer.ps1, password protected with DPAPI by the launcher)
    /// and hands Unity Transport the PEM certificate and the PEM private key its DTLS layer needs. The key exists
    /// only in memory; nothing is written to disk.
    /// </summary>
    internal static class ServerCertificate
    {
        public static void Load(string path, string password, out string certificatePem, out string privateKeyPem, out string fingerprint)
        {
            using var certificate = new X509Certificate2(path, password, X509KeyStorageFlags.Exportable);
            if (!certificate.HasPrivateKey) throw new IOException("The server certificate needs a private key.");
            using RSA key = certificate.GetRSAPrivateKey() ?? throw new IOException("The server certificate needs an RSA key.");
            RSAParameters parameters = key.ExportParameters(true);
            try
            {
                byte[] der = certificate.RawData;
                certificatePem = Pem.Encode("CERTIFICATE", der);
                privateKeyPem = Pem.Encode("RSA PRIVATE KEY", Pkcs1(parameters));
                fingerprint = RaceServerSettings.Fingerprint(der);
            }
            finally
            {
                Clear(parameters.D, parameters.P, parameters.Q, parameters.DP, parameters.DQ, parameters.InverseQ);
            }
        }

        // RSAPrivateKey ::= SEQUENCE { version, modulus, publicExponent, privateExponent, prime1, prime2, exponent1, exponent2, coefficient }
        private static byte[] Pkcs1(RSAParameters p)
        {
            using var body = new MemoryStream();
            foreach (byte[] value in new[] { new byte[] { 0 }, p.Modulus, p.Exponent, p.D, p.P, p.Q, p.DP, p.DQ, p.InverseQ })
                WriteElement(body, 0x02, Integer(value));
            using var sequence = new MemoryStream();
            WriteElement(sequence, 0x30, body.ToArray());
            return sequence.ToArray();
        }

        private static byte[] Integer(byte[] value)
        {
            int start = 0;
            while (start < value.Length - 1 && value[start] == 0) start++;
            bool pad = (value[start] & 0x80) != 0;
            var result = new byte[value.Length - start + (pad ? 1 : 0)];
            Buffer.BlockCopy(value, start, result, pad ? 1 : 0, value.Length - start);
            return result;
        }

        private static void WriteElement(Stream stream, byte tag, byte[] content)
        {
            stream.WriteByte(tag);
            int length = content.Length;
            if (length < 0x80) stream.WriteByte((byte)length);
            else
            {
                int bytes = length > 0xFFFF ? 3 : length > 0xFF ? 2 : 1;
                stream.WriteByte((byte)(0x80 | bytes));
                for (int i = bytes - 1; i >= 0; i--) stream.WriteByte((byte)(length >> (8 * i)));
            }
            stream.Write(content, 0, content.Length);
        }

        private static void Clear(params byte[][] secrets)
        {
            foreach (byte[] secret in secrets)
                if (secret != null) Array.Clear(secret, 0, secret.Length);
        }
    }
}
