using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Myria.Wpf.Services;

namespace Myria.Wpf.View.Converters
{
    /// <summary>Skill id -> its painted icon (null when it has none).</summary>
    public class SkillIconConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            GameArt.SkillIcon(value as string);

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>Skill id -> Visible when it has an icon; with ConverterParameter "fallback", Visible when it
    /// has none (for the old glyph).</summary>
    public class SkillIconVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            bool has = GameArt.SkillIcon(value as string) is not null;
            if (parameter as string == "fallback") has = !has;
            return has ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
