using System.Security.Cryptography;
using System.Text.Json;
namespace GeXingzhou.DomainChecks;

// Guards the licensing claims in assets/manifest.json against the bytes actually shipped.
public static class AssetManifestChecks
{
    private const string ManifestPath = "assets/manifest.json";
    private static readonly string[] AudioManifests = {
        "assets/audio/vs01/manifest.json",
        "assets/audio/vs02/manifest.json",
        "assets/audio/vs03/manifest.json",
        "assets/audio/combat-v1/manifest.json"
    };

    public static void Register(List<(string,string,Action)> tests)
    {
        tests.Add(("AssetManifest","FileBackedAssetsAreLicensedAndProvable",()=>{
            using var document = JsonDocument.Parse(File.ReadAllText(ManifestPath));
            var assets = document.RootElement.GetProperty("used_assets").EnumerateArray().ToArray();
            Check.True(assets.Length > 0, "used_assets 为空");
            foreach (var asset in assets)
            {
                var id = asset.GetProperty("id").GetString()!;
                // Entries without a file declare runtime-only resources that are never redistributed.
                if (!asset.TryGetProperty("file", out var file)) continue;
                var path = file.GetString()!;
                Check.True(File.Exists(path), $"{id} 的文件不存在：{path}");
                Check.True(asset.TryGetProperty("sha256", out _), $"{id} 缺少 sha256");
                Check.True(asset.TryGetProperty("license_status", out var license) && !string.IsNullOrWhiteSpace(license.GetString()),
                    $"{id} 缺少 license_status");
                Check.True(asset.TryGetProperty("provenance", out var provenance) && File.Exists(provenance.GetString()!),
                    $"{id} 的 provenance 文件不存在");
            }
        }));

        tests.Add(("AssetManifest","DeclaredArtHashesMatchShippedBytes",()=>{
            using var document = JsonDocument.Parse(File.ReadAllText(ManifestPath));
            foreach (var asset in document.RootElement.GetProperty("used_assets").EnumerateArray())
            {
                if (!asset.TryGetProperty("file", out var file)) continue;
                var id = asset.GetProperty("id").GetString()!;
                var expected = asset.GetProperty("sha256").GetString()!;
                var actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.GetString()!)));
                Check.Equal(expected.ToUpperInvariant(), actual);
            }
        }));

        tests.Add(("AssetManifest","DeclaredAudioHashesMatchShippedBytes",()=>{
            foreach (var manifest in AudioManifests)
            {
                using var document = JsonDocument.Parse(File.ReadAllText(manifest));
                foreach (var entry in document.RootElement.GetProperty("files").EnumerateArray())
                {
                    var name = entry.GetProperty("file").GetString()!;
                    var path = Path.Combine(Path.GetDirectoryName(manifest)!, name);
                    Check.True(File.Exists(path), $"{manifest} 声明的 {name} 不存在");
                    var actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
                    Check.Equal(entry.GetProperty("sha256").GetString()!.ToUpperInvariant(), actual);
                }
            }
        }));
    }
}
