using System.Security.Cryptography.X509Certificates;
using Tavrn.Protocol;

namespace Tavrn.Node.Identity;

/// <summary>
/// The certificate with which the Node proves to apps that it has its key. It is made anew at each start, because apps
/// only look at the key inside.
/// </summary>
internal sealed class NodeCertificate : IDisposable
{
    public NodeCertificate(NodeKeys keys, TimeProvider time)
    {
        Certificate = keys.SigningKey.CreateCertificate(ConnectionRules.AppTlsName, time);
        Fingerprint = KeyFingerprint.From(keys.SigningKey.PublicKey.Span);
    }

    public X509Certificate2 Certificate { get; }

    /// <summary>With this, people can check that their app talks to the right Node.</summary>
    public KeyFingerprint Fingerprint { get; }

    public void Dispose()
    {
        Certificate.Dispose();
    }
}
