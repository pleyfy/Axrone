namespace Axrone.AssetGltf.Codecs;

using System.Runtime.InteropServices;

/// <summary>
/// Shared RID native-library probing for the codec bridges. Deployment layout
/// mirrors the .NET <c>runtimes/&lt;rid&gt;/native</c> probing used at pack
/// time; distro-specific RIDs fall back to the portable RID and to the
/// host's native search directories.
/// </summary>
internal static class NativeLibraryProbe
{
    static NativeLibraryProbe()
    {
        // Single registration per assembly: the runtime rejects a second
        // resolver for the same assembly, and both bridges share this one.
        NativeLibrary.SetDllImportResolver(
            typeof(NativeLibraryProbe).Assembly,
            static (libraryName, _, _) =>
                FindLibraryPathFor(libraryName) is { } path
                    ? NativeLibrary.Load(path)
                    : 0);
    }

    internal static bool IsOperatingSystemSupported =>
        OperatingSystem.IsWindows() ||
        OperatingSystem.IsLinux() ||
        OperatingSystem.IsMacOS() ||
        OperatingSystem.IsAndroid();

    /// <summary>Locates a native library by its logical name, without loading it.</summary>
    internal static string? FindLibraryPathFor(string libraryName)
    {
        string fileName = libraryName switch
        {
            "axrone_draco" => OperatingSystem.IsWindows()
                ? "axrone_draco.dll"
                : OperatingSystem.IsMacOS() ? "libaxrone_draco.dylib" : "libaxrone_draco.so",
            "draco_aot" => OperatingSystem.IsWindows()
                ? "draco_aot.dll"
                : OperatingSystem.IsMacOS() ? "libdraco_aot.dylib" : "libdraco_aot.so",
            _ => libraryName,
        };

        string baseDirectory = AppContext.BaseDirectory;
        string rid = RuntimeInformation.RuntimeIdentifier;

        string? path = Probe(Path.Combine(baseDirectory, "runtimes", rid, "native"), fileName);
        if (path is not null)
        {
            return path;
        }

        string portableRid = GetPortableRuntimeIdentifier();
        if (!string.Equals(portableRid, rid, StringComparison.Ordinal))
        {
            path = Probe(Path.Combine(baseDirectory, "runtimes", portableRid, "native"), fileName);
            if (path is not null)
            {
                return path;
            }
        }

        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string searchDirectories)
        {
            foreach (string directory in searchDirectories.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                path = Probe(directory, fileName);
                if (path is not null)
                {
                    return path;
                }
            }
        }

        return Probe(baseDirectory, fileName);

        static string? Probe(string directory, string fileName)
        {
            string candidate = Path.Combine(directory, fileName);
            return File.Exists(candidate) ? candidate : null;
        }
    }

    /// <summary>Portable RID for the current OS and process architecture.</summary>
    internal static string GetPortableRuntimeIdentifier()
    {
        string architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            Architecture.Arm64 => "arm64",
            Architecture.Arm => "arm",
            _ => "x64",
        };

        if (OperatingSystem.IsWindows())
        {
            return "win-" + architecture;
        }

        if (OperatingSystem.IsAndroid())
        {
            return "android-" + architecture;
        }

        if (OperatingSystem.IsMacOS())
        {
            return "osx-" + architecture;
        }

        return "linux-" + architecture;
    }
}
