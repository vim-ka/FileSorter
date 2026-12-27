using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using FileSorter.Localization;

namespace FileSorter.Localization;

/// <summary>
/// <c>{l:Loc Key}</c>: the UI text in the current language. Read when the XAML loads — windows are
/// recreated on a language switch (like a theme switch).
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) => Strings.Get(Key);
}

/// <summary>Display name of an enum value in the current language (rule fields, operators).</summary>
public sealed class EnumNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Enum e ? Strings.EnumName(e) : value?.ToString() ?? "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>"3 files" / "3 файла" for a count.</summary>
public sealed class FileCountConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int n ? Strings.Count(n, "Files") : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>"English" / "Русский" for a language code.</summary>
public sealed class LanguageNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string code ? Strings.Get($"Lang.{code}") : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>The method button's label ("By type", "А–Я") for an <see cref="Models.OrganizeMethod"/>.</summary>
public sealed class MethodNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Enum e ? Strings.Get($"Method.{e}") : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
