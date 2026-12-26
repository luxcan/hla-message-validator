using System.Diagnostics;
using System.Text;
using HlaMessageValidator.Core.Checking;

namespace HlaMessageValidator.Core.Federation;

/// <summary>
/// Runs the native listener process for one federation and reports what it hears. The RTI is loaded in that
/// process, never in this one, so an RTI fault cannot take the app down.
/// </summary>
/// <remarks>Events are raised one at a time on a background thread.</remarks>
public sealed class FederationListener : IDisposable {
    private const int LogLinesKept = 200;
    private const int DllNotFound = unchecked((int)0xC0000135);
    private static readonly TimeSpan s_resignTimeout = TimeSpan.FromSeconds(8);

    private readonly Process _process;
    private readonly Queue<string> _log = new();
    private readonly string _rtiBin;
    private readonly IReadOnlyList<string> _commands;
    private volatile bool _stopping;
    private bool _joined;
    private bool _reportedFatal;
    private Task _run = Task.CompletedTask;

    private FederationListener(Process process, string rtiBin, IReadOnlyList<string> commands) {
        _process = process;
        _rtiBin = rtiBin;
        _commands = commands;
    }

    /// <summary>Raised for everything the listener reports.</summary>
    public event Action<ListenerEvent>? Reported;

    /// <summary>Raised once, when the process has ended for any reason.</summary>
    public event Action? Ended;

    /// <summary>The RTI's most recent diagnostic output.</summary>
    public string Log {
        get {
            lock (_log) {
                return string.Join(Environment.NewLine, _log);
            }
        }
    }

    /// <summary>Prepares a listener for the FOM's HLA version. Nothing runs until <see cref="Start"/>.</summary>
    /// <param name="listenerFolder">The folder that holds the listener executables.</param>
    /// <param name="fom">The FOM whose classes to subscribe to.</param>
    /// <param name="settings">What to join, and how.</param>
    /// <exception cref="ListenerException">A setting is missing, or a file it names does not exist.</exception>
    public static FederationListener Create(string listenerFolder, LoadedFom fom, ListenerSettings settings) {
        ArgumentNullException.ThrowIfNull(fom);
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(settings.FederationName)) {
            throw new ListenerException("Enter the federation name.");
        }

        if (string.IsNullOrWhiteSpace(settings.FederateName)) {
            throw new ListenerException("Enter a federate name.");
        }

        (string executable, string library) = fom.Version == HlaVersion.Hla13
            ? ("listener-hla13.exe", "libRTI-NG_64.dll")
            : ("listener-evolved.exe", "librti1516e64.dll");

        string executablePath = Path.Combine(listenerFolder, executable);
        if (!File.Exists(executablePath)) {
            throw new ListenerException($"Part of the app is missing: {executable} isn't in {listenerFolder}. Download the app again. If you built it yourself, run build-listeners.bat, then build again.");
        }

        string rtiBin = Path.Combine(settings.RtiFolder, "bin");
        if (!File.Exists(Path.Combine(rtiBin, library))) {
            throw new ListenerException($"{library} isn't in {rtiBin}. Choose the folder of a 64-bit MAK RTI.");
        }

        if (fom.Version == HlaVersion.Hla13 && !settings.HasRtiexec && !fom.Files.Any(IsFed)) {
            throw new ListenerException("Without an rtiexec, the RTI needs the federation's .fed file. Add it to the FOM files.");
        }

        if (settings.RidFile.Length > 0 && !File.Exists(settings.RidFile)) {
            throw new ListenerException($"The RID file {settings.RidFile} doesn't exist.");
        }

        var start = new ProcessStartInfo(executablePath) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // No byte order mark: it would become part of the first command.
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            // An RTI can need the federation's .fed file on every machine. It looks in the working folder first.
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(fom.Files[0])),
        };
        start.Environment["PATH"] = rtiBin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");

        // Where the RTI looks after the working folder. Its own MIM files are in bin.
        start.Environment.TryAdd("RTI_CONFIG", rtiBin);
        if (settings.RidFile.Length > 0) {
            start.Environment["RTI_RID_FILE"] = settings.RidFile;
        }

        return new FederationListener(new Process { StartInfo = start }, rtiBin, CommandsFor(fom, settings));
    }

    /// <summary>Starts the process, which joins the federation and subscribes.</summary>
    /// <exception cref="ListenerException">Windows could not start the process.</exception>
    public void Start() {
        try {
            _process.Start();
        } catch (System.ComponentModel.Win32Exception ex) {
            throw new ListenerException($"The app can't start listening: {ex.Message}");
        }

        _run = Task.Run(RunAsync);
    }

    /// <summary>Leaves the federation and waits for the process to end, ending it by force if it does not respond.</summary>
    public async Task StopAsync() {
        _stopping = true;
        try {
            await _process.StandardInput.WriteLineAsync(ListenerProtocol.Quit);
            await _process.StandardInput.FlushAsync();
        } catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) {
            // The process has already gone, or is still being sent its commands; the wait below covers both.
        }

        if (await Task.WhenAny(_run, Task.Delay(s_resignTimeout)) != _run) {
            Kill();
            await _run;
        }
    }

    /// <summary>Ends the process if it is still running.</summary>
    public void Dispose() {
        _stopping = true;
        Kill();
        _process.Dispose();
    }

    private static List<string> CommandsFor(LoadedFom fom, ListenerSettings settings) {
        return
        [
            ListenerProtocol.Join(settings, FomFilesFor(fom, settings)),
            .. fom.Checker.ObjectClasses.Select(ListenerProtocol.Subscribe),
            .. fom.Checker.InteractionClasses.Select(ListenerProtocol.Subscribe),
            ListenerProtocol.Start,
        ];
    }

    private static IEnumerable<string> FomFilesFor(LoadedFom fom, ListenerSettings settings) {
        IEnumerable<string> files = fom.Files.Select(Path.GetFullPath);
        return fom.Version switch {
            // The RTI reads only the .fed file; the .omt is for people and for this app.
            HlaVersion.Hla13 when !settings.HasRtiexec => files.Where(IsFed),
            HlaVersion.Evolved when !settings.HasRtiexec || settings.AddModules => files,
            _ => [],
        };
    }

    private static bool IsFed(string file) => Path.GetExtension(file).Equals(".fed", StringComparison.OrdinalIgnoreCase);

    private async Task RunAsync() {
        try {
            await Task.WhenAll(SendCommandsAsync(), ReadEventsAsync(), ReadLogAsync());
            await _process.WaitForExitAsync();
            ReportUnexpectedExit();
        } finally {
            Ended?.Invoke();
        }
    }

    private async Task SendCommandsAsync() {
        try {
            foreach (string command in _commands) {
                await _process.StandardInput.WriteLineAsync(command);
            }

            await _process.StandardInput.FlushAsync();
        } catch (Exception ex) when (ex is IOException or InvalidOperationException) {
            // The process ended first. ReportUnexpectedExit says why.
        }
    }

    private async Task ReadEventsAsync() {
        while (await _process.StandardOutput.ReadLineAsync() is { } line) {
            ListenerEvent reported;
            try {
                reported = ListenerProtocol.Parse(line);
            } catch (FormatException ex) {
                reported = new ListenerEvent.Problem(ex.Message, IsFatal: false);
            }

            _joined |= reported is ListenerEvent.Joined;
            _reportedFatal |= reported is ListenerEvent.Problem { IsFatal: true };
            Reported?.Invoke(reported);
        }
    }

    private async Task ReadLogAsync() {
        while (await _process.StandardError.ReadLineAsync() is { } line) {
            lock (_log) {
                _log.Enqueue(line);
                if (_log.Count > LogLinesKept) {
                    _log.Dequeue();
                }
            }
        }
    }

    private void ReportUnexpectedExit() {
        if (_stopping || _reportedFatal || _process.ExitCode == 0) {
            return;
        }

        string text = (_process.ExitCode, _joined) switch {
            (DllNotFound, _) => $"The RTI libraries in {_rtiBin} can't be loaded. Choose Edit connection and select the folder of a 64-bit MAK RTI.",
            // MAK faults, rather than reporting an error, when it has no rtiexec to ask about the federation.
            (_, false) => "The RTI crashed while joining. It may have expected an rtiexec that isn't there. Choose Edit connection and check step 3, RTI.",
            _ => $"The connection to the federation ended unexpectedly (exit code 0x{_process.ExitCode:X8}). The RTI log may say why.",
        };
        Reported?.Invoke(new ListenerEvent.Problem(text, IsFatal: true));
    }

    private void Kill() {
        try {
            _process.Kill();
        } catch (InvalidOperationException) {
            // Never started, or already ended.
        }
    }
}
