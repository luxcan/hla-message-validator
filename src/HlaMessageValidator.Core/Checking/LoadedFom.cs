using Lxn.Hla.Fom;
using Lxn.Hla.Fom.Model;
using HlaMessageValidator.Core.Federation;

namespace HlaMessageValidator.Core.Checking;

/// <summary>A FOM read from disk and ready to check messages with.</summary>
public sealed class LoadedFom {
    private LoadedFom(IReadOnlyList<string> files, HlaVersion version, FomMessageChecker checker, IReadOnlyList<string> problems) {
        Files = files;
        Version = version;
        Checker = checker;
        Problems = problems;
    }

    /// <summary>The files it was read from, in order.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The HLA version of a federation that uses this FOM.</summary>
    public HlaVersion Version { get; }

    /// <summary>Checks messages against this FOM.</summary>
    public FomMessageChecker Checker { get; }

    /// <summary>Problems in the FOM itself that can limit what is checked.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Reads an HLA 1.3 <c>.fed</c> and <c>.omt</c>, or IEEE 1516-2010 modules in merge order.</summary>
    /// <exception cref="FomLoadException">The files are not a FOM this app can check messages with.</exception>
    public static LoadedFom Load(IReadOnlyList<string> files) {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0) {
            throw new FomLoadException("Add at least one FOM file.");
        }

        FomLoadResult result = FomLoader.Load(files);
        if (result.IsEmpty) {
            throw new FomLoadException("No classes could be read from these files. Add a .fed with its .omt, or the FOM's XML modules.\n" + Describe(result.Diagnostics));
        }

        HlaVersion version = result.Document.Standard switch {
            FomStandard.Hla13 => HlaVersion.Hla13,
            FomStandard.Ieee1516_2010 => HlaVersion.Evolved,
            FomStandard.Ieee1516_2000 => throw Unsupported("This FOM is for IEEE 1516-2000, which the app doesn't support."),
            FomStandard.Ieee1516_2025 => throw Unsupported("This FOM is for IEEE 1516-2025, which the app doesn't support."),
            _ => throw Unsupported("The app can't tell which HLA version this FOM is for."),
        };

        var checker = new FomMessageChecker(result.Document);
        List<string> problems =
        [
            .. result.Diagnostics.Where(diagnostic => diagnostic.Severity != DiagnosticSeverity.Info).Select(InWords),
            .. checker.ModelFindings.Select(finding => Sentence(finding.Message, finding.Code)),
        ];
        return new LoadedFom([.. files], version, checker, problems);
    }

    private static string Describe(IEnumerable<FomDiagnostic> diagnostics) =>
        string.Join('\n', diagnostics.Take(5).Select(InWords));

    /// <summary>A problem in a file, such as <c>The attribute is defined twice (rpr.xml, line 12, FOM1013).</c></summary>
    private static string InWords(FomDiagnostic diagnostic) => Sentence(
        diagnostic.Message, Path.GetFileName(diagnostic.SourceFile), diagnostic.Line is { } line ? $"line {line}" : null, diagnostic.Code);

    private static string Sentence(string message, params string?[] details) =>
        $"{FindingText.InBytes(message).TrimEnd('.')} ({string.Join(", ", details.Where(detail => !string.IsNullOrEmpty(detail)))}).";

    private static FomLoadException Unsupported(string reason) => new($"{reason} Choose an HLA 1.3 or HLA Evolved (IEEE 1516-2010) FOM.");
}
