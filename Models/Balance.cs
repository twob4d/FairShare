namespace FairShare.Models;

// A positive amount is owed to the person; a negative amount is owed by them.
public sealed record Balance(Person Person, decimal Amount)
{
    // Add money to the same person's balance without changing its owner.
    public static Balance operator +(Balance balance, decimal amount) =>
        balance with { Amount = balance.Amount + amount };

    // Subtract a shared cost from the same person's balance.
    public static Balance operator -(Balance balance, decimal amount) =>
        balance with { Amount = balance.Amount - amount };
}
