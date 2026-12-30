using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MonkeMessaging;

internal static class EncryptionStuff
{
    private const string BackupAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int KdfRounds = 100000;

    private static readonly byte[] CipherTagBytes = Encoding.UTF8.GetBytes("enc");
    private static readonly byte[] AuthTagBytes = Encoding.UTF8.GetBytes("mac");
    private static readonly long[] CurveConstA24 = { 0xdb41, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    public static string GenerateRecoveryCode(int len = 12)
    {
        var chars = new char[len];
        int cutoff = (256 / BackupAlphabet.Length) * BackupAlphabet.Length;
        byte[] tmp = new byte[16];
        int pos = 0;

        using var rng = new RNGCryptoServiceProvider();
        while (pos < len) {
            rng.GetBytes(tmp);
            for (int i = 0; i < tmp.Length && pos < len; i++) {
                if (tmp[i] >= cutoff) continue;
                chars[pos++] = BackupAlphabet[tmp[i] % BackupAlphabet.Length];
            }
        }
        return new string(chars);
    }

    public static string NormalizeRecoveryCode(string rawCode) {
        if (string.IsNullOrEmpty(rawCode)) return "";

        string s = rawCode.Trim().ToUpperInvariant();
        var cleanBuf = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++) {
            if (char.IsLetterOrDigit(s[i])) cleanBuf.Append(s[i]);
        }
        return cleanBuf.ToString();
    }

    public static string RecoveryAuthHash(string rawCode)
    {
        string cleaned = NormalizeRecoveryCode(rawCode);
        byte[] preimage = Encoding.UTF8.GetBytes("monke-auth:" + cleaned);
        using var sha = SHA256.Create();
        return ToHex(sha.ComputeHash(preimage));
    }


    public static (string privateKey, string publicKey) GenerateKeyPair()
    {
        byte[] privRaw = RandomBytes(32);
        privRaw[0] &= 248;
        privRaw[31] = (byte)((privRaw[31] & 127) | 64);

        byte[] baseU = new byte[32];
        baseU[0] = 9;
        byte[] pubRaw = ScalarMult(privRaw, baseU);
        return (Convert.ToBase64String(privRaw), Convert.ToBase64String(pubRaw));
    }

    public static string? EncryptPrivateKey(string privB64, string rawCode)
    {
        if (!TryDecode32(privB64, out byte[] privBytes)) return null;

        byte[] saltBytes = RandomBytes(16);
        byte[] ivBytes = RandomBytes(16);
        byte[] kdfPass = Encoding.UTF8.GetBytes("monke-key:" + NormalizeRecoveryCode(rawCode));
        byte[] masterKey = Pbkdf2Sha256(kdfPass, saltBytes, KdfRounds, 32);

        byte[] aesKey = Sha256Concat(masterKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(masterKey, AuthTagBytes);
        byte[] cipherBytes = AesCbcEncrypt(aesKey, ivBytes, privBytes);
        byte[] macTag = HmacSha256(hmacKey, Concat(new byte[] { 0x02 }, saltBytes, ivBytes, cipherBytes));

        return "k1:" + Convert.ToBase64String(Concat(saltBytes, ivBytes, macTag, cipherBytes));
    }

    public static string? DecryptPrivateKey(string? encryptedBlob, string rawCode)
    {
        if (string.IsNullOrEmpty(encryptedBlob) || !encryptedBlob!.StartsWith("k1:", StringComparison.Ordinal)) return null;

        byte[] wireData;
        try { wireData = Convert.FromBase64String(encryptedBlob.Substring(3)); }
        catch (FormatException) { return null; }

        if (wireData.Length < 80 || (wireData.Length - 64) % 16 != 0) return null;

        byte[] saltBytes = Slice(wireData, 0, 16);
        byte[] ivBytes = Slice(wireData, 16, 16);
        byte[] macTag = Slice(wireData, 32, 32);
        byte[] cipherBytes = Slice(wireData, 64, wireData.Length - 64);

        byte[] kdfPass = Encoding.UTF8.GetBytes("monke-key:" + NormalizeRecoveryCode(rawCode));
        byte[] masterKey = Pbkdf2Sha256(kdfPass, saltBytes, KdfRounds, 32);
        byte[] aesKey = Sha256Concat(masterKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(masterKey, AuthTagBytes);

        byte[] expectedMac = HmacSha256(hmacKey, Concat(new byte[] { 0x02 }, saltBytes, ivBytes, cipherBytes));
        if (!FixedTimeEquals(expectedMac, macTag)) return null;

        try {
            byte[] plainBytes = AesCbcDecrypt(aesKey, ivBytes, cipherBytes);
            if (plainBytes.Length != 32) return null;
            return Convert.ToBase64String(plainBytes);
        } catch (CryptographicException) {
            return null;
        }
    }

    public static string? EncryptMessage(string myPriv, string peerPub, string plainMessage)
    {
        byte[]? sharedKey = SharedSecret(myPriv, peerPub);
        if (sharedKey == null) return null;

        byte[] saltBytes = RandomBytes(16);
        byte[] ivBytes = RandomBytes(16);
        byte[] perMsgKey = HmacSha256(sharedKey, saltBytes);
        byte[] aesKey = Sha256Concat(perMsgKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(perMsgKey, AuthTagBytes);

        byte[] plainUtf8 = Encoding.UTF8.GetBytes(plainMessage);
        byte[] cipherBytes = AesCbcEncrypt(aesKey, ivBytes, plainUtf8);
        byte[] macTag = HmacSha256(hmacKey, Concat(new byte[] { 0x01 }, saltBytes, ivBytes, cipherBytes));
        return "e1:" + Convert.ToBase64String(Concat(saltBytes, ivBytes, macTag, cipherBytes));
    }

    public static string DecryptMessage(string? myPriv, string? peerPub, string? rawWire)
    {
        if (string.IsNullOrEmpty(rawWire)) return string.Empty;
        if (!rawWire!.StartsWith("e1:", StringComparison.Ordinal)) return rawWire;
        if (string.IsNullOrEmpty(myPriv) || string.IsNullOrEmpty(peerPub)) return "[UNREADABLE MSG]";

        byte[] wireData;
        try { wireData = Convert.FromBase64String(rawWire.Substring(3)); }
        catch (FormatException) { return "[UNREADABLE MSG]"; }

        if (wireData.Length < 80 || (wireData.Length - 64) % 16 != 0) return "[UNREADABLE MSG]";

        byte[]? sharedKey = SharedSecret(myPriv!, peerPub!);
        if (sharedKey == null) return "[UNREADABLE MSG]";

        byte[] saltBytes = Slice(wireData, 0, 16);
        byte[] ivBytes = Slice(wireData, 16, 16);
        byte[] macTag = Slice(wireData, 32, 32);
        byte[] cipherBytes = Slice(wireData, 64, wireData.Length - 64);

        byte[] perMsgKey = HmacSha256(sharedKey, saltBytes);
        byte[] aesKey = Sha256Concat(perMsgKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(perMsgKey, AuthTagBytes);

        byte[] expectedMac = HmacSha256(hmacKey, Concat(new byte[] { 0x01 }, saltBytes, ivBytes, cipherBytes));
        if (!FixedTimeEquals(expectedMac, macTag)) return "[UNREADABLE MSG]";

        try {
            byte[] plainBytes = AesCbcDecrypt(aesKey, ivBytes, cipherBytes);
            return Encoding.UTF8.GetString(plainBytes);
        } catch (CryptographicException) {
            return "[UNREADABLE MSG]";
        } catch (ArgumentException) {
            return "[UNREADABLE MSG]";
        }
    }

    public static string? ExtractMessageKey(string? myPriv, string? peerPub, string? rawWire)
    {
        if (string.IsNullOrEmpty(rawWire) || !rawWire!.StartsWith("e1:", StringComparison.Ordinal)) return null;
        if (string.IsNullOrEmpty(myPriv) || string.IsNullOrEmpty(peerPub)) return null;

        byte[] wireData;
        try { wireData = Convert.FromBase64String(rawWire.Substring(3)); }
        catch (FormatException) { return null; }

        if (wireData.Length < 80 || (wireData.Length - 64) % 16 != 0) return null;

        byte[]? sharedKey = SharedSecret(myPriv!, peerPub!);
        if (sharedKey == null) return null;

        byte[] saltBytes = Slice(wireData, 0, 16);
        byte[] perMsgKey = HmacSha256(sharedKey, saltBytes);
        return Convert.ToBase64String(perMsgKey);
    }

    public static string GenerateGroupKey()
    {
        return Convert.ToBase64String(RandomBytes(32));
    }

    public static string? EncryptGroupKey(string myPriv, string peerPub, string groupKeyB64)
    {
        if (!TryDecode32(groupKeyB64, out byte[] groupKeyBytes)) return null;
        byte[]? sharedKey = SharedSecret(myPriv, peerPub);
        if (sharedKey == null) return null;

        byte[] saltBytes = RandomBytes(16);
        byte[] ivBytes = RandomBytes(16);
        byte[] wrapKey = HmacSha256(sharedKey, saltBytes);
        byte[] aesKey = Sha256Concat(wrapKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(wrapKey, AuthTagBytes);

        byte[] cipherBytes = AesCbcEncrypt(aesKey, ivBytes, groupKeyBytes);
        byte[] macTag = HmacSha256(hmacKey, Concat(new byte[] { 0x04 }, saltBytes, ivBytes, cipherBytes));
        return "gk1:" + Convert.ToBase64String(Concat(saltBytes, ivBytes, macTag, cipherBytes));
    }

    public static string? DecryptGroupKey(string? myPriv, string? senderPub, string? rawBlob)
    {
        if (string.IsNullOrEmpty(rawBlob) || !rawBlob!.StartsWith("gk1:", StringComparison.Ordinal)) return null;
        if (string.IsNullOrEmpty(myPriv) || string.IsNullOrEmpty(senderPub)) return null;

        byte[] wireData;
        try { wireData = Convert.FromBase64String(rawBlob.Substring(4)); }
        catch (FormatException) { return null; }
        if (wireData.Length != 112) return null;

        byte[]? sharedKey = SharedSecret(myPriv!, senderPub!);
        if (sharedKey == null) return null;

        byte[] saltBytes = Slice(wireData, 0, 16);
        byte[] ivBytes = Slice(wireData, 16, 16);
        byte[] macTag = Slice(wireData, 32, 32);
        byte[] cipherBytes = Slice(wireData, 64, wireData.Length - 64);

        byte[] wrapKey = HmacSha256(sharedKey, saltBytes);
        byte[] aesKey = Sha256Concat(wrapKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(wrapKey, AuthTagBytes);

        byte[] expectedMac = HmacSha256(hmacKey, Concat(new byte[] { 0x04 }, saltBytes, ivBytes, cipherBytes));
        if (!FixedTimeEquals(expectedMac, macTag)) return null;

        try {
            byte[] plainBytes = AesCbcDecrypt(aesKey, ivBytes, cipherBytes);
            return plainBytes.Length == 32 ? Convert.ToBase64String(plainBytes) : null;
        } catch (CryptographicException) {
            return null;
        }
    }

    public static string? EncryptGroupMessage(string? groupKeyB64, string plainMessage)
    {
        if (!TryDecode32(groupKeyB64, out byte[] groupKeyBytes)) return null;

        byte[] saltBytes = RandomBytes(16);
        byte[] ivBytes = RandomBytes(16);
        byte[] perMsgKey = HmacSha256(groupKeyBytes, saltBytes);
        byte[] aesKey = Sha256Concat(perMsgKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(perMsgKey, AuthTagBytes);

        byte[] plainUtf8 = Encoding.UTF8.GetBytes(plainMessage);
        byte[] cipherBytes = AesCbcEncrypt(aesKey, ivBytes, plainUtf8);
        byte[] macTag = HmacSha256(hmacKey, Concat(new byte[] { 0x05 }, saltBytes, ivBytes, cipherBytes));
        return "g1:" + Convert.ToBase64String(Concat(saltBytes, ivBytes, macTag, cipherBytes));
    }

    public static string DecryptGroupMessage(string? groupKeyB64, string? rawWire)
    {
        if (string.IsNullOrEmpty(rawWire)) return string.Empty;
        if (!rawWire!.StartsWith("g1:", StringComparison.Ordinal)) return rawWire;
        if (!TryDecode32(groupKeyB64, out byte[] groupKeyBytes)) return "[UNREADABLE MSG]";

        byte[] wireData;
        try { wireData = Convert.FromBase64String(rawWire.Substring(3)); }
        catch (FormatException) { return "[UNREADABLE MSG]"; }
        if (wireData.Length < 80 || (wireData.Length - 64) % 16 != 0) return "[UNREADABLE MSG]";

        byte[] saltBytes = Slice(wireData, 0, 16);
        byte[] ivBytes = Slice(wireData, 16, 16);
        byte[] macTag = Slice(wireData, 32, 32);
        byte[] cipherBytes = Slice(wireData, 64, wireData.Length - 64);

        byte[] perMsgKey = HmacSha256(groupKeyBytes, saltBytes);
        byte[] aesKey = Sha256Concat(perMsgKey, CipherTagBytes);
        byte[] hmacKey = Sha256Concat(perMsgKey, AuthTagBytes);

        byte[] expectedMac = HmacSha256(hmacKey, Concat(new byte[] { 0x05 }, saltBytes, ivBytes, cipherBytes));
        if (!FixedTimeEquals(expectedMac, macTag)) return "[UNREADABLE MSG]";

        try {
            byte[] plainBytes = AesCbcDecrypt(aesKey, ivBytes, cipherBytes);
            return Encoding.UTF8.GetString(plainBytes);
        } catch (CryptographicException) {
            return "[UNREADABLE MSG]";
        } catch (ArgumentException) {
            return "[UNREADABLE MSG]";
        }
    }

    public static byte[]? SharedSecret(string myPriv, string peerPub)
    {
        if (!TryDecode32(myPriv, out byte[] privBytes) || !TryDecode32(peerPub, out byte[] pubBytes)) return null;

        byte[] secretOut = ScalarMult(privBytes, pubBytes);
        int check = 0;
        for (int i = 0; i < secretOut.Length; i++) check |= secretOut[i];

        if (check == 0) return null;
        return secretOut;
    }


    internal static byte[] ScalarMult(byte[] n, byte[] p)
    {
        byte[] clamped = new byte[32];
        Buffer.BlockCopy(n, 0, clamped, 0, 32);
        clamped[0] &= 248;
        clamped[31] = (byte)((clamped[31] & 127) | 64);

        long[] xLimbs = new long[16];
        Unpack25519(xLimbs, p);

        long[] a = new long[16];
        long[] b = new long[16];
        long[] c = new long[16];
        long[] d = new long[16];
        long[] tmpSum = new long[16];
        long[] tmpSq = new long[16];

        for (int i = 0; i < 16; i++) b[i] = xLimbs[i];
        a[0] = 1;
        d[0] = 1;

        for (int i = 254; i >= 0; i--)
        {
            int bit = (clamped[i >> 3] >> (i & 7)) & 1;
            Sel25519(a, b, bit);
            Sel25519(c, d, bit);
            Add(tmpSum, a, c);
            Sub(a, a, c);
            Add(c, b, d);
            Sub(b, b, d);
            Mul(d, tmpSum, tmpSum);
            Mul(tmpSq, a, a);
            Mul(a, c, a);
            Mul(c, b, tmpSum);
            Add(tmpSum, a, c);
            Sub(a, a, c);
            Mul(b, a, a);
            Sub(c, d, tmpSq);
            Mul(a, c, CurveConstA24);
            Add(a, a, d);
            Mul(c, c, a);
            Mul(a, d, tmpSq);
            Mul(d, b, xLimbs);
            Mul(b, tmpSum, tmpSum);
            Sel25519(a, b, bit);
            Sel25519(c, d, bit);
        }

        Inv25519(c, c);
        Mul(a, a, c);

        byte[] packed = new byte[32];
        Pack25519(packed, a);
        return packed;
    }

    private static void Sel25519(long[] p, long[] q, int b)
    {
        long mask = ~((long)b - 1L);
        for (int i = 0; i < 16; i++) {
            long tmp = mask & (p[i] ^ q[i]);
            p[i] ^= tmp;
            q[i] ^= tmp;
        }
    }

    private static void Car25519(long[] o)
    {
        for (int i = 0; i < 16; i++)
        {
            o[i] += 65536L;
            long carry = o[i] >> 16;
            int nextSlot = i < 15 ? i + 1 : 0;
            o[nextSlot] += carry - 1L + 37L * (carry - 1L) * (i == 15 ? 1L : 0L);
            o[i] -= carry << 16;
        }
    }

    private static void Unpack25519(long[] o, byte[] n) {
        for (int i = 0; i < 16; i++) o[i] = n[2 * i] + ((long)n[2 * i + 1] << 8);
        o[15] &= 0x7fff;
    }

    private static void Pack25519(byte[] o, long[] n)
    {
        long[] m = new long[16];
        long[] t = new long[16];
        for (int i = 0; i < 16; i++) t[i] = n[i];

        Car25519(t);
        Car25519(t);
        Car25519(t);

        for (int j = 0; j < 2; j++)
        {
            m[0] = t[0] - 0xffedL;
            for (int i = 1; i < 15; i++) {
                m[i] = t[i] - 0xffffL - ((m[i - 1] >> 16) & 1L);
                m[i - 1] &= 0xffffL;
            }
            m[15] = t[15] - 0x7fffL - ((m[14] >> 16) & 1L);
            int borrow = (int)((m[15] >> 16) & 1L);
            m[14] &= 0xffffL;
            Sel25519(t, m, 1 - borrow);
        }

        for (int i = 0; i < 16; i++) {
            o[2 * i] = (byte)(t[i] & 0xff);
            o[2 * i + 1] = (byte)(t[i] >> 8);
        }
    }

    private static void Add(long[] o, long[] a, long[] b) {
        for (int i = 0; i < 16; i++) o[i] = a[i] + b[i];
    }
    private static void Sub(long[] o, long[] a, long[] b) {
        for (int i = 0; i < 16; i++) o[i] = a[i] - b[i];
    }

    private static void Mul(long[] o, long[] a, long[] b)
    {
        long[] wide = new long[31];
        for (int i = 0; i < 16; i++) {
            for (int j = 0; j < 16; j++) wide[i + j] += a[i] * b[j];
        }
        for (int i = 0; i < 15; i++) wide[i] += 38L * wide[i + 16];
        for (int i = 0; i < 16; i++) o[i] = wide[i];

        Car25519(o);
        Car25519(o);
    }

    private static void Inv25519(long[] o, long[] inp)
    {
        long[] tmp = new long[16];
        for (int i = 0; i < 16; i++) tmp[i] = inp[i];

        for (int step = 253; step >= 0; step--) {
            Mul(tmp, tmp, tmp);
            if (step != 2 && step != 4) Mul(tmp, tmp, inp);
        }

        for (int i = 0; i < 16; i++) o[i] = tmp[i];
    }


    private static byte[] Pbkdf2Sha256(byte[] passBytes, byte[] saltBytes, int roundCount, int wantedBytes)
    {
        using var kdfHmac = new HMACSHA256(passBytes);
        byte[] outBytes = new byte[wantedBytes];
        byte[] saltCounter = new byte[saltBytes.Length + 4];
        Buffer.BlockCopy(saltBytes, 0, saltCounter, 0, saltBytes.Length);

        int offset = 0;
        int chunkNum = 1;
        while (offset < wantedBytes)
        {
            saltCounter[saltBytes.Length] = (byte)(chunkNum >> 24);
            saltCounter[saltBytes.Length + 1] = (byte)(chunkNum >> 16);
            saltCounter[saltBytes.Length + 2] = (byte)(chunkNum >> 8);
            saltCounter[saltBytes.Length + 3] = (byte)chunkNum;

            byte[] prevHash = kdfHmac.ComputeHash(saltCounter);
            byte[] xorBlock = new byte[prevHash.Length];
            Buffer.BlockCopy(prevHash, 0, xorBlock, 0, prevHash.Length);

            for (int i = 1; i < roundCount; i++) {
                prevHash = kdfHmac.ComputeHash(prevHash);
                for (int k = 0; k < xorBlock.Length; k++) xorBlock[k] ^= prevHash[k];
            }

            int takeBytes = Math.Min(xorBlock.Length, wantedBytes - offset);
            Buffer.BlockCopy(xorBlock, 0, outBytes, offset, takeBytes);
            offset += takeBytes;
            chunkNum++;
        }

        return outBytes;
    }

    private static byte[] AesCbcEncrypt(byte[] aesKey, byte[] ivBytes, byte[] plainData)
    {
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = aesKey;
        aes.IV = ivBytes;

        using var memBuf = new MemoryStream();
        using (var encStream = new CryptoStream(memBuf, aes.CreateEncryptor(), CryptoStreamMode.Write)) {
            encStream.Write(plainData, 0, plainData.Length);
        }
        return memBuf.ToArray();
    }

    private static byte[] AesCbcDecrypt(byte[] aesKey, byte[] ivBytes, byte[] cipherData)
    {
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = aesKey;
        aes.IV = ivBytes;

        using var memBuf = new MemoryStream();
        using (var decStream = new CryptoStream(memBuf, aes.CreateDecryptor(), CryptoStreamMode.Write)) {
            decStream.Write(cipherData, 0, cipherData.Length);
        }
        return memBuf.ToArray();
    }

    private static byte[] Sha256Concat(byte[] leftBytes, byte[] rightBytes) {
        using var sha = SHA256.Create();
        return sha.ComputeHash(Concat(leftBytes, rightBytes));
    }

    private static byte[] HmacSha256(byte[] hmacKey, byte[] msgBytes) {
        using var hmac = new HMACSHA256(hmacKey);
        return hmac.ComputeHash(msgBytes);
    }

    private static bool FixedTimeEquals(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    private static bool TryDecode32(string? b64Text, out byte[] decoded)
    {
        decoded = Array.Empty<byte>();
        if (string.IsNullOrEmpty(b64Text)) return false;

        try {
            decoded = Convert.FromBase64String(b64Text!.Trim());
            return decoded.Length == 32;
        } catch (FormatException) {
            return false;
        }
    }

    private static byte[] RandomBytes(int count) {
        byte[] tmp = new byte[count];
        using var rng = new RNGCryptoServiceProvider();
        rng.GetBytes(tmp);
        return tmp;
    }

    private static byte[] Concat(params byte[][] chunks)
    {
        int total = 0;
        for (int i = 0; i < chunks.Length; i++) total += chunks[i].Length;

        byte[] res = new byte[total];
        int offset = 0;
        for (int i = 0; i < chunks.Length; i++) {
            Buffer.BlockCopy(chunks[i], 0, res, offset, chunks[i].Length);
            offset += chunks[i].Length;
        }
        return res;
    }

    private static byte[] Slice(byte[] src, int startAt, int len) {
        byte[] res = new byte[len];
        Buffer.BlockCopy(src, startAt, res, 0, len);
        return res;
    }

    private static string ToHex(byte[] rawBytes) {
        var hexOut = new StringBuilder(rawBytes.Length * 2);
        for (int i = 0; i < rawBytes.Length; i++) hexOut.Append(rawBytes[i].ToString("x2"));
        return hexOut.ToString();
    }
}
