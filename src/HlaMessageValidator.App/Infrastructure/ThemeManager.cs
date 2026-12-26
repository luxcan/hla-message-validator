using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using HlaMessageValidator.Core.Configuration;
using Microsoft.Win32;

namespace HlaMessageValidator.App.Infrastructure;

/// <summary>Swaps the app's colours while it runs. Every view uses DynamicResource, so it repaints at once.</summary>
public static class ThemeManager {
    private const int UseImmersiveDarkMode = 20;
    private static AppTheme s_theme;
    private static bool s_isDark;

    /// <summary>Starts following Windows, for <see cref="AppTheme.MatchWindows"/>. Call once.</summary>
    public static void Initialize() =>
        SystemEvents.UserPreferenceChanged += (_, e) => {
            if (e.Category == UserPreferenceCategory.General) {
                Application.Current?.Dispatcher.BeginInvoke(() => Apply(s_theme));
            }
        };

    /// <summary>Applies <paramref name="theme"/> to the app and its open windows.</summary>
    public static void Apply(AppTheme theme) {
        s_theme = theme;
        s_isDark = theme == AppTheme.Dark || (theme == AppTheme.MatchWindows && IsWindowsDark());

        // App.xaml merges the colours first and the control styles second.
        Application.Current.Resources.MergedDictionaries[0] =
            new ResourceDictionary { Source = new Uri($"/Themes/Precision.{(s_isDark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
        foreach (Window window in Application.Current.Windows) {
            ApplyTitleBar(window);
        }
    }

    /// <summary>Gives <paramref name="window"/> a title bar in the current theme. Does nothing until it has a handle.</summary>
    public static void ApplyTitleBar(Window window) {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero) {
            int enabled = s_isDark ? 1 : 0;

            // Only a colour: a Windows version without the attribute returns an error and keeps its own title bar.
            _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref enabled, sizeof(int));
        }
    }

    private static bool IsWindowsDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
