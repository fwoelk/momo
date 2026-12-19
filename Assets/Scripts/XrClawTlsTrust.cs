using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Shared TLS trust store and certificate validator for XR Claw Server HTTPS/WSS connections in Wi-Fi mode (#339, #402).
/// Loads the pushed local CA (<c>xrclaw-ca.crt</c>) from <see cref="Application.persistentDataPath"/>, parses PEM blocks
/// via base64 into <see cref="X509Certificate2"/>, and validates server certificate chains (including IP SAN / hostname
/// matching and validity dates) against both the pushed local CA and standard system CAs. Fails closed on any mismatch
/// or error.
/// </summary>
public sealed class XrClawTlsTrust
{
    /// <summary>Filename of the pushed local CA bundle stored in <see cref="Application.persistentDataPath"/>.</summary>
    public const string CaFileName = "xrclaw-ca.crt";
    /// <summary>Prefix used in formatted TLS trust failure messages.</summary>
    public const string TlsFailurePrefix = "TLS certificate not trusted";
    /// <summary>Actionable hint appended to TLS failure messages instructing how to push <see cref="CaFileName"/>.</summary>
    public const string DefaultTlsActionHint = "re-run the Wi-Fi deploy/install script to push " + CaFileName;

    const string SubjectAltNameOid = "2.5.29.17";

    static readonly Regex PemBlockRegex = new Regex(
        @"-----BEGIN CERTIFICATE-----\s*([A-Za-z0-9+/=\s]+?)\s*-----END CERTIFICATE-----",
        RegexOptions.Compiled);

    static readonly object CacheLock = new object();
    static XrClawTlsTrust currentOverride;
    static XrClawTlsTrust cachedDefault;
    static string cachedPath;
    static bool cachedExists;
    static DateTime cachedWriteTimeUtc;
    static long cachedLength;

    readonly List<X509Certificate2> localRoots;
    readonly List<X509Certificate2> localIntermediates;

    /// <summary>Default path of the pushed local CA file in <see cref="Application.persistentDataPath"/>.</summary>
    public static string DefaultCaFile { get; private set; } = CaFileName;

    /// <summary>An empty trust store with no local CA (still trusts standard system CAs, fails closed for local CAs).</summary>
    public static XrClawTlsTrust None { get; } = new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} missing");

    /// <summary>
    /// Active TLS trust store for this run. By default loads <see cref="DefaultCaFile"/> (reloading if the file changes);
    /// tests may assign an explicit instance and reset to null in TearDown.
    /// </summary>
    public static XrClawTlsTrust Current
    {
        get => currentOverride ?? LoadCachedDefault();
        set => currentOverride = value;
    }

    /// <summary>True when at least one local root CA certificate was loaded from <c>xrclaw-ca.crt</c>.</summary>
    public bool HasLocalCa => localRoots.Count > 0;

    /// <summary>Reason why no local CA was loaded, or null when loaded cleanly.</summary>
    public string LoadError { get; }

    XrClawTlsTrust(List<X509Certificate2> localRoots, List<X509Certificate2> localIntermediates, string loadError)
    {
        this.localRoots = localRoots;
        this.localIntermediates = localIntermediates;
        LoadError = loadError;
    }

    // Read Application.persistentDataPath on the main thread so background WebSocket threads can use DefaultCaFile safely.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void CacheDefaultCaFile() =>
        DefaultCaFile = Path.Combine(Application.persistentDataPath, CaFileName);

    static XrClawTlsTrust LoadCachedDefault()
    {
        var path = DefaultCaFile;
        lock (CacheLock)
        {
            var exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            var writeTime = DateTime.MinValue;
            var length = 0L;
            if (exists)
            {
                try
                {
                    var info = new FileInfo(path);
                    writeTime = info.LastWriteTimeUtc;
                    length = info.Length;
                }
                catch (IOException)
                {
                    exists = false;
                }
            }

            if (cachedDefault != null &&
                cachedPath == path &&
                cachedExists == exists &&
                cachedWriteTimeUtc == writeTime &&
                cachedLength == length)
                return cachedDefault;

            cachedPath = path;
            cachedExists = exists;
            cachedWriteTimeUtc = writeTime;
            cachedLength = length;
            cachedDefault = FromFile(path);
            return cachedDefault;
        }
    }

    /// <summary>Loads a PEM CA file from <paramref name="path"/>; returns a fail-closed instance without local CA if missing or unreadable.</summary>
    public static XrClawTlsTrust FromFile(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} missing");
        try
        {
            return FromPemBytes(File.ReadAllBytes(path));
        }
        catch (Exception e)
        {
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"cannot read {CaFileName} ({e.Message})");
        }
    }

    /// <summary>Loads one or more PEM-encoded CA certificates from UTF-8 bytes.</summary>
    public static XrClawTlsTrust FromPemBytes(byte[] pemBytes)
    {
        if (pemBytes == null || pemBytes.Length == 0)
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} is empty");
        return FromPem(Encoding.UTF8.GetString(pemBytes));
    }

    /// <summary>
    /// Loads one or more PEM-encoded CA certificates from PEM text using base64 decoding (Mono/IL2CPP compatible).
    /// Self-issued certificates are treated as pinned root trust anchors; non-self-issued certificates (such as Caddy's
    /// local intermediate CA) are kept as chain-building intermediates only.
    /// </summary>
    public static XrClawTlsTrust FromPem(string pem)
    {
        if (string.IsNullOrWhiteSpace(pem))
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} is empty");

        var roots = new List<X509Certificate2>();
        var intermediates = new List<X509Certificate2>();
        var matches = PemBlockRegex.Matches(pem);
        if (matches.Count == 0)
            return new XrClawTlsTrust(roots, intermediates, $"{CaFileName} contains no PEM certificate blocks");

        try
        {
            foreach (Match match in matches)
            {
                var base64 = Regex.Replace(match.Groups[1].Value, @"\s+", "");
                var der = Convert.FromBase64String(base64);
                var cert = new X509Certificate2(der);
                if (IsSelfIssued(cert))
                    roots.Add(cert);
                else
                    intermediates.Add(cert);
            }
        }
        catch (Exception e)
        {
            foreach (var c in roots)
                c.Dispose();
            foreach (var c in intermediates)
                c.Dispose();
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} is invalid ({e.Message})");
        }

        if (roots.Count == 0)
        {
            foreach (var c in intermediates)
                c.Dispose();
            return new XrClawTlsTrust(new List<X509Certificate2>(), new List<X509Certificate2>(), $"{CaFileName} contains no root CA certificate");
        }

        return new XrClawTlsTrust(roots, intermediates, null);
    }

    static bool IsSelfIssued(X509Certificate2 cert) =>
        ByteArraysEqual(cert.SubjectName.RawData, cert.IssuerName.RawData);

    /// <summary>Validates a DER-encoded server leaf certificate against <paramref name="expectedHost"/>.</summary>
    public bool ValidateCertificate(byte[] certificateData, string expectedHost, out string failureReason)
    {
        if (certificateData == null || certificateData.Length == 0)
        {
            failureReason = "server presented no certificate";
            return false;
        }
        try
        {
            using var cert = new X509Certificate2(certificateData);
            return ValidateCertificate(cert, null, expectedHost, SslPolicyErrors.RemoteCertificateChainErrors, out failureReason);
        }
        catch (Exception e)
        {
            failureReason = "invalid server certificate (" + e.Message + ")";
            return false;
        }
    }

    /// <summary>
    /// Validates <paramref name="serverCert"/> (and any intermediates in <paramref name="presentedChain"/>) for
    /// <paramref name="expectedHost"/> against both standard system CAs and the loaded local CA. Fails closed on any error.
    /// </summary>
    public bool ValidateCertificate(
        X509Certificate2 serverCert,
        X509Chain presentedChain,
        string expectedHost,
        SslPolicyErrors sslPolicyErrors,
        out string failureReason)
    {
        try
        {
            if (serverCert == null)
            {
                failureReason = "server presented no certificate";
                return false;
            }
            if (string.IsNullOrWhiteSpace(expectedHost))
            {
                failureReason = "missing target host";
                return false;
            }

            var now = DateTime.UtcNow;
            if (now < serverCert.NotBefore.ToUniversalTime() || now > serverCert.NotAfter.ToUniversalTime())
            {
                failureReason = "certificate expired or not yet valid";
                return false;
            }

            if (!MatchesHost(serverCert, expectedHost))
            {
                failureReason = $"certificate does not match host {expectedHost}";
                return false;
            }

            // 1. Standard system CA trust (e.g. public certificates).
            if (presentedChain != null && sslPolicyErrors == SslPolicyErrors.None)
            {
                failureReason = null;
                return true;
            }

            if (ValidateWithSystemStore(serverCert, presentedChain))
            {
                failureReason = null;
                return true;
            }

            // 2. Pushed local CA trust.
            if (!HasLocalCa)
            {
                failureReason = LoadError ?? $"{CaFileName} missing";
                return false;
            }

            if (ValidateWithLocalCa(serverCert, presentedChain, out failureReason))
            {
                failureReason = null;
                return true;
            }

            return false;
        }
        catch (Exception e)
        {
            failureReason = e.Message;
            return false;
        }
    }

    static bool ValidateWithSystemStore(X509Certificate2 serverCert, X509Chain presentedChain)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return ValidateWithAndroidSystemStore(serverCert, presentedChain);
#else
        try
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
            chain.ChainPolicy.VerificationTime = DateTime.Now;
            AddIntermediates(chain, presentedChain, serverCert);
            if (!chain.Build(serverCert))
                return false;
            return chain.ChainStatus.All(s => s.Status == X509ChainStatusFlags.NoError);
        }
        catch (CryptographicException)
        {
            return false;
        }
#endif
    }

    bool ValidateWithLocalCa(X509Certificate2 serverCert, X509Chain presentedChain, out string failureReason)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return ValidateWithAndroidLocalCa(serverCert, presentedChain, out failureReason);
#else
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
        chain.ChainPolicy.VerificationTime = DateTime.Now;
        AddIntermediates(chain, presentedChain, serverCert);
        foreach (var intermediate in localIntermediates)
            chain.ChainPolicy.ExtraStore.Add(intermediate);
        foreach (var rootCa in localRoots)
            chain.ChainPolicy.ExtraStore.Add(rootCa);

        if (!chain.Build(serverCert))
        {
            failureReason = DescribeChainFailure(chain.ChainStatus);
            return false;
        }

        foreach (var status in chain.ChainStatus)
        {
            if (status.Status != X509ChainStatusFlags.NoError &&
                status.Status != X509ChainStatusFlags.UntrustedRoot)
            {
                failureReason = DescribeChainFailure(chain.ChainStatus);
                return false;
            }
        }

        if (chain.ChainElements.Count == 0)
        {
            failureReason = "empty certificate chain";
            return false;
        }

        var root = chain.ChainElements[chain.ChainElements.Count - 1].Certificate;
        var rootBytes = root.RawData;
        var anchoredInLocalCa = localRoots.Any(ca => ByteArraysEqual(ca.RawData, rootBytes));
        if (!anchoredInLocalCa)
        {
            failureReason = "certificate not signed by trusted local CA";
            return false;
        }

        failureReason = null;
        return true;
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    // Mono's managed X509Chain on Android/IL2CPP cannot decode ECDSA public keys (OID 1.2.840.10045.2.1),
    // which Caddy's internal PKI uses by default. Delegate chain building to Android's native PKIX validator.
    static bool ValidateWithAndroidSystemStore(X509Certificate2 serverCert, X509Chain presentedChain)
    {
        AndroidJNI.AttachCurrentThread();
        var owned = new List<AndroidJavaObject>();
        try
        {
            using var certFactoryClass = new AndroidJavaClass("java.security.cert.CertificateFactory");
            using var factory = certFactoryClass.CallStatic<AndroidJavaObject>("getInstance", "X.509");
            var leaf = ToJavaCert(factory, serverCert.RawData, owned);

            using var ksClass = new AndroidJavaClass("java.security.KeyStore");
            using var keyStore = ksClass.CallStatic<AndroidJavaObject>("getInstance", "AndroidCAStore");
            keyStore.Call("load", (AndroidJavaObject)null);

            using var allCerts = new AndroidJavaObject("java.util.ArrayList");
            allCerts.Call<bool>("add", leaf);
            AddJavaIntermediates(factory, allCerts, presentedChain, serverCert.RawData, owned);

            using var storeParams = new AndroidJavaObject("java.security.cert.CollectionCertStoreParameters", allCerts);
            using var certStoreClass = new AndroidJavaClass("java.security.cert.CertStore");
            using var certStore = certStoreClass.CallStatic<AndroidJavaObject>("getInstance", "Collection", storeParams);

            using var selector = new AndroidJavaObject("java.security.cert.X509CertSelector");
            selector.Call("setCertificate", leaf);

            using var pkixParams = new AndroidJavaObject("java.security.cert.PKIXBuilderParameters", keyStore, selector);
            pkixParams.Call("setRevocationEnabled", false);
            pkixParams.Call("addCertStore", certStore);

            using var builderClass = new AndroidJavaClass("java.security.cert.CertPathBuilder");
            using var builder = builderClass.CallStatic<AndroidJavaObject>("getInstance", "PKIX");
            using var result = builder.Call<AndroidJavaObject>("build", pkixParams);
            return result != null;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            foreach (var obj in owned)
                obj.Dispose();
        }
    }

    bool ValidateWithAndroidLocalCa(X509Certificate2 serverCert, X509Chain presentedChain, out string failureReason)
    {
        AndroidJNI.AttachCurrentThread();
        var owned = new List<AndroidJavaObject>();
        try
        {
            using var certFactoryClass = new AndroidJavaClass("java.security.cert.CertificateFactory");
            using var factory = certFactoryClass.CallStatic<AndroidJavaObject>("getInstance", "X.509");
            var leaf = ToJavaCert(factory, serverCert.RawData, owned);

            using var trustAnchors = new AndroidJavaObject("java.util.HashSet");
            using var allCerts = new AndroidJavaObject("java.util.ArrayList");
            allCerts.Call<bool>("add", leaf);

            foreach (var rootCa in localRoots)
            {
                var jRoot = ToJavaCert(factory, rootCa.RawData, owned);
                var anchor = new AndroidJavaObject("java.security.cert.TrustAnchor", jRoot, (sbyte[])null);
                owned.Add(anchor);
                trustAnchors.Call<bool>("add", anchor);
                allCerts.Call<bool>("add", jRoot);
            }

            foreach (var intermediate in localIntermediates)
                allCerts.Call<bool>("add", ToJavaCert(factory, intermediate.RawData, owned));

            AddJavaIntermediates(factory, allCerts, presentedChain, serverCert.RawData, owned);

            using var storeParams = new AndroidJavaObject("java.security.cert.CollectionCertStoreParameters", allCerts);
            using var certStoreClass = new AndroidJavaClass("java.security.cert.CertStore");
            using var certStore = certStoreClass.CallStatic<AndroidJavaObject>("getInstance", "Collection", storeParams);

            using var selector = new AndroidJavaObject("java.security.cert.X509CertSelector");
            selector.Call("setCertificate", leaf);

            using var pkixParams = new AndroidJavaObject("java.security.cert.PKIXBuilderParameters", trustAnchors, selector);
            pkixParams.Call("setRevocationEnabled", false);
            pkixParams.Call("addCertStore", certStore);

            using var builderClass = new AndroidJavaClass("java.security.cert.CertPathBuilder");
            using var builder = builderClass.CallStatic<AndroidJavaObject>("getInstance", "PKIX");
            using var result = builder.Call<AndroidJavaObject>("build", pkixParams);

            failureReason = null;
            return result != null;
        }
        catch (Exception e)
        {
            failureReason = "certificate not signed by trusted local CA (" + e.Message + ")";
            return false;
        }
        finally
        {
            foreach (var obj in owned)
                obj.Dispose();
        }
    }

    static AndroidJavaObject ToJavaCert(AndroidJavaObject factory, byte[] der, List<AndroidJavaObject> owned)
    {
        var signed = new sbyte[der.Length];
        Buffer.BlockCopy(der, 0, signed, 0, der.Length);
        using var stream = new AndroidJavaObject("java.io.ByteArrayInputStream", signed);
        var cert = factory.Call<AndroidJavaObject>("generateCertificate", stream);
        owned.Add(cert);
        return cert;
    }

    static void AddJavaIntermediates(
        AndroidJavaObject factory,
        AndroidJavaObject allCerts,
        X509Chain presentedChain,
        byte[] leafBytes,
        List<AndroidJavaObject> owned)
    {
        if (presentedChain == null)
            return;
        foreach (var element in presentedChain.ChainElements)
        {
            if (element.Certificate != null && !ByteArraysEqual(element.Certificate.RawData, leafBytes))
                allCerts.Call<bool>("add", ToJavaCert(factory, element.Certificate.RawData, owned));
        }
    }
#endif

    static void AddIntermediates(X509Chain target, X509Chain presentedChain, X509Certificate2 leaf)
    {
        if (presentedChain == null)
            return;
        var leafBytes = leaf.RawData;
        foreach (var element in presentedChain.ChainElements)
        {
            if (element.Certificate != null && !ByteArraysEqual(element.Certificate.RawData, leafBytes))
                target.ChainPolicy.ExtraStore.Add(element.Certificate);
        }
    }

    static string DescribeChainFailure(X509ChainStatus[] statuses)
    {
        if (statuses == null || statuses.Length == 0)
            return "certificate chain validation failed";
        var flags = statuses
            .Where(s => s.Status != X509ChainStatusFlags.NoError && s.Status != X509ChainStatusFlags.UntrustedRoot)
            .Select(s => s.Status.ToString())
            .Distinct()
            .ToArray();
        return flags.Length > 0
            ? "certificate chain invalid: " + string.Join(", ", flags)
            : "certificate chain validation failed";
    }

    static bool ByteArraysEqual(byte[] a, byte[] b)
    {
        if (a == null || b == null || a.Length != b.Length)
            return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }

    /// <summary>
    /// Checks whether <paramref name="cert"/> matches <paramref name="expectedHost"/> using X.509 Subject Alternative Name
    /// (OID 2.5.29.17). IP addresses must match an iPAddress SAN entry; DNS names match dNSName SAN entries (or CN if no SAN).
    /// </summary>
    public static bool MatchesHost(X509Certificate2 cert, string expectedHost)
    {
        if (cert == null || string.IsNullOrWhiteSpace(expectedHost))
            return false;

        var host = expectedHost.Trim();
        var isIp = IPAddress.TryParse(host, out var expectedIp);

        var hasSanExtension = false;
        var ipSans = new List<IPAddress>();
        var dnsSans = new List<string>();

        foreach (var ext in cert.Extensions)
        {
            if (ext.Oid != null && ext.Oid.Value == SubjectAltNameOid)
            {
                hasSanExtension = true;
                ParseSubjectAltName(ext.RawData, ipSans, dnsSans);
            }
        }

        if (isIp)
            return ipSans.Any(ip => ip.Equals(expectedIp));

        if (hasSanExtension)
            return dnsSans.Any(dns => MatchesDnsName(dns, host));

        var cn = cert.GetNameInfo(X509NameType.SimpleName, false);
        return !string.IsNullOrEmpty(cn) && MatchesDnsName(cn, host);
    }

    static bool MatchesDnsName(string pattern, string host)
    {
        if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(host))
            return false;
        if (string.Equals(pattern, host, StringComparison.OrdinalIgnoreCase))
            return true;
        if (pattern.StartsWith("*.", StringComparison.Ordinal) && pattern.Length > 2)
        {
            var suffix = pattern.Substring(1); // ".example.com"
            if (host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && host.Length > suffix.Length)
            {
                var label = host.Substring(0, host.Length - suffix.Length);
                return label.IndexOf('.') < 0;
            }
        }
        return false;
    }

    // Minimal DER parser for SubjectAltName ::= SEQUENCE OF GeneralName
    // Tag 0x82 = dNSName (IA5String), Tag 0x87 = iPAddress (OCTET STRING, 4 or 16 bytes).
    static void ParseSubjectAltName(byte[] der, List<IPAddress> ipSans, List<string> dnsSans)
    {
        if (der == null || der.Length < 2 || der[0] != 0x30)
            return;

        var offset = 1;
        if (!TryReadDerLength(der, ref offset, out var seqLen) || offset + seqLen > der.Length)
            return;

        var end = offset + seqLen;
        while (offset < end)
        {
            var tag = der[offset++];
            if (!TryReadDerLength(der, ref offset, out var itemLen) || offset + itemLen > end)
                return;

            if (tag == 0x87 && (itemLen == 4 || itemLen == 16))
            {
                var bytes = new byte[itemLen];
                Buffer.BlockCopy(der, offset, bytes, 0, itemLen);
                ipSans.Add(new IPAddress(bytes));
            }
            else if (tag == 0x82 && itemLen > 0)
            {
                dnsSans.Add(Encoding.ASCII.GetString(der, offset, itemLen));
            }

            offset += itemLen;
        }
    }

    static bool TryReadDerLength(byte[] der, ref int offset, out int length)
    {
        length = 0;
        if (offset >= der.Length)
            return false;

        var first = der[offset++];
        if ((first & 0x80) == 0)
        {
            length = first;
            return true;
        }

        var count = first & 0x7F;
        if (count == 0 || count > 4 || offset + count > der.Length)
            return false;

        for (var i = 0; i < count; i++)
            length = (length << 8) | der[offset++];
        return length >= 0;
    }

    /// <summary>Creates a <see cref="CertificateHandler"/> validating TLS certificates for <paramref name="url"/>.</summary>
    public XrClawCertificateHandler CreateCertificateHandler(string url)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";
        return new XrClawCertificateHandler(this, host);
    }

    /// <summary>Attaches a TLS <see cref="XrClawCertificateHandler"/> from <see cref="Current"/> to <paramref name="request"/>.</summary>
    public static XrClawCertificateHandler AttachCertificateHandler(UnityWebRequest request)
    {
        var handler = Current.CreateCertificateHandler(request.url);
        request.certificateHandler = handler;
        request.disposeCertificateHandlerOnDispose = true;
        return handler;
    }

    /// <summary>Creates a <see cref="RemoteCertificateValidationCallback"/> for <see cref="ClientWebSocket"/> targeting <paramref name="uri"/>.</summary>
    public RemoteCertificateValidationCallback CreateRemoteCertificateValidationCallback(Uri uri)
    {
        var expectedHost = uri != null ? uri.Host : "";
        return (sender, certificate, chain, sslPolicyErrors) =>
        {
            if (certificate == null)
            {
                AppLog.Warn($"TLS: rejected WebSocket certificate for {expectedHost}: server presented no certificate");
                return false;
            }

            var owned = !(certificate is X509Certificate2);
            var cert2 = certificate as X509Certificate2 ?? new X509Certificate2(certificate);
            try
            {
                var ok = ValidateCertificate(cert2, chain, expectedHost, sslPolicyErrors, out var reason);
                if (!ok)
                    AppLog.Warn($"TLS: rejected WebSocket certificate for {expectedHost}: {reason}");
                return ok;
            }
            finally
            {
                if (owned)
                    cert2.Dispose();
            }
        };
    }

    /// <summary>
    /// Opens a WebSocket connection to <paramref name="uri"/> using <see cref="Current"/> TLS trust for <c>wss://</c>
    /// (and standard <see cref="ClientWebSocket"/> for <c>ws://</c>). On Unity Mono (.NET 4.x),
    /// <see cref="ClientWebSocketOptions.RemoteCertificateValidationCallback"/> is ignored by <c>UnityTls</c>, so
    /// <c>wss://</c> establishes TLS via <see cref="SslStream"/> with our validation callback and upgrades over RFC 6455.
    /// </summary>
    public static Task<WebSocket> ConnectWebSocketAsync(Uri uri, CancellationToken cancel) =>
        Current.ConnectWebSocketCoreAsync(uri, cancel);

    /// <summary>Instance version of <see cref="ConnectWebSocketAsync"/>.</summary>
    public async Task<WebSocket> ConnectWebSocketCoreAsync(Uri uri, CancellationToken cancel)
    {
        if (uri == null)
            throw new ArgumentNullException(nameof(uri));

        if (!string.Equals(uri.Scheme, "wss", StringComparison.OrdinalIgnoreCase))
        {
            var ws = new ClientWebSocket();
            try
            {
                await ws.ConnectAsync(uri, cancel);
                return ws;
            }
            catch
            {
                ws.Dispose();
                throw;
            }
        }

        var tcp = new TcpClient();
        SslStream ssl = null;
        try
        {
            using (cancel.Register(() => tcp.Close()))
                await tcp.ConnectAsync(uri.Host, uri.Port);
            cancel.ThrowIfCancellationRequested();

            ssl = new SslStream(tcp.GetStream(), false, CreateRemoteCertificateValidationCallback(uri));
            using (cancel.Register(() => ssl.Close()))
                await ssl.AuthenticateAsClientAsync(uri.Host);
            cancel.ThrowIfCancellationRequested();

            await PerformWebSocketUpgradeAsync(ssl, uri, cancel);
            var inner = WebSocket.CreateFromStream(ssl, isServer: false, subProtocol: null, keepAliveInterval: WebSocket.DefaultKeepAliveInterval);
            return new OwnedStreamWebSocket(inner, ssl, tcp);
        }
        catch
        {
            ssl?.Dispose();
            tcp.Dispose();
            throw;
        }
    }

    static async Task PerformWebSocketUpgradeAsync(Stream stream, Uri uri, CancellationToken cancel)
    {
        var keyBytes = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(keyBytes);
        var key = Convert.ToBase64String(keyBytes);

        var pathAndQuery = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
        var hostHeader = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        var request =
            $"GET {pathAndQuery} HTTP/1.1\r\n" +
            $"Host: {hostHeader}\r\n" +
            "Upgrade: websocket\r\n" +
            "Connection: Upgrade\r\n" +
            $"Sec-WebSocket-Key: {key}\r\n" +
            "Sec-WebSocket-Version: 13\r\n\r\n";

        var reqBytes = Encoding.ASCII.GetBytes(request);
        await stream.WriteAsync(reqBytes, 0, reqBytes.Length, cancel);
        await stream.FlushAsync(cancel);

        var headers = await ReadHttpResponseHeadersAsync(stream, cancel);
        var lines = headers.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || !lines[0].StartsWith("HTTP/1.1 101", StringComparison.OrdinalIgnoreCase))
            throw new WebSocketException($"WebSocket upgrade failed: {(lines.Length > 0 ? lines[0] : "empty response")}");

        string expectedAccept;
        using (var sha1 = SHA1.Create())
            expectedAccept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));

        var acceptMatch = Regex.Match(headers, @"^Sec-WebSocket-Accept:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!acceptMatch.Success || !string.Equals(acceptMatch.Groups[1].Value.Trim(), expectedAccept, StringComparison.Ordinal))
            throw new WebSocketException("WebSocket upgrade failed: invalid Sec-WebSocket-Accept");
    }

    static async Task<string> ReadHttpResponseHeadersAsync(Stream stream, CancellationToken cancel)
    {
        var sb = new StringBuilder();
        var buf = new byte[1];
        while (sb.Length < 16384)
        {
            var n = await stream.ReadAsync(buf, 0, 1, cancel);
            if (n <= 0)
                throw new WebSocketException("Connection closed during WebSocket handshake.");
            sb.Append((char)buf[0]);
            if (sb.Length >= 4 &&
                sb[sb.Length - 4] == '\r' && sb[sb.Length - 3] == '\n' &&
                sb[sb.Length - 2] == '\r' && sb[sb.Length - 1] == '\n')
                return sb.ToString();
        }
        throw new WebSocketException("WebSocket handshake headers exceeded 16 KiB.");
    }

    /// <summary>Returns true when a failed <see cref="UnityWebRequest"/> failed due to a TLS/certificate trust error.</summary>
    public static bool IsTlsError(XrClawCertificateHandler handler, string requestError)
    {
        if (handler != null && handler.CertificateRejected)
            return true;
        if (string.IsNullOrEmpty(requestError))
            return false;
        return requestError.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0
            || requestError.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0
            || requestError.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0
            || requestError.IndexOf("Curl error 60", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Formats an actionable TLS error message telling the user to push <c>xrclaw-ca.crt</c>.</summary>
    public static string FormatTlsFailure(string reason) =>
        string.IsNullOrEmpty(reason)
            ? $"{TlsFailurePrefix}; {DefaultTlsActionHint}"
            : $"{TlsFailurePrefix} ({reason}); {DefaultTlsActionHint}";

    /// <summary>Unity <see cref="CertificateHandler"/> backed by <see cref="XrClawTlsTrust"/>.</summary>
    public sealed class XrClawCertificateHandler : CertificateHandler
    {
        readonly XrClawTlsTrust trust;
        readonly string expectedHost;

        /// <summary>True if <see cref="ValidateCertificate"/> rejected the server certificate.</summary>
        public bool CertificateRejected { get; private set; }
        /// <summary>Reason why the server certificate was rejected, or null if accepted.</summary>
        public string FailureReason { get; private set; }

        /// <summary>Creates a certificate handler validating certificates for <paramref name="expectedHost"/> using <paramref name="trust"/>.</summary>
        public XrClawCertificateHandler(XrClawTlsTrust trust, string expectedHost)
        {
            this.trust = trust;
            this.expectedHost = expectedHost;
        }

        protected override bool ValidateCertificate(byte[] certificateData)
        {
            var ok = trust.ValidateCertificate(certificateData, expectedHost, out var reason);
            if (!ok)
            {
                CertificateRejected = true;
                FailureReason = reason;
                AppLog.Warn($"TLS: rejected certificate for {expectedHost}: {reason}");
            }
            return ok;
        }
    }

    // Owns the SslStream and TcpClient backing a WebSocket.CreateFromStream instance so Dispose() releases sockets cleanly.
    sealed class OwnedStreamWebSocket : WebSocket
    {
        readonly WebSocket inner;
        readonly SslStream ssl;
        readonly TcpClient tcp;
        int disposed;

        public OwnedStreamWebSocket(WebSocket inner, SslStream ssl, TcpClient tcp)
        {
            this.inner = inner;
            this.ssl = ssl;
            this.tcp = tcp;
        }

        public override WebSocketCloseStatus? CloseStatus => inner.CloseStatus;
        public override string CloseStatusDescription => inner.CloseStatusDescription;
        public override WebSocketState State => inner.State;
        public override string SubProtocol => inner.SubProtocol;

        public override void Abort() => inner.Abort();

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken) =>
            inner.CloseAsync(closeStatus, statusDescription, cancellationToken);

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken) =>
            inner.CloseOutputAsync(closeStatus, statusDescription, cancellationToken);

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
            inner.ReceiveAsync(buffer, cancellationToken);

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            inner.SendAsync(buffer, messageType, endOfMessage, cancellationToken);

        public override void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            try { inner.Dispose(); } catch { }
            try { ssl.Dispose(); } catch { }
            try { tcp.Dispose(); } catch { }
        }
    }
}
