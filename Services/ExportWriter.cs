using System.IO.Compression;
using System.Security;
using System.Text;

namespace ISKOTrack.Services;

// Turns an ExportTable into a CSV or an Excel (.xlsx) file. No extra packages are needed.
public static class ExportWriter
{
    public const string CsvType = "text/csv; charset=utf-8";
    public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] ToCsv(ExportTable table)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", table.Headers.Select(Csv)));

        foreach (var row in table.Rows)
        {
            csv.AppendLine(string.Join(",", row.Select(Csv)));
        }

        // The byte order mark lets Excel open the file as UTF-8.
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public static byte[] ToXlsx(ExportTable table, string sheetName = "Applications")
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");

            Add(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");

            Add(zip, "xl/workbook.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Escape(sheetName)}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

            Add(zip, "xl/_rels/workbook.xml.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");

            // Style 1 is bold, used for the header row.
            Add(zip, "xl/styles.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs></styleSheet>""");

            var sheet = new StringBuilder();
            sheet.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
            AppendRow(sheet, 1, table.Headers, style: 1);

            for (var i = 0; i < table.Rows.Count; i++)
            {
                AppendRow(sheet, i + 2, table.Rows[i], style: 0);
            }

            sheet.Append("</sheetData></worksheet>");
            Add(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return memory.ToArray();
    }

    // Quotes a value for CSV. A leading = + - @ is neutralised so Excel does not run it as a formula.
    public static string Csv(string? value)
    {
        value ??= string.Empty;

        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static void AppendRow(StringBuilder sheet, int rowNumber, IEnumerable<string> values, int style)
    {
        sheet.Append("<row r=\"").Append(rowNumber).Append("\">");
        var column = 0;

        foreach (var value in values)
        {
            var text = value ?? string.Empty;

            // Text cells are written as plain text, so a value starting with = is never a formula.
            sheet.Append("<c r=\"").Append(ColumnName(column++)).Append(rowNumber)
                .Append("\" t=\"inlineStr\"").Append(style == 1 ? " s=\"1\"" : "")
                .Append("><is><t xml:space=\"preserve\">").Append(Escape(text)).Append("</t></is></c>");
        }

        sheet.Append("</row>");
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;

        for (var n = index; n >= 0; n = n / 26 - 1)
        {
            name = (char)('A' + n % 26) + name;
        }

        return name;
    }

    private static string Escape(string value)
    {
        // Control characters are not allowed in XML.
        var clean = new string(value.Where(c => c == '\t' || c == '\n' || c == '\r' || c >= ' ').ToArray());
        return SecurityElement.Escape(clean) ?? string.Empty;
    }

    private static void Add(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path);
        using var stream = entry.Open();
        var bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}
