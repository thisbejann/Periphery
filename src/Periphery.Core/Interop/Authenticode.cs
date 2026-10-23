using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace Periphery.Core.Interop;

/// <summary>Checks a file's embedded Authenticode signature before Periphery loads it as native code.</summary>
public static unsafe class Authenticode
{
    const uint UINone = 2, ChoiceFile = 1, StateVerify = 1, StateClose = 2, CacheOnlyUrlRetrieval = 0x1000;
    static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    /// <summary>Null if the file carries a valid embedded signature from <paramref name="publisher"/>; otherwise why not.</summary>
    public static string? Verify(string path, string publisher)
    {
        fixed (char* file = path)
        {
            var fileInfo = new FileInfo { Size = (uint)sizeof(FileInfo), Path = file };
            var data = new TrustData
            {
                Size = (uint)sizeof(TrustData),
                UIChoice = UINone,
                UnionChoice = ChoiceFile,
                File = &fileInfo,
                StateAction = StateVerify,
                ProvFlags = CacheOnlyUrlRetrieval,
            };
            var action = GenericVerifyV2;
            try
            {
                var status = WinVerifyTrust(-1, &action, &data);
                if (status != 0) return $"signature not trusted (WinVerifyTrust 0x{status:X8})";
                var signer = WTHelperGetProvSignerFromChain(WTHelperProvDataFromStateData(data.StateData), 0, false, 0);
                if (signer is null || signer->CertChainLength == 0 || signer->CertChain is null) return "no signer certificate";
                using var cert = new X509Certificate2(signer->CertChain[0].Cert);
                var name = cert.GetNameInfo(X509NameType.SimpleName, false);
                return name == publisher ? null : $"signed by \"{name}\", expected \"{publisher}\"";
            }
            finally
            {
                data.StateAction = StateClose;
                _ = WinVerifyTrust(-1, &action, &data);
            }
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern int WinVerifyTrust(nint hwnd, Guid* action, TrustData* data);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern nint WTHelperProvDataFromStateData(nint stateData);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern ProviderSigner* WTHelperGetProvSignerFromChain(nint provData, uint signerIndex, [MarshalAs(UnmanagedType.Bool)] bool counterSigner, uint counterSignerIndex);

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfo
    {
        public uint Size;
        public char* Path;
        public nint Handle;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public void* PolicyCallbackData;
        public void* SipClientData;
        public uint UIChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public FileInfo* File;
        public uint StateAction;
        public nint StateData;
        public char* UrlReference;
        public uint ProvFlags;
        public uint UIContext;
        public void* SignatureSettings;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProviderSigner
    {
        public uint Size;
        public uint VerifyAsOfLow, VerifyAsOfHigh;
        public uint CertChainLength;
        public ProviderCert* CertChain;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProviderCert
    {
        public uint Size;
        public nint Cert;
    }
}
