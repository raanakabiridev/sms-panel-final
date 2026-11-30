using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SmsPanel.Application;
using SmsPanel.Domain;
using SmsPanel.Persistence;
using System.IO.Compression;

namespace SmsPanel.Infrastructure;

public sealed class SpreadsheetService(PanelDb db) : ISpreadsheetService,IPlanValidation
{
    public async Task<SpreadsheetInfo> Upload(long departmentId,string name,Stream content,Actor actor,CancellationToken ct)
    {
        PanelRepository.DemandWrite(actor,departmentId);
        if (!await db.Departments.AnyAsync(x => x.Id == departmentId,ct) || name.Length > 200 ||
            !name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase) || !content.CanSeek || content.Length is <= 0 or > 8_000_000)
            throw new PanelException("InvalidSpreadsheet");
        using var memory = new MemoryStream();
        await content.CopyToAsync(memory,ct);
        var bytes = memory.ToArray();
        using var book = Open(bytes);
        var sheets = book.Worksheets.Select(x => new SheetInfo(x.Name,Columns(x))).ToArray();
        var spreadsheet = new Spreadsheet { DepartmentId = departmentId, Name = Path.GetFileName(name), Content = bytes };
        db.Add(spreadsheet);
        await db.SaveChangesAsync(ct);
        return new(spreadsheet.Id,spreadsheet.Name,sheets);
    }

    public async Task ValidateSpreadsheet(long spreadsheetId,long departmentId,SheetMap[] sheets,CancellationToken ct)
    {
        var file = await Load(spreadsheetId,departmentId,ct);
        using var book = Open(file);
        if (sheets.Any(x => x is null || string.IsNullOrWhiteSpace(x.Sheet) || string.IsNullOrWhiteSpace(x.PhoneColumn) ||
            string.IsNullOrWhiteSpace(x.TextColumn)) || sheets.Select(x => x.Sheet).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sheets.Length)
            throw new PanelException("InvalidSpreadsheet");
        foreach (var sheet in sheets)
        {
            using var rows = ReadSheet(book,sheet).GetEnumerator();
            if (!rows.MoveNext()) throw new PanelException("InvalidSpreadsheet");
        }
    }

    public async Task<byte[]> Load(long id,long departmentId,CancellationToken ct) =>
        await db.Spreadsheets.Where(x => x.Id == id && x.DepartmentId == departmentId).Select(x => x.Content).SingleOrDefaultAsync(ct)
        ?? throw new PanelException("InvalidSpreadsheet");

    public static XLWorkbook Open(byte[] contents)
    {
        try
        {
            using var stream = new MemoryStream(contents);
            using (var zip = new ZipArchive(stream,ZipArchiveMode.Read,true))
                if (zip.Entries.Count > 500 || zip.Entries.Sum(x => x.Length) > 48_000_000)
                    throw new PanelException("InvalidSpreadsheet");
            stream.Position = 0;
            return new XLWorkbook(stream);
        }
        catch (Exception e) when (e is not PanelException and not OutOfMemoryException)
        {
            throw new PanelException("InvalidSpreadsheet");
        }
    }

    private static string[] Columns(IXLWorksheet sheet) => sheet.Row(1).CellsUsed().Take(100).Select(x => x.GetString().Trim())
        .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static IEnumerable<(string Key,string Phone,string Text)> ReadSheet(XLWorkbook book,SheetMap map)
    {
        if (!book.Worksheets.TryGetWorksheet(map.Sheet,out var sheet)) throw new PanelException("InvalidSpreadsheet");
        var headers = sheet.Row(1).CellsUsed().Take(100).ToArray();
        var phone = headers.FirstOrDefault(x => x.GetString().Trim().Equals(map.PhoneColumn,StringComparison.OrdinalIgnoreCase));
        var text = headers.FirstOrDefault(x => x.GetString().Trim().Equals(map.TextColumn,StringComparison.OrdinalIgnoreCase));
        if (phone is null || text is null || phone.Address.ColumnNumber == text.Address.ColumnNumber)
            throw new PanelException("InvalidSpreadsheet");
        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            var number = row.Cell(phone.Address.ColumnNumber).GetString().Trim();
            if (number.Length == 10 && number.StartsWith('9')) number = "0" + number;
            yield return ($"{sheet.Name}:{row.RowNumber()}",number,row.Cell(text.Address.ColumnNumber).GetString());
        }
    }
}
