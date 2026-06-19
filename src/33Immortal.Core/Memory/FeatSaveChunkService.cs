using System.Text;

namespace Immortal33.Core.Memory;

/// <summary>
/// Locates a FeatSaveChunk IL2CPP object and writes feat level (full-game CE table Lua port).
/// </summary>
public static class FeatSaveChunkService
{
    private static readonly byte[] FeatSaveChunkName = Encoding.ASCII.GetBytes("FeatSaveChunk");
    private static readonly byte[] DanteNamespace = Encoding.ASCII.GetBytes("Dante");

    public sealed record SetFeatLevelResult(IntPtr ObjectAddress, int TargetLevel);

    public static SetFeatLevelResult SetFeatLevel(GameProcess process, int currentLevel, int targetLevel)
    {
        IntPtr obj = FindFeatSaveChunk(process, currentLevel)
            ?? throw new InvalidOperationException(
                $"No FeatSaveChunk matched current level {currentLevel}. Set your real level and run from the main menu.");

        process.WriteInt32(obj + 0x2C, targetLevel);
        process.WriteByte(obj + 0x14, 1);
        process.WriteByte(obj + 0x15, 1);
        return new SetFeatLevelResult(obj, targetLevel);
    }

    private static IntPtr? FindFeatSaveChunk(GameProcess process, int currentLevel)
    {
        List<IntPtr> nameHits = ProcessMemoryScanner.ScanBytes(process, FeatSaveChunkName);
        if (nameHits.Count == 0)
            return null;

        HashSet<ulong> namespaceSet = ProcessMemoryScanner.ScanBytes(process, DanteNamespace)
            .Select(a => (ulong)a.ToInt64())
            .ToHashSet();

        var classCandidates = new HashSet<ulong>();

        foreach (IntPtr nameAddr in nameHits)
        {
            ulong name = (ulong)nameAddr.ToInt64();
            foreach (IntPtr refAddr in ProcessMemoryScanner.ScanQword(process, name))
            {
                long refValue = refAddr.ToInt64();
                long classAddr = refValue - 0x10;
                if (classAddr <= 0)
                    continue;

                if (!process.TryReadQword((IntPtr)(classAddr + 0x10), out ulong namePtr) || namePtr != name)
                    continue;

                if (namespaceSet.Count > 0)
                {
                    if (!process.TryReadQword((IntPtr)(classAddr + 0x18), out ulong nsPtr) || !namespaceSet.Contains(nsPtr))
                        continue;
                }

                classCandidates.Add((ulong)classAddr);
            }
        }

        foreach (ulong classAddr in classCandidates)
        {
            foreach (IntPtr objRef in ProcessMemoryScanner.ScanQword(process, classAddr))
            {
                long objAddr = objRef.ToInt64();
                if (!process.TryReadQword((IntPtr)objAddr, out ulong klass) || klass != classAddr)
                    continue;

                if (!process.TryReadInt32((IntPtr)(objAddr + 0x2C), out int featLevel) || featLevel != currentLevel)
                    continue;

                if (!process.TryReadInt32((IntPtr)(objAddr + 0x30), out int featProgress))
                    continue;

                if (featProgress < 0 || featProgress > 1_000_000)
                    continue;

                return (IntPtr)objAddr;
            }
        }

        return null;
    }
}
