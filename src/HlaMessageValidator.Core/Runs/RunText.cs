using System.Globalization;

namespace HlaMessageValidator.Core.Runs;

/// <summary>Dates and lengths of runs, in the app's words.</summary>
public static class RunText {
    /// <summary><c>Today, 16:39</c>, <c>18 Dec, 10:12</c>, or with the year when it isn't this year's.</summary>
    public static string Date(DateTime local, DateTime now) {
        string format = local.Date == now.Date ? "'Today', HH:mm" : local.Year == now.Year ? "d MMM, HH:mm" : "d MMM yyyy, HH:mm";
        return local.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary><c>45 s</c>, <c>12 min</c> or <c>1 h 04 min</c>.</summary>
    public static string Length(TimeSpan length) =>
        length < TimeSpan.FromMinutes(1) ? $"{Math.Max((int)length.TotalSeconds, 0)} s"
        : length < TimeSpan.FromHours(1) ? $"{(int)length.TotalMinutes} min"
        : $"{(int)length.TotalHours} h {length.Minutes:00} min";
}
