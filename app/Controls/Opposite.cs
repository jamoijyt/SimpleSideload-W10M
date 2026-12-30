using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Data;

namespace Sideload.Controls
{
    public sealed class Opposite : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, string language) { return (Visibility)value == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; }
        public object ConvertBack(object value, Type type, object parameter, string language) { throw new NotSupportedException(); }
    }
}
