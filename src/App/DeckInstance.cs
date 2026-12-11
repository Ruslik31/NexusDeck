using System.Security.Principal;

internal sealed class DeckInstance : IDisposable
{
    const string InstallerMutex = @"Local\NexusDeckInstalledApp";
    readonly Mutex owner;
    readonly Mutex? installerMarker;
    readonly EventWaitHandle activation;

    DeckInstance(Mutex owner, EventWaitHandle activation, Mutex? installerMarker)
    {
        this.owner = owner;
        this.activation = activation;
        this.installerMarker = installerMarker;
    }

    internal static DeckInstance? Start(string? qaScope = null, string? portableApplication = null)
    {
        using var identity = qaScope is null ? WindowsIdentity.GetCurrent() : null;
        var sid = qaScope ?? identity?.User?.Value ?? Environment.UserName;
        if (portableApplication is not null)
            sid +=
                ".Portable."
                + Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(
                            Path.GetFullPath(portableApplication)
                                .TrimEnd(Path.DirectorySeparatorChar)
                                .ToUpperInvariant()
                        )
                    )
                );
        var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NexusDeck.Activate." + sid);
        Mutex? gate = null;
        try
        {
            gate = new Mutex(false, @"Global\NexusDeck.Profile." + sid, out bool first);
            if (first)
            {
                if (qaScope is not null || portableApplication is not null)
                    return new(gate, wake, null);
                var marker = new Mutex(false, InstallerMutex, out var idle);
                if (idle)
                    return new(gate, wake, marker);
                // Older builds hold the install marker without the new profile lock.
                marker.Dispose();
                gate.Dispose();
                wake.Dispose();
                return null;
            }
            wake.Set();
        }
        catch
        {
            gate?.Dispose();
            wake.Dispose();
            throw;
        }
        gate?.Dispose();
        wake.Dispose();
        return null;
    }

    internal System.Windows.Forms.Timer Watch(Form deck)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 200 };
        timer.Tick += (_, _) =>
        {
            if (!activation.WaitOne(0) || deck.IsDisposed)
                return;
            if (!deck.Visible)
                deck.Show();
            if (deck.WindowState == FormWindowState.Minimized)
                deck.WindowState = FormWindowState.Normal;
            deck.Activate();
        };
        timer.Start();
        return timer;
    }

    internal static bool RunProbe(string[] args)
    {
        if (args.Length < 3 || args[0] != "--qa-single-instance" || !Guid.TryParseExact(args[1], "N", out _))
            return false;
        using var instance = Start(args[1]);
        if (args.Length == 4 && args[3] == "signal")
        {
            File.WriteAllText(args[2], instance is null ? "secondary" : "unexpected-primary");
            return true;
        }
        if (instance is null)
        {
            File.WriteAllText(args[2], "unexpected-secondary");
            return true;
        }
        File.WriteAllText(args[2] + ".ready", "ready");
        File.WriteAllText(args[2], instance.activation.WaitOne(TimeSpan.FromSeconds(10)) ? "activated" : "timeout");
        return true;
    }

    public void Dispose()
    {
        installerMarker?.Dispose();
        owner.Dispose();
        activation.Dispose();
    }
}
