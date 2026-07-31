namespace FairShare.Models;

// Preferences that are retained between application sessions.
public sealed class UserPreferences
{
    public string DisplayCurrency { get; set; } = "ZAR";
    public decimal BudgetLimit { get; set; } = 5000m;
    public bool UseDarkTheme { get; set; } = true;
}
