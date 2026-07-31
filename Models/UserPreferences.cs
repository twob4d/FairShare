namespace FairShare.Models;

public sealed class UserPreferences
{
    public string DisplayCurrency { get; set; } = "ZAR";
    public decimal BudgetLimit { get; set; } = 5000m;
    public bool UseDarkTheme { get; set; } = true;
}

