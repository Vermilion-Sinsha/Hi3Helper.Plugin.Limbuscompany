using Hi3Helper.Plugin.Core;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
// ReSharper disable IdentifierTypo
// ReSharper disable CommentTypo

namespace Hi3Helper.Plugin.Limbus;

/// <summary>
/// Provides necessary unmanaged API exports for the plugin to be loaded.
/// </summary>
public partial class LimbusCompany : SharedStaticV1Ext<LimbusCompany> // SharedStaticV1Ext<T> registers the extension exports,
                                                                      // including the game launch API (v0.1-update1) overridden in Exports.Ext1Update1.cs.
{
    static LimbusCompany() => Load<LimbusPlugin>(); // Loads the IPlugin instance as LimbusPlugin.

    [UnmanagedCallersOnly(EntryPoint = "TryGetApiExport", CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe int TryGetApiExport(char* exportName, void** delegateP) =>
        TryGetApiExportPointer(exportName, delegateP);

    [UnmanagedCallersOnly(EntryPoint = "DllProcessAttach")]
    private static void DllProcessAttach(nint hModule) { }
}
