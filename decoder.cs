using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

public static class KaiKeDecoder
{
    static readonly byte[] CoreKey = new byte[] { 0x68, 0x7A, 0x48, 0x52, 0x41, 0x6D, 0x73, 0x6F, 0x35, 0x6B, 0x49, 0x6E, 0x62, 0x61, 0x78, 0x57 };
    static readonly byte[] ModifyKey = new byte[] { 0x23, 0x31, 0x34, 0x6C, 0x6A, 0x6B, 0x5F, 0x21, 0x5C, 0x5D, 0x26, 0x30, 0x55, 0x3C, 0x27, 0x28 };

    static readonly int[][] BrTable = new int[][] {
        new int[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 },
        new int[] { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 }
    };
    static readonly int[][] SrTable = new int[][] {
        new int[] { 44100, 48000, 32000 },
        new int[] { 22050, 24000, 16000 },
        new int[] { 11025, 12000, 8000 }
    };

    static byte[] AesEcbDecrypt(byte[] key, byte[] data, int len)
    {
        int blockLen = len / 16 * 16;
        byte[] raw = new byte[blockLen];
        using (Aes aes = Aes.Create())
        {
            aes.Mode = CipherMode.ECB;
            aes.Padding = PaddingMode.None;
            aes.Key = key;
            using (ICryptoTransform dec = aes.CreateDecryptor())
            {
                dec.TransformBlock(data, 0, blockLen, raw, 0);
            }
        }
        int pad = raw[blockLen - 1];
        if (pad <= 0 || pad > 16) pad = 0;
        byte[] res = new byte[blockLen - pad];
        Buffer.BlockCopy(raw, 0, res, 0, res.Length);
        return res;
    }

    static byte[] ReadLenData(byte[] b, ref int pos)
    {
        if (pos + 4 > b.Length) return new byte[0];
        uint n = BitConverter.ToUInt32(b, pos);
        pos += 4;
        if (n == 0 || n > (uint)(b.Length - pos)) return new byte[0];
        byte[] d = new byte[n];
        Buffer.BlockCopy(b, pos, d, 0, (int)n);
        pos += (int)n;
        return d;
    }

    static byte[] BuildKeyBox(byte[] key)
    {
        byte[] box = new byte[256];
        for (int i = 0; i < 256; i++) box[i] = (byte)i;
        int keyLen = key.Length;
        int keyOffset = 0;
        byte lastByte = 0;
        for (int i = 0; i < 256; i++)
        {
            byte c = (byte)((box[i] + lastByte + key[keyOffset]) & 0xff);
            keyOffset++;
            if (keyOffset >= keyLen) keyOffset = 0;
            byte t = box[i];
            box[i] = box[c];
            box[c] = t;
            lastByte = c;
        }
        return box;
    }

    static byte Ks(byte[] box, int i)
    {
        int j = (i + 1) & 0xff;
        return box[(box[j] + box[(box[j] + j) & 0xff]) & 0xff];
    }

    // 解出候选起点处的明文头
    static int FrameLen(byte[] h, out int kind)
    {
        kind = 0;
        if (h[0] != 0xFF || (h[1] & 0xE0) != 0xE0) return 0;
        int verBits = (h[1] >> 3) & 0x03;
        int layer = (h[1] >> 1) & 0x03;
        if (verBits == 1 || layer != 1) return 0;          // 只要 Layer III
        int brIdx = (h[2] >> 4) & 0x0F;
        int srIdx = (h[2] >> 2) & 0x03;
        int pad = (h[2] >> 1) & 0x01;
        if (brIdx == 0 || brIdx == 15 || srIdx == 3) return 0;
        int tbl = (verBits == 3) ? 0 : 1;
        int srTbl = (verBits == 3) ? 0 : ((verBits == 2) ? 1 : 2);
        int br = BrTable[tbl][brIdx];
        int sr = SrTable[srTbl][srIdx];
        if (br == 0 || sr == 0) return 0;
        kind = verBits;
        if (verBits == 3) return (144 * br * 1000 / sr) + pad;
        return (72 * br * 1000 / sr) + pad;
    }

    static bool IsAudioStart(byte[] b, byte[] box, int pos)
    {
        if (pos + 16 > b.Length) return false;
        byte[] h = new byte[8];
        for (int i = 0; i < 8; i++) h[i] = (byte)(b[pos + i] ^ Ks(box, i));

        // ID3 头
        if (h[0] == 0x49 && h[1] == 0x44 && h[2] == 0x33) return (h[3] >= 2 && h[3] <= 4);

        // FLAC
        if (h[0] == 0x66 && h[1] == 0x4C && h[2] == 0x61 && h[3] == 0x43) return true;

        // MPEG 帧：要连续三帧都能对上
        int kind;
        int len1 = FrameLen(h, out kind);
        if (len1 <= 0) return false;
        int p2 = pos + len1;
        if (p2 + 4 > b.Length) return false;
        byte[] h2 = new byte[4];
        for (int i = 0; i < 4; i++) h2[i] = (byte)(b[p2 + i] ^ Ks(box, (len1 + i) & 0xff));
        int kind2;
        int len2 = FrameLen(h2, out kind2);
        if (len2 <= 0) return false;
        int p3 = p2 + len2;
        if (p3 + 4 > b.Length) return false;
        byte[] h3 = new byte[4];
        for (int i = 0; i < 4; i++) h3[i] = (byte)(b[p3 + i] ^ Ks(box, ((len1 + len2 + i) & 0xff)));
        int kind3;
        return FrameLen(h3, out kind3) > 0;
    }

    static string Field(string json, string name)
    {
        Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    static string ArtistField(string json)
    {
        Match m = Regex.Match(json, "\"artist\"\\s*:\\s*\\[\\s*\\[\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string Decode(string ncmPath, string outDirectory, out string format, out string title, out string artist)
    {
        byte[] b = File.ReadAllBytes(ncmPath);
        if (b.Length < 20 || Encoding.ASCII.GetString(b, 0, 8) != "CTENFDAM")
            throw new Exception("不是有效的 ncm 文件");

        int pos = 10;
        byte[] keyData = ReadLenData(b, ref pos);
        for (int i = 0; i < keyData.Length; i++) keyData[i] ^= 0x64;
        byte[] keyArea = AesEcbDecrypt(CoreKey, keyData, keyData.Length);
        if (keyArea.Length <= 17) throw new Exception("密钥盒解析失败");
        byte[] key = new byte[keyArea.Length - 17];
        Buffer.BlockCopy(keyArea, 17, key, 0, key.Length);

        byte[] modify = ReadLenData(b, ref pos);
        format = "mp3";
        title = null;
        artist = null;
        if (modify.Length > 22)
        {
            for (int i = 0; i < modify.Length; i++) modify[i] ^= 0x63;
            try
            {
                string b64 = Encoding.ASCII.GetString(modify, 22, modify.Length - 22);
                byte[] cipher = Convert.FromBase64String(b64);
                byte[] metaBytes = AesEcbDecrypt(ModifyKey, cipher, cipher.Length);
                string json = Encoding.UTF8.GetString(metaBytes, 6, metaBytes.Length - 6).TrimEnd('\0');
                string f = Field(json, "format");
                if (!string.IsNullOrEmpty(f)) format = f;
                title = Field(json, "musicName");
                artist = ArtistField(json);
            }
            catch { }
        }

        pos += 9;                 // crc32 + 间隔
        ReadLenData(b, ref pos);  // 封面，先跳过一个

        byte[] box = BuildKeyBox(key);

        // 在封面之后寻找真正的音频起点（可能还有附加图块）
        int audioStart = -1;
        int scanFrom = pos;
        int scanTo = Math.Min(b.Length - 16, pos + 2 * 1024 * 1024);
        for (int p = scanFrom; p < scanTo; p++)
        {
            if (IsAudioStart(b, box, p)) { audioStart = p; break; }
        }
        if (audioStart < 0) throw new Exception("找不到音频段");

        int audioLen = b.Length - audioStart;
        byte[] audio = new byte[audioLen];
        Buffer.BlockCopy(b, audioStart, audio, 0, audioLen);
        int chunk = 0x8000;
        for (int off = 0; off < audioLen; off += chunk)
        {
            int n = Math.Min(chunk, audioLen - off);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) & 0xff;
                audio[off + i] ^= box[(box[j] + box[(box[j] + j) & 0xff]) & 0xff];
            }
        }

        string baseName = Path.GetFileNameWithoutExtension(ncmPath);
        string outPath = Path.Combine(outDirectory, baseName + "." + format);
        int k = 2;
        while (File.Exists(outPath))
        {
            outPath = Path.Combine(outDirectory, baseName + " (" + k + ")." + format);
            k++;
        }
        File.WriteAllBytes(outPath, audio);
        return outPath;
    }
}
