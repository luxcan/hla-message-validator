using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using HlaMessageValidator.App.Infrastructure;
using HlaMessageValidator.Core.Configuration;

namespace HlaMessageValidator.App.ViewModels;

/// <summary>The Settings screen. Every change is saved at once.</summary>
public sealed class SettingsViewModel : ObservableObject {
    private const string CopyLink = "Copy link";
    private static readonly Assembly s_app = typeof(SettingsViewModel).Assembly;

    private readonly Action<Func<AppConfig, AppConfig>> _change;
    private readonly DispatcherTimer _copyConfirmation = new() { Interval = TimeSpan.FromSeconds(2) };
    private AppTheme _theme;
    private string _messageLimit;
    private string _limitProblem = "";
    private string _copyLinkLabel = CopyLink;
    private string _updatesProblem = "";

    public SettingsViewModel(AppConfig config, Action<Func<AppConfig, AppConfig>> change) {
        ArgumentNullException.ThrowIfNull(config);

        _change = change;
        _theme = config.Theme;
        _messageLimit = config.MessageLimit.ToString("N0", CultureInfo.InvariantCulture);
        ThemeCommand = new RelayCommand<AppTheme>(theme => Theme = theme);
        OpenReleasesCommand = new RelayCommand(OpenReleases);
        CopyReleasesLinkCommand = new RelayCommand(CopyReleasesLink);
        _copyConfirmation.Tick += (_, _) => {
            _copyConfirmation.Stop();
            CopyLinkLabel = CopyLink;
        };
    }

    public RelayCommand<AppTheme> ThemeCommand { get; }

    public RelayCommand OpenReleasesCommand { get; }

    public RelayCommand CopyReleasesLinkCommand { get; }

    public AppTheme Theme {
        get => _theme;
        private set {
            if (SetProperty(ref _theme, value)) {
                ThemeManager.Apply(value);
                _change(config => config with { Theme = value });
            }
        }
    }

    public string MessageLimit {
        get => _messageLimit;
        set {
            if (!SetProperty(ref _messageLimit, value)) {
                return;
            }

            bool isValid = int.TryParse(value, NumberStyles.AllowThousands | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int limit)
                && limit is >= AppConfig.LowestMessageLimit and <= AppConfig.HighestMessageLimit;
            LimitProblem = isValid ? "" : $"Enter a number from {AppConfig.LowestMessageLimit} to {AppConfig.HighestMessageLimit.ToString("N0", CultureInfo.InvariantCulture)}.";
            if (isValid) {
                _change(config => config with { MessageLimit = limit });
            }
        }
    }

    public string LimitProblem {
        get => _limitProblem;
        private set => SetProperty(ref _limitProblem, value);
    }

    public string ProductName => s_app.GetCustomAttribute<AssemblyProductAttribute>()!.Product;

    public string Description => s_app.GetCustomAttribute<AssemblyDescriptionAttribute>()!.Description;

    /// <summary>Which build this is: its version, the day it was built and the commit it came from.</summary>
    public string VersionLine {
        get {
            // The SDK adds "+" and the commit to the version when it builds from a repository.
            string[] version = s_app.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+');
            string built = s_app.GetCustomAttributes<AssemblyMetadataAttribute>().First(data => data.Key == "BuildDate").Value!;
            string commit = version.Length > 1 ? $"  ·  commit {version[1][..Math.Min(7, version[1].Length)]}" : "";
            return $"Version {version[0]}  ·  built {built}{commit}";
        }
    }

    /// <summary>The page a new version appears on.</summary>
    public string ReleasesUrl => "https://github.com/luxcan/hla-message-validator/releases";

    /// <summary>What the copy button says. It confirms a copy for a moment.</summary>
    public string CopyLinkLabel {
        get => _copyLinkLabel;
        private set => SetProperty(ref _copyLinkLabel, value);
    }

    public string UpdatesProblem {
        get => _updatesProblem;
        private set => SetProperty(ref _updatesProblem, value);
    }

    private void OpenReleases() {
        UpdatesProblem = "";
        try {
            Process.Start(new ProcessStartInfo(ReleasesUrl) { UseShellExecute = true })?.Dispose();
        } catch (Win32Exception ex) {
            UpdatesProblem = $"The page can't be opened: {ex.Message}";
        }
    }

    private void CopyReleasesLink() {
        UpdatesProblem = "";
        try {
            Clipboard.SetText(ReleasesUrl);
            CopyLinkLabel = "Copied";
            _copyConfirmation.Stop();
            _copyConfirmation.Start();
        } catch (COMException) {
            UpdatesProblem = "Another program is using the clipboard. Try again.";
        }
    }
}
