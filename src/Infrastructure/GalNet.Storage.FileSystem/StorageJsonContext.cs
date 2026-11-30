using System.Text.Json.Serialization;

namespace GalNet.Storage.FileSystem;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(FileSaveService.StoredSave))]
[JsonSerializable(typeof(FileSaveService.StoredSaveListEntry))]
[JsonSerializable(typeof(FileGameProgressService.ProgressData))]
[JsonSerializable(typeof(ApplicationPackageLayout))]
internal sealed partial class StorageJsonContext : JsonSerializerContext;
