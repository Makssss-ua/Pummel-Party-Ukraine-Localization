using System.Text;
using System.Text.RegularExpressions;
using PummelPartyLocTool.Config;
using PummelPartyLocTool.Models;

namespace PummelPartyLocTool.Services
{
    public sealed class LocalizationBuildService
    {
        private const string DefaultPackageDirName = "Pummel Party UKR";
        private const string DefaultInstallGuideFileName = "ІНСТРУКЦІЯ.txt";

        private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

        private static readonly Regex PlaceholderRegex = new(
            @"(\{\[[^\]]+\]\}|\{\d+(?::[^}]+)?\}|%[A-Za-z0-9_]+%)",
            RegexOptions.Compiled);

        private readonly UnityI2AssetService _unityService;
        private readonly ExcelLocalizationService _excelService;

        public LocalizationBuildService(
            UnityI2AssetService unityService,
            ExcelLocalizationService excelService)
        {
            _unityService = unityService;
            _excelService = excelService;
        }

        public void RunExtract(LocConfig config, string projectRoot)
        {
            string translationsDir = ResolvePath(projectRoot, config.TranslationsDir);

            Console.WriteLine($"Reading game assets from: {config.GamePath}");
            I2ExtractionResult extracted = _unityService.ExtractFromGame(
                config.GamePath,
                config.SourceLanguageCode,
                config.LanguageCode);

            Console.WriteLine($"Found {extracted.Languages.Count} languages and {extracted.Entries.Count} localization keys.");

            Dictionary<string, (string Ukrainian, string Notes)> existing =
                _excelService.LoadExistingTranslationsWithNotes(translationsDir);

            if (existing.Count > 0)
            {
                Console.WriteLine($"Preserving existing Ukrainian translations for up to {existing.Count} keys.");
            }

            string excelPath = _excelService.ExportToExcel(translationsDir, extracted.Entries, existing);
            Console.WriteLine($"Excel table written to: {excelPath}");
        }

        public void RunBuild(LocConfig config, string projectRoot)
        {
            string translationsDir = ResolvePath(projectRoot, config.TranslationsDir);
            string buildRootDir = ResolvePath(projectRoot, config.BuildDir);
            string packageDirName = string.IsNullOrWhiteSpace(config.PackageDirName)
                ? DefaultPackageDirName
                : config.PackageDirName.Trim();
            string packageDir = Path.Combine(buildRootDir, packageDirName);
            string outputResourcesPath = Path.Combine(packageDir, "PummelParty_Data", "resources.assets");

            Console.WriteLine($"Loading Excel translations from: {translationsDir}");
            Dictionary<string, string> translations = _excelService.LoadTranslations(translationsDir, out int duplicateCount);
            Console.WriteLine($"Loaded {translations.Count} keys from Excel" +
                              (duplicateCount > 0 ? $" ({duplicateCount} duplicate key warnings)." : "."));

            I2ExtractionResult originalData = _unityService.ExtractFromGame(
                config.GamePath,
                config.SourceLanguageCode,
                config.LanguageCode);

            ValidatePlaceholders(originalData.Entries, translations);

            Console.WriteLine($"Patching resources.assets from: {config.GamePath}");
            PatchSummary patchSummary = _unityService.PatchResourcesAssets(
                config.GamePath,
                outputResourcesPath,
                config.LanguageName,
                config.LanguageCode,
                config.SourceLanguageCode,
                translations,
                config.FallbackToOriginalWhenEmpty);

            VerificationSummary verification = _unityService.VerifyPatchedResourcesAssets(
                config.GamePath,
                outputResourcesPath,
                config.LanguageCode);

            if (verification.TargetLanguageIndex < 0 || verification.MismatchedTermArrays > 0)
            {
                throw new InvalidOperationException(
                    $"Verification failed! TargetIndex={verification.TargetLanguageIndex}, MismatchedArrays={verification.MismatchedTermArrays}");
            }

            string installGuidePath = WriteInstallGuide(config, projectRoot, packageDir);

            double percent = patchSummary.TotalTerms > 0
                ? (double)patchSummary.TranslatedTerms / patchSummary.TotalTerms * 100.0
                : 0.0;

            Console.WriteLine();
            Console.WriteLine("=== Build Summary ===");
            Console.WriteLine($"Language:    {verification.TargetLanguageName} ({config.LanguageCode}) [index {verification.TargetLanguageIndex} / {verification.LanguageCount} total]");
            Console.WriteLine($"Terms:       {patchSummary.TotalTerms}");
            Console.WriteLine($"Translated:  {patchSummary.TranslatedTerms} ({percent:F1}%)");
            Console.WriteLine($"Fallback EN: {patchSummary.FallbackTerms}");
            if (patchSummary.EmptyTerms > 0)
            {
                Console.WriteLine($"Empty:       {patchSummary.EmptyTerms}");
            }
            Console.WriteLine($"Verified:    OK ({verification.TermCount} terms, 0 array mismatches)");
            Console.WriteLine($"Output:      {packageDir}");
            Console.WriteLine($"Guide:       {installGuidePath}");
            Console.WriteLine();
            Console.WriteLine($"To install: copy the 'PummelParty_Data' folder from '{packageDir}' into your Pummel Party game folder.");
        }

        private static string WriteInstallGuide(LocConfig config, string projectRoot, string packageDir)
        {
            Directory.CreateDirectory(packageDir);

            string outputFileName = string.IsNullOrWhiteSpace(config.InstallGuideFileName)
                ? DefaultInstallGuideFileName
                : config.InstallGuideFileName.Trim();
            string destinationPath = Path.Combine(packageDir, outputFileName);

            string? templatePath = string.IsNullOrWhiteSpace(config.InstallGuideTemplatePath)
                ? null
                : ResolvePath(projectRoot, config.InstallGuideTemplatePath);

            string content = !string.IsNullOrEmpty(templatePath) && File.Exists(templatePath)
                ? File.ReadAllText(templatePath, Encoding.UTF8)
                : BuildDefaultInstallGuide(config.LanguageName);

            File.WriteAllText(destinationPath, content, Utf8WithBom);
            return destinationPath;
        }

        private static string BuildDefaultInstallGuide(string languageName)
        {
            string displayLanguage = string.IsNullOrWhiteSpace(languageName) ? "Українська" : languageName;
            return $"""
                ========================================================
                  Pummel Party — Українська локалізація
                ========================================================

                1. ВСТАНОВЛЕННЯ ЛОКАЛІЗАЦІЇ
                ---------------------------
                1. Відкрийте Steam, натисніть правою кнопкою миші на «Pummel Party»
                   -> «Управління» (Manage) -> «Переглянути локальні файли» (Browse local files).
                2. (Рекомендовано) Зробіть резервну копію оригінального файлу:
                   PummelParty_Data\resources.assets
                3. Скопіюйте папку «PummelParty_Data» з папки «Pummel Party UKR»
                   у кореневу папку гри «Pummel Party» та підтвердіть заміну файлів.

                2. ЯК УВІМКНУТИ УКРАЇНСЬКУ МОВУ В ГРІ
                -------------------------------------
                1. Запустіть Pummel Party.
                2. У головному меню відкрийте «Options» (Налаштування).
                3. Перейдіть на вкладку «General» (Загальні).
                4. У пункті «Language» (Мова) оберіть «{displayLanguage}».
                5. Натисніть «Apply» (Застосувати), щоб зберегти зміни.

                3. ЯК ВИДАЛИТИ ЛОКАЛІЗАЦІЮ
                --------------------------
                - Поверніть резервну копію файлу resources.assets у папку PummelParty_Data, АБО
                - У Steam натисніть ПКМ на «Pummel Party» -> «Властивості» (Properties)
                  -> «Інстальовані файли» (Installed Files)
                  -> «Перевірити цілісність файлів гри» (Verify integrity of game files).
                """;
        }

        private static void ValidatePlaceholders(
            IReadOnlyList<LocalizationEntry> originals,
            IReadOnlyDictionary<string, string> translations)
        {
            int warningCount = 0;
            foreach (LocalizationEntry entry in originals)
            {
                if (!translations.TryGetValue(entry.Key, out string? ukr) || string.IsNullOrEmpty(ukr))
                {
                    continue;
                }

                HashSet<string> expectedTokens = PlaceholderRegex.Matches(entry.Original)
                    .Select(m => m.Value)
                    .ToHashSet(StringComparer.Ordinal);

                if (expectedTokens.Count == 0)
                {
                    continue;
                }

                HashSet<string> actualTokens = PlaceholderRegex.Matches(ukr)
                    .Select(m => m.Value)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (string token in expectedTokens)
                {
                    if (!actualTokens.Contains(token))
                    {
                        if (warningCount < 20)
                        {
                            Console.WriteLine($"[WARN] Key '{entry.Key}': missing placeholder '{token}' in Ukrainian text.");
                        }

                        warningCount++;
                    }
                }
            }

            if (warningCount > 20)
            {
                Console.WriteLine($"[WARN] ... and {warningCount - 20} more placeholder warnings.");
            }
        }

        private static string ResolvePath(string projectRoot, string configuredPath)
        {
            return Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.GetFullPath(Path.Combine(projectRoot, configuredPath));
        }
    }
}
