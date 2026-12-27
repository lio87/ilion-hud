using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// Reading Windows Error Reporting. The one rule that matters: the module named is where the
/// fault was recorded, and nothing here turns that into a claim about the cause.
/// </summary>
public class CrashReportTests
{
    private const string AppCrash =
        "Version=1\r\n" +
        "EventType=APPCRASH\r\n" +
        "EventTime=133800000000000000\r\n" +
        "Consent=1\r\n" +
        "Sig[0].Name=Application Name\r\n" +
        "Sig[0].Value=Game.exe\r\n" +
        "Sig[1].Name=Application Version\r\n" +
        "Sig[1].Value=1.0.0.1\r\n" +
        "Sig[2].Name=Application Timestamp\r\n" +
        "Sig[2].Value=6553f100\r\n" +
        "Sig[3].Name=Fault Module Name\r\n" +
        "Sig[3].Value=dxgi.dll\r\n" +
        "Sig[4].Name=Fault Module Version\r\n" +
        "Sig[4].Value=1.7.0.0\r\n" +
        "AppPath=C:\\Games\\Game\\Game.exe\r\n";

    [Fact]
    public void It_reads_the_application_and_the_faulting_module()
    {
        var report = CrashReports.Parse(AppCrash, new DateTime(2026, 12, 27, 18, 0, 0), "x.wer");

        Assert.NotNull(report);
        Assert.Equal("Game.exe", report!.App);
        Assert.Equal("dxgi.dll", report.Module);
        Assert.Equal("1.7.0.0", report.ModuleVersion);
    }

    [Fact]
    public void The_summary_says_where_the_fault_was_and_not_what_caused_it()
    {
        var report = CrashReports.Parse(AppCrash, new DateTime(2026, 12, 27, 18, 0, 0), "x.wer")!;
        var text = CrashReports.Describe(report);

        Assert.Contains("Windows recorded the fault in dxgi.dll", text);
        Assert.DoesNotContain("caused", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_hang_is_not_reported_as_a_crash()
    {
        var hang = AppCrash.Replace("EventType=APPCRASH", "EventType=AppHang");
        Assert.Null(CrashReports.Parse(hang, DateTime.Now, "x.wer"));
    }

    [Fact]
    public void A_report_with_no_application_is_ignored()
    {
        Assert.Null(CrashReports.Parse("Version=1\r\nEventType=APPCRASH\r\n", DateTime.Now, "x.wer"));
    }

    [Fact]
    public void A_report_without_a_module_still_reports_the_crash()
    {
        var noModule = AppCrash
            .Replace("Sig[3].Value=dxgi.dll", "Sig[3].Value=")
            .Replace("Sig[4].Value=1.7.0.0", "Sig[4].Value=");

        var report = CrashReports.Parse(noModule, new DateTime(2026, 12, 27, 18, 0, 0), "x.wer");

        Assert.NotNull(report);
        Assert.Equal("unknown module", report!.Module);
    }
}
