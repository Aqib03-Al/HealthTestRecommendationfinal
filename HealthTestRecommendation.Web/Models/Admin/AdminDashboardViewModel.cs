namespace HealthTestRecommendation.Web.Models.Admin;

public class AdminDashboardViewModel
{
    public int TotalPatients { get; set; }
    public string TotalPatientsFormatted { get; set; } = "0";
    public string PatientTrendLabel { get; set; } = "";

    public int TotalTestsConducted { get; set; }
    public string TotalTestsFormatted { get; set; } = "0";
    public string TestsTrendLabel { get; set; } = "";

    public string SystemStatusText { get; set; } = "Online";
    public string SystemUptimeLabel { get; set; } = "";

    public int PendingRuleUpdates { get; set; }
    public string PendingRuleFormatted => PendingRuleUpdates < 10 ? PendingRuleUpdates.ToString("D2") : PendingRuleUpdates.ToString();
    public bool HasPendingInactiveRules { get; set; }

    public IReadOnlyList<string> WeekDayLabels { get; set; } = Array.Empty<string>();
    public IReadOnlyList<int> WeeklyScreenings { get; set; } = Array.Empty<int>();

    public IReadOnlyList<AdminTopTestRow> TopRecommendedTests { get; set; } = Array.Empty<AdminTopTestRow>();
    public bool HasTopTests { get; set; }

    public IReadOnlyList<AdminActivityRow> RecentActivity { get; set; } = Array.Empty<AdminActivityRow>();
    public bool HasActivityFeed { get; set; }

    public bool SearchAndFiltersComingSoon { get; set; } = true;
    public bool SystemTelemetryComingSoon { get; set; } = true;
    public bool WeeklyRangeFilterComingSoon { get; set; } = true;
}

public class AdminTopTestRow
{
    public string Name { get; set; } = "";
    public int Percent { get; set; }
    public int Count { get; set; }
}

public class AdminActivityRow
{
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Module { get; set; } = "";
    public string ModuleTagClass { get; set; } = "adm-tag-neutral";
    public string Timestamp { get; set; } = "";
    public string Status { get; set; } = "Success";
    public string StatusClass { get; set; } = "adm-status-success";
    public DateTime OccurredAtUtc { get; set; }
}
