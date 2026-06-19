namespace Immortal33.Core.Memory;

/// <summary>
/// Scans the live GameAssembly.dll module for an array-of-bytes signature.
/// Supports '*' and '??' wildcard tokens (matching Cheat Engine syntax).
/// </summary>
public static class PatternScanner
{
    private readonly record struct Token(byte Value, bool IsWildcard);

    public readonly record struct ScanResult(IntPtr Address, int MatchCount)
    {
        public bool IsUnique => MatchCount == 1;
        public bool Found => MatchCount >= 1;
    }

    /// <summary>
    /// Reads the module's bytes from the target and searches for the pattern.
    /// Returns the absolute address of the first match and how many matches exist.
    /// </summary>
    public static ScanResult Scan(GameProcess process, string aob)
    {
        Token[] tokens = Parse(aob);
        byte[] data = process.ReadBytes(process.ModuleBase, process.ModuleSize);

        IntPtr first = IntPtr.Zero;
        int count = 0;
        int limit = data.Length - tokens.Length;

        for (int i = 0; i <= limit; i++)
        {
            bool match = true;
            for (int j = 0; j < tokens.Length; j++)
            {
                Token t = tokens[j];
                if (!t.IsWildcard && data[i + j] != t.Value)
                {
                    match = false;
                    break;
                }
            }

            if (!match)
                continue;

            count++;
            if (count == 1)
                first = process.ModuleBase + i;
            else
                break; // we only care whether it is unique; stop after the second hit
        }

        return new ScanResult(first, count);
    }

    private static Token[] Parse(string aob)
    {
        string[] parts = aob.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tokens = new Token[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            if (p is "*" or "??" or "?")
                tokens[i] = new Token(0, true);
            else
                tokens[i] = new Token(Convert.ToByte(p, 16), false);
        }
        return tokens;
    }
}
