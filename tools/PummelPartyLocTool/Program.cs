using System.Text;
using PummelPartyLocTool.Config;
using PummelPartyLocTool.Services;

namespace PummelPartyLocTool
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            if (args.Length == 0)
            {
                PrintUsage();
                return 1;
            }

            string command = args[0].Trim().ToLowerInvariant();
            string projectRoot = args.Length > 1
                ? Path.GetFullPath(args[1])
                : Directory.GetCurrentDirectory();

            string configPath = Path.Combine(projectRoot, "config.json");

            try
            {
                LocConfig config = LocConfig.Load(configPath);
                UnityI2AssetService unityService = new();
                ExcelLocalizationService excelService = new();
                LocalizationBuildService buildService = new(unityService, excelService);

                switch (command)
                {
                    case "extract":
                        buildService.RunExtract(config, projectRoot);
                        return 0;
                    case "build":
                        buildService.RunBuild(config, projectRoot);
                        return 0;
                    default:
                        Console.Error.WriteLine($"Unknown command: {command}");
                        PrintUsage();
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ERROR] {ex.Message}");
                return 1;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Pummel Party Ukrainian Localization Tool");
            Console.WriteLine("Usage:");
            Console.WriteLine("  PummelPartyLocTool extract [projectRoot]");
            Console.WriteLine("  PummelPartyLocTool build   [projectRoot]");
        }
    }
}
