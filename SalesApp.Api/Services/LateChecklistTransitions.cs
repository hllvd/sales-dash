namespace SalesApp.Services
{
    public enum LateCycleAction
    {
        None,
        Open,
        UpdateLevel,
        CloseRecovered,
        CloseLost
    }

    /// <summary>Pure rules that translate a contract status transition into a late-cycle action.</summary>
    public static class LateChecklistTransitions
    {
        public static bool IsLate(string? status) =>
            status is "Late1" or "Late2" or "Late3";

        private static bool IsLost(string? status) =>
            status is "Defaulted" or "Desistente";

        public static LateCycleAction Decide(string? fromStatus, string? toStatus, bool hasOpenItem)
        {
            if (fromStatus == toStatus && hasOpenItem == IsLate(toStatus))
                return LateCycleAction.None;

            if (IsLate(toStatus))
                return hasOpenItem ? LateCycleAction.UpdateLevel : LateCycleAction.Open;

            if (!hasOpenItem)
                return LateCycleAction.None;

            if (toStatus == "Active")
                return LateCycleAction.CloseRecovered;

            return IsLost(toStatus) ? LateCycleAction.CloseLost : LateCycleAction.None;
        }
    }
}
