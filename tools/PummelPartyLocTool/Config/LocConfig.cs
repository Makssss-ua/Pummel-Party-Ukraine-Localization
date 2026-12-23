using System.Text.Json;

namespace PummelPartyLocTool.Config
{
    public sealed class LocConfig
    {
        public string GamePath { get; set; } = @"D:\Steam\steamapps\common\Pummel Party";
        public string TranslationsDir { get; set; } = "translations";
        public string BuildDir { get; set; } = "build";
        public string PackageDirName { get; set; } = "Pummel Party UKR";
        public string InstallGuideTemplatePath { get; set; } = Path.Combine("docs", "INSTALL_GUIDE.txt");
        public string InstallGuideFileName { get; set; } = "ІНСТРУКЦІЯ.txt";
        public string LanguageName { get; set; } = "Українська";
        public string LanguageCode { get; set; } = "uk";
        public string SourceLanguageCode { get; set; } = "en";
        public bool FallbackToOriginalWhenEmpty { get; set; } = true;
        public bool SplitIntoCategoryFiles { get; set; } = false;

        public static LocConfig Load(string configPath)
        {
            if (!File.Exists(configPath))
            {
                throw new FileNotFoundException($"Configuration file not found: {configPath}");
            }

            string json = File.ReadAllText(configPath);
            LocConfig? config = JsonSerializer.Deserialize<LocConfig>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            return config ?? throw new InvalidOperationException($"Failed to parse configuration file: {configPath}");
        }
    }
}
