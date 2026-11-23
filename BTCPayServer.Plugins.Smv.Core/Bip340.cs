using System;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace BTCPayServer.Plugins.Smv.Core;

/// <summary>
/// BIP-340 Schnorr signature VERIFICATION over secp256k1, dependency-free
/// (CBOR epic Phase 2, RFC-PLUGIN-016). Used to check a creator's Nostr
/// attestation before it is embedded in an object forever, and to verify
/// embedded attestations when rendering from the node alone.
///
/// Verification only — no secret material ever touches this code, so it is
/// written for clarity (affine arithmetic, BigInteger) rather than constant
/// time. Follows BIP-340 "Verification" step by step.
/// </summary>
public static class Bip340
{
    private static readonly BigInteger P = BigInteger.Parse("0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEFFFFFC2F", System.Globalization.NumberStyles.HexNumber);
    private static readonly BigInteger N = BigInteger.Parse("0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEBAAEDCE6AF48A03BBFD25E8CD0364141", System.Globalization.NumberStyles.HexNumber);
    private static readonly BigInteger Gx = BigInteger.Parse("079BE667EF9DCBBAC55A06295CE870B07029BFCDB2DCE28D959F2815B16F81798", System.Globalization.NumberStyles.HexNumber);
    private static readonly BigInteger Gy = BigInteger.Parse("0483ADA7726A3C4655DA4FBFC0E1108A8FD17B448A68554199C47D08FFB10D4B8", System.Globalization.NumberStyles.HexNumber);

    private readonly record struct Point(BigInteger X, BigInteger Y, bool Infinity)
    {
        public static readonly Point AtInfinity = new(BigInteger.Zero, BigInteger.Zero, true);
    }

    /// <summary>True iff <paramref name="signature"/> (64 bytes) is a valid BIP-340 signature of <paramref name="message"/> by x-only <paramref name="publicKey"/> (32 bytes).</summary>
    public static bool Verify(ReadOnlySpan<byte> signature, ReadOnlySpan<byte> message, ReadOnlySpan<byte> publicKey)
    {
        if (signature.Length != 64 || publicKey.Length != 32) return false;
        var pk = LiftX(ToInt(publicKey));
        if (pk is null) return false;
        var r = ToInt(signature[..32]);
        var s = ToInt(signature[32..]);
        if (r >= P || s >= N) return false;

        var challenge = TaggedHash("BIP0340/challenge", Concat(signature[..32], publicKey, message));
        var e = ToInt(challenge) % N;

        // R = s·G − e·P
        var sG = Multiply(new Point(Gx, Gy, false), s);
        var eP = Multiply(pk.Value, e);
        var R = Add(sG, Negate(eP));
        if (R.Infinity || !R.Y.IsEven || R.X != r) return false;
        return true;
    }

    public static bool Verify(string signatureHex, string messageHex, string publicKeyHex)
    {
        try
        {
            return Verify(Convert.FromHexString(signatureHex), Convert.FromHexString(messageHex), Convert.FromHexString(publicKeyHex));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static Point? LiftX(BigInteger x)
    {
        if (x >= P) return null;
        var c = (BigInteger.ModPow(x, 3, P) + 7) % P;
        var y = BigInteger.ModPow(c, (P + 1) / 4, P);
        if (BigInteger.ModPow(y, 2, P) != c) return null;
        return new Point(x, y.IsEven ? y : P - y, false);
    }

    private static Point Negate(Point a) => a.Infinity ? a : new Point(a.X, (P - a.Y) % P, false);

    private static Point Add(Point a, Point b)
    {
        if (a.Infinity) return b;
        if (b.Infinity) return a;
        BigInteger lambda;
        if (a.X == b.X)
        {
            if ((a.Y + b.Y) % P == 0) return Point.AtInfinity;
            lambda = Mod(3 * a.X * a.X * Inverse(2 * a.Y));
        }
        else
        {
            lambda = Mod((b.Y - a.Y) * Inverse(b.X - a.X));
        }
        var x = Mod(lambda * lambda - a.X - b.X);
        var y = Mod(lambda * (a.X - x) - a.Y);
        return new Point(x, y, false);
    }

    private static Point Multiply(Point p, BigInteger k)
    {
        var result = Point.AtInfinity;
        var addend = p;
        while (k > 0)
        {
            if (!k.IsEven) result = Add(result, addend);
            addend = Add(addend, addend);
            k >>= 1;
        }
        return result;
    }

    private static BigInteger Mod(BigInteger a) => ((a % P) + P) % P;

    private static BigInteger Inverse(BigInteger a) => BigInteger.ModPow(Mod(a), P - 2, P);

    private static BigInteger ToInt(ReadOnlySpan<byte> bigEndian) =>
        new(bigEndian, isUnsigned: true, isBigEndian: true);

    private static byte[] Concat(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c)
    {
        var o = new byte[a.Length + b.Length + c.Length];
        a.CopyTo(o);
        b.CopyTo(o.AsSpan(a.Length));
        c.CopyTo(o.AsSpan(a.Length + b.Length));
        return o;
    }

    private static byte[] TaggedHash(string tag, byte[] data)
    {
        var t = SHA256.HashData(Encoding.UTF8.GetBytes(tag));
        var buf = new byte[t.Length * 2 + data.Length];
        t.CopyTo(buf, 0);
        t.CopyTo(buf, t.Length);
        data.CopyTo(buf, t.Length * 2);
        return SHA256.HashData(buf);
    }
}
