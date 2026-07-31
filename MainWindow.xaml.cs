using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FairShare.Models;
using FairShare.Services;

namespace FairShare;

public partial class MainWindow : Window
{
    // Currency and category choices shared by the expense forms.
    private static readonly string[] Currencies = ["ZAR", "USD", "EUR", "GBP", "AUD", "CAD", "JPY"];
    private static readonly string[] Categories = ["Food", "Transport", "Stay", "Activities", "Shopping", "Other"];

    private readonly List<ExpenseGroup> _groups = [];
    private ExpenseGroup _activeGroup = null!;
    private List<Person> _people => _activeGroup.People;
    private List<Expense> _expenses => _activeGroup.Expenses;
    private Budget _budget => _activeGroup.Budget;
    private readonly ExchangeRateService _rates = new(new HttpClient { Timeout = TimeSpan.FromSeconds(12) });
    private readonly PreferencesStore _preferencesStore = new();
    private readonly FairShareDatabase _database = new();
    private Expense? _editingExpense;
    private string _displayCurrency = "ZAR";
    private bool _isDark = true;
    private bool _syncingCurrency;

    public MainWindow()
    {
        // Load saved data before binding controls so the first screen is current.
        InitializeComponent();
        LoadPreferences();
        _database.Initialize();
        SeedData();
        ConfigureInputs();
        ShowPanel(DashboardPanel, "Overview", "Your group's money at a glance");
        RefreshAll();
        Closing += (_, _) =>
        {
            SavePreferences();
            SaveDatabase();
        };
    }

    private void LoadPreferences()
    {
        // Preferences control presentation only; holiday data comes from SQLite.
        var preferences = _preferencesStore.Load();
        _displayCurrency = Currencies.Contains(preferences.DisplayCurrency)
            ? preferences.DisplayCurrency
            : "ZAR";
        _isDark = preferences.UseDarkTheme;
        ApplyTheme();
    }

    private void SavePreferences() => _preferencesStore.Save(new UserPreferences
    {
        DisplayCurrency = _displayCurrency,
        BudgetLimit = _budget.Limit,
        UseDarkTheme = _isDark
    });

    private void SeedData()
    {
        // Create a blank first holiday only when the database has no saved groups.
        _groups.AddRange(_database.LoadGroups());
        if (_groups.Count == 0)
        {
            _activeGroup = new ExpenseGroup { Name = "My Holiday" };
            _activeGroup.Budget.Limit = _preferencesStore.Load().BudgetLimit;
            _groups.Add(_activeGroup);
            SaveDatabase();
        }
        else
        {
            _activeGroup = _groups[0];
        }
    }

    private void SaveDatabase() => _database.SaveGroups(_groups);

    private void ConfigureInputs()
    {
        // Configure fixed choices once, then bind controls for the active holiday.
        CategoryCombo.ItemsSource = Categories;
        CategoryCombo.SelectedIndex = 0;

        SidebarCurrencyCombo.ItemsSource = Currencies;
        SettingsCurrencyCombo.ItemsSource = Currencies;
        ExpenseCurrencyCombo.ItemsSource = Currencies;
        _syncingCurrency = true;
        SidebarCurrencyCombo.SelectedItem = _displayCurrency;
        SettingsCurrencyCombo.SelectedItem = _displayCurrency;
        ExpenseCurrencyCombo.SelectedItem = _displayCurrency;
        _syncingCurrency = false;

        BudgetAmountBox.Text = _budget.Limit.ToString("0.00", CultureInfo.InvariantCulture);
        GroupSelector.ItemsSource = _groups;
        GroupSelector.SelectedItem = _activeGroup;
        RebindGroupInputs();
    }

    private void RebindGroupInputs()
    {
        // Rebuild traveller-dependent controls whenever the active holiday changes.
        MemberCountText.Text = $"{_people.Count} traveller{(_people.Count == 1 ? string.Empty : "s")}";
        PaidByCombo.ItemsSource = null;
        PaidByCombo.ItemsSource = _people;
        PaidByCombo.SelectedIndex = _people.Count > 0 ? 0 : -1;
        SplitPeopleList.Items.Clear();
        foreach (var person in _people)
        {
            SplitPeopleList.Items.Add(new CheckBox
            {
                Content = person.Name, Tag = person, IsChecked = true,
                Margin = new Thickness(0, 4, 0, 4)
            });
        }
        BudgetAmountBox.Text = _budget.Limit.ToString("0.00", CultureInfo.InvariantCulture);
        TravellersTitle.Text = $"Travellers · {_activeGroup.Name}";
        RenderPeopleManagement();
    }

    private decimal ConvertToDisplay(decimal amount, string currency) =>
        _rates.Convert(amount, currency, _displayCurrency);

    private string Money(decimal amount) => _displayCurrency switch
    {
        "ZAR" => $"R{amount:N2}",
        "USD" => $"${amount:N2}",
        "EUR" => $"€{amount:N2}",
        "GBP" => $"£{amount:N2}",
        "JPY" => $"¥{amount:N0}",
        _ => $"{_displayCurrency} {amount:N2}"
    };

    private void RefreshAll()
    {
        // Recalculate every summary from the current in-memory holiday data.
        var balances = BalanceCalculator.Calculate(_people, _expenses, ConvertToDisplay);
        var settlements = SettlementCalculator.Calculate(balances);
        var categoryTotals = ExpenseAggregator.ByCategory(_expenses, ConvertToDisplay);
        var total = _expenses.Sum(expense => ConvertToDisplay(expense.Amount, expense.Currency));

        TotalSpentText.Text = Money(total);
        ExpenseCountText.Text = $"{_expenses.Count} expense{(_expenses.Count == 1 ? string.Empty : "s")}";
        var currentPerson = balances.FirstOrDefault();
        YourPositionCaption.Text = currentPerson is null
            ? "Add a traveller to begin"
            : $"Based on {currentPerson.Person.Name}'s share";
        YourBalanceText.Text = currentPerson?.Amount switch
        {
            > 0.01m => $"+{Money(currentPerson.Amount)}",
            < -0.01m => $"-{Money(Math.Abs(currentPerson.Amount))}",
            _ => "Settled"
        };
        YourBalanceText.Foreground = Brush(currentPerson is null || currentPerson.Amount >= 0 ? "AccentBrush" : "DangerBrush");

        var left = _budget.Limit - total;
        BudgetLeftText.Text = Money(left);
        BudgetProgress.Value = _budget.Limit <= 0 ? 0 : Math.Min(100, (double)(total / _budget.Limit * 100));
        BudgetProgress.Foreground = Brush(total > _budget.Limit ? "DangerBrush" : "AccentBrush");

        RenderExpenses();
        RenderBalances(balances, DashboardBalances, compact: true);
        RenderBalances(balances, BalanceList, compact: false);
        RenderSettlements(settlements);
        RenderChart(DashboardChart, categoryTotals);
        RenderChart(BudgetChart, categoryTotals);
        RenderBudget(total);
    }

    private void RenderExpenses()
    {
        // Both lists share the same row renderer to keep their content consistent.
        RecentExpensesList.Items.Clear();
        AllExpensesList.Items.Clear();
        ExpenseListSummary.Text = $"{_expenses.Count} entries · {Money(_expenses.Sum(e => ConvertToDisplay(e.Amount, e.Currency)))} total";

        foreach (var expense in _expenses.OrderByDescending(item => item.Date))
        {
            var row = ExpenseRow(expense);
            AllExpensesList.Items.Add(row);
        }

        foreach (var expense in _expenses.OrderByDescending(item => item.Date).Take(3))
        {
            RecentExpensesList.Items.Add(ExpenseRow(expense));
        }
    }

    private Border ExpenseRow(Expense expense)
    {
        // Expense rows are built in code so converted values update immediately.
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var detail = new StackPanel();
        detail.Children.Add(new TextBlock { Text = expense.Description, FontWeight = FontWeights.SemiBold });
        detail.Children.Add(new TextBlock
        {
            Text = $"{expense.PaidBy.Name} paid · {expense.Category} · {expense.Date:dd MMM}",
            Foreground = Brush("MutedTextBrush"), FontSize = 11
        });
        Grid.SetColumn(detail, 0);
        grid.Children.Add(detail);

        var amount = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        amount.Children.Add(new TextBlock
        {
            Text = Money(ConvertToDisplay(expense.Amount, expense.Currency)),
            FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right
        });
        if (expense.Currency != _displayCurrency)
        {
            amount.Children.Add(new TextBlock
            {
                Text = $"{expense.Currency} {expense.Amount:N2}",
                Foreground = Brush("MutedTextBrush"), FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right
            });
        }
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 6, 0, 0)
        };
        var editButton = new Button
        {
            Content = "Edit", Tag = expense, Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 0, 6, 0)
        };
        editButton.Click += EditExpense_Click;
        var deleteButton = new Button
        {
            Content = "Delete", Tag = expense, Padding = new Thickness(8, 3, 8, 3),
            Foreground = Brush("DangerBrush")
        };
        deleteButton.Click += DeleteExpense_Click;
        actions.Children.Add(editButton);
        actions.Children.Add(deleteButton);
        amount.Children.Add(actions);
        Grid.SetColumn(amount, 1);
        grid.Children.Add(amount);

        return new Border
        {
            Child = grid, BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 10, 0, 10)
        };
    }

    private void RenderBalances(IEnumerable<Balance> balances, ItemsControl target, bool compact)
    {
        // Green values receive money; oranage values still need to pay.
        target.Items.Clear();
        foreach (var balance in balances)
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock
            {
                Text = balance.Person.Name, FontWeight = compact ? FontWeights.Normal : FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            var value = new TextBlock
            {
                Text = balance.Amount switch
                {
                    > 0.01m => $"gets {Money(balance.Amount)}",
                    < -0.01m => $"owes {Money(Math.Abs(balance.Amount))}",
                    _ => "settled"
                },
                Foreground = Brush(balance.Amount >= 0 ? "AccentBrush" : "DangerBrush"),
                FontWeight = FontWeights.SemiBold
            };
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
            target.Items.Add(new Border
            {
                Child = grid, Background = Brush("SurfaceAltBrush"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 6)
            });
        }
    }

    private void RenderSettlements(IEnumerable<Settlement> settlements)
    {
        // Present each settlement as an explicit payer-to-recipient instruction.
        SettlementList.Items.Clear();
        var paymentList = settlements.ToList();
        if (paymentList.Count == 0)
        {
            SettlementList.Items.Add(new Border
            {
                Background = Brush("SurfaceAltBrush"), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14),
                Child = new TextBlock
                {
                    Text = _expenses.Count == 0
                        ? "No payments yet. Add expenses first."
                        : "Everyone is already settled.",
                    Foreground = Brush("MutedTextBrush"), TextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var settlement in paymentList)
        {
            var text = new TextBlock();
            text.Inlines.Add(new System.Windows.Documents.Run(settlement.From.Name) { Foreground = Brush("DangerBrush"), FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new System.Windows.Documents.Run("  PAYS  ") { Foreground = Brush("MutedTextBrush"), FontSize = 11 });
            text.Inlines.Add(new System.Windows.Documents.Run(settlement.To.Name) { Foreground = Brush("AccentBrush"), FontWeight = FontWeights.SemiBold });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(text);
            var value = new TextBlock { Text = Money(settlement.Amount), FontWeight = FontWeights.Bold };
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
            SettlementList.Items.Add(new Border
            {
                Child = grid, BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 8)
            });
        }
    }

    private void RenderChart(ItemsControl target, IReadOnlyDictionary<string, decimal> values)
    {
        // Scale every bar relative to the largest category total.
        target.Items.Clear();
        var max = values.Count == 0 ? 1m : Math.Max(1m, values.Values.Max());
        foreach (var item in values.OrderByDescending(item => item.Value))
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            var label = new Grid();
            label.ColumnDefinitions.Add(new ColumnDefinition());
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.Children.Add(new TextBlock { Text = item.Key });
            var amount = new TextBlock { Text = Money(item.Value), FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(amount, 1);
            label.Children.Add(amount);
            stack.Children.Add(label);
            stack.Children.Add(new Border
            {
                Height = 9, CornerRadius = new CornerRadius(5), Background = Brush("SurfaceAltBrush"),
                Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = new Border
                {
                    Width = Math.Max(8, 380 * (double)(item.Value / max)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = Brush("AccentDarkBrush"), CornerRadius = new CornerRadius(5)
                }
            });
            target.Items.Add(stack);
        }
    }

    private void RenderBudget(decimal total)
    {
        var percent = _budget.Limit <= 0 ? 0 : total / _budget.Limit * 100;
        BudgetUsedText.Text = $"{Money(total)} of {Money(_budget.Limit)}";
        BudgetMessageText.Text = total > _budget.Limit
            ? $"Over budget by {Money(total - _budget.Limit)}."
            : $"{percent:N0}% used · {Money(_budget.Limit - total)} remaining.";
        BudgetMessageText.Foreground = Brush(total > _budget.Limit ? "DangerBrush" : "AccentBrush");
    }

    private void AddExpense_Click(object sender, RoutedEventArgs e)
    {
        // The same form creates new expenses and saves edits to existing ones.
        ExpenseErrorText.Text = string.Empty;
        if (PaidByCombo.SelectedItem is not Person paidBy ||
            string.IsNullOrWhiteSpace(DescriptionBox.Text) ||
            !decimal.TryParse(AmountBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ||
            amount <= 0 ||
            ExpenseCurrencyCombo.SelectedItem is not string currency)
        {
            ExpenseErrorText.Text = "Enter a description and a valid amount greater than zero.";
            return;
        }

        var sharedBy = SplitPeopleList.Items
            .OfType<CheckBox>()
            .Where(checkBox => checkBox.IsChecked == true)
            .Select(checkBox => (Person)checkBox.Tag)
            .ToList();
        if (sharedBy.Count == 0)
        {
            ExpenseErrorText.Text = "Choose at least one person to share this expense.";
            return;
        }

        var savedExpense = new Expense
        {
            Id = _editingExpense?.Id ?? Guid.NewGuid(),
            PaidBy = paidBy,
            Description = DescriptionBox.Text.Trim(),
            Category = CategoryCombo.Text.Trim() is { Length: > 0 } category ? category : "Other",
            Amount = amount,
            Currency = currency,
            SharedBy = sharedBy
        };
        var wasEditing = _editingExpense is not null;
        if (_editingExpense is not null)
        {
            _expenses.Remove(_editingExpense);
        }
        _expenses.Add(savedExpense);

        ResetExpenseEditor();
        SaveDatabase();
        RefreshAll();
        ShowPanel(DashboardPanel, "Overview",
            wasEditing ? "Expense updated — balances recalculated" : "Expense added — your totals are up to date");
    }

    private void EditExpense_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Expense expense }) return;
        _editingExpense = expense;
        PaidByCombo.SelectedItem = expense.PaidBy;
        DescriptionBox.Text = expense.Description;
        CategoryCombo.SelectedItem = Categories.Contains(expense.Category) ? expense.Category : "Other";
        AmountBox.Text = expense.Amount.ToString("0.00", CultureInfo.InvariantCulture);
        ExpenseCurrencyCombo.SelectedItem = expense.Currency;
        foreach (var checkBox in SplitPeopleList.Items.OfType<CheckBox>())
        {
            checkBox.IsChecked = expense.SharedBy.Contains((Person)checkBox.Tag);
        }
        SaveExpenseButton.Content = "Save changes";
        CancelEditExpenseButton.Visibility = Visibility.Visible;
        ShowPanel(ExpensesPanel, "Edit expense", $"Editing {expense.Description}");
    }

    private void DeleteExpense_Click(object sender, RoutedEventArgs e)
    {
        // Require confirmation because deleting changes every balance and chart.
        if (sender is not Button { Tag: Expense expense }) return;
        var result = MessageBox.Show(
            $"Delete “{expense.Description}” for {Money(ConvertToDisplay(expense.Amount, expense.Currency))}?",
            "Delete expense",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        _expenses.Remove(expense);
        if (_editingExpense == expense) ResetExpenseEditor();
        SaveDatabase();
        RefreshAll();
        PageSubtitle.Text = "Expense deleted — balances recalculated";
    }

    private void CancelEditExpense_Click(object sender, RoutedEventArgs e) => ResetExpenseEditor();

    private void ResetExpenseEditor()
    {
        _editingExpense = null;
        DescriptionBox.Clear();
        AmountBox.Clear();
        PaidByCombo.SelectedIndex = _people.Count > 0 ? 0 : -1;
        CategoryCombo.SelectedIndex = 0;
        ExpenseCurrencyCombo.SelectedItem = _displayCurrency;
        foreach (var checkBox in SplitPeopleList.Items.OfType<CheckBox>())
        {
            checkBox.IsChecked = true;
        }
        SaveExpenseButton.Content = "Add expense";
        CancelEditExpenseButton.Visibility = Visibility.Collapsed;
    }

    private void SaveBudget_Click(object sender, RoutedEventArgs e)
    {
        if (decimal.TryParse(BudgetAmountBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount > 0)
        {
            _budget.Limit = amount;
            SavePreferences();
            SaveDatabase();
            RefreshAll();
            PageSubtitle.Text = $"Budget saved in {_displayCurrency}";
        }
        else
        {
            BudgetMessageText.Text = "Enter a valid budget greater than zero.";
            BudgetMessageText.Foreground = Brush("DangerBrush");
        }
    }

    private void CreateGroup_Click(object sender, RoutedEventArgs e)
    {
        GroupErrorText.Text = string.Empty;
        var name = NewGroupNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            GroupErrorText.Text = "Enter a holiday name.";
            return;
        }
        if (_groups.Any(group => group.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            GroupErrorText.Text = "A holiday with this name already exists.";
            return;
        }

        var group = new ExpenseGroup { Name = name };
        _groups.Add(group);
        SaveDatabase();
        GroupSelector.Items.Refresh();
        GroupSelector.SelectedItem = group;
        NewGroupNameBox.Clear();
    }

    private void DeleteGroup_Click(object sender, RoutedEventArgs e)
    {
        GroupErrorText.Text = string.Empty;
        if (_groups.Count == 1)
        {
            GroupErrorText.Text = "Keep at least one holiday. Create another before deleting this one.";
            return;
        }

        var deletedName = _activeGroup.Name;
        _groups.Remove(_activeGroup);
        GroupSelector.Items.Refresh();
        GroupSelector.SelectedItem = _groups[0];
        SaveDatabase();
        GroupErrorText.Text = $"{deletedName} was deleted.";
        GroupErrorText.Foreground = Brush("MutedTextBrush");
    }

    private void AddPerson_Click(object sender, RoutedEventArgs e)
    {
        GroupErrorText.Text = string.Empty;
        var name = NewPersonNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        if (_people.Any(person => person.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            GroupErrorText.Text = "That traveller is already in this holiday.";
            return;
        }

        _people.Add(new Person { Name = name });
        SaveDatabase();
        NewPersonNameBox.Clear();
        RebindGroupInputs();
        RefreshAll();
    }

    private void RenderPeopleManagement()
    {
        PeopleManagementList.Items.Clear();
        foreach (var person in _people)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock
            {
                Text = person.Name, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.SemiBold
            });
            var remove = new Button
            {
                Content = "Remove", Tag = person, Padding = new Thickness(10, 5, 10, 5),
                Foreground = Brush("DangerBrush")
            };
            remove.Click += RemovePerson_Click;
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            PeopleManagementList.Items.Add(new Border
            {
                Child = row, Background = Brush("SurfaceAltBrush"),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            });
        }
    }

    private void RemovePerson_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Person person }) return;
        if (_expenses.Any(expense => expense.PaidBy == person || expense.SharedBy.Contains(person)))
        {
            GroupErrorText.Text = $"{person.Name} cannot be removed because they are part of an expense.";
            GroupErrorText.Foreground = Brush("DangerBrush");
            return;
        }

        _people.Remove(person);
        SaveDatabase();
        RebindGroupInputs();
        RefreshAll();
    }

    private void GroupSelector_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (GroupSelector.SelectedItem is not ExpenseGroup group || group == _activeGroup) return;
        _activeGroup = group;
        GroupErrorText.Text = string.Empty;
        RebindGroupInputs();
        ResetExpenseEditor();
        RefreshAll();
        ShowPanel(DashboardPanel, group.Name, "Holiday spending, balances and budget");
    }

    private async void RefreshRates_Click(object sender, RoutedEventArgs e)
    {
        RefreshRatesButton.IsEnabled = false;
        SettingsStatusText.Text = "Contacting ExchangeRate-API…";
        var key = ApiConfiguration.ExchangeRateApiKey;
        var result = await _rates.RefreshAsync(_displayCurrency, key);
        SettingsStatusText.Text = result.Message;
        SettingsStatusText.Foreground = Brush(result.Success ? "AccentBrush" : "WarningBrush");
        RateStatusText.Text = result.Success ? "Live rates" : "Offline rates";
        RefreshRatesButton.IsEnabled = true;
        RefreshAll();
    }

    private void DisplayCurrency_Changed(object sender, SelectionChangedEventArgs e)
    {
        // Convert budgets as well as expenses so their real-world value is preserved.
        if (_syncingCurrency || sender is not ComboBox combo || combo.SelectedItem is not string currency) return;
        var previousCurrency = _displayCurrency;
        foreach (var group in _groups)
        {
            group.Budget.Limit = _rates.Convert(group.Budget.Limit, previousCurrency, currency);
        }
        _displayCurrency = currency;
        _syncingCurrency = true;
        SidebarCurrencyCombo.SelectedItem = currency;
        SettingsCurrencyCombo.SelectedItem = currency;
        _syncingCurrency = false;
        BudgetAmountBox.Text = _budget.Limit.ToString("0.00", CultureInfo.InvariantCulture);
        SavePreferences();
        SaveDatabase();
        RefreshAll();
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _isDark = !_isDark;
        ApplyTheme();
        RebindGroupInputs();
        RefreshAll();
        SavePreferences();
    }

    private void ApplyTheme()
    {
        // Dynamic resources update XAML controls without recreating the window.
        SetBrush("WindowBrush", _isDark ? "#D9E5ED" : "#EAF3F8");
        SetBrush("SurfaceBrush", _isDark ? "#15212C" : "#F4F8FB");
        SetBrush("SurfaceAltBrush", _isDark ? "#213343" : "#DCEAF2");
        SetBrush("TextBrush", _isDark ? "#F4F7FB" : "#17202A");
        SetBrush("CanvasTextBrush", "#17324A");
        SetBrush("CanvasMutedTextBrush", "#536B7C");
        SetBrush("MutedTextBrush", _isDark ? "#AFC3D3" : "#536B7C");
        SetBrush("BorderBrush", _isDark ? "#344B5E" : "#BDD1DE");
        SetBrush("AccentBrush", _isDark ? "#74C9EA" : "#278DB8");
        SetBrush("AccentDarkBrush", _isDark ? "#2E91B8" : "#19759C");
        ThemeButton.Content = _isDark ? "☀  Switch to light" : "☾  Switch to dark";
    }

    private void ShowPanel(Grid panel, string title, string subtitle)
    {
        // Only one main content panel is visible at a time.
        foreach (var candidate in new[] { DashboardPanel, ExpensesPanel, BalancesPanel, BudgetPanel, SettingsPanel, GroupsPanel })
            candidate.Visibility = candidate == panel ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;
    }

    private void ShowDashboard_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(DashboardPanel, "Overview", "Your group's money at a glance");
    private void ShowExpenses_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(ExpensesPanel, "Expenses", "Record costs in any supported currency");
    private void ShowBalances_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(BalancesPanel, "Balances and settle", "See who owes what and finish with fewer payments");
    private void ShowBudget_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(BudgetPanel, "Budget", "Stay on top of the group's spending");
    private void ShowSettings_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(SettingsPanel, "Settings", "Currency, live rates and appearance");
    private void ShowGroups_Click(object sender, RoutedEventArgs e) =>
        ShowPanel(GroupsPanel, "Holidays and travellers", "Create a trip and add the people who are actually going");
    private void QuickAddExpense_Click(object sender, RoutedEventArgs e) => ShowExpenses_Click(sender, e);

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    private static void SetBrush(string key, string color) =>
        Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
}
