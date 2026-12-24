using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SkySaga.ChatCommunication;

public static class PresenceForwarder
{
    private const byte TlsHandshake = 0x16;
    private const int WebApiPort = 5100;

    private static readonly TimeSpan FirstByteTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly Lazy<X509Certificate2> Certificate = new(CreateCertificate);

    public static async Task<bool> IsTlsAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(FirstByteTimeout);

        try
        {
            var first = new byte[1];

            return await client.Client.ReceiveAsync(first, SocketFlags.Peek, timeout.Token) == 1 && first[0] == TlsHandshake;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public static async Task ForwardAsync(TcpClient client, ILogger logger, CancellationToken cancellationToken)
    {
        using var _ = client;

        try
        {
            await using var secure = new SslStream(client.GetStream());
            await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate.Value }, cancellationToken);

            using var webApi = new TcpClient();
            await webApi.ConnectAsync(IPAddress.Loopback, WebApiPort, cancellationToken);
            await using var target = webApi.GetStream();

            await Task.WhenAny(secure.CopyToAsync(target, cancellationToken), target.CopyToAsync(secure, cancellationToken));
        }
        catch (Exception exception) when (exception is IOException or SocketException or System.Security.Authentication.AuthenticationException or OperationCanceledException)
        {
            logger.LogInformation("Presence connection ended: {Reason}", exception.GetBaseException().Message);
        }
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=SkySaga", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));

        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null);
    }
}
