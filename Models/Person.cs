namespace FairShare.Models;

public sealed class Person
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }

    public override string ToString() => Name;
}
