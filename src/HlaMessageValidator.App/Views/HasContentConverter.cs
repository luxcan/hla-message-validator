using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace HlaMessageValidator.App.Views;

/// <summary>
/// Visible for something, Collapsed for nothing: null, false, 0, an empty text or an empty list. The parameter
/// <c>Not</c> turns it round.
/// </summary>
public sealed class HasContentConverter : IValueConverter {
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
        bool hasContent = value switch {
            null => false,
            bool flag => flag,
            int count => count > 0,
            string text => text.Length > 0,
            ICollection list => list.Count > 0,
            _ => true,
        };
        return hasContent != (parameter as string == "Not") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
