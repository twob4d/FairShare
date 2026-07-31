using FairShare.Models;

namespace FairShare.Services;

public static class SettlementCalculator
{
    public static IReadOnlyList<Settlement> Calculate(IEnumerable<Balance> balances)
    {
        var creditors = balances
            .Where(balance => balance.Amount > 0.01m)
            .Select(balance => (balance.Person, Amount: balance.Amount))
            .OrderByDescending(item => item.Amount)
            .ToList();
        var debtors = balances
            .Where(balance => balance.Amount < -0.01m)
            .Select(balance => (balance.Person, Amount: -balance.Amount))
            .OrderByDescending(item => item.Amount)
            .ToList();

        var settlements = new List<Settlement>();
        var creditorIndex = 0;
        var debtorIndex = 0;

        while (creditorIndex < creditors.Count && debtorIndex < debtors.Count)
        {
            var creditor = creditors[creditorIndex];
            var debtor = debtors[debtorIndex];
            var amount = Math.Min(creditor.Amount, debtor.Amount);
            settlements.Add(new Settlement(debtor.Person, creditor.Person, decimal.Round(amount, 2)));

            creditors[creditorIndex] = (creditor.Person, creditor.Amount - amount);
            debtors[debtorIndex] = (debtor.Person, debtor.Amount - amount);

            if (creditors[creditorIndex].Item2 <= 0.01m) creditorIndex++;
            if (debtors[debtorIndex].Item2 <= 0.01m) debtorIndex++;
        }

        return settlements;
    }
}

