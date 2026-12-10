using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace SharpFlare.Sdk.Tasks;

/// <summary>
/// Scans a NativeAOT relocatable WebAssembly object file (<c>$(NativeObject)</c>) for defined
/// function symbols beginning with <c>sharpflare_</c> and emits <c>-Wl,--export=&lt;name&gt;</c> linker flags.
/// </summary>
public sealed class CollectSharpFlareWasmExportsTask : Microsoft.Build.Utilities.Task
{
    [Required]
    public string NativeObjectPath { get; set; } = string.Empty;

    [Output]
    public ITaskItem[] LinkerArgs { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        try
        {
            if (!File.Exists(NativeObjectPath))
            {
                Log.LogError($"SharpFlare: Expected NativeAOT Wasm object '{NativeObjectPath}' was not found.");
                return false;
            }

            var bytes = File.ReadAllBytes(NativeObjectPath);
            var exportedNames = ExtractDefinedSharpFlareFunctions(bytes);

            // Always ensure core SharpFlare WASI runtime helpers are exported if defined.
            var items = exportedNames
                .OrderBy(static n => n, StringComparer.Ordinal)
                .Select(static name => (ITaskItem)new TaskItem($"-Wl,--export={name}"))
                .ToArray();

            LinkerArgs = items;
            return true;
        }
        catch (Exception ex)
        {
            Log.LogErrorFromException(ex, showStackTrace: true);
            return false;
        }
    }

    internal static HashSet<string> ExtractDefinedSharpFlareFunctions(byte[] wasmBytes)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (wasmBytes is null || wasmBytes.Length < 8)
        {
            return result;
        }

        if (wasmBytes[0] != 0x00 || wasmBytes[1] != 0x61 || wasmBytes[2] != 0x73 || wasmBytes[3] != 0x6D
            || wasmBytes[4] != 0x01 || wasmBytes[5] != 0x00 || wasmBytes[6] != 0x00 || wasmBytes[7] != 0x00)
        {
            return result;
        }

        var pos = 8;
        while (pos < wasmBytes.Length)
        {
            var sectionId = wasmBytes[pos++];
            if (!GenerateSharpFlareWorkerTask.TryReadLebU32(wasmBytes, ref pos, out var sectionSize))
            {
                break;
            }
            if (sectionSize > (uint)(wasmBytes.Length - pos))
            {
                break;
            }

            var sectionEnd = pos + (int)sectionSize;
            if (sectionId == 0) // Custom section
            {
                var customPos = pos;
                if (GenerateSharpFlareWorkerTask.TryReadUtf8String(wasmBytes, ref customPos, sectionEnd, out var sectionName)
                    && string.Equals(sectionName, "linking", StringComparison.Ordinal))
                {
                    ParseLinkingSection(wasmBytes, customPos, sectionEnd, result);
                }
            }
            pos = sectionEnd;
        }

        return result;
    }

    private static void ParseLinkingSection(byte[] bytes, int pos, int sectionEnd, HashSet<string> output)
    {
        if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out var version) || version != 2)
        {
            return;
        }

        while (pos < sectionEnd)
        {
            var subType = bytes[pos++];
            if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out var subLen))
            {
                return;
            }
            if (subLen > (uint)(sectionEnd - pos))
            {
                return;
            }

            var subEnd = pos + (int)subLen;
            if (subType == 8) // WASM_SYMBOL_TABLE
            {
                ParseSymbolTable(bytes, pos, subEnd, output);
                return;
            }
            pos = subEnd;
        }
    }

    private static void ParseSymbolTable(byte[] bytes, int pos, int subEnd, HashSet<string> output)
    {
        const uint WasmSymUndefined = 0x10;
        const uint WasmSymExplicitName = 0x40;

        if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out var count))
        {
            return;
        }

        for (uint i = 0; i < count && pos < subEnd; i++)
        {
            var kind = bytes[pos++];
            if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out var flags))
            {
                return;
            }

            var isUndefined = (flags & WasmSymUndefined) != 0;
            var hasExplicitName = (flags & WasmSymExplicitName) != 0;

            switch (kind)
            {
                case 0: // SYMTAB_FUNCTION
                case 2: // SYMTAB_GLOBAL
                case 4: // SYMTAB_EVENT / TAG
                case 5: // SYMTAB_TABLE
                {
                    if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out _))
                    {
                        return;
                    }
                    if (!isUndefined || hasExplicitName)
                    {
                        if (!GenerateSharpFlareWorkerTask.TryReadUtf8String(bytes, ref pos, subEnd, out var symName))
                        {
                            return;
                        }
                        if (kind == 0 && !isUndefined && symName.StartsWith("sharpflare_", StringComparison.Ordinal))
                        {
                            output.Add(symName);
                        }
                    }
                    break;
                }
                case 1: // SYMTAB_DATA
                {
                    if (!GenerateSharpFlareWorkerTask.TryReadUtf8String(bytes, ref pos, subEnd, out _))
                    {
                        return;
                    }
                    if (!isUndefined)
                    {
                        if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out _)) return;
                        if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out _)) return;
                        if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out _)) return;
                    }
                    break;
                }
                case 3: // SYMTAB_SECTION
                {
                    if (!GenerateSharpFlareWorkerTask.TryReadLebU32(bytes, ref pos, out _))
                    {
                        return;
                    }
                    break;
                }
                default:
                    return;
            }
        }
    }
}
