using System;
using System.Runtime.InteropServices;

/// <summary>
/// Cross-platform wrapper for the SPZ native library.
/// Place the native libraries in your Unity project under:
///   Assets/Plugins/x86_64/libspz_capi.so   (Linux)
///   Assets/Plugins/Windows/spz_capi.dll     (Windows)
///   Assets/Plugins/macOS/libspz_capi.dylib  (macOS)
/// </summary>
public class SpzConverter
{
    private const string LibName = "spz_capi";

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern bool spz_convert_to_ply(string inputSpz, string outputPly);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
    private static extern bool spz_convert_to_spz(string inputPly, string outputSpz);

    /// <summary>Converts an SPZ file to PLY format.</summary>
    /// <param name="inputSpz">Absolute path to the input .spz file.</param>
    /// <param name="outputPly">Absolute path to the output .ply file.</param>
    /// <returns>True on success, false on failure.</returns>
    public static bool ConvertToPly(string inputSpz, string outputPly)
    {
        return spz_convert_to_ply(inputSpz, outputPly);
    }

    /// <summary>Converts a PLY file to SPZ format.</summary>
    /// <param name="inputPly">Absolute path to the input .ply file.</param>
    /// <param name="outputSpz">Absolute path to the output .spz file.</param>
    /// <returns>True on success, false on failure.</returns>
    public static bool ConvertToSpz(string inputPly, string outputSpz)
    {
        return spz_convert_to_spz(inputPly, outputSpz);
    }
}
