namespace FoodManagementProject.Services
{
    // shared by the admin and moderator dashboards, in order for them to be displayed the same way
    public static class DashboardHelper
    {
        // an item waiting longer than this counts as stale
        public const int StaleDays = 7; // can be changed

        // an item waiting at least this long is highlighted as needing attention
        public const int AttentionDays = 3; // can be changed

        // the hint under a "waiting" card (how long the oldest item has waited, coloured by urgency)
        public static (string Hint, string Status) WaitingHint(IReadOnlyCollection<DateTime> dates, DateTime now)
        {
            if (dates.Count == 0)
            {
                return ("All caught up", "ok"); // reuses the fridge expiry colors (ok/soon/expired) as urgency looks accross the app
            }

            var stale = dates.Count(d => (now - d).TotalDays > StaleDays);
            if (stale > 0)
            {
                return ($"{stale} waiting more than {StaleDays} days", "expired");
            }

            var oldest = (int)(now - dates.Min()).TotalDays;
            var oldestText = oldest == 0 ? "less than a day" : $"{oldest} {(oldest == 1 ? "day" : "days")}";
            return ($"Oldest: {oldestText}", oldest >= AttentionDays ? "soon" : "ok");
        }

    }
}
