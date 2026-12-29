using System.Text.Json.Nodes;

namespace AdMng.PowerShell.Tests;

/// <summary>ADR-0010, "Package licenses": the non-OSI sni.dll packages of the SDK's closure are excluded from every output.</summary>
public sealed class PackageLicenseTests
{
    [Fact]
    public void The_build_output_has_no_sni_dll_and_the_deps_file_does_not_name_it()
    {
        var found = System.IO.Directory.EnumerateFiles(AppContext.BaseDirectory, "sni.dll", SearchOption.AllDirectories).ToList();
        var deps = System.IO.Directory.EnumerateFiles(AppContext.BaseDirectory, "*.deps.json").ToList();

        Assert.Empty(found);
        Assert.NotEmpty(deps);
        Assert.All(deps, file => Assert.DoesNotContain(Names(file), name => name.Contains("sni", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The package names, asset paths and other texts of a deps file - every property name and string value except the
    /// packages' <c>sha512</c> hashes, whose Base64 can hold the three letters by chance (it did with the SDK 7.6.11).
    /// </summary>
    private static List<string> Names(string depsFile)
    {
        var names = new List<string>();
        Collect(JsonNode.Parse(File.ReadAllText(depsFile)));
        return names;

        void Collect(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var (name, value) in obj)
                    {
                        names.Add(name);
                        if (!string.Equals(name, "sha512", StringComparison.Ordinal))
                        {
                            Collect(value);
                        }
                    }

                    break;
                case JsonArray array:
                    foreach (var item in array)
                    {
                        Collect(item);
                    }

                    break;
                case JsonValue value when value.TryGetValue<string>(out var text):
                    names.Add(text);
                    break;
            }
        }
    }

    [Fact]
    public void The_engine_assembly_is_in_the_output_so_the_check_looks_at_a_real_build()
    {
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "System.Management.Automation.dll"))
            || System.IO.Directory.EnumerateFiles(AppContext.BaseDirectory, "System.Management.Automation.dll", SearchOption.AllDirectories).Any());
    }
}
