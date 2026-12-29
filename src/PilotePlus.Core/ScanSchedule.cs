using System.Xml.Linq;

namespace PilotePlus.Core;

/// <summary>Décrit l'analyse planifiée sous la forme attendue par le Planificateur de tâches Windows.</summary>
public static class ScanSchedule
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static readonly string[] Months =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <param name="frequency">daily, weekly ou monthly</param>
    public static string ToXml(string frequency, DayOfWeek day, int hour, string exePath, string userId)
    {
        XElement E(string name, params object[] content) => new(Ns + name, content);
        var schedule = frequency switch
        {
            "daily" => E("ScheduleByDay", E("DaysInterval", 1)),
            "weekly" => E("ScheduleByWeek", E("DaysOfWeek", E(day.ToString())), E("WeeksInterval", 1)),
            "monthly" => E("ScheduleByMonth", E("DaysOfMonth", E("Day", 1)), E("Months", Months.Select(m => (object)E(m)).ToArray())),
            _ => throw new ArgumentOutOfRangeException(nameof(frequency)),
        };
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)hour, 23u, nameof(hour));
        return new XDocument(E("Task", new XAttribute("version", "1.2"),
            E("Triggers", E("CalendarTrigger", E("StartBoundary", $"2026-01-01T{hour:00}:00:00"), E("Enabled", true), schedule)),
            E("Principals", E("Principal", new XAttribute("id", "Author"),
                E("UserId", userId), E("LogonType", "InteractiveToken"), E("RunLevel", "HighestAvailable"))),
            E("Settings",
                E("MultipleInstancesPolicy", "IgnoreNew"), E("DisallowStartIfOnBatteries", true), E("StopIfGoingOnBatteries", false),
                E("StartWhenAvailable", true), E("ExecutionTimeLimit", "PT1H")),
            E("Actions", new XAttribute("Context", "Author"), E("Exec", E("Command", exePath), E("Arguments", "--scheduled"))))).ToString();
    }
}
