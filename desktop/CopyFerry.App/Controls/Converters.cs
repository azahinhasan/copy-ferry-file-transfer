using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CopyFerry.App.Controls;

public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) => (value is true) != Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Collapses null, "" and empty lists.</summary>
public sealed class EmptyToCollapsed : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is null or "" || value is ICollection { Count: 0 } ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class BoolToDouble : IValueConverter
{
    public double True { get; set; }
    public double False { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? True : False;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
