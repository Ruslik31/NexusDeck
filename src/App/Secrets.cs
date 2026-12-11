using System.Runtime.InteropServices;
using System.Text;

// The API key at rest: Windows DPAPI for the current user.
static class Secrets
{
    [StructLayout(LayoutKind.Sequential)]
    struct Blob
    {
        public int size;
        public IntPtr data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptProtectData(
        ref Blob input,
        string desc,
        IntPtr ent,
        IntPtr r,
        IntPtr prompt,
        int flags,
        out Blob output
    );

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(
        ref Blob input,
        IntPtr desc,
        IntPtr ent,
        IntPtr r,
        IntPtr prompt,
        int flags,
        out Blob output
    );

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr p);

    public static byte[] Protect(string s) => Bytes(Encoding.UTF8.GetBytes(s), true);

    public static string Transform(byte[] b, bool encrypt) => Encoding.UTF8.GetString(Bytes(b, encrypt));

    static byte[] Bytes(byte[] b, bool enc)
    {
        var input = new Blob { size = b.Length, data = Marshal.AllocHGlobal(b.Length) };
        try
        {
            Marshal.Copy(b, 0, input.data, b.Length);
            Blob o;
            bool okay = enc
                ? CryptProtectData(ref input, "Nexus Deck", 0, 0, 0, 1, out o)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, 1, out o);
            if (!okay)
                throw new InvalidOperationException(Deck.L("Windows couldn't process the encrypted key."));
            try
            {
                var bytes = new byte[o.size];
                Marshal.Copy(o.data, bytes, 0, o.size);
                return bytes;
            }
            finally
            {
                LocalFree(o.data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.data);
        }
    }
}
