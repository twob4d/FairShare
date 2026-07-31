namespace FairShare.Models;

public sealed class Expense
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Person PaidBy { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public DateTime Date { get; init; } = DateTime.Today;
    public required IReadOnlyList<Person> SharedBy { get; init; }
}
