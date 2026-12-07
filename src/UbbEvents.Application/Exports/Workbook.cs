namespace UbbEvents.Application.Exports;

public enum CellKind
{
    Empty = 0,
    Text = 1,
    Number = 2,
    Date = 3,
    DateTime = 4,
}

public sealed record Cell(CellKind Kind, string? Text = null, decimal? Number = null, DateTime? Moment = null)
{
    public static readonly Cell Empty = new(CellKind.Empty);

    public static Cell Of(string? text) => string.IsNullOrEmpty(text) ? Empty : new(CellKind.Text, Text: text);

    public static Cell Of(decimal? number) => number is null ? Empty : new(CellKind.Number, Number: number);

    public static Cell Of(DateOnly? date) => date is { } day ? new(CellKind.Date, Moment: day.ToDateTime(TimeOnly.MinValue)) : Empty;

    public static Cell Of(DateTimeOffset? moment, TimeZoneInfo zone) =>
        moment is { } at ? new(CellKind.DateTime, Moment: TimeZoneInfo.ConvertTime(at, zone).DateTime) : Empty;
}

public sealed record Column(string Header, double Width);

public sealed record Sheet(string Name, IReadOnlyList<Column> Columns, IReadOnlyList<IReadOnlyList<Cell>> Rows);

public sealed record Workbook(IReadOnlyList<Sheet> Sheets);

public interface IWorkbookWriter
{
    void Write(Workbook workbook, Stream output);
}