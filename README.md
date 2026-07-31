# Fair Share

Fair Share is a WPF desktop application for tracking shared holiday expenses. It
allows a group of travellers to record purchases made in different currencies,
split each purchase between selected people, see who is owed money and generate
a short list of payments that settles the group.

## The problem

Shared trips often involve one person paying for accommodation, another paying
for transport, and others covering food or activities. These purchases may use
different currencies, which makes it difficult to determine each person's fair
share. Fair Share solves this by converting expenses into one selected display
currency, calculating every traveller's balance and clearly showing who must
pay whom.

## Registered theme and data source

 **Theme:** Holiday and travel expense management.
 **Exchange-rate source:** [ExchangeRate-API](https://www.exchangerate-api.com/).
 **API endpoint:** `https://v6.exchangerate-api.com/v6/{API_KEY}/latest/{BASE_CURRENCY}`.
 **Base/display currency:** Selected by the user in the application.

The live-rate request is implemented in
[`Services/ExchangeRateService.cs`, line 39](Services/ExchangeRateService.cs#L39),
and is called by [`MainWindow.xaml.cs`, lines 617–618](MainWindow.xaml.cs#L617).
When the service cannot be reached, the application remains usable with clearly
labelled offline demonstration rates.

## Main functionality

- Create and delete separate holiday groups.
- Add and remove travellers.
- Add, edit, and delete shared expenses.
- Select exactly which travellers share an expense.
- Record expenses in ZAR, USD, EUR, GBP, AUD, CAD or JPY.
- Convert totals, balances, settlements, and budgets into a selected currency.
- Calculate how much each traveller owes or should receive.
- Produce a concise payer-to-recipient settlement plan.
- Save holiday data locally in SQLite.
- Switch between light and dark appearance modes.

## Personal feature: holiday budgeting

The personal feature is a currency-aware holiday budget. A user can set a
budget for each holiday and see:

- the total amount used;
- the amount remaining or exceeded;
- the percentage of the budget consumed; and
- a bar chart showing spending by category.

Category totals are generated in
[`Services/ExpenseAggregator.cs`, lines 8–15](Services/ExpenseAggregator.cs#L8).
The chart and budget summary are rendered in
[`MainWindow.xaml.cs`, lines 336–375](MainWindow.xaml.cs#L336), while budget
changes are validated and saved at
[`MainWindow.xaml.cs`, lines 480–494](MainWindow.xaml.cs#L480).
When the display currency changes, the budget is converted and persisted at
[`MainWindow.xaml.cs`, lines 633–642](MainWindow.xaml.cs#L633).

## Generics

Generics provide type-safe collections and reusable calculation methods. The
main examples are:

- `List<Person>` and `List<Expense>` in
  [`Models/ExpenseGroup.cs`, lines 8–9](Models/ExpenseGroup.cs#L8).
- `IReadOnlyList<Person>` for an expense's participants in
  [`Models/Expense.cs`, line 13](Models/Expense.cs#L13).
- `IEnumerable<Person>`, `IEnumerable<Expense>`, and
  `IReadOnlyList<Balance>` in
  [`Services/BalanceCalculator.cs`, lines 8–13](Services/BalanceCalculator.cs#L8).
- `Dictionary<string, decimal>` for currency rates in
  [`Services/ExchangeRateService.cs`, lines 11–22](Services/ExchangeRateService.cs#L11).
- `Dictionary<Guid, Person>` for rebuilding related database records in
  [`Services/FairShareDatabase.cs`, lines 138–150](Services/FairShareDatabase.cs#L138).

These generic types prevent, for example, an object that is not a `Person` from
being added to a holiday's traveller list.

## Operator overloading

The `Balance` record overloads the `+` and `-` operators in
[`Models/Balance.cs`, lines 7–12](Models/Balance.cs#L7). Adding an amount credits
the same traveller, while subtracting an amount applies that traveller's share
without losing the associated `Person`.

The overloads are used during balance calculation in
[`Services/BalanceCalculator.cs`, lines 24 and 29](Services/BalanceCalculator.cs#L24):

```csharp
balances[expense.PaidBy] += converted;
balances[person] -= share;
```

This keeps the money-engine code concise while returning a new immutable
`Balance` value from each operation.

## Screenshots

### Dark-mode overview

![Fair Share overview in dark mode](docs/screenshots/overview-dark.png)

### Balances and settlement plan

![Fair Share balances and settlement instructions](docs/screenshots/settlements-dark.png)

### Light-mode overview

![Fair Share overview in light mode](docs/screenshots/overview-light.png)

## Local storage

Fair Share stores holidays, travellers, budgets, expenses, and split
participants in a SQLite database created at:

```text
%LOCALAPPDATA%\FairShare\fairshare.db
```

The database schema and transactional save operation are implemented in
[`Services/FairShareDatabase.cs`](Services/FairShareDatabase.cs).

## Running the project

1. Open `FairShare.sln` in Visual Studio 2022.
2. Restore NuGet packages.
3. Add the ExchangeRate-API key to `Services/ApiConfiguration.cs`.
4. Build and run the `FairShare` project.

The project targets `.NET 9` for Windows and uses the
`Microsoft.Data.Sqlite` package.
