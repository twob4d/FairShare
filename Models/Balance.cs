namespace FairShare.Models;

// A positive amount is owed to the person; a negative amount is owed by them.
public sealed record Balance(Person Person, decimal Amount);
