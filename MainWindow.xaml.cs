using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace ServiceDeskWpf;

internal record Ticket(int Id, string Item, string Owner, DateTime Due, string Status);

internal record ReadResult(List<Ticket> Tickets, List<string> Warnings);

internal static class TestData
{
    public static List<Ticket> Create(DateTime today) =>
    [
        new Ticket(101, "Растение А", "Агроном А", today.AddDays(-2), "Открыта"),
        new Ticket(102, "Растение Б", "Агроном Б", today.AddDays(-1), "Завершена")
    ];

    public static int CountOverdue(IEnumerable<Ticket> tickets, DateTime today) =>
        tickets.Count(t => t.Status != "Завершена" && t.Due.Date < today.Date);
}

internal static class CsvStore
{
    private const string Header = "Id;Item;Owner;Due;Status";

    public static ReadResult Read(string path)
    {
        var rows = new List<Ticket>();
        var warnings = new List<string>();
        var lines = File.ReadAllLines(path, Encoding.UTF8);

        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i];

            if (string.IsNullOrWhiteSpace(line))
                continue;

            var cells = line.Split(';');

            if (cells.Length != 5)
            {
                warnings.Add($"Строка {i + 1}: ожидается пять полей");
                continue;
            }

            if (!int.TryParse(cells[0], out int id))
            {
                warnings.Add($"Строка {i + 1}: неверный Id");
                continue;
            }

            if (!DateTime.TryParseExact(
                cells[3],
                "dd.MM.yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime due))
            {
                warnings.Add($"Строка {i + 1}: неверная дата");
                continue;
            }

            rows.Add(new Ticket(
                id,
                cells[1],
                cells[2],
                due,
                cells[4]));
        }

        return new ReadResult(rows, warnings);
    }

    public static void Write(string path, IEnumerable<Ticket> tickets)
    {
        var lines = new List<string> { Header };

        foreach (var t in tickets)
        {
            if (new[] { t.Item, t.Owner, t.Status }
                .Any(value => value.Contains(';') ||
                              value.Contains('\n') ||
                              value.Contains('\r')))
            {
                throw new InvalidDataException(
                    "В поле нельзя использовать разделитель или перевод строки");
            }

            lines.Add(
                $"{t.Id};{t.Item};{t.Owner};{t.Due.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)};{t.Status}");
        }

        File.WriteAllLines(path, lines, Encoding.UTF8);
    }

    public static int CountOverdue(IEnumerable<Ticket> tickets, DateTime today) =>
        tickets.Count(t => t.Status != "Завершена" && t.Due.Date < today.Date);
}

internal static class OperatorView
{
    public static List<Ticket> Select(IEnumerable<Ticket> rows, DateTime today) =>
        rows.Where(t => t.Status == "Открыта" && t.Due.Date < today.Date)
            .OrderByDescending(t => t.Due)
            .ThenBy(t => t.Id)
            .ToList();
}

public partial class MainWindow : Window
{
    private List<Ticket> tickets = new();

    private DateTime CheckDate => ControlDate.SelectedDate!.Value.Date;

    public MainWindow(string? demoPath = null, DateTime? checkDate = null)
    {
        InitializeComponent();

        ControlDate.SelectedDate = checkDate ?? new DateTime(2026, 10, 1);

        if (demoPath != null)
            Loaded += (_, _) =>
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                    new Action(() => LoadCsv(demoPath)));
    }

    private void ControlDate_Changed(
        object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ControlDate.SelectedDate is null)
            ControlDate.SelectedDate = new DateTime(2026, 10, 1);
    }

    private void LoadTestData_Click(object sender, RoutedEventArgs e) =>
        LoadTestData();

    private void LoadTestData()
    {
        tickets = TestData.Create(CheckDate);
        TicketsGrid.ItemsSource = tickets.ToList();
        StatusText.Text = $"Тестовых записей: {tickets.Count}";
    }

    private void OpenCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "CSV (*.csv)|*.csv"
        };

        if (dialog.ShowDialog() == true)
            LoadCsv(dialog.FileName);
    }

    private void LoadCsv(string path)
    {
        try
        {
            var result = FlexibleHeader.IsChecked == true
                ? HeaderExchange.Read(path)
                : CsvStore.Read(path);

            tickets = result.Tickets;
            TicketsGrid.ItemsSource = tickets.ToList();

            StatusText.Text =
                $"Загружено: {tickets.Count}; пропущено: {result.Warnings.Count}";

            if (result.Warnings.Count > 0)
                MessageBox.Show(
                    string.Join(Environment.NewLine, result.Warnings),
                    "Предупреждения импорта");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка импорта");
        }
    }

    private void SaveCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = "export.csv"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            CsvStore.Write(dialog.FileName, tickets);
            StatusText.Text = "Файл сохранён";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка экспорта");
        }
    }

    private void CountOverdue_Click(object sender, RoutedEventArgs e) =>
        StatusText.Text =
            $"Просрочено: {CsvStore.CountOverdue(tickets, CheckDate)}";

    private void SelectForOperator_Click(object sender, RoutedEventArgs e)
    {
        var selected = OperatorView.Select(tickets, CheckDate);
        TicketsGrid.ItemsSource = selected;
        StatusText.Text = $"Для оператора: {selected.Count}; всего: {tickets.Count}";
    }

    private void ShowCompleted_Click(object sender, RoutedEventArgs e)
    {
        var completed = tickets
            .Where(t => t.Status == "Завершена")
            .ToList();

        TicketsGrid.ItemsSource = completed;
        StatusText.Text = $"Завершённые: {completed.Count}; всего: {tickets.Count}";
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e)
    {
        TicketsGrid.ItemsSource = tickets.ToList();
        StatusText.Text = $"Все записи: {tickets.Count}";
    }
}