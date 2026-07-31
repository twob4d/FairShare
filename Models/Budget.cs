namespace FairShare.Models;

public sealed class Budget
{
    public decimal Limit { get; set; } = 5000m;
    public string Period { get; set; } = "This month";
}

