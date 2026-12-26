using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace HlaMessageValidator.App.Views;

/// <summary>Shows a path as its file name.</summary>
public sealed class FileNameConverter : IValueConverter {
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Path.GetFileName(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
