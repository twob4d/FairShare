using FairShare.Models;

namespace FairShare.Services;

public static class BalanceCalculator
{
    public static IReadOnlyList<Balance> Calculate(
        IEnumerable<Person> people,
        IEnumerable<Expense> expenses,
        Func<decimal, string, decimal> convert)
    {
        var balances = people.ToDictionary(person => person, _ => 0m);

        foreach (var expense in expenses)
        {
            if (expense.SharedBy.Count == 0)
            {
                continue;
            }

            var converted = convert(expense.Amount, expense.Currency);
            balances[expense.PaidBy] += converted;
            var share = converted / expense.SharedBy.Count;

            foreach (var person in expense.SharedBy)
            {
                balances[person] -= share;
            }
        }

        return balances
            .Select(item => new Balance(item.Key, decimal.Round(item.Value, 2)))
            .OrderByDescending(balance => balance.Amount)
            .ToList();
    }
}

