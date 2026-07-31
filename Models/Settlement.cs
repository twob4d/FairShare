namespace FairShare.Models;

// Describes one payment needed to settle the group's balances.
public sealed record Settlement(Person From, Person To, decimal Amount);
