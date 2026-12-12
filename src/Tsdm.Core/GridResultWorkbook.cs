using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Tsdm.Core;

/// <summary>Writes a single-sheet SpreadsheetML package without buffering its rows or building a shared string table.</summary>
internal static partial class GridResultWorkbook
{
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const int MaximumRows = 1_048_576;
    private const int MaximumColumns = 16_384;
    private const int MaximumCellLength = 32_767;
    private const int MaximumCellLineFeeds = 253;
    private const string HeaderStyle = "1";
    private const string DateStyle = "2";
    private const string DateTimeStyle = "3";
    private const string TimeStyle = "4";
    private const string EscapedCharacters = @"\x00-\x08\x0B-\x0D\x0E-\x1F\uFFFE\uFFFF";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly DateTime FirstExcelDate = new(1900, 1, 1);
    private static readonly DateTime March1900 = new(1900, 3, 1);
    private static readonly string[] DateTimeFormats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF"];
    private static readonly string[] TimeFormats = [@"hh\:mm\:ss", @"hh\:mm\:ss\.FFFFFFF"];

    internal static void Write(Stream stream, int rowCount, IReadOnlyList<string> columns, IReadOnlyList<string>? sqlTypes,
        IEnumerable<IReadOnlyList<string?>> rows, bool headers, CultureInfo culture, Func<string, string> normalize)
    {
        if (rowCount > MaximumRows - (headers ? 1 : 0) || columns.Count > MaximumColumns)
            throw new IOException(Localizer.CoreText("GridExportExcelSheetLimit", MaximumRows, MaximumColumns));

        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        WritePart("[Content_Types].xml", """
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """);
        WritePart("_rels/.rels", $"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);
        WritePart("xl/_rels/workbook.xml.rels", $"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/>
              <Relationship Id="rId2" Type="{Relationships}/styles" Target="styles.xml"/>
            </Relationships>
            """);
        WritePart("xl/styles.xml", $"""
            <styleSheet xmlns="{Spreadsheet}">
              <numFmts count="3">
                <numFmt numFmtId="164" formatCode="yyyy-mm-dd"/>
                <numFmt numFmtId="165" formatCode="yyyy-mm-dd hh:mm:ss.000"/>
                <numFmt numFmtId="166" formatCode="hh:mm:ss.000"/>
              </numFmts>
              <fonts count="2"><font/><font><b/></font></fonts>
              <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
              <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="5">
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
                <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
              </cellXfs>
              <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """);

        using (var workbook = CreateXml("xl/workbook.xml"))
        {
            workbook.WriteStartElement("workbook", Spreadsheet);
            workbook.WriteStartElement("sheets", Spreadsheet);
            workbook.WriteStartElement("sheet", Spreadsheet);
            workbook.WriteAttributeString("name", Localizer.CoreText("GridExportExcelSheetName"));
            workbook.WriteAttributeString("sheetId", "1");
            workbook.WriteAttributeString("r", "id", Relationships, "rId1");
            workbook.WriteEndElement();
            workbook.WriteEndElement();
            workbook.WriteEndElement();
        }

        using var sheet = CreateXml("xl/worksheets/sheet1.xml");
        sheet.WriteStartElement("worksheet", Spreadsheet);
        sheet.WriteStartElement("sheetData", Spreadsheet);
        if (headers)
            WriteRow(columns, header: true);
        foreach (var row in rows)
            WriteRow(row, header: false);
        sheet.WriteEndElement();
        sheet.WriteEndElement();

        void WriteRow(IReadOnlyList<string?> fields, bool header)
        {
            sheet.WriteStartElement("row", Spreadsheet);
            for (int i = 0; i < fields.Count; i++)
            {
                sheet.WriteStartElement("c", Spreadsheet);
                if (fields[i] is { } value)
                {
                    if (header)
                        WriteText(normalize(value), HeaderStyle);
                    else if (ConvertCell(value, sqlTypes?[i], culture) is { } cell)
                    {
                        sheet.WriteAttributeString("t", cell.Type);
                        if (cell.Style != null)
                            sheet.WriteAttributeString("s", cell.Style);
                        sheet.WriteElementString("v", Spreadsheet, cell.Value);
                    }
                    else
                        WriteText(normalize(value));
                }
                sheet.WriteEndElement();
            }
            sheet.WriteEndElement();
        }

        void WriteText(string value, string? style = null)
        {
            if (value.Length > MaximumCellLength || value.AsSpan().Count('\n') > MaximumCellLineFeeds)
                throw new IOException(Localizer.CoreText("GridExportExcelCellLimit", MaximumCellLength, MaximumCellLineFeeds));
            sheet.WriteAttributeString("t", "inlineStr");
            if (style != null)
                sheet.WriteAttributeString("s", style);
            sheet.WriteStartElement("is", Spreadsheet);
            sheet.WriteStartElement("t", Spreadsheet);
            sheet.WriteAttributeString("xml", "space", null, "preserve");
            sheet.WriteString(EscapePattern().Replace(value, match =>
                string.Create(Invariant, $"_x{(int)match.ValueSpan[0]:X4}_")));
            sheet.WriteEndElement();
            sheet.WriteEndElement();
        }

        XmlWriter CreateXml(string name) => XmlWriter.Create(archive.CreateEntry(name).Open(),
            new XmlWriterSettings { CloseOutput = true, NewLineHandling = NewLineHandling.None });

        void WritePart(string name, string xml)
        {
            using var part = new StreamWriter(archive.CreateEntry(name).Open(), Encoding.UTF8);
            part.Write(xml);
        }
    }

    private static (string Type, string Value, string? Style)? ConvertCell(string value, string? sqlType, CultureInfo culture)
    {
        switch (sqlType)
        {
            case "bit" when value is "0" or "1":
                return ("b", value, null);
            case "tinyint" or "smallint" or "int" or "bigint" or "decimal" or "numeric":
                // SQL can carry more significant digits than Excel. Keep those exact values as text.
                var significantDigits = value.AsSpan().TrimStart("+-0.").TrimEnd("0.");
                if (significantDigits.Length - significantDigits.Count('.') <= 15 &&
                    double.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Invariant, out var number) &&
                    double.IsFinite(number))
                    return ("n", value, null);
                break;
            case "money" or "smallmoney":
                if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out var money))
                    return ConvertCell(money.ToString(Invariant), "decimal", Invariant);
                break;
            case "float" or "real":
                if (double.TryParse(value, NumberStyles.Float, culture, out var floating) &&
                    double.IsFinite(floating) && (floating == 0 || double.IsNormal(floating)))
                    return ("n", floating.ToString("R", Invariant), null);
                break;
            case "date" or "datetime" or "smalldatetime" or "datetime2":
                bool dateOnly = sqlType == "date";
                if (DateTime.TryParseExact(value, dateOnly ? ["yyyy-MM-dd"] : DateTimeFormats, Invariant,
                        DateTimeStyles.None, out var date) && date >= FirstExcelDate && date.Ticks % TimeSpan.TicksPerMillisecond == 0)
                {
                    // Excel reserves serial 60 for the fictitious 1900-02-29.
                    double serial = date.ToOADate() - (date < March1900 ? 1 : 0);
                    return ("n", serial.ToString("R", Invariant), dateOnly ? DateStyle : DateTimeStyle);
                }
                break;
            case "time":
                if (TimeSpan.TryParseExact(value, TimeFormats, Invariant, out var time) &&
                    time.Ticks % TimeSpan.TicksPerMillisecond == 0)
                    return ("n", time.TotalDays.ToString("R", Invariant), TimeStyle);
                break;
        }
        return null;
    }

    // Match only the leading underscore so a trailing underscore can also begin another escape.
    // A character encoded as _xHHHH_ also supplies a trailing underscore to the preceding text.
    [GeneratedRegex(@"_(?=[xX][0-9a-fA-F]{4}[_" + EscapedCharacters + "])|[" + EscapedCharacters + "]",
        RegexOptions.CultureInvariant)]
    private static partial Regex EscapePattern();
}
