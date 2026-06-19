namespace Immortal33.Core.Memory;

/// <summary>Small helpers to emit the handful of x64 instructions the trainer needs.</summary>
public static class X64
{
    /// <summary>5-byte near jump (E9 rel32). <paramref name="from"/> is the address of the jmp itself.</summary>
    public static byte[] JmpRel32(IntPtr from, IntPtr to)
    {
        long rel = to.ToInt64() - (from.ToInt64() + 5);
        if (rel < int.MinValue || rel > int.MaxValue)
            throw new InvalidOperationException("Relative jump target is outside the 2GB rel32 window.");

        var bytes = new byte[5];
        bytes[0] = 0xE9;
        BitConverter.GetBytes((int)rel).CopyTo(bytes, 1);
        return bytes;
    }

    /// <summary>5-byte jmp padded with NOPs (0x90) up to <paramref name="totalLength"/>.</summary>
    public static byte[] JmpRel32Padded(IntPtr from, IntPtr to, int totalLength)
    {
        if (totalLength < 5)
            throw new ArgumentOutOfRangeException(nameof(totalLength), "Need at least 5 bytes to write a rel32 jump.");

        byte[] jmp = JmpRel32(from, to);
        var result = new byte[totalLength];
        Array.Fill(result, (byte)0x90);
        jmp.CopyTo(result, 0);
        return result;
    }

    /// <summary>10-byte 'mov r64, imm64'. <paramref name="reg"/> uses the standard register encoding (0=rax..15=r15).</summary>
    public static byte[] MovRegImm64(int reg, long imm)
    {
        byte rex = (byte)(0x48 | ((reg >> 3) & 1)); // REX.W + REX.B for r8-r15
        byte opcode = (byte)(0xB8 + (reg & 7));
        var bytes = new byte[10];
        bytes[0] = rex;
        bytes[1] = opcode;
        BitConverter.GetBytes(imm).CopyTo(bytes, 2);
        return bytes;
    }

    /// <summary>6-byte 'imul r32, r32, imm32'.</summary>
    public static byte[] ImulRegRegImm32(int destReg, int srcReg, int imm)
    {
        var bytes = new byte[6];
        bytes[0] = 0x69;
        bytes[1] = (byte)(0xC0 | ((destReg & 7) << 3) | (srcReg & 7));
        BitConverter.GetBytes(imm).CopyTo(bytes, 2);
        return bytes;
    }
}
