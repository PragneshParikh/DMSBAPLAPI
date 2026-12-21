namespace DMS_BAPL_Data.Services.SupportTickets;

public static class SupportTicketCatalog
{
    public static readonly string[] Priorities = ["High", "Medium", "Low"];
    public static readonly string[] Statuses =
        ["Open", "Assigned", "In Progress", "Rejected", "Resolved", "Closed", "Reopened", "New", "Accepted"];
    public static readonly string[] Teams = ["DMS", "SALES", "SERVICES"];

    public static bool IsValidTeam(string? teamName) =>
        !string.IsNullOrWhiteSpace(teamName) &&
        Teams.Contains(teamName, StringComparer.OrdinalIgnoreCase);

    public static int GetHierarchyOrder(string department, string designation)
    {
        var name = NormalizeDesignation(designation);
        var order = NormalizeDepartment(department) switch
        {
            "DMS" or "SALES" => name switch
            {
                "COMMANDO" => 0,
                "TSM" => 1,
                "RSM" => 2,
                "ZSM" => 3,
                "VP" or "VICEPRESIDENT" or "NATIONALHEAD" => 4,
                _ => -1
            },
            "SERVICES" => name switch
            {
                "ENGINEER" => 0,
                "SRENGINEER" or "SENIORENGINEER" => 1,
                "TSM" => 2,
                "RSM" => 3,
                "ZSM" => 4,
                "VP" or "VICEPRESIDENT" or "NATIONALHEAD" => 5,
                _ => -1
            },
            _ => -1
        };
        return order;
    }

    public static string NormalizeDepartment(string? departmentName)
    {
        var normalized = new string((departmentName ?? string.Empty)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant)
            .ToArray());
        if (normalized.Contains("SALE", StringComparison.Ordinal))
            return "SALES";
        if (normalized.Contains("SERVICE", StringComparison.Ordinal))
            return "SERVICES";
        if (normalized.Contains("DMS", StringComparison.Ordinal) ||
            normalized.Contains("SPARE", StringComparison.Ordinal))
            return "DMS";
        return normalized;
    }

    public static bool IsValidPriority(string? priority) =>
        Priorities.Contains(priority, StringComparer.OrdinalIgnoreCase);

    public static bool IsValidStatus(string? status) =>
        Statuses.Contains(status, StringComparer.OrdinalIgnoreCase) ||
        string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase);

    public static string CanonicalPriority(string priority) =>
        Priorities.First(value => value.Equals(priority, StringComparison.OrdinalIgnoreCase));

    public static string CanonicalTeam(string teamName) =>
        Teams.First(value => value.Equals(teamName, StringComparison.OrdinalIgnoreCase));

    public static string CanonicalStatus(string status) =>
        string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
            ? "Completed"
            : Statuses.First(value => value.Equals(status, StringComparison.OrdinalIgnoreCase));

    private static string NormalizeDesignation(string designation) =>
        CanonicalHierarchyDesignation(
            new(designation.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()));

    private static string CanonicalHierarchyDesignation(string designation)
    {
        if (designation.Contains("NATIONALHEAD", StringComparison.Ordinal))
            return "NATIONALHEAD";
        if (designation.Contains("VICEPRESIDENT", StringComparison.Ordinal) ||
            designation.StartsWith("VP", StringComparison.Ordinal) ||
            designation.EndsWith("VP", StringComparison.Ordinal))
            return "VP";
        if (designation.Contains("ZSM", StringComparison.Ordinal) ||
            designation.Contains("ZONALSALESMANAGER", StringComparison.Ordinal) ||
            designation.Contains("ZONESALESMANAGER", StringComparison.Ordinal))
            return "ZSM";
        if (designation.Contains("RSM", StringComparison.Ordinal) ||
            designation.Contains("REGIONALSALESMANAGER", StringComparison.Ordinal))
            return "RSM";
        if (designation.Contains("TSM", StringComparison.Ordinal) ||
            designation.Contains("TERRITORYSALESMANAGER", StringComparison.Ordinal))
            return "TSM";
        if (designation.Contains("COMMANDO", StringComparison.Ordinal))
            return "COMMANDO";
        if (designation.Contains("SENIORENGINEER", StringComparison.Ordinal))
            return "SENIORENGINEER";
        if (designation.Contains("ENGINEER", StringComparison.Ordinal))
            return "ENGINEER";
        return designation;
    }
}
