using AssetsTools.NET;
using AssetsTools.NET.Extra;
using PummelPartyLocTool.Models;

namespace PummelPartyLocTool.Services
{
    public sealed class UnityI2AssetService
    {
        private const string I2AssetName = "I2Languages";
        private const string LanguageSourceAssetClass = "LanguageSourceAsset";
        private const string ResourcesAssetsFileName = "resources.assets";
        private const string DataFolderName = "PummelParty_Data";
        private const string ManagedFolderName = "Managed";

        public I2ExtractionResult ExtractFromGame(string gamePath, string sourceLanguageCode, string targetLanguageCode)
        {
            string resourcesPath = GetResourcesAssetsPath(gamePath);
            string managedDir = GetManagedDirPath(gamePath);
            string gameDataDir = Path.Combine(gamePath, DataFolderName);

            AssetsManager manager = new();
            MonoCecilTempGenerator cecilGen = new(managedDir);
            manager.MonoTempGenerator = cecilGen;

            try
            {
                AssetsFileInstance assetsInst = manager.LoadAssetsFile(resourcesPath, true);
                (_, AssetTypeValueField baseField) = FindI2LanguagesAsset(manager, cecilGen, assetsInst, gameDataDir);

                return ParseExtractionResult(baseField, sourceLanguageCode, targetLanguageCode);
            }
            finally
            {
                manager.UnloadAll();
                cecilGen.Dispose();
            }
        }

        public PatchSummary PatchResourcesAssets(
            string gamePath,
            string outputResourcesPath,
            string targetLanguageName,
            string targetLanguageCode,
            string sourceLanguageCode,
            IReadOnlyDictionary<string, string> translations,
            bool fallbackToOriginalWhenEmpty)
        {
            string sourceResourcesPath = GetResourcesAssetsPath(gamePath);
            string managedDir = GetManagedDirPath(gamePath);
            string gameDataDir = Path.Combine(gamePath, DataFolderName);

            string? outputDir = Path.GetDirectoryName(outputResourcesPath);
            if (!string.IsNullOrEmpty(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            AssetsManager manager = new();
            MonoCecilTempGenerator cecilGen = new(managedDir);
            manager.MonoTempGenerator = cecilGen;

            try
            {
                AssetsFileInstance assetsInst = manager.LoadAssetsFile(sourceResourcesPath, true);
                (AssetFileInfo info, AssetTypeValueField baseField) = FindI2LanguagesAsset(manager, cecilGen, assetsInst, gameDataDir);

                PatchSummary summary = ApplyTranslationsToBaseField(
                    baseField,
                    targetLanguageName,
                    targetLanguageCode,
                    sourceLanguageCode,
                    translations,
                    fallbackToOriginalWhenEmpty);

                byte[] newAssetBytes = baseField.WriteToByteArray();
                info.SetNewData(newAssetBytes);

                using FileStream outStream = File.Create(outputResourcesPath);
                using AssetsFileWriter writer = new(outStream);
                assetsInst.file.Write(writer);

                return summary;
            }
            finally
            {
                manager.UnloadAll();
                cecilGen.Dispose();
            }
        }

        public VerificationSummary VerifyPatchedResourcesAssets(
            string gamePath,
            string patchedResourcesPath,
            string expectedLanguageCode)
        {
            string managedDir = GetManagedDirPath(gamePath);
            string gameDataDir = Path.Combine(gamePath, DataFolderName);
            AssetsManager manager = new();
            MonoCecilTempGenerator cecilGen = new(managedDir);
            manager.MonoTempGenerator = cecilGen;

            try
            {
                AssetsFileInstance assetsInst = manager.LoadAssetsFile(patchedResourcesPath, false);
                (_, AssetTypeValueField baseField) = FindI2LanguagesAsset(manager, cecilGen, assetsInst, gameDataDir);

                AssetTypeValueField source = baseField["mSource"];
                AssetTypeValueField langsArray = source["mLanguages"]["Array"];
                AssetTypeValueField termsArray = source["mTerms"]["Array"];

                int targetIndex = -1;
                string targetName = string.Empty;
                for (int i = 0; i < langsArray.Children.Count; i++)
                {
                    if (string.Equals(langsArray[i]["Code"].AsString, expectedLanguageCode, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIndex = i;
                        targetName = langsArray[i]["Name"].AsString;
                        break;
                    }
                }

                int mismatchedArrayCount = 0;
                int expectedLangCount = langsArray.Children.Count;
                for (int i = 0; i < termsArray.Children.Count; i++)
                {
                    AssetTypeValueField term = termsArray[i];
                    int transLen = term["Languages"]["Array"].Children.Count;
                    int flagsLen = GetByteArrayLength(term["Flags"]["Array"]);
                    if (transLen != expectedLangCount || flagsLen != expectedLangCount)
                    {
                        mismatchedArrayCount++;
                    }
                }

                return new VerificationSummary(
                    LanguageCount: expectedLangCount,
                    TermCount: termsArray.Children.Count,
                    TargetLanguageIndex: targetIndex,
                    TargetLanguageName: targetName,
                    MismatchedTermArrays: mismatchedArrayCount);
            }
            finally
            {
                manager.UnloadAll();
                cecilGen.Dispose();
            }
        }

        private static string GetResourcesAssetsPath(string gamePath)
        {
            string path = Path.Combine(gamePath, DataFolderName, ResourcesAssetsFileName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Game resources.assets not found at: {path}");
            }

            return path;
        }

        private static string GetManagedDirPath(string gamePath)
        {
            string path = Path.Combine(gamePath, DataFolderName, ManagedFolderName);
            if (!Directory.Exists(path))
            {
                throw new DirectoryNotFoundException($"Game Managed directory not found at: {path}");
            }

            return path;
        }

        private static (AssetFileInfo Info, AssetTypeValueField BaseField) FindI2LanguagesAsset(
            AssetsManager manager,
            MonoCecilTempGenerator cecilGen,
            AssetsFileInstance assetsInst,
            string gameDataDir)
        {
            AssetsFile assetsFile = assetsInst.file;
            AssetTypeTemplateField baseTemplate = BuildMonoBehaviourBaseTemplate();

            foreach (AssetFileInfo info in assetsFile.GetAssetsOfType(AssetClassID.MonoBehaviour))
            {
                AssetsFileReader reader = assetsFile.Reader;
                reader.Position = info.GetAbsoluteByteOffset(assetsFile);
                AssetTypeValueField headerVal = baseTemplate.MakeValue(reader);

                string assetName = headerVal["m_Name"].AsString;
                if (!string.Equals(assetName, I2AssetName, StringComparison.Ordinal))
                {
                    continue;
                }

                int fileId = headerVal["m_Script"]["m_FileID"].AsInt;
                long pathId = headerVal["m_Script"]["m_PathID"].AsLong;
                (string scriptClass, string scriptNamespace, string scriptAsm) = ReadMonoScriptInfo(
                    manager,
                    assetsInst,
                    fileId,
                    pathId,
                    gameDataDir);

                if (!string.Equals(scriptClass, LanguageSourceAssetClass, StringComparison.Ordinal))
                {
                    continue;
                }

                AssetTypeTemplateField fullTemplate = cecilGen.GetTemplateField(
                    baseTemplate,
                    scriptAsm,
                    scriptNamespace,
                    scriptClass,
                    new UnityVersion(assetsFile.Metadata.UnityVersion));

                if (fullTemplate == null)
                {
                    throw new InvalidOperationException($"Failed to build template for {scriptNamespace}.{scriptClass} ({scriptAsm}).");
                }

                reader.Position = info.GetAbsoluteByteOffset(assetsFile);
                AssetTypeValueField fullVal = fullTemplate.MakeValue(reader);
                return (info, fullVal);
            }

            throw new InvalidOperationException($"Could not locate '{I2AssetName}' ({LanguageSourceAssetClass}) in resources.assets.");
        }

        private static I2ExtractionResult ParseExtractionResult(
            AssetTypeValueField baseField,
            string sourceLanguageCode,
            string targetLanguageCode)
        {
            I2ExtractionResult result = new();
            AssetTypeValueField source = baseField["mSource"];
            AssetTypeValueField langsArray = source["mLanguages"]["Array"];
            AssetTypeValueField termsArray = source["mTerms"]["Array"];

            int sourceIndex = -1;
            int targetIndex = -1;

            for (int i = 0; i < langsArray.Children.Count; i++)
            {
                AssetTypeValueField lang = langsArray[i];
                I2LanguageInfo langInfo = new()
                {
                    Name = lang["Name"].AsString,
                    Code = lang["Code"].AsString,
                    Flags = lang["Flags"].AsByte
                };
                result.Languages.Add(langInfo);

                if (string.Equals(langInfo.Code, sourceLanguageCode, StringComparison.OrdinalIgnoreCase))
                {
                    sourceIndex = i;
                }

                if (string.Equals(langInfo.Code, targetLanguageCode, StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = i;
                }
            }

            if (sourceIndex < 0)
            {
                sourceIndex = 0;
            }

            for (int i = 0; i < termsArray.Children.Count; i++)
            {
                AssetTypeValueField term = termsArray[i];
                string key = term["Term"].AsString;
                AssetTypeValueField termLangs = term["Languages"]["Array"];

                string original = sourceIndex < termLangs.Children.Count
                    ? termLangs[sourceIndex].AsString
                    : string.Empty;

                string existingTarget = targetIndex >= 0 && targetIndex < termLangs.Children.Count
                    ? termLangs[targetIndex].AsString
                    : string.Empty;

                result.Entries.Add(new LocalizationEntry
                {
                    Key = key,
                    Category = ResolveCategory(key),
                    Original = original,
                    Ukrainian = existingTarget
                });
            }

            return result;
        }

        private static PatchSummary ApplyTranslationsToBaseField(
            AssetTypeValueField baseField,
            string targetLanguageName,
            string targetLanguageCode,
            string sourceLanguageCode,
            IReadOnlyDictionary<string, string> translations,
            bool fallbackToOriginalWhenEmpty)
        {
            AssetTypeValueField source = baseField["mSource"];
            AssetTypeValueField langsArray = source["mLanguages"]["Array"];
            AssetTypeValueField termsArray = source["mTerms"]["Array"];

            int sourceIndex = FindLanguageIndexByCode(langsArray, sourceLanguageCode);
            if (sourceIndex < 0)
            {
                sourceIndex = 0;
            }

            int targetIndex = FindLanguageIndexByCode(langsArray, targetLanguageCode);
            bool addedNewLanguage = false;

            if (targetIndex < 0)
            {
                AssetTypeTemplateField langTemplate = langsArray.TemplateField.Children[1];
                AssetTypeValueField newLang = ValueBuilder.DefaultValueFieldFromTemplate(langTemplate);
                newLang["Name"].AsString = targetLanguageName;
                newLang["Code"].AsString = targetLanguageCode;
                newLang["Flags"].AsByte = 0;

                langsArray.Children.Add(newLang);
                targetIndex = langsArray.Children.Count - 1;
                addedNewLanguage = true;
            }
            else
            {
                langsArray[targetIndex]["Name"].AsString = targetLanguageName;
                langsArray[targetIndex]["Flags"].AsByte = 0;
            }

            int totalLanguageCount = langsArray.Children.Count;
            int translatedCount = 0;
            int fallbackCount = 0;
            int emptyCount = 0;

            for (int i = 0; i < termsArray.Children.Count; i++)
            {
                AssetTypeValueField term = termsArray[i];
                string key = term["Term"].AsString;

                AssetTypeValueField termLangs = term["Languages"]["Array"];
                AssetTypeValueField termFlags = term["Flags"]["Array"];
                AssetTypeValueField termTouch = term["Languages_Touch"]["Array"];

                string originalText = sourceIndex < termLangs.Children.Count
                    ? termLangs[sourceIndex].AsString
                    : string.Empty;

                EnsureArraySize(termLangs, totalLanguageCount, static field => field.AsString = string.Empty);
                EnsureByteArraySize(termFlags, totalLanguageCount);

                if (termTouch.Children.Count > 0 && termTouch.Children.Count < totalLanguageCount)
                {
                    EnsureArraySize(termTouch, totalLanguageCount, static field => field.AsString = string.Empty);
                }

                string finalValue;
                if (translations.TryGetValue(key, out string? ukrText) && !string.IsNullOrEmpty(ukrText))
                {
                    finalValue = ukrText;
                    translatedCount++;
                }
                else if (fallbackToOriginalWhenEmpty)
                {
                    finalValue = originalText;
                    fallbackCount++;
                }
                else
                {
                    finalValue = string.Empty;
                    emptyCount++;
                }

                termLangs[targetIndex].AsString = finalValue;
                SetByteArrayValue(termFlags, targetIndex, 0);
            }

            return new PatchSummary(
                TotalTerms: termsArray.Children.Count,
                TranslatedTerms: translatedCount,
                FallbackTerms: fallbackCount,
                EmptyTerms: emptyCount,
                AddedNewLanguage: addedNewLanguage,
                TargetLanguageIndex: targetIndex);
        }

        private static int FindLanguageIndexByCode(AssetTypeValueField langsArray, string code)
        {
            for (int i = 0; i < langsArray.Children.Count; i++)
            {
                if (string.Equals(langsArray[i]["Code"].AsString, code, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private static void EnsureArraySize(
            AssetTypeValueField arrayField,
            int requiredSize,
            Action<AssetTypeValueField> initializeDefault)
        {
            AssetTypeTemplateField elementTemplate = arrayField.TemplateField.Children[1];
            while (arrayField.Children.Count < requiredSize)
            {
                AssetTypeValueField item = ValueBuilder.DefaultValueFieldFromTemplate(elementTemplate);
                initializeDefault(item);
                arrayField.Children.Add(item);
            }
        }

        private static int GetByteArrayLength(AssetTypeValueField arrayField)
        {
            if (arrayField.Value?.ValueType == AssetValueType.ByteArray)
            {
                return arrayField.AsByteArray?.Length ?? 0;
            }

            return arrayField.Children.Count;
        }

        private static void EnsureByteArraySize(AssetTypeValueField arrayField, int requiredSize)
        {
            if (arrayField.Value?.ValueType == AssetValueType.ByteArray)
            {
                byte[] existing = arrayField.AsByteArray ?? Array.Empty<byte>();
                if (existing.Length < requiredSize)
                {
                    byte[] resized = new byte[requiredSize];
                    Array.Copy(existing, resized, existing.Length);
                    arrayField.AsByteArray = resized;
                }

                return;
            }

            EnsureArraySize(arrayField, requiredSize, static field => field.AsByte = 0);
        }

        private static void SetByteArrayValue(AssetTypeValueField arrayField, int index, byte value)
        {
            if (arrayField.Value?.ValueType == AssetValueType.ByteArray)
            {
                byte[] bytes = arrayField.AsByteArray;
                bytes[index] = value;
                arrayField.AsByteArray = bytes;
                return;
            }

            arrayField[index].AsByte = value;
        }

        private static string ResolveCategory(string key)
        {
            int slashIndex = key.IndexOf('/');
            if (slashIndex > 0)
            {
                return key[..slashIndex];
            }

            int underscoreIndex = key.IndexOf('_');
            if (underscoreIndex > 0)
            {
                return key[..underscoreIndex];
            }

            return "General";
        }

        private static (string ClassName, string Namespace, string AssemblyName) ReadMonoScriptInfo(
            AssetsManager manager,
            AssetsFileInstance assetsInst,
            int fileId,
            long pathId,
            string gameDataDir)
        {
            if (pathId == 0)
            {
                return (string.Empty, string.Empty, string.Empty);
            }

            AssetsFileInstance? scriptFileInst = null;
            if (fileId == 0)
            {
                scriptFileInst = assetsInst;
            }
            else
            {
                int depIndex = fileId - 1;
                scriptFileInst = assetsInst.GetDependency(manager, depIndex);
                if (scriptFileInst == null && depIndex >= 0 && depIndex < assetsInst.file.Metadata.Externals.Count)
                {
                    string depName = assetsInst.file.Metadata.Externals[depIndex].PathName;
                    string fallbackDepPath = Path.Combine(gameDataDir, Path.GetFileName(depName));
                    if (File.Exists(fallbackDepPath))
                    {
                        scriptFileInst = manager.LoadAssetsFile(fallbackDepPath, false);
                    }
                }
            }

            if (scriptFileInst == null)
            {
                return (string.Empty, string.Empty, string.Empty);
            }

            AssetFileInfo? scriptInfo = scriptFileInst.file.GetAssetInfo(pathId);
            if (scriptInfo == null)
            {
                return (string.Empty, string.Empty, string.Empty);
            }

            AssetsFileReader reader = scriptFileInst.file.Reader;
            reader.Position = scriptInfo.GetAbsoluteByteOffset(scriptFileInst.file);
            _ = reader.ReadCountStringInt32();
            reader.Align();
            _ = reader.ReadInt32();
            _ = reader.ReadBytes(16);
            string className = reader.ReadCountStringInt32();
            reader.Align();
            string scriptNamespace = reader.ReadCountStringInt32();
            reader.Align();
            string assemblyName = reader.ReadCountStringInt32();
            reader.Align();

            return (className, scriptNamespace, assemblyName);
        }

        private static AssetTypeTemplateField BuildMonoBehaviourBaseTemplate()
        {
            return new AssetTypeTemplateField
            {
                Name = "Base",
                Type = "MonoBehaviour",
                ValueType = AssetValueType.None,
                IsArray = false,
                IsAligned = false,
                HasValue = false,
                Children = new List<AssetTypeTemplateField>
                {
                    new()
                    {
                        Name = "m_GameObject",
                        Type = "PPtr<GameObject>",
                        ValueType = AssetValueType.None,
                        Children = new List<AssetTypeTemplateField>
                        {
                            CreateLeaf("m_FileID", "int", AssetValueType.Int32),
                            CreateLeaf("m_PathID", "SInt64", AssetValueType.Int64)
                        }
                    },
                    CreateLeaf("m_Enabled", "UInt8", AssetValueType.UInt8, isAligned: true),
                    new()
                    {
                        Name = "m_Script",
                        Type = "PPtr<MonoScript>",
                        ValueType = AssetValueType.None,
                        Children = new List<AssetTypeTemplateField>
                        {
                            CreateLeaf("m_FileID", "int", AssetValueType.Int32),
                            CreateLeaf("m_PathID", "SInt64", AssetValueType.Int64)
                        }
                    },
                    new()
                    {
                        Name = "m_Name",
                        Type = "string",
                        ValueType = AssetValueType.String,
                        IsAligned = true,
                        HasValue = true,
                        Children = new List<AssetTypeTemplateField>
                        {
                            new()
                            {
                                Name = "Array",
                                Type = "Array",
                                ValueType = AssetValueType.ByteArray,
                                IsArray = true,
                                IsAligned = true,
                                Children = new List<AssetTypeTemplateField>
                                {
                                    CreateLeaf("size", "int", AssetValueType.Int32),
                                    CreateLeaf("data", "char", AssetValueType.UInt8)
                                }
                            }
                        }
                    }
                }
            };
        }

        private static AssetTypeTemplateField CreateLeaf(
            string name,
            string type,
            AssetValueType valueType,
            bool isAligned = false)
        {
            return new AssetTypeTemplateField
            {
                Name = name,
                Type = type,
                ValueType = valueType,
                IsAligned = isAligned,
                HasValue = true,
                Children = new List<AssetTypeTemplateField>()
            };
        }
    }

    public readonly record struct PatchSummary(
        int TotalTerms,
        int TranslatedTerms,
        int FallbackTerms,
        int EmptyTerms,
        bool AddedNewLanguage,
        int TargetLanguageIndex);

    public readonly record struct VerificationSummary(
        int LanguageCount,
        int TermCount,
        int TargetLanguageIndex,
        string TargetLanguageName,
        int MismatchedTermArrays);
}
