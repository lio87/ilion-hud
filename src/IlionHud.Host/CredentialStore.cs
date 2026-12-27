using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace IlionHud.Host;

/// <summary>
/// The GitHub key he pastes once, kept where Windows keeps secrets: the Credential Manager, under
/// this app's own target name. It is never written to a file, never logged, and never goes into the
/// package. Reading it back is the only thing the updater needs.
/// </summary>
public static class CredentialStore
{
    private const string Target = "IlionHud/GitHub";
    private const int CredTypeGeneric = 1;
    private const int PersistLocalMachine = 2;

    public static bool HasToken => Read() is { Length: > 0 };

    public static string? Read()
    {
        if (!CredRead(Target, CredTypeGeneric, 0, out var handle)) return null;

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(handle);
            if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(credential.CredentialBlob, credential.CredentialBlobSize / 2);
        }
        catch (Exception ex)
        {
            Log.Warn("Could not read the saved key: " + ex.Message);
            return null;
        }
        finally
        {
            CredFree(handle);
        }
    }

    /// <summary>Saves it under the current user. Returns false and says why if Windows refuses.</summary>
    public static bool Save(string token, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(token))
        {
            error = "The key is empty.";
            return false;
        }

        var bytes = Encoding.Unicode.GetBytes(token.Trim());
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);

            var credential = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = Target,
                CredentialBlob = blob,
                CredentialBlobSize = bytes.Length,
                Persist = PersistLocalMachine,
                UserName = "github",
                Comment = "Read-only key for the Xbox Ally X update check",
            };

            if (CredWrite(ref credential, 0)) return true;

            error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }

    public static void Delete() => CredDelete(Target, CredTypeGeneric, 0);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int reservedFlag, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}
