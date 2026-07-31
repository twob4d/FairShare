using System.Globalization;
using System.IO;
using FairShare.Models;
using Microsoft.Data.Sqlite;

namespace FairShare.Services;

// Provides SQLite persistence for holidays, travellers, expenses, and shares.
public sealed class FairShareDatabase
{
    private readonly string _connectionString;

    public FairShareDatabase(string? databasePath = null)
    {
        var folder = databasePath is null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FairShare")
            : Path.GetDirectoryName(databasePath)!;
        Directory.CreateDirectory(folder);
        _connectionString = $"Data Source={databasePath ?? Path.Combine(folder, "fairshare.db")};Pooling=False";
    }

    public void Initialize()
    {
        // CREATE IF NOT EXISTS makes startup safe for new and returning users.
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Groups (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                BudgetLimit TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS People (
                Id TEXT PRIMARY KEY,
                GroupId TEXT NOT NULL,
                Name TEXT NOT NULL,
                FOREIGN KEY (GroupId) REFERENCES Groups(Id) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS Expenses (
                Id TEXT PRIMARY KEY,
                GroupId TEXT NOT NULL,
                PaidById TEXT NOT NULL,
                Description TEXT NOT NULL,
                Category TEXT NOT NULL,
                Amount TEXT NOT NULL,
                Currency TEXT NOT NULL,
                Date TEXT NOT NULL,
                FOREIGN KEY (GroupId) REFERENCES Groups(Id) ON DELETE CASCADE,
                FOREIGN KEY (PaidById) REFERENCES People(Id)
            );
            CREATE TABLE IF NOT EXISTS ExpenseShares (
                ExpenseId TEXT NOT NULL,
                PersonId TEXT NOT NULL,
                PRIMARY KEY (ExpenseId, PersonId),
                FOREIGN KEY (ExpenseId) REFERENCES Expenses(Id) ON DELETE CASCADE,
                FOREIGN KEY (PersonId) REFERENCES People(Id)
            );
            """;
        command.ExecuteNonQuery();
    }

    public List<ExpenseGroup> LoadGroups()
    {
        // Rebuild complete holiday objects from their related database tables.
        using var connection = Open();
        var groups = new List<ExpenseGroup>();

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Name, BudgetLimit FROM Groups ORDER BY rowid;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var group = new ExpenseGroup
                {
                    Id = Guid.Parse(reader.GetString(0)),
                    Name = reader.GetString(1)
                };
                group.Budget.Limit = decimal.Parse(reader.GetString(2), CultureInfo.InvariantCulture);
                groups.Add(group);
            }
        }

        foreach (var group in groups)
        {
            var peopleById = LoadPeople(connection, group);
            LoadExpenses(connection, group, peopleById);
        }

        return groups;
    }

    public void SaveGroups(IEnumerable<ExpenseGroup> groups)
    {
        // A transaction prevents partially saved groups if any insert fails.
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM ExpenseShares; DELETE FROM Expenses; DELETE FROM People; DELETE FROM Groups;");

        foreach (var group in groups)
        {
            Execute(connection, transaction,
                "INSERT INTO Groups (Id, Name, BudgetLimit) VALUES ($id, $name, $budget);",
                ("$id", group.Id), ("$name", group.Name), ("$budget", DecimalText(group.Budget.Limit)));

            foreach (var person in group.People)
            {
                Execute(connection, transaction,
                    "INSERT INTO People (Id, GroupId, Name) VALUES ($id, $groupId, $name);",
                    ("$id", person.Id), ("$groupId", group.Id), ("$name", person.Name));
            }

            foreach (var expense in group.Expenses)
            {
                Execute(connection, transaction, """
                    INSERT INTO Expenses
                        (Id, GroupId, PaidById, Description, Category, Amount, Currency, Date)
                    VALUES
                        ($id, $groupId, $paidById, $description, $category, $amount, $currency, $date);
                    """,
                    ("$id", expense.Id), ("$groupId", group.Id), ("$paidById", expense.PaidBy.Id),
                    ("$description", expense.Description), ("$category", expense.Category),
                    ("$amount", DecimalText(expense.Amount)), ("$currency", expense.Currency),
                    ("$date", expense.Date.ToString("O", CultureInfo.InvariantCulture)));

                foreach (var person in expense.SharedBy)
                {
                    Execute(connection, transaction,
                        "INSERT INTO ExpenseShares (ExpenseId, PersonId) VALUES ($expenseId, $personId);",
                        ("$expenseId", expense.Id), ("$personId", person.Id));
                }
            }
        }

        transaction.Commit();
    }

    private static Dictionary<Guid, Person> LoadPeople(SqliteConnection connection, ExpenseGroup group)
    {
        // The lookup reconnects expenses and shares to the same Person objects.
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name FROM People WHERE GroupId = $groupId ORDER BY rowid;";
        command.Parameters.AddWithValue("$groupId", group.Id.ToString());
        using var reader = command.ExecuteReader();
        var people = new Dictionary<Guid, Person>();
        while (reader.Read())
        {
            var person = new Person { Id = Guid.Parse(reader.GetString(0)), Name = reader.GetString(1) };
            group.People.Add(person);
            people[person.Id] = person;
        }
        return people;
    }

    private static void LoadExpenses(
        SqliteConnection connection,
        ExpenseGroup group,
        IReadOnlyDictionary<Guid, Person> people)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PaidById, Description, Category, Amount, Currency, Date
            FROM Expenses WHERE GroupId = $groupId ORDER BY Date;
            """;
        command.Parameters.AddWithValue("$groupId", group.Id.ToString());
        using var reader = command.ExecuteReader();
        var rows = new List<(Guid Id, Guid PaidById, string Description, string Category, decimal Amount, string Currency, DateTime Date)>();
        while (reader.Read())
        {
            rows.Add((
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                decimal.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
                reader.GetString(5),
                DateTime.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
        }
        reader.Close();

        foreach (var row in rows)
        {
            using var sharesCommand = connection.CreateCommand();
            sharesCommand.CommandText = "SELECT PersonId FROM ExpenseShares WHERE ExpenseId = $expenseId;";
            sharesCommand.Parameters.AddWithValue("$expenseId", row.Id.ToString());
            using var sharesReader = sharesCommand.ExecuteReader();
            var shares = new List<Person>();
            while (sharesReader.Read())
            {
                shares.Add(people[Guid.Parse(sharesReader.GetString(0))]);
            }
            group.Expenses.Add(new Expense
            {
                Id = row.Id,
                PaidBy = people[row.PaidById],
                Description = row.Description,
                Category = row.Category,
                Amount = row.Amount,
                Currency = row.Currency,
                Date = row.Date,
                SharedBy = shares
            });
        }
    }

    private SqliteConnection Open()
    {
        // Foreign-key enforcement must be enabled for every SQLite connection.
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON;";
        command.ExecuteNonQuery();
        return connection;
    }

    private static void Execute(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value.ToString()!);
        }
        command.ExecuteNonQuery();
    }

    private static string DecimalText(decimal value) =>
        value.ToString(CultureInfo.InvariantCulture);
}
