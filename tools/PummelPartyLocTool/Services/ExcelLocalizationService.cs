using System.Text.RegularExpressions;
using ClosedXML.Excel;
using PummelPartyLocTool.Models;

namespace PummelPartyLocTool.Services
{
    public sealed class ExcelLocalizationService
    {
        private const string MainFileName = "PummelParty_Localization.xlsx";
        private const string MainSheetName = "Localization";

        private const string ColKey = "Key";
        private const string ColOriginal = "Original (English)";
        private const string ColUkrainian = "Ukrainian";
        private const string ColNotes = "Notes";

        private static readonly Regex TagOrPlaceholderRegex = new(
            @"(\{\[[^\]]+\]\}|\{\d+(?::[^}]+)?\}|<\/?[a-zA-Z][^>]*>|\[i2[^\]]*\]|%[A-Za-z0-9_]+%)",
            RegexOptions.Compiled);

        public Dictionary<string, (string Ukrainian, string Notes)> LoadExistingTranslationsWithNotes(string translationsDir)
        {
            Dictionary<string, (string Ukrainian, string Notes)> result = new(StringComparer.Ordinal);
            if (!Directory.Exists(translationsDir))
            {
                return result;
            }

            foreach (string filePath in GetExcelFiles(translationsDir))
            {
                ReadWorkbookIntoMap(filePath, result);
            }

            return result;
        }

        public Dictionary<string, string> LoadTranslations(string translationsDir, out int duplicateCount)
        {
            Dictionary<string, string> translations = new(StringComparer.Ordinal);
            duplicateCount = 0;

            if (!Directory.Exists(translationsDir))
            {
                throw new DirectoryNotFoundException($"Translations folder not found: {translationsDir}");
            }

            List<string> files = GetExcelFiles(translationsDir);
            if (files.Count == 0)
            {
                throw new FileNotFoundException($"No .xlsx files found in: {translationsDir}");
            }

            foreach (string filePath in files)
            {
                using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using XLWorkbook workbook = new(stream);

                foreach (IXLWorksheet sheet in workbook.Worksheets)
                {
                    if (!TryFindColumns(sheet, out int keyCol, out int ukrCol, out _))
                    {
                        continue;
                    }

                    IXLRow? lastRow = sheet.LastRowUsed();
                    if (lastRow == null)
                    {
                        continue;
                    }

                    int maxRow = lastRow.RowNumber();
                    for (int row = 2; row <= maxRow; row++)
                    {
                        string key = sheet.Cell(row, keyCol).GetString().Trim();
                        if (string.IsNullOrEmpty(key))
                        {
                            continue;
                        }

                        string ukrainian = NormalizeLineEndings(sheet.Cell(row, ukrCol).GetString());
                        if (translations.ContainsKey(key))
                        {
                            duplicateCount++;
                            if (!string.IsNullOrEmpty(ukrainian))
                            {
                                translations[key] = ukrainian;
                            }
                        }
                        else
                        {
                            translations[key] = ukrainian;
                        }
                    }
                }
            }

            return translations;
        }

        public string ExportToExcel(
            string translationsDir,
            IReadOnlyList<LocalizationEntry> entries,
            IReadOnlyDictionary<string, (string Ukrainian, string Notes)> existingData)
        {
            Directory.CreateDirectory(translationsDir);
            string outputPath = Path.Combine(translationsDir, MainFileName);

            using XLWorkbook workbook = new();
            IXLWorksheet sheet = workbook.Worksheets.Add(MainSheetName);

            WriteHeader(sheet);

            for (int i = 0; i < entries.Count; i++)
            {
                LocalizationEntry entry = entries[i];
                int row = i + 2;

                string ukrainian = entry.Ukrainian;
                string notes = BuildAutoNotes(entry.Original);

                if (existingData.TryGetValue(entry.Key, out (string Ukrainian, string Notes) saved))
                {
                    if (!string.IsNullOrEmpty(saved.Ukrainian))
                    {
                        ukrainian = saved.Ukrainian;
                    }

                    if (!string.IsNullOrEmpty(saved.Notes))
                    {
                        notes = saved.Notes;
                    }
                }

                IXLCell keyCell = sheet.Cell(row, 1);
                IXLCell origCell = sheet.Cell(row, 2);
                IXLCell ukrCell = sheet.Cell(row, 3);
                IXLCell notesCell = sheet.Cell(row, 4);

                keyCell.SetValue(entry.Key);
                origCell.SetValue(entry.Original);
                ukrCell.SetValue(ukrainian);
                notesCell.SetValue(notes);

                keyCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F4F6");
                keyCell.Style.Font.FontName = "Consolas";
                keyCell.Style.Font.FontSize = 10;

                origCell.Style.Alignment.WrapText = true;
                ukrCell.Style.Alignment.WrapText = true;
                notesCell.Style.Alignment.WrapText = true;
                notesCell.Style.Font.FontColor = XLColor.FromHtml("#6B7280");
                notesCell.Style.Font.Italic = true;

                IXLRow xlRow = sheet.Row(row);
                xlRow.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                xlRow.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                xlRow.Style.Border.BottomBorderColor = XLColor.FromHtml("#E5E7EB");
            }

            ConfigureSheetLayout(sheet, entries.Count + 1);
            workbook.SaveAs(outputPath);
            return outputPath;
        }

        private static void WriteHeader(IXLWorksheet sheet)
        {
            sheet.Cell(1, 1).SetValue(ColKey);
            sheet.Cell(1, 2).SetValue(ColOriginal);
            sheet.Cell(1, 3).SetValue(ColUkrainian);
            sheet.Cell(1, 4).SetValue(ColNotes);

            IXLRange header = sheet.Range(1, 1, 1, 4);
            header.Style.Font.Bold = true;
            header.Style.Font.FontSize = 11;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

            sheet.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#374151");
            sheet.Cell(1, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#1D4ED8");
            sheet.Cell(1, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#047857");
            sheet.Cell(1, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#4B5563");

            sheet.Row(1).Height = 26;
        }

        private static void ConfigureSheetLayout(IXLWorksheet sheet, int lastRow)
        {
            sheet.Column(1).Width = 36;
            sheet.Column(2).Width = 58;
            sheet.Column(3).Width = 58;
            sheet.Column(4).Width = 34;

            sheet.SheetView.FreezeRows(1);
            sheet.Range(1, 1, lastRow, 4).SetAutoFilter();
        }

        private static List<string> GetExcelFiles(string translationsDir)
        {
            return Directory.GetFiles(translationsDir, "*.xlsx", SearchOption.AllDirectories)
                .Where(path => !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void ReadWorkbookIntoMap(
            string filePath,
            Dictionary<string, (string Ukrainian, string Notes)> target)
        {
            using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using XLWorkbook workbook = new(stream);

            foreach (IXLWorksheet sheet in workbook.Worksheets)
            {
                if (!TryFindColumns(sheet, out int keyCol, out int ukrCol, out int notesCol))
                {
                    continue;
                }

                IXLRow? lastRow = sheet.LastRowUsed();
                if (lastRow == null)
                {
                    continue;
                }

                int maxRow = lastRow.RowNumber();
                for (int row = 2; row <= maxRow; row++)
                {
                    string key = sheet.Cell(row, keyCol).GetString().Trim();
                    if (string.IsNullOrEmpty(key))
                    {
                        continue;
                    }

                    string ukrainian = NormalizeLineEndings(sheet.Cell(row, ukrCol).GetString());
                    string notes = notesCol > 0 ? NormalizeLineEndings(sheet.Cell(row, notesCol).GetString()) : string.Empty;
                    target[key] = (ukrainian, notes);
                }
            }
        }

        private static bool TryFindColumns(IXLWorksheet sheet, out int keyCol, out int ukrCol, out int notesCol)
        {
            keyCol = -1;
            ukrCol = -1;
            notesCol = -1;

            IXLRow headerRow = sheet.Row(1);
            IXLCell? lastCell = headerRow.LastCellUsed();
            if (lastCell == null)
            {
                return false;
            }

            int maxCol = lastCell.Address.ColumnNumber;
            for (int col = 1; col <= maxCol; col++)
            {
                string header = headerRow.Cell(col).GetString().Trim();
                if (header.Equals(ColKey, StringComparison.OrdinalIgnoreCase))
                {
                    keyCol = col;
                }
                else if (header.Equals(ColUkrainian, StringComparison.OrdinalIgnoreCase) ||
                         header.Equals("UKR", StringComparison.OrdinalIgnoreCase) ||
                         header.Equals("Українська", StringComparison.OrdinalIgnoreCase))
                {
                    ukrCol = col;
                }
                else if (header.Equals(ColNotes, StringComparison.OrdinalIgnoreCase))
                {
                    notesCol = col;
                }
            }

            return keyCol > 0 && ukrCol > 0;
        }

        private static string BuildAutoNotes(string original)
        {
            if (string.IsNullOrEmpty(original))
            {
                return string.Empty;
            }

            MatchCollection matches = TagOrPlaceholderRegex.Matches(original);
            if (matches.Count == 0)
            {
                return string.Empty;
            }

            List<string> uniqueTokens = matches
                .Select(m => m.Value)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            return $"Keep tags/tokens: {string.Join(", ", uniqueTokens)}";
        }

        private static string NormalizeLineEndings(string value)
        {
            return value.Replace("\r\n", "\n").Replace("\r", "\n");
        }
    }
}
