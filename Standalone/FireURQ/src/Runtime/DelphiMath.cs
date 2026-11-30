global using static FireURQ.Runtime.DelphiMath;

using System.Globalization;

namespace FireURQ.Runtime;

internal static class DelphiMath
{
    public const double Pi = Math.PI;

    public static double Sin(double value) => Math.Sin(value);
    public static double Cos(double value) => Math.Cos(value);
    public static double Tan(double value) => Math.Tan(value);
    public static double ArcSin(double value) => Math.Asin(value);
    public static double ArcCos(double value) => Math.Acos(value);
    public static double ArcTan(double value) => Math.Atan(value);
    public static double Sqrt(double value) => Math.Sqrt(value);
    public static double Power(double value, double exponent) => Math.Pow(value, exponent);

    private static NumberFormatInfo FloatFormat()
    {
        var format = (NumberFormatInfo)CultureInfo.CurrentCulture.NumberFormat.Clone();
        format.NumberDecimalSeparator = DelphiText.DecimalSeparator.ToString();
        return format;
    }

    public static double StrToFloat(string text) =>
        double.Parse(text, NumberStyles.Float, FloatFormat());

    public static string FloatToStr(double value) =>
        value.ToString("G15", FloatFormat());

    public static double Now => DateTime.Now.ToOADate();

    public static double EncodeDateTime(int year, int month, int day, int hour,
        int minute, int second, int millisecond) =>
        new DateTime(year, month, day, hour, minute, second, millisecond).ToOADate();
}
