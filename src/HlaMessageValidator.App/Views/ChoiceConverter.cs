using System.Globalization;
using System.Windows.Data;

namespace HlaMessageValidator.App.Views;

/// <summary>One of two texts for a yes or no.</summary>
public sealed class ChoiceConverter : IValueConverter {
    public string WhenTrue { get; set; } = "";

    public string WhenFalse { get; set; } = "";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? WhenTrue : WhenFalse;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
