using FairShare.Models;

namespace FairShare.Services;

// Calculates how much each traveller should receive or pay after all expenses.
public static class BalanceCalculator
{
    public static IReadOnlyList<Balance> Calculate(
        IEnumerable<Person> people,
        IEnumerable<Expense> expenses,
        Func<decimal, string, decimal> convert)
    {
        var balances = people.ToDictionary(person => person, person => new Balance(person, 0m));

        foreach (var expense in expenses)
        {
            if (expense.SharedBy.Count == 0)
            {
                continue;
            }

            // Convert first so every balance uses the selected display currency.
            var converted = convert(expense.Amount, expense.Currency);
            balances[expense.PaidBy] += converted;
            var share = converted / expense.SharedBy.Count;

            foreach (var person in expense.SharedBy)
            {
                balances[person] -= share;
            }
        }

        return balances
            .Select(item => item.Value with { Amount = decimal.Round(item.Value.Amount, 2) })
            .OrderByDescending(balance => balance.Amount)
            .ToList();
    }
}
