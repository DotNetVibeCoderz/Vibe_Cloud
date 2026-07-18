using System.ComponentModel;
using System.Data;
using Microsoft.SemanticKernel;

namespace BlazorCloud.AI.Plugins;

public class UtilityPlugin
{
    [KernelFunction("current_datetime")]
    [Description("Get the current date and time, including day of week and timezone.")]
    public string CurrentDateTime() =>
        $"{DateTime.Now:dddd, dd MMMM yyyy HH:mm:ss} (server local, UTC{TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).Hours:+#;-#;+0}) | UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}";

    [KernelFunction("calculate")]
    [Description("Evaluate a math expression, e.g. '2*(3+4)/5' or '4800*24*30'. Supports + - * / % and parentheses.")]
    public string Calculate([Description("The arithmetic expression to evaluate")] string expression)
    {
        try
        {
            var result = new DataTable().Compute(expression, null);
            return $"{expression} = {result}";
        }
        catch (Exception ex)
        {
            return $"Cannot evaluate '{expression}': {ex.Message}";
        }
    }

    [KernelFunction("days_between")]
    [Description("Number of days between two dates (yyyy-MM-dd).")]
    public string DaysBetween(string fromDate, string toDate)
    {
        if (!DateTime.TryParse(fromDate, out var f) || !DateTime.TryParse(toDate, out var t))
            return "Format tanggal tidak valid, gunakan yyyy-MM-dd.";
        return $"{(t - f).TotalDays:F0} hari antara {f:yyyy-MM-dd} dan {t:yyyy-MM-dd}";
    }

    [KernelFunction("add_days")]
    [Description("Add (or subtract with negative) days to a date and return the resulting date.")]
    public string AddDays(string date, int days)
    {
        if (!DateTime.TryParse(date, out var d)) return "Format tanggal tidak valid, gunakan yyyy-MM-dd.";
        return d.AddDays(days).ToString("dddd, yyyy-MM-dd");
    }

    [KernelFunction("format_currency")]
    [Description("Format a number as Indonesian Rupiah currency.")]
    public string FormatCurrency(double amount) => $"Rp {amount:N0}";
}
