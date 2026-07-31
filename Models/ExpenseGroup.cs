namespace FairShare.Models;

// Keeps the travellers, expenses, and budget for one holiday together.
public sealed class ExpenseGroup
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public List<Person> People { get; } = [];
    public List<Expense> Expenses { get; } = [];
    public Budget Budget { get; } = new();

    public override string ToString() => Name;
}
