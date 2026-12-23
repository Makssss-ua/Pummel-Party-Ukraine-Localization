namespace PummelPartyLocTool.Models
{
    public sealed class LocalizationEntry
    {
        public string Key { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Original { get; set; } = string.Empty;
        public string Ukrainian { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
    }

    public sealed class I2LanguageInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public byte Flags { get; set; }
    }

    public sealed class I2ExtractionResult
    {
        public List<I2LanguageInfo> Languages { get; } = new();
        public List<LocalizationEntry> Entries { get; } = new();
    }
}
