namespace NoteValut.Admin.Desk;

public static class AdminFormat
{
    public static string Bytes(long value)
    {
        if (value < 1024)
        {
            return value + " B";
        }

        if (value < 1024 * 1024)
        {
            return (value / 1024d).ToString("0.0") + " KB";
        }

        return (value / (1024d * 1024d)).ToString("0.00") + " MB";
    }
}
