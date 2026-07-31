using FairShare.Models;

namespace FairShare.Services;

// Groups converted expense totals by category for the budget charts.
public static class ExpenseAggregator
{
    public static IReadOnlyDictionary<string, decimal> ByCategory(
        IEnumerable<Expense> expenses,
        Func<decimal, string, decimal> convert) =>
        expenses
            .GroupBy(expense => expense.Category)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(expense => convert(expense.Amount, expense.Currency)));
}
