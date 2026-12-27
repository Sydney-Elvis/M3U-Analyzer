using System.Globalization;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Desktop.Pages;

/// <summary>Shows content types and qualities as people say them; an unknown quality stays blank.</summary>
public sealed class CatalogValueConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ContentType type => BrowseViewModel.TypeName(type),
        VideoQuality.Unknown => string.Empty,
        _ => value?.ToString() ?? string.Empty,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
