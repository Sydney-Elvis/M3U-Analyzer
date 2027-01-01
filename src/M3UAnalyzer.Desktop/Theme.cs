using Microsoft.Maui.Controls.Shapes;

namespace M3UAnalyzer.Desktop;

/// <summary>
/// The few looks shared by the pages: bordered panels, shaded headings and every other row shaded.
/// The colours are see-through grey, so they work in light and dark mode and let a selection show.
/// </summary>
internal static class Theme
{
    private static readonly Color Line = Color.FromArgb("#55808080");
    private static readonly Color Panel = Color.FromArgb("#0C808080");

    public static ResourceDictionary Create()
    {
        var card = new Style(typeof(Border));
        card.Setters.Add(new Setter { Property = Border.StrokeProperty, Value = new SolidColorBrush(Line) });
        card.Setters.Add(new Setter { Property = Border.StrokeThicknessProperty, Value = 1d });
        card.Setters.Add(new Setter { Property = Border.StrokeShapeProperty, Value = new RoundRectangle { CornerRadius = 8 } });
        card.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Panel });
        card.Setters.Add(new Setter { Property = Border.PaddingProperty, Value = new Thickness(10) });

        var header = new Style(typeof(Grid));
        header.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Color.FromArgb("#30808080") });
        header.Setters.Add(new Setter { Property = Layout.PaddingProperty, Value = new Thickness(8, 6) });

        var title = new Style(typeof(Label));
        title.Setters.Add(new Setter { Property = Label.FontSizeProperty, Value = 16d });
        title.Setters.Add(new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold });

        // A button that looks like text, for numbers and steps that can be opened. It stays reachable with the keyboard.
        var link = new Style(typeof(Button));
        link.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Transparent });
        link.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = Color.FromArgb("#2F80ED") });
        link.Setters.Add(new Setter { Property = Button.BorderWidthProperty, Value = 0d });
        link.Setters.Add(new Setter { Property = Button.PaddingProperty, Value = new Thickness(0) });
        link.Setters.Add(new Setter { Property = VisualElement.MinimumHeightRequestProperty, Value = 20d });
        link.Setters.Add(new Setter { Property = View.HorizontalOptionsProperty, Value = LayoutOptions.Start });

        return new ResourceDictionary
        {
            { "Link", link },
            { "Card", card },
            { "HeaderRow", header },
            { "Title", title },
            { "Shade", new ShadeConverter() },
            { "StarIfUsed", new StarIfUsedConverter() },
        };
    }

    private sealed class ShadeConverter : IValueConverter
    {
        private static readonly Color Shaded = Color.FromArgb("#18808080");

        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is true ? Shaded : Colors.Transparent;

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>A column without a source takes no room.</summary>
    private sealed class StarIfUsedConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is true ? GridLength.Star : new GridLength(0);

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
