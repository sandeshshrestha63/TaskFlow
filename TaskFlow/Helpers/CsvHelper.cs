using System.Globalization;

namespace TaskFlow.Helpers
{
    public static class CsvHelper
    {
        // One CSV cell: always quoted, quotes doubled. A value starting with = + - @ (or tab/CR) gets a leading
        // apostrophe so Excel shows it as text instead of running it as a formula (CSV injection).
        public static string Cell(object? value)
        {
            string text = value switch
            {
                null => string.Empty,
                DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty
            };
            if (text.Length > 0 && "=+-@\t\r".Contains(text[0]))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        public static string Row(params object?[] values) => string.Join(",", values.Select(Cell));
    }
}
