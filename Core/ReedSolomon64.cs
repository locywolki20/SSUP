using System;
using System.Collections.Generic;

namespace MaxiCodeDecoder.Core;

/// <summary>GF(64) with primitive polynomial x^6 + x + 1 (0x43), as used by MaxiCode.</summary>
public static class GF64
{
    public static readonly int[] Exp = new int[128];
    public static readonly int[] Log = new int[64];

    static GF64()
    {
        int x = 1;
        for (int i = 0; i < 63; i++)
        {
            Exp[i] = x;
            Log[x] = i;
            x <<= 1;
            if ((x & 0x40) != 0) x ^= 0x43;
        }
        for (int i = 63; i < 128; i++) Exp[i] = Exp[i - 63];
    }

    public static int Mul(int a, int b) => a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]];
    public static int Div(int a, int b)
    {
        if (b == 0) throw new DivideByZeroException();
        return a == 0 ? 0 : Exp[(Log[a] - Log[b] + 63) % 63];
    }
    public static int Pow(int e) => Exp[((e % 63) + 63) % 63];
}

public sealed record RsCorrection(int Position, int OldValue, int NewValue);

/// <summary>Reed-Solomon over GF(64), first consecutive root alpha^1. Index 0 = highest-degree coefficient.</summary>
public static class ReedSolomon64
{
    public static int[] Syndromes(int[] r, int nsym)
    {
        var s = new int[nsym];
        for (int j = 0; j < nsym; j++)
        {
            int a = GF64.Pow(j + 1), acc = 0;
            for (int i = 0; i < r.Length; i++) acc = GF64.Mul(acc, a) ^ r[i];
            s[j] = acc;
        }
        return s;
    }

    /// <summary>Corrects in place. Returns null when uncorrectable, otherwise the list of corrections.</summary>
    public static List<RsCorrection>? Decode(int[] r, int nsym)
    {
        int n = r.Length;
        var S = Syndromes(r, nsym);
        bool clean = true;
        foreach (int v in S) if (v != 0) { clean = false; break; }
        if (clean) return new List<RsCorrection>();

        // Berlekamp-Massey; polynomials in ascending powers
        var C = new int[nsym + 1]; C[0] = 1;
        var B = new int[nsym + 1]; B[0] = 1;
        int L = 0, m = 1, b = 1;
        for (int k = 0; k < nsym; k++)
        {
            int d = S[k];
            for (int i = 1; i <= L; i++) d ^= GF64.Mul(C[i], S[k - i]);
            if (d == 0) { m++; continue; }
            int coef = GF64.Div(d, b);
            if (2 * L <= k)
            {
                var T = (int[])C.Clone();
                for (int i = 0; i + m <= nsym; i++) C[i + m] ^= GF64.Mul(coef, B[i]);
                L = k + 1 - L;
                B = T; b = d; m = 1;
            }
            else
            {
                for (int i = 0; i + m <= nsym; i++) C[i + m] ^= GF64.Mul(coef, B[i]);
                m++;
            }
        }
        if (L == 0 || 2 * L > nsym) return null;

        // Chien search
        var positions = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int xinv = GF64.Pow(-(n - 1 - i));
            int acc = 0;
            for (int k = L; k >= 0; k--) acc = GF64.Mul(acc, xinv) ^ C[k];
            if (acc == 0) positions.Add(i);
        }
        if (positions.Count != L) return null;

        // Omega = S * Lambda mod x^nsym
        var omega = new int[nsym];
        for (int i = 0; i < nsym; i++)
        {
            int acc = 0;
            for (int k = 0; k <= Math.Min(i, L); k++) acc ^= GF64.Mul(C[k], S[i - k]);
            omega[i] = acc;
        }

        var fixes = new List<RsCorrection>();
        foreach (int pos in positions)
        {
            int xinv = GF64.Pow(-(n - 1 - pos));
            int num = 0;
            for (int k = nsym - 1; k >= 0; k--) num = GF64.Mul(num, xinv) ^ omega[k];
            int den = 0, xpow = 1, xinv2 = GF64.Mul(xinv, xinv);
            for (int k = 1; k <= L; k += 2) { den ^= GF64.Mul(C[k], xpow); xpow = GF64.Mul(xpow, xinv2); }
            if (den == 0) return null;
            int e = GF64.Div(num, den);
            fixes.Add(new RsCorrection(pos, r[pos], r[pos] ^ e));
        }
        foreach (var f in fixes) r[f.Position] = f.NewValue;

        foreach (int v in Syndromes(r, nsym))
            if (v != 0)
            {
                foreach (var f in fixes) r[f.Position] = f.OldValue;
                return null;
            }
        return fixes;
    }

    public static int[] Encode(int[] data, int nsym)
    {
        var gen = new int[] { 1 };
        for (int j = 1; j <= nsym; j++)
        {
            var q = new int[gen.Length + 1];
            int a = GF64.Pow(j);
            for (int i = 0; i < gen.Length; i++) { q[i] ^= gen[i]; q[i + 1] ^= GF64.Mul(gen[i], a); }
            gen = q;
        }
        var rem = new int[nsym];
        foreach (int d in data)
        {
            int fb = d ^ rem[0];
            Array.Copy(rem, 1, rem, 0, nsym - 1);
            rem[nsym - 1] = 0;
            if (fb != 0) for (int j = 0; j < nsym; j++) rem[j] ^= GF64.Mul(fb, gen[j + 1]);
        }
        var outp = new int[data.Length + nsym];
        Array.Copy(data, outp, data.Length);
        Array.Copy(rem, 0, outp, data.Length, nsym);
        return outp;
    }
}
