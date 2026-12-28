using System.Text.RegularExpressions;

namespace NoteValut.Application.Common;

public static class SafeRegex
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);

    public static Regex Create(string pattern, RegexOptions options = RegexOptions.CultureInvariant) =>
        new(pattern, options, Timeout);

    public static string Replace(string input, string pattern, string replacement, RegexOptions options = RegexOptions.CultureInvariant)
    {
        try
        {
            return Regex.Replace(input, pattern, replacement, options, Timeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return input;
        }
    }

    public static string Replace(string input, Regex regex, string replacement)
    {
        try
        {
            return regex.Replace(input, replacement);
        }
        catch (RegexMatchTimeoutException)
        {
            return input;
        }
    }
}
